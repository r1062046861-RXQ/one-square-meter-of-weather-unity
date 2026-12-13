using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace WeatherTown
{
    public enum StoryMusicCue
    {
        Silent = 0,
        OvertureVelvet = 1,
        WorkshopWaltz = 2,
        StormTension = 3,
        OneSqmReunion = 4,
        FinaleCranes = 5,
        SandboxLullaby = 6
    }

    public class ProceduralAudioSynth : MonoBehaviour
    {
        private const int SampleRate = 44100;

        public WeatherTownVRStageController stageController;
        public Transform stageRoot;

        private AudioClip _clipMusicBox;
        private AudioClip[] _clipPluckNotes;
        private AudioClip _clipPaperRustle;
        private AudioClip _clipRainLoop;
        private AudioClip _clipPulleyCreak;
        private AudioClip _clipClockBell;
        private AudioClip _clipCelloDrone;
        private AudioClip _clipUmbrellaPop;
        private AudioClip _clipWindChime;
        private AudioClip _clipCatPurr;
        private AudioClip _clipBirdChirp;
        private AudioClip _clipWaterSplash;
        private AudioClip _clipCelebration;
        private AudioClip _clipBrassDetent;
        private AudioClip _clipWindowKnock;
        private AudioClip _clipCordCreak;
        private AudioClip _clipOvertureVelvet;
        private AudioClip _clipWorkshopWaltz;
        private AudioClip _clipStormTension;
        private AudioClip _clipOneSqmReunion;
        private AudioClip _clipFinaleCranes;

        private const int SfxPoolSize = 8;
        private AudioSource _srcMusicBox;
        private AudioSource _srcRain;
        private AudioSource _srcCello;
        private AudioSource _srcPulley;
        private AudioSource _srcSfx3D;
        private AudioSource[] _sfxPool;
        private int _sfxPoolCursor;
        private AudioSource _srcClockBell3D;
        private AudioSource _musicDeckA;
        private AudioSource _musicDeckB;
        private bool _usingDeckA = true;
        private float _musicDeckTargetVol = 0.24f;
        private float _musicFadeStartVol = 0f;
        private float _musicCrossfadeT = 1f;
        private float _musicCrossfadeDur = 3.5f;
        private StoryMusicCue _currentCue = StoryMusicCue.Silent;

        public StoryMusicCue CurrentMusicCue => _currentCue;
        public float VoiceDuckMultiplier { get; set; } = 1.0f;
        public float ActiveMusicVolume => Mathf.Max(
            _musicDeckA != null ? _musicDeckA.volume : 0f,
            _musicDeckB != null ? _musicDeckB.volume : 0f);

        private float _targetRainVol;
        private float _targetCelloVol;
        private float _targetMusicVol;
        private float _targetPulleyVol;

        // Offline frame-accurate audio capture for -recordRehearsalVideo
        private bool _recActive;
        private int _recSamplesPerFrame = SampleRate / 30;
        private List<short> _recPcm;
        private Dictionary<AudioClip, float[]> _recClipCache;
        private AudioClip _recActiveClip;
        private AudioClip _recFadeClip;
        private int _recActivePos;
        private int _recFadePos;
        private int _recRainPos;
        private float _recActiveVol;
        private float _recFadeVol;
        private float _recRainVol;
        private struct RecOneShot { public float[] pcm; public int pos; public float vol; }
        private readonly List<RecOneShot> _recOneShots = new List<RecOneShot>(32);

        private void Awake()
        {
            if (stageController == null) stageController = FindFirstObjectByType<WeatherTownVRStageController>();
            if (stageRoot == null && stageController != null) stageRoot = stageController.stageRoot;

            WeatherTownUserSettings.EnsureLoaded();
            WeatherTownUserSettings.ApplyMasterAudio();

            BuildAllClips();
            BuildAudioSources();

            if (stageController != null)
            {
                stageController.OnScaleModeChanged += HandleScaleChanged;
                HandleScaleChanged(stageController.currentMode, stageController.CurrentScale);
            }
        }

        private void OnDestroy()
        {
            if (stageController != null)
            {
                stageController.OnScaleModeChanged -= HandleScaleChanged;
            }
        }

        private void HandleScaleChanged(StageScaleMode _, float scale)
        {
            float ratio = Mathf.Clamp(scale / 0.085f, 0.35f, 2.5f);
            ApplySpatialRange(_srcRain, 2.5f * ratio, 14f * ratio);
            ApplySpatialRange(_srcCello, 3.0f * ratio, 18f * ratio);
            float sfxMin = Mathf.Max(0.25f, 1.15f * ratio);
            float sfxMax = Mathf.Max(6.0f, 12.0f * ratio);
            if (_sfxPool != null)
            {
                for (int i = 0; i < _sfxPool.Length; i++)
                    ApplySpatialRange(_sfxPool[i], sfxMin, sfxMax);
            }
            else
            {
                ApplySpatialRange(_srcSfx3D, sfxMin, sfxMax);
            }
            ApplySpatialRange(_srcClockBell3D, Mathf.Max(0.55f, 2.0f * ratio), Mathf.Max(10.0f, 18f * ratio));
        }

        private static void ApplySpatialRange(AudioSource src, float minD, float maxD)
        {
            if (src == null) return;
            src.minDistance = minD;
            src.maxDistance = maxD;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            WeatherTownUserSettings.ApplyMasterAudio();
            float voiceDuck = Mathf.Clamp(VoiceDuckMultiplier, 0.35f, 1.0f);
            float musicScale = WeatherTownUserSettings.EffectiveMusicScale * voiceDuck;
            float ambScale = WeatherTownUserSettings.EffectiveAmbienceScale * Mathf.Lerp(0.75f, 1.0f, voiceDuck);

            if (_srcMusicBox != null)
                _srcMusicBox.volume = Mathf.MoveTowards(_srcMusicBox.volume, Mathf.Clamp01(_targetMusicVol * 1.45f * musicScale), dt * 0.65f);
            if (_srcRain != null)
                _srcRain.volume = Mathf.MoveTowards(_srcRain.volume, Mathf.Clamp01(_targetRainVol * ambScale), dt * 0.50f);
            if (_srcCello != null)
                _srcCello.volume = Mathf.MoveTowards(_srcCello.volume, Mathf.Clamp01(_targetCelloVol * 1.45f * musicScale), dt * 0.45f);
            if (_srcPulley != null)
                _srcPulley.volume = Mathf.MoveTowards(_srcPulley.volume, Mathf.Clamp01(_targetPulleyVol * ambScale), dt * 0.65f);

            AudioSource activeDeck = _usingDeckA ? _musicDeckA : _musicDeckB;
            AudioSource fadeDeck = _usingDeckA ? _musicDeckB : _musicDeckA;
            // Boosted Quest 3 / PICO open-ear speaker presence (1.72x base deck gain, cleanly scaled by VR Music Volume 0%..150%)
            float want = _currentCue == StoryMusicCue.Silent ? 0f : Mathf.Clamp01(Mathf.Clamp(_musicDeckTargetVol * 1.72f, 0f, 0.96f) * musicScale);
            if (_musicCrossfadeT < 1f)
            {
                _musicCrossfadeT = Mathf.Clamp01(_musicCrossfadeT + dt / Mathf.Max(0.4f, _musicCrossfadeDur));
                float smooth = _musicCrossfadeT * _musicCrossfadeT * (3f - 2f * _musicCrossfadeT);
                float inGain = Mathf.Sin(smooth * Mathf.PI * 0.5f);
                float outGain = Mathf.Cos(smooth * Mathf.PI * 0.5f);
                if (activeDeck != null) activeDeck.volume = want * inGain;
                if (fadeDeck != null)
                {
                    fadeDeck.volume = _musicFadeStartVol * outGain;
                    if (_musicCrossfadeT >= 0.999f && fadeDeck.isPlaying)
                    {
                        fadeDeck.volume = 0f;
                        fadeDeck.Stop();
                    }
                }
            }
            else
            {
                if (activeDeck != null) activeDeck.volume = Mathf.MoveTowards(activeDeck.volume, want, dt * 1.2f);
                if (fadeDeck != null && fadeDeck.isPlaying)
                {
                    fadeDeck.volume = Mathf.MoveTowards(fadeDeck.volume, 0f, dt * 0.35f);
                    if (fadeDeck.volume <= 0.001f) fadeDeck.Stop();
                }
            }
        }

        public void SetStoryMusicCue(StoryMusicCue cue, float volume = 0.52f, float fadeSec = 3.5f)
        {
            if (volume > 1.0f)
            {
                fadeSec = Mathf.Clamp(volume * 1.55f, 2.8f, 4.5f);
                volume = 0.52f;
            }
            _musicDeckTargetVol = Mathf.Clamp(volume, 0.08f, 0.95f);
            if (cue == _currentCue) return;
            _currentCue = cue;

            AudioClip nextClip = GetClipForCue(cue);
            AudioSource prevActive = _usingDeckA ? _musicDeckA : _musicDeckB;
            _musicFadeStartVol = prevActive != null ? prevActive.volume : 0f;
            _musicCrossfadeDur = Mathf.Clamp(fadeSec, 1.5f, 5.0f);
            _musicCrossfadeT = 0f;

            if (_recActive)
            {
                _recFadeClip = _recActiveClip;
                _recFadePos = _recActivePos;
                _recFadeVol = _recActiveVol;
                _recActiveClip = nextClip;
                _recActivePos = 0;
                _recActiveVol = 0f;
            }
            _usingDeckA = !_usingDeckA;
            AudioSource nextDeck = _usingDeckA ? _musicDeckA : _musicDeckB;
            if (nextDeck != null)
            {
                nextDeck.Stop();
                nextDeck.clip = nextClip;
                nextDeck.volume = 0f;
                if (nextClip != null && cue != StoryMusicCue.Silent)
                {
                    nextDeck.Play();
                }
            }
        }

        public void SetRainAmbience(float rain01)
        {
            _targetRainVol = Mathf.Clamp01(rain01) * 0.16f;
        }

        private AudioClip GetClipForCue(StoryMusicCue cue)
        {
            switch (cue)
            {
                case StoryMusicCue.OvertureVelvet: return _clipOvertureVelvet;
                case StoryMusicCue.WorkshopWaltz: return _clipWorkshopWaltz;
                case StoryMusicCue.StormTension: return _clipStormTension;
                case StoryMusicCue.OneSqmReunion: return _clipOneSqmReunion;
                case StoryMusicCue.FinaleCranes:
                case StoryMusicCue.SandboxLullaby: return _clipFinaleCranes;
                default: return null;
            }
        }

        public void SetAmbienceMix(float musicBoxVol, float rainVol, float celloVol, float pulleyVol)
        {
            _targetMusicVol = Mathf.Clamp01(musicBoxVol);
            _targetRainVol = Mathf.Clamp01(rainVol);
            _targetCelloVol = Mathf.Clamp01(celloVol);
            _targetPulleyVol = Mathf.Clamp01(pulleyVol);
        }

        private AudioSource AcquireSfxVoice()
        {
            if (_sfxPool == null || _sfxPool.Length == 0) return _srcSfx3D;
            for (int i = 0; i < _sfxPool.Length; i++)
            {
                int idx = (_sfxPoolCursor + i) % _sfxPool.Length;
                if (_sfxPool[idx] != null && !_sfxPool[idx].isPlaying)
                {
                    _sfxPoolCursor = (idx + 1) % _sfxPool.Length;
                    return _sfxPool[idx];
                }
            }
            AudioSource voice = _sfxPool[_sfxPoolCursor];
            _sfxPoolCursor = (_sfxPoolCursor + 1) % _sfxPool.Length;
            return voice;
        }

        private void PlayPooledSfx3D(AudioClip clip, Vector3 worldPos, float volume, float pitch = 1f, float recScale = 0.85f)
        {
            if (clip == null) return;
            AudioSource src = AcquireSfxVoice();
            if (src == null) return;
            src.transform.position = worldPos;
            src.volume = 1f;
            src.pitch = Mathf.Clamp(pitch, 0.5f, 2.2f);
            src.PlayOneShot(clip, Mathf.Clamp01(volume * WeatherTownUserSettings.EffectiveSfxScale));
            if (_recActive) EnqueueRecOneShot(clip, volume * recScale);
        }

        public void PlaySettingsPreviewTone()
        {
            if (_clipPluckNotes == null || _clipPluckNotes.Length == 0) return;
            Vector3 listenerPos = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            PlayPooledSfx3D(_clipPluckNotes[2], listenerPos, 0.72f, 1f, 0f);
        }

        public void PlayPluckNote(int noteIdx, Vector3 worldPos, float volume = 0.55f)
        {
            if (_clipPluckNotes == null || _clipPluckNotes.Length == 0) return;
            int idx = Mathf.Abs(noteIdx) % _clipPluckNotes.Length;
            PlayPooledSfx3D(_clipPluckNotes[idx], worldPos, volume, 1f, 0.85f);
        }

        public void PlayPaperRustle(Vector3 worldPos, float volume = 0.45f)
        {
            PlayPooledSfx3D(_clipPaperRustle, worldPos, volume, 1f + Random.Range(-0.04f, 0.04f), 0.85f);
        }

        public void PlayClockBell(Vector3 clockWorldPos, float volume = 0.80f)
        {
            if (_srcClockBell3D == null || _clipClockBell == null) return;
            _srcClockBell3D.transform.position = clockWorldPos;
            _srcClockBell3D.volume = 1f;
            _srcClockBell3D.pitch = 1f;
            _srcClockBell3D.PlayOneShot(_clipClockBell, Mathf.Clamp01(volume * WeatherTownUserSettings.EffectiveSfxScale));
            if (_recActive) EnqueueRecOneShot(_clipClockBell, volume * 0.90f);
        }

        public void PlayUmbrellaPop(Vector3 worldPos, float volume = 0.85f)
        {
            PlayPooledSfx3D(_clipUmbrellaPop, worldPos, volume, 1f, 0.90f);
        }

        public void PlayWindChime(Vector3 worldPos, int step = 0, float volume = 0.50f)
        {
            if (_clipWindChime == null) return;
            float[] ratios = { 1.0f, 1.122f, 1.26f, 1.498f, 1.682f, 2.0f };
            float pitch = ratios[Mathf.Abs(step) % ratios.Length];
            PlayPooledSfx3D(_clipWindChime, worldPos, volume, pitch, 0.80f);
        }

        public void PlayCatPurrChime(Vector3 worldPos, float volume = 0.55f)
        {
            PlayPooledSfx3D(_clipCatPurr, worldPos, volume, 1f, 0.85f);
        }

        public void PlayBirdChirp(Vector3 worldPos, float volume = 0.46f)
        {
            PlayPooledSfx3D(_clipBirdChirp, worldPos, volume, 1f + Random.Range(-0.05f, 0.06f), 0.80f);
        }

        public void PlayWaterSplash(Vector3 worldPos, float volume = 0.48f)
        {
            PlayPooledSfx3D(_clipWaterSplash, worldPos, volume, 1f + Random.Range(-0.04f, 0.04f), 0.80f);
        }

        public void PlayCelebrationFanfare(Vector3 worldPos, float volume = 0.68f)
        {
            PlayPooledSfx3D(_clipCelebration, worldPos, volume, 1f, 0.90f);
        }

        public void PlayBrassDetentClick(Vector3 worldPos, float pitch = 1.0f, float volume = 0.58f)
        {
            PlayPooledSfx3D(_clipBrassDetent, worldPos, volume, pitch, 0.78f);
        }

        public void PlayWindowKnock(Vector3 worldPos, float volume = 0.66f)
        {
            PlayPooledSfx3D(_clipWindowKnock, worldPos, volume, 1f + Random.Range(-0.03f, 0.03f), 0.82f);
        }

        public void PlayCordPullCreak(Vector3 worldPos, float pitch = 1.0f, float volume = 0.52f)
        {
            PlayPooledSfx3D(_clipCordCreak, worldPos, volume, pitch, 0.75f);
        }

        public void BeginOfflineAudioCapture(int fps = 30)
        {
            _recActive = true;
            _recSamplesPerFrame = Mathf.Max(1, SampleRate / Mathf.Max(1, fps));
            _recPcm = new List<short>(SampleRate * 2 * 130);
            _recClipCache = new Dictionary<AudioClip, float[]>();
            _recOneShots.Clear();
            _recActiveClip = GetClipForCue(_currentCue);
            _recActivePos = 0;
            _recActiveVol = _currentCue == StoryMusicCue.Silent ? 0f : Mathf.Clamp(_musicDeckTargetVol, 0f, 0.78f);
            _recFadeClip = null;
            _recFadePos = 0;
            _recFadeVol = 0f;
            _recRainPos = 0;
            _recRainVol = _targetRainVol;
        }

        public void CaptureAudioFrame()
        {
            if (!_recActive || _recPcm == null) return;
            float[] actPcm = GetClipPcm(_recActiveClip);
            float[] fadePcm = GetClipPcm(_recFadeClip);
            float[] rainPcm = GetClipPcm(_clipRainLoop);
            int actFrames = actPcm != null ? (actPcm.Length >> 1) : 0;
            int fadeFrames = fadePcm != null ? (fadePcm.Length >> 1) : 0;
            int rainFrames = rainPcm != null ? (rainPcm.Length >> 1) : 0;

            float wantMusic = _currentCue == StoryMusicCue.Silent ? 0f : Mathf.Clamp(_musicDeckTargetVol, 0f, 0.78f);
            float actStep = 0.38f / SampleRate;
            float fadeStep = 0.45f / SampleRate;
            float rainStep = 0.50f / SampleRate;

            for (int i = 0; i < _recSamplesPerFrame; i++)
            {
                _recActiveVol = Mathf.MoveTowards(_recActiveVol, wantMusic, actStep);
                _recFadeVol = Mathf.MoveTowards(_recFadeVol, 0f, fadeStep);
                _recRainVol = Mathf.MoveTowards(_recRainVol, _targetRainVol, rainStep);

                float mixL = 0f;
                float mixR = 0f;
                if (actFrames > 0 && _recActiveVol > 0.0005f)
                {
                    int idx = (_recActivePos % actFrames) << 1;
                    mixL += actPcm[idx] * _recActiveVol;
                    mixR += actPcm[idx + 1] * _recActiveVol;
                    _recActivePos = (_recActivePos + 1) % actFrames;
                }
                if (fadeFrames > 0 && _recFadeVol > 0.0005f)
                {
                    int idx = (_recFadePos % fadeFrames) << 1;
                    mixL += fadePcm[idx] * _recFadeVol;
                    mixR += fadePcm[idx + 1] * _recFadeVol;
                    _recFadePos = (_recFadePos + 1) % fadeFrames;
                }
                if (rainFrames > 0 && _recRainVol > 0.0005f)
                {
                    int idx = (_recRainPos % rainFrames) << 1;
                    float rv = _recRainVol * 0.40f;
                    mixL += rainPcm[idx] * rv;
                    mixR += rainPcm[idx + 1] * rv;
                    _recRainPos = (_recRainPos + 1) % rainFrames;
                }

                for (int s = _recOneShots.Count - 1; s >= 0; s--)
                {
                    var os = _recOneShots[s];
                    int osFrames = os.pcm != null ? (os.pcm.Length >> 1) : 0;
                    if (osFrames == 0 || os.pos >= osFrames)
                    {
                        _recOneShots.RemoveAt(s);
                        continue;
                    }
                    int idx = os.pos << 1;
                    float ov = os.vol * 0.45f;
                    mixL += os.pcm[idx] * ov;
                    mixR += os.pcm[idx + 1] * ov;
                    os.pos++;
                    _recOneShots[s] = os;
                }

                float cL = (float)System.Math.Tanh(mixL * 1.08);
                float cR = (float)System.Math.Tanh(mixR * 1.08);
                _recPcm.Add((short)Mathf.RoundToInt(Mathf.Clamp(cL, -1f, 1f) * 32767f));
                _recPcm.Add((short)Mathf.RoundToInt(Mathf.Clamp(cR, -1f, 1f) * 32767f));
            }
        }

        public bool FinishOfflineAudioCaptureToWav(string wavPath)
        {
            _recActive = false;
            if (_recPcm == null || _recPcm.Count == 0 || string.IsNullOrEmpty(wavPath)) return false;
            try
            {
                string dir = Path.GetDirectoryName(wavPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                int dataBytes = _recPcm.Count * 2;
                using (var fs = new FileStream(wavPath, FileMode.Create, FileAccess.Write))
                using (var bw = new BinaryWriter(fs))
                {
                    bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                    bw.Write(36 + dataBytes);
                    bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
                    bw.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
                    bw.Write(16);
                    bw.Write((short)1);           // PCM
                    bw.Write((short)2);           // Stereo
                    bw.Write(SampleRate);         // 44100 Hz
                    bw.Write(SampleRate * 4);     // ByteRate (44100 * 2ch * 2bytes)
                    bw.Write((short)4);           // BlockAlign
                    bw.Write((short)16);          // BitsPerSample
                    bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));
                    bw.Write(dataBytes);
                    for (int i = 0; i < _recPcm.Count; i++) bw.Write(_recPcm[i]);
                }
                _recPcm.Clear();
                _recOneShots.Clear();
                return true;
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[ProceduralAudioSynth] Failed to write offline WAV: {ex.Message}");
                return false;
            }
        }

        private float[] GetClipPcm(AudioClip clip)
        {
            if (clip == null) return null;
            if (_recClipCache != null && _recClipCache.TryGetValue(clip, out var cached)) return cached;
            int srcSamples = clip.samples;
            int ch = Mathf.Max(1, clip.channels);
            if (srcSamples <= 0) return null;
            var raw = new float[srcSamples * ch];
            clip.GetData(raw, 0);

            int srcFreq = Mathf.Max(8000, clip.frequency);
            int dstSamples = srcFreq == SampleRate ? srcSamples : Mathf.Max(1, Mathf.RoundToInt((float)(srcSamples * (SampleRate / (double)srcFreq))));
            var stereo = new float[dstSamples * 2];

            if (srcFreq == SampleRate)
            {
                if (ch == 1)
                {
                    for (int i = 0; i < srcSamples; i++) { float v = raw[i]; stereo[i * 2] = v; stereo[i * 2 + 1] = v; }
                }
                else
                {
                    for (int i = 0; i < srcSamples; i++) { stereo[i * 2] = raw[i * ch]; stereo[i * 2 + 1] = raw[i * ch + 1]; }
                }
            }
            else
            {
                double ratio = (double)(srcSamples - 1) / Mathf.Max(1, dstSamples - 1);
                for (int i = 0; i < dstSamples; i++)
                {
                    double srcPos = i * ratio;
                    int i0 = (int)srcPos;
                    int i1 = Mathf.Min(srcSamples - 1, i0 + 1);
                    float t = (float)(srcPos - i0);
                    float l0 = raw[i0 * ch];
                    float l1 = raw[i1 * ch];
                    float r0 = ch > 1 ? raw[i0 * ch + 1] : l0;
                    float r1 = ch > 1 ? raw[i1 * ch + 1] : l1;
                    stereo[i * 2] = Mathf.Lerp(l0, l1, t);
                    stereo[i * 2 + 1] = Mathf.Lerp(r0, r1, t);
                }
            }
            if (_recClipCache != null) _recClipCache[clip] = stereo;
            return stereo;
        }

        private void EnqueueRecOneShot(AudioClip clip, float vol)
        {
            float[] pcm = GetClipPcm(clip);
            if (pcm == null || pcm.Length == 0 || vol <= 0.001f) return;
            _recOneShots.Add(new RecOneShot { pcm = pcm, pos = 0, vol = vol });
        }

        private void BuildAudioSources()
        {
            _srcMusicBox = CreateSource("Audio_MusicBox", _clipMusicBox, true, 0f, 0f);
            _srcRain = CreateSource("Audio_RainLoop", _clipRainLoop, true, 1f, 0f);
            _srcCello = CreateSource("Audio_CelloDrone", _clipCelloDrone, true, 0.7f, 0f);
            _srcPulley = CreateSource("Audio_PulleyOverExpose", _clipPulleyCreak, true, 0.6f, 0f);

            // P0-02 Fix: Pre-warmed 8-voice 3D spatial SFX pool with volume = 1.0f & doppler = 0 (never 0f!)
            _sfxPool = new AudioSource[SfxPoolSize];
            for (int i = 0; i < SfxPoolSize; i++)
            {
                _sfxPool[i] = CreateSource($"Audio_SFX3D_{i}", null, false, 1f, 1f);
                _sfxPool[i].minDistance = 0.25f;
                _sfxPool[i].maxDistance = 12.0f;
            }
            _srcSfx3D = _sfxPool[0];

            _srcClockBell3D = CreateSource("Audio_ClockBell3D", null, false, 0.85f, 1f);
            _srcClockBell3D.minDistance = 0.6f;
            _srcClockBell3D.maxDistance = 18.0f;

            _musicDeckA = CreateSource("Audio_TheatreScore_A", null, true, 0f, 0f);
            _musicDeckB = CreateSource("Audio_TheatreScore_B", null, true, 0f, 0f);

            _srcMusicBox.Play();
            _srcRain.Play();
            _srcCello.Play();
            _srcPulley.Play();

            SetStoryMusicCue(StoryMusicCue.SandboxLullaby, 0.24f);
            Debug.Log($"[AudioAudit] sfxPool={SfxPoolSize} sfxVol={_srcSfx3D.volume:F2} clockVol={_srcClockBell3D.volume:F2} doppler={_srcSfx3D.dopplerLevel:F2} sfxScale={WeatherTownUserSettings.EffectiveSfxScale:F2}");
        }

        private AudioSource CreateSource(string goName, AudioClip clip, bool loop, float spatialBlend, float initialVolume)
        {
            var go = new GameObject(goName);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = loop;
            src.playOnAwake = false;
            src.volume = initialVolume;
            src.spatialBlend = spatialBlend;
            src.dopplerLevel = 0f;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            return src;
        }

        private void BuildAllClips()
        {
            _clipMusicBox = BuildMusicBoxClip();
            _clipPluckNotes = new AudioClip[5];
            float[] penta = { 523.25f, 587.33f, 659.25f, 783.99f, 880.00f };
            for (int i = 0; i < 5; i++) _clipPluckNotes[i] = BuildPluckClip(penta[i]);
            _clipPaperRustle = BuildPaperRustleClip();
            _clipRainLoop = BuildRainClip();
            _clipPulleyCreak = BuildPulleyOverExposureClip();
            _clipClockBell = BuildClockBellClip();
            _clipWindChime = BuildWindChimeClip();
            _clipCatPurr = BuildCatPurrClip();
            _clipBirdChirp = BuildBirdChirpClip();
            _clipWaterSplash = BuildWaterSplashClip();
            _clipCelebration = BuildCelebrationClip();
            _clipBrassDetent = BuildBrassDetentClip();
            _clipWindowKnock = BuildWindowKnockClip();
            _clipCordCreak = BuildCordCreakClip();
            _clipCelloDrone = BuildCelloDroneClip();
            _clipUmbrellaPop = BuildUmbrellaPopClip();
            _clipOvertureVelvet = LoadFlowMusicOrFallback("FlowMusic/flow_01_overture_velvet", BuildOvertureVelvetClip);
            _clipWorkshopWaltz  = LoadFlowMusicOrFallback("FlowMusic/flow_02_workshop_waltz",  BuildWorkshopWaltzClip);
            _clipStormTension   = LoadFlowMusicOrFallback("FlowMusic/flow_03_storm_tension",   BuildStormTensionClip);
            _clipOneSqmReunion  = LoadFlowMusicOrFallback("FlowMusic/flow_04_onesqm_reunion",  BuildOneSqmReunionClip);
            _clipFinaleCranes   = LoadFlowMusicOrFallback("FlowMusic/flow_05_finale_cranes",   BuildFinaleCranesClip);
        }

        private static AudioClip LoadFlowMusicOrFallback(string resourcePath, System.Func<AudioClip> fallback)
        {
            AudioClip clip = Resources.Load<AudioClip>(resourcePath);
            if (clip != null)
            {
                if (clip.loadState != AudioDataLoadState.Loaded) clip.LoadAudioData();
                Debug.Log($"[ProceduralAudioSynth] Loaded Flow Music: {resourcePath} ({clip.length:F1}s, {clip.channels}ch, {clip.frequency}Hz)");
                return clip;
            }
            Debug.LogWarning($"[ProceduralAudioSynth] Flow Music missing at Resources/{resourcePath}; using procedural fallback.");
            return fallback != null ? fallback() : null;
        }

        private static AudioClip BuildMusicBoxClip()
        {
            float dur = 8.0f;
            int n = (int)(SampleRate * dur);
            float[] data = new float[n];
            // C pentatonic gentle motif: C5 E5 G5 E5 A5 G5 E5 D5
            float[] freqs = { 523.25f, 659.25f, 783.99f, 659.25f, 880.0f, 783.99f, 659.25f, 587.33f };
            float noteDur = dur / freqs.Length;

            for (int ni = 0; ni < freqs.Length; ni++)
            {
                int start = (int)(ni * noteDur * SampleRate);
                int len = (int)(1.6f * SampleRate);
                float f = freqs[ni];
                for (int k = 0; k < len && start + k < n; k++)
                {
                    float t = (float)k / SampleRate;
                    float env = Mathf.Min(1f, t / 0.008f) * Mathf.Exp(-t * 3.1f);
                    float s = (Mathf.Sin(2f * Mathf.PI * f * t) + 0.35f * Mathf.Sin(2f * Mathf.PI * f * 2f * t)) * env * 0.24f;
                    data[start + k] += s;
                }
            }

            var clip = AudioClip.Create("WT_MusicBoxTheme", n, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildPluckClip(float freq)
        {
            float dur = 0.75f;
            int n = (int)(SampleRate * dur);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Min(1f, t / 0.004f) * Mathf.Exp(-t * 5.8f);
                float wave = Mathf.Sin(2f * Mathf.PI * freq * t)
                           + 0.4f * Mathf.Sin(2f * Mathf.PI * freq * 2f * t) * Mathf.Exp(-t * 10f);
                data[i] = wave * env * 0.32f;
            }
            var clip = AudioClip.Create($"WT_Pluck_{Mathf.RoundToInt(freq)}", n, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildPaperRustleClip()
        {
            float dur = 0.55f;
            int n = (int)(SampleRate * dur);
            float[] data = new float[n];
            var rng = new System.Random(101);
            float prev = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float hp = white - prev * 0.78f;
                prev = white;
                float pulse = Mathf.Sin(t * 28f) * 0.4f + 0.6f;
                float env = Mathf.Sin((t / dur) * Mathf.PI) * pulse;
                data[i] = Mathf.Clamp(hp * env * 0.18f, -0.8f, 0.8f);
            }
            var clip = AudioClip.Create("WT_PaperRustle", n, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildRainClip()
        {
            float dur = 4.0f;
            int n = (int)(SampleRate * dur);
            float[] data = new float[n];
            var rng = new System.Random(2024);
            float b0 = 0f, b1 = 0f, b2 = 0f, lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                b0 = 0.997f * b0 + white * 0.029f;
                b1 = 0.985f * b1 + white * 0.032f;
                b2 = 0.950f * b2 + white * 0.048f;
                float pink = b0 + b1 + b2 + white * 0.14f;
                lp = lp * 0.74f + pink * 0.26f;
                data[i] = Mathf.Clamp(lp * 0.30f, -0.7f, 0.7f);
            }
            // Crossfade loop seam cleanly
            int fade = SampleRate / 10;
            for (int i = 0; i < fade; i++)
            {
                float w = (float)i / fade;
                data[i] = data[i] * w + data[n - fade + i] * (1f - w);
            }
            var clip = AudioClip.Create("WT_RainPinkLoop", n, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildPulleyOverExposureClip()
        {
            float dur = 3.0f;
            int n = (int)(SampleRate * dur);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float creakMod = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 0.667f * t);
                float creak = Mathf.Sin(2f * Mathf.PI * (145f + 22f * Mathf.Sin(t * 4f)) * t) * creakMod * 0.12f;
                float harmonic = (Mathf.Sin(2f * Mathf.PI * 880f * t) * 0.05f + Mathf.Sin(2f * Mathf.PI * 1320f * t) * 0.035f);
                data[i] = (creak + harmonic) * 0.65f;
            }
            var clip = AudioClip.Create("WT_PulleyHarmonicLoop", n, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildClockBellClip()
        {
            float dur = 3.4f;
            int n = (int)(SampleRate * dur);
            float[] data = new float[n];
            float f0 = 196.0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float strike = Mathf.Min(1f, t / 0.012f);
                float s =
                    Mathf.Sin(2f * Mathf.PI * f0 * t) * Mathf.Exp(-t * 1.15f) * 0.42f +
                    Mathf.Sin(2f * Mathf.PI * f0 * 2.0f * t) * Mathf.Exp(-t * 1.8f) * 0.24f +
                    Mathf.Sin(2f * Mathf.PI * f0 * 2.98f * t) * Mathf.Exp(-t * 2.6f) * 0.14f +
                    Mathf.Sin(2f * Mathf.PI * f0 * 4.12f * t) * Mathf.Exp(-t * 4.2f) * 0.08f;
                data[i] = s * strike;
            }
            var clip = AudioClip.Create("WT_ClockBell", n, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildCelloDroneClip()
        {
            float dur = 6.0f;
            int n = (int)(SampleRate * dur);
            float[] data = new float[n];
            float f1 = 130.81f; // C3
            float f2 = 196.00f; // G3
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float vib = 1f + 0.004f * Mathf.Sin(2f * Mathf.PI * 4.5f * t);
                float p1 = (t * f1 * vib) % 1f * 2f - 1f;
                float p2 = (t * f2 * vib) % 1f * 2f - 1f;
                float raw = (p1 * 0.65f + p2 * 0.35f) * 0.25f + Mathf.Sin(2f * Mathf.PI * f1 * t) * 0.20f;
                lp = lp * 0.90f + raw * 0.10f;
                data[i] = lp * (0.85f + 0.15f * Mathf.Sin(2f * Mathf.PI * 0.333f * t));
            }
            var clip = AudioClip.Create("WT_CelloDroneLoop", n, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildUmbrellaPopClip()
        {
            float dur = 0.22f;
            int n = (int)(SampleRate * dur);
            float[] data = new float[n];
            var rng = new System.Random(77);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 28f);
                float click = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(420f, 160f, Mathf.Clamp01(t * 20f)) * t);
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.35f;
                data[i] = (click * 0.55f + noise) * env * 0.7f;
            }
            var clip = AudioClip.Create("WT_UmbrellaPop", n, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // ==================== 5-Movement Multi-Voice Theatrical Score ====================
        private static void AddFeltPianoNote(float[] buf, float startSec, float durSec, float freq, float amp)
        {
            int n = buf.Length;
            int s0 = Mathf.RoundToInt(startSec * SampleRate);
            int len = Mathf.RoundToInt(durSec * SampleRate);
            float twoPi = Mathf.PI * 2f;
            for (int k = 0; k < len; k++)
            {
                int idx = (s0 + k) % n;
                if (idx < 0) idx += n;
                float t = (float)k / SampleRate;
                float att = Mathf.Clamp01(t / 0.018f);
                float dec = Mathf.Exp(-t * 2.15f);
                float wave = Mathf.Sin(twoPi * freq * t) * 0.72f
                           + Mathf.Sin(twoPi * freq * 2.0f * t) * 0.20f * Mathf.Exp(-t * 3.5f)
                           + Mathf.Sin(twoPi * freq * 3.0f * t) * 0.08f * Mathf.Exp(-t * 5.0f);
                buf[idx] += wave * att * dec * amp;
            }
        }

        private static void AddCelestaNote(float[] buf, float startSec, float durSec, float freq, float amp)
        {
            int n = buf.Length;
            int s0 = Mathf.RoundToInt(startSec * SampleRate);
            int len = Mathf.RoundToInt(durSec * SampleRate);
            float twoPi = Mathf.PI * 2f;
            for (int k = 0; k < len; k++)
            {
                int idx = (s0 + k) % n;
                if (idx < 0) idx += n;
                float t = (float)k / SampleRate;
                float att = Mathf.Clamp01(t / 0.006f);
                float dec = Mathf.Exp(-t * 3.2f);
                float bell = Mathf.Sin(twoPi * freq * t) * 0.76f
                           + Mathf.Sin(twoPi * freq * 2.0f * t) * 0.16f
                           + Mathf.Sin(twoPi * freq * 4.0f * t) * 0.08f * Mathf.Exp(-t * 7.0f);
                buf[idx] += bell * att * dec * amp;
            }
        }

        private static void AddWarmStringPad(float[] buf, float startSec, float durSec, float freq, float amp)
        {
            int n = buf.Length;
            int s0 = Mathf.RoundToInt(startSec * SampleRate);
            int len = Mathf.RoundToInt(durSec * SampleRate);
            float twoPi = Mathf.PI * 2f;
            for (int k = 0; k < len; k++)
            {
                int idx = (s0 + k) % n;
                if (idx < 0) idx += n;
                float t = (float)k / SampleRate;
                float u = (float)k / Mathf.Max(1, len - 1);
                float env = Mathf.Sin(u * Mathf.PI);
                env = Mathf.Pow(Mathf.Max(0f, env), 0.75f);
                float vib = 1f + 0.0035f * Mathf.Sin(twoPi * 4.8f * t);
                float f = freq * vib;
                float s = (Mathf.Sin(twoPi * f * t) * 0.62f
                         + Mathf.Sin(twoPi * f * 1.003f * t + 0.7f) * 0.26f
                         + Mathf.Sin(twoPi * f * 2.0f * t) * 0.12f);
                buf[idx] += s * env * amp;
            }
        }

        private static AudioClip FinalizeConcertHallClip(string clipName, float[] buf)
        {
            int n = buf.Length;
            // Subtle warm concert-hall echo tap (wrap-around seamless loop!)
            int tap1 = Mathf.RoundToInt(0.29f * SampleRate);
            int tap2 = Mathf.RoundToInt(0.51f * SampleRate);
            float[] wet = new float[n];
            float peak = 0.001f;
            for (int i = 0; i < n; i++)
            {
                int i1 = (i - tap1 + n) % n;
                int i2 = (i - tap2 + n) % n;
                float v = buf[i] + buf[i1] * 0.24f + buf[i2] * 0.13f;
                wet[i] = v;
                float av = Mathf.Abs(v);
                if (av > peak) peak = av;
            }
            float norm = Mathf.Min(1.0f, 0.78f / peak);
            for (int i = 0; i < n; i++) wet[i] = Mathf.Clamp(wet[i] * norm, -0.95f, 0.95f);

            var clip = AudioClip.Create(clipName, n, 1, SampleRate, false);
            clip.SetData(wet, 0);
            return clip;
        }

        private static AudioClip BuildOvertureVelvetClip()
        {
            float dur = 12.0f;
            float[] buf = new float[(int)(SampleRate * dur)];
            // Hushed Gm -> Ebmaj7 -> Bb -> Fsus4 theatrical velvet anticipation
            float[] bass = { 196.00f, 155.56f, 233.08f, 174.61f };
            float[] mid  = { 293.66f, 233.08f, 293.66f, 261.63f };
            float[][] arp =
            {
                new[] { 392.00f, 466.16f, 587.33f, 698.46f },
                new[] { 311.13f, 392.00f, 466.16f, 587.33f },
                new[] { 349.23f, 466.16f, 587.33f, 783.99f },
                new[] { 349.23f, 440.00f, 523.25f, 659.25f }
            };
            for (int bar = 0; bar < 4; bar++)
            {
                float t0 = bar * 3.0f;
                AddWarmStringPad(buf, t0, 3.2f, bass[bar], 0.16f);
                AddWarmStringPad(buf, t0, 3.2f, mid[bar], 0.10f);
                for (int i = 0; i < 4; i++)
                {
                    AddCelestaNote(buf, t0 + i * 0.75f, 1.8f, arp[bar][i], 0.14f);
                }
            }
            return FinalizeConcertHallClip("WT_Score_OvertureVelvet", buf);
        }

        private static AudioClip BuildWorkshopWaltzClip()
        {
            float dur = 12.0f; // 8 bars of cozy 3/4 miniature waltz (1.5s/bar = 120 BPM quarter)
            float[] buf = new float[(int)(SampleRate * dur)];
            float[] roots = { 174.61f, 220.00f, 233.08f, 196.00f, 174.61f, 146.83f, 233.08f, 261.63f };
            float[] ch1   = { 261.63f, 261.63f, 293.66f, 293.66f, 261.63f, 220.00f, 293.66f, 329.63f };
            float[] ch2   = { 349.23f, 329.63f, 349.23f, 349.23f, 349.23f, 349.23f, 392.00f, 392.00f };
            float[] mel   = { 523.25f, 587.33f, 659.25f, 587.33f, 698.46f, 659.25f, 587.33f, 523.25f,
                              523.25f, 440.00f, 587.33f, 523.25f, 466.16f, 523.25f, 587.33f, 523.25f };
            for (int bar = 0; bar < 8; bar++)
            {
                float b0 = bar * 1.5f;
                AddFeltPianoNote(buf, b0, 1.3f, roots[bar], 0.18f);
                AddFeltPianoNote(buf, b0 + 0.50f, 0.7f, ch1[bar], 0.11f);
                AddFeltPianoNote(buf, b0 + 0.50f, 0.7f, ch2[bar], 0.10f);
                AddFeltPianoNote(buf, b0 + 1.00f, 0.7f, ch1[bar], 0.10f);
                AddFeltPianoNote(buf, b0 + 1.00f, 0.7f, ch2[bar], 0.09f);
                AddWarmStringPad(buf, b0, 1.6f, roots[bar] * 2f, 0.07f);
                AddCelestaNote(buf, b0, 1.2f, mel[bar * 2], 0.14f);
                AddCelestaNote(buf, b0 + 0.75f, 1.1f, mel[bar * 2 + 1], 0.12f);
            }
            return FinalizeConcertHallClip("WT_Score_WorkshopWaltz", buf);
        }

        private static AudioClip BuildStormTensionClip()
        {
            float dur = 10.0f;
            float[] buf = new float[(int)(SampleRate * dur)];
            // Restless D-minor pulsing strings + clockwork pulse + fragile piano
            float[] bass = { 146.83f, 146.83f, 116.54f, 130.81f };
            float[] top  = { 587.33f, 659.25f, 698.46f, 523.25f, 587.33f, 440.00f, 466.16f, 523.25f };
            for (int bar = 0; bar < 4; bar++)
            {
                float b0 = bar * 2.5f;
                AddWarmStringPad(buf, b0, 2.6f, bass[bar], 0.19f);
                AddWarmStringPad(buf, b0, 2.6f, bass[bar] * 1.5f, 0.10f);
                for (int pulse = 0; pulse < 5; pulse++)
                {
                    AddFeltPianoNote(buf, b0 + pulse * 0.50f, 0.45f, bass[bar] * 2f, 0.09f);
                }
                AddFeltPianoNote(buf, b0 + 0.25f, 1.5f, top[bar * 2], 0.13f);
                AddCelestaNote(buf, b0 + 1.50f, 1.3f, top[bar * 2 + 1], 0.11f);
            }
            return FinalizeConcertHallClip("WT_Score_StormTension", buf);
        }

        private static AudioClip BuildOneSqmReunionClip()
        {
            float dur = 12.0f;
            float[] buf = new float[(int)(SampleRate * dur)];
            // Luminous Cmaj7 -> Am7 -> Fmaj7 -> G6 warm reunion theme
            float[] roots = { 130.81f, 110.00f, 174.61f, 196.00f };
            float[][] chords =
            {
                new[] { 261.63f, 329.63f, 392.00f, 493.88f },
                new[] { 220.00f, 261.63f, 329.63f, 392.00f },
                new[] { 174.61f, 261.63f, 329.63f, 440.00f },
                new[] { 196.00f, 293.66f, 329.63f, 392.00f }
            };
            float[] melody = { 659.25f, 783.99f, 659.25f, 587.33f, 523.25f, 659.25f, 587.33f, 523.25f };
            for (int bar = 0; bar < 4; bar++)
            {
                float b0 = bar * 3.0f;
                AddWarmStringPad(buf, b0, 3.3f, roots[bar] * 2f, 0.15f);
                AddWarmStringPad(buf, b0, 3.3f, chords[bar][2], 0.11f);
                for (int i = 0; i < 4; i++)
                {
                    AddFeltPianoNote(buf, b0 + i * 0.75f, 2.2f, chords[bar][i], 0.13f);
                }
                AddCelestaNote(buf, b0 + 0.35f, 2.0f, melody[bar * 2], 0.14f);
                AddFeltPianoNote(buf, b0 + 1.85f, 2.0f, melody[bar * 2 + 1], 0.15f);
            }
            return FinalizeConcertHallClip("WT_Score_OneSqmReunion", buf);
        }

        private static AudioClip BuildFinaleCranesClip()
        {
            float dur = 12.0f;
            float[] buf = new float[(int)(SampleRate * dur)];
            // Airy pentatonic celesta & harp lullaby over sustained warm string fifths
            float[] pads = { 261.63f, 392.00f, 329.63f, 293.66f };
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.50f, 880.00f, 783.99f, 659.25f, 587.33f,
                              523.25f, 587.33f, 659.25f, 783.99f, 880.00f, 783.99f, 659.25f, 523.25f };
            for (int bar = 0; bar < 4; bar++)
            {
                float b0 = bar * 3.0f;
                AddWarmStringPad(buf, b0, 3.4f, pads[bar] * 0.5f, 0.14f);
                AddWarmStringPad(buf, b0, 3.4f, pads[bar], 0.10f);
                for (int i = 0; i < 4; i++)
                {
                    AddCelestaNote(buf, b0 + i * 0.75f, 2.2f, notes[bar * 4 + i], 0.13f);
                    if (i == 0 || i == 2)
                        AddFeltPianoNote(buf, b0 + i * 0.75f, 2.4f, notes[bar * 4 + i] * 0.5f, 0.10f);
                }
            }
            return FinalizeConcertHallClip("WT_Score_FinaleCranes", buf);
        }

        private static AudioClip BuildWindChimeClip()
        {
            int n = (int)(SampleRate * 0.95f);
            float[] d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 4.2f) * Mathf.Clamp01(t * 240f);
                float s = Mathf.Sin(2f * Mathf.PI * 1046.5f * t) * 0.50f
                        + Mathf.Sin(2f * Mathf.PI * 2093.0f * t) * 0.28f
                        + Mathf.Sin(2f * Mathf.PI * 3135.9f * t) * 0.14f;
                d[i] = s * env * 0.55f;
            }
            var c = AudioClip.Create("SFX_WindChime", n, 1, SampleRate, false);
            c.SetData(d, 0);
            return c;
        }

        private static AudioClip BuildCatPurrClip()
        {
            int n = (int)(SampleRate * 0.72f);
            float[] d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float purrEnv = Mathf.Sin(Mathf.Clamp01(t / 0.72f) * Mathf.PI);
                float purr = Mathf.Sin(2f * Mathf.PI * 128f * t) * (0.55f + 0.45f * Mathf.Sin(2f * Mathf.PI * 24f * t)) * purrEnv * 0.22f;
                float bellEnv = Mathf.Exp(-t * 7.5f) * Mathf.Clamp01(t * 300f);
                float bell = (Mathf.Sin(2f * Mathf.PI * 1567.98f * t) * 0.55f + Mathf.Sin(2f * Mathf.PI * 3135.96f * t) * 0.25f) * bellEnv * 0.42f;
                d[i] = Mathf.Clamp(purr + bell, -0.85f, 0.85f);
            }
            var c = AudioClip.Create("SFX_CatPurrChime", n, 1, SampleRate, false);
            c.SetData(d, 0);
            return c;
        }

        private static AudioClip BuildBirdChirpClip()
        {
            int n = (int)(SampleRate * 0.42f);
            float[] d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float s = 0f;
                if (t < 0.16f)
                {
                    float u = t / 0.16f;
                    float freq = Mathf.Lerp(1780f, 2640f, u * u);
                    float env = Mathf.Sin(u * Mathf.PI);
                    s += Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.36f;
                }
                else if (t > 0.20f && t < 0.38f)
                {
                    float u = (t - 0.20f) / 0.18f;
                    float freq = Mathf.Lerp(2120f, 3080f, Mathf.Sin(u * Mathf.PI * 0.65f));
                    float env = Mathf.Sin(u * Mathf.PI);
                    s += Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.38f;
                }
                d[i] = s;
            }
            var c = AudioClip.Create("SFX_BirdChirp", n, 1, SampleRate, false);
            c.SetData(d, 0);
            return c;
        }

        private static AudioClip BuildWaterSplashClip()
        {
            int n = (int)(SampleRate * 0.36f);
            float[] d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 14f) * Mathf.Clamp01(t * 280f);
                float freq = Mathf.Lerp(460f, 1180f, Mathf.Clamp01(t / 0.14f));
                float drop = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.52f;
                float ripple = Mathf.Sin(2f * Mathf.PI * 820f * t) * Mathf.Exp(-t * 9f) * 0.18f;
                d[i] = Mathf.Clamp(drop + ripple, -0.8f, 0.8f);
            }
            var c = AudioClip.Create("SFX_WaterSplash", n, 1, SampleRate, false);
            c.SetData(d, 0);
            return c;
        }

        private static AudioClip BuildCelebrationClip()
        {
            int n = (int)(SampleRate * 1.35f);
            float[] d = new float[n];
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.50f };
            for (int k = 0; k < notes.Length; k++)
            {
                float t0 = k * 0.14f;
                for (int i = 0; i < n; i++)
                {
                    float t = (float)i / SampleRate - t0;
                    if (t < 0f) continue;
                    float env = Mathf.Exp(-t * 3.8f) * Mathf.Clamp01(t * 180f);
                    float tone = Mathf.Sin(2f * Mathf.PI * notes[k] * t) * 0.60f
                               + Mathf.Sin(2f * Mathf.PI * notes[k] * 2f * t) * 0.22f;
                    d[i] += tone * env * 0.32f;
                }
            }
            for (int i = 0; i < n; i++) d[i] = Mathf.Clamp(d[i], -0.9f, 0.9f);
            var c = AudioClip.Create("SFX_CelebrationFanfare", n, 1, SampleRate, false);
            c.SetData(d, 0);
            return c;
        }

        private static AudioClip BuildBrassDetentClip()
        {
            int n = (int)(SampleRate * 0.085f);
            float[] d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float envTick = Mathf.Exp(-t * 95f) * Mathf.Clamp01(t * 1400f);
                float envRing = Mathf.Exp(-t * 36f) * Mathf.Clamp01(t * 700f);
                float tick = Mathf.Sin(2f * Mathf.PI * 1680f * t) * envTick * 0.55f
                           + Mathf.Sin(2f * Mathf.PI * 2940f * t) * envTick * 0.25f;
                float ring = Mathf.Sin(2f * Mathf.PI * 920f * t) * envRing * 0.34f;
                d[i] = Mathf.Clamp(tick + ring, -0.85f, 0.85f);
            }
            var c = AudioClip.Create("SFX_BrassDetent", n, 1, SampleRate, false);
            c.SetData(d, 0);
            return c;
        }

        private static AudioClip BuildWindowKnockClip()
        {
            int n = (int)(SampleRate * 0.32f);
            float[] d = new float[n];
            float[] hits = { 0.00f, 0.125f };
            for (int h = 0; h < hits.Length; h++)
            {
                float t0 = hits[h];
                float gain = h == 0 ? 0.78f : 0.64f;
                for (int i = 0; i < n; i++)
                {
                    float t = (float)i / SampleRate - t0;
                    if (t < 0f || t > 0.14f) continue;
                    float env = Mathf.Exp(-t * 42f) * Mathf.Clamp01(t * 950f);
                    float body = Mathf.Sin(2f * Mathf.PI * 245f * t) * 0.58f
                               + Mathf.Sin(2f * Mathf.PI * 490f * t) * 0.26f
                               + Mathf.Sin(2f * Mathf.PI * 820f * t) * Mathf.Exp(-t * 85f) * 0.18f;
                    d[i] += body * env * gain;
                }
            }
            for (int i = 0; i < n; i++) d[i] = Mathf.Clamp(d[i], -0.9f, 0.9f);
            var c = AudioClip.Create("SFX_WindowKnock", n, 1, SampleRate, false);
            c.SetData(d, 0);
            return c;
        }

        private static AudioClip BuildCordCreakClip()
        {
            int n = (int)(SampleRate * 0.18f);
            float[] d = new float[n];
            var rng = new System.Random(1097);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.18f) * Mathf.PI);
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, noise, 0.12f);
                float wood = Mathf.Sin(2f * Mathf.PI * (340f + t * 520f) * t) * 0.26f;
                d[i] = Mathf.Clamp((lp * 0.35f + wood) * env, -0.75f, 0.75f);
            }
            var c = AudioClip.Create("SFX_CordCreak", n, 1, SampleRate, false);
            c.SetData(d, 0);
            return c;
        }
    }
}
