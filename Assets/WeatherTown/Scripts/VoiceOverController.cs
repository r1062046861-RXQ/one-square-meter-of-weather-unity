using System;
using System.Collections.Generic;
using UnityEngine;

namespace WeatherTown
{
    /// <summary>
    /// Expressive human-acting Chinese theatrical voiceover controller (Narrator, Xiaoman, Xiaoxia).
    /// Resolves pre-generated studio Qwen3-TTS Resources/VoiceOver/vo_*.wav clips,
    /// queues sequential dialogue & narration beats so lines NEVER get cut off mid-sentence,
    /// exposes IsSpeaking / TimeSinceSpeechEnded / GetClipDurationForText so TonightLetterStoryController
    /// strictly paces every action AFTER the active voice line finishes, and smoothly ducks BGM.
    /// </summary>
    public class VoiceOverController : MonoBehaviour
    {
        public static VoiceOverController Instance { get; private set; }
        [NonSerialized] public bool voiceoverEnabled = true;

        public static bool IsSpeaking
        {
            get
            {
                if (Instance == null || !Instance.voiceoverEnabled || Instance._voiceSource == null) return false;
                return Instance._voiceSource.isPlaying || Instance._speechQueue.Count > 0;
            }
        }

        public static float TimeSinceSpeechEnded
        {
            get
            {
                if (Instance == null || !Instance.voiceoverEnabled) return 99f;
                return IsSpeaking ? 0f : Instance._silentElapsed;
            }
        }

        public static float RemainingQueuedSeconds
        {
            get
            {
                if (Instance == null || !Instance.voiceoverEnabled || Instance._voiceSource == null) return 0f;
                float rem = 0f;
                if (Instance._voiceSource.isPlaying && Instance._voiceSource.clip != null)
                {
                    rem += Mathf.Max(0f, Instance._voiceSource.clip.length - Instance._voiceSource.time);
                }
                foreach (var q in Instance._speechQueue)
                {
                    AudioClip c = Instance.LoadClip(q.clipId);
                    if (c != null) rem += c.length + 0.30f;
                }
                return rem;
            }
        }

        private struct SpeechQueueItem
        {
            public string clipId;
            public string speaker;
            public string text;
            public bool isDialogue;
            public Action<float> onStarted;
        }

        private GameObject _voiceHostGo;
        private AudioSource _voiceSource;
        private VoiceMakeupGainFilter _gainFilter;
        private ProceduralAudioSynth _audioSynth;
        private readonly Dictionary<string, AudioClip> _clipCache = new Dictionary<string, AudioClip>(64);
        private readonly Queue<SpeechQueueItem> _speechQueue = new Queue<SpeechQueueItem>(12);
        private float _duckLevel = 1f;
        private string _lastQueuedOrPlayedKey = string.Empty;
        private float _lastQueuedOrPlayedTime = -10f;
        private bool _currentIsDialogue;
        private float _queueGapTimer;
        private float _silentElapsed = 10f;
        private bool _auditLogged;

        public static string ActiveSpeaker { get; private set; } = string.Empty;
        public static string ActiveSpokenText { get; private set; } = string.Empty;

        /// <summary>
        /// Zero-GC soft-limited studio makeup gain (+5.2 dB base, scaled 0%..150% by VR Voice Volume)
        /// so Qwen3-TTS -16 LUFS broadcast stems sound warm, crystal-clear & loud on Quest 3 / PICO open-ear speakers with ZERO clipping!
        /// </summary>
        private sealed class VoiceMakeupGainFilter : MonoBehaviour
        {
            public volatile float LinearGain = 1.82f;

            private void OnAudioFilterRead(float[] data, int channels)
            {
                float g = LinearGain;
                if (g <= 0.0001f)
                {
                    for (int i = 0; i < data.Length; i++) data[i] = 0f;
                    return;
                }
                for (int i = 0; i < data.Length; i++)
                {
                    float s = data[i] * g;
                    float a = s >= 0f ? s : -s;
                    if (a > 0.74f)
                    {
                        float over = a - 0.74f;
                        float lim = 0.74f + (0.23f * over) / (0.23f + over);
                        s = s >= 0f ? lim : -lim;
                    }
                    data[i] = s;
                }
            }
        }

        // Deterministic mapping: unique Chinese keyword substring -> Resources/VoiceOver/<id>
        private static readonly (string key, string clipId, bool isDialogue)[] VoiceCatalog =
        {
            // ===== Xiaoman (小满) Dialogue (14 clips) =====
            ("红幕拉开了！今晚的雨夜故事", "vo_xm_01", true),
            ("金黄水粉用光了，伞里的太阳只画了一半", "vo_xm_02", true),
            ("红画室和纸艺坊正在升起啦", "vo_xm_03", true),
            ("红画室和纸艺坊升起来啦", "vo_xm_03", true),
            ("能帮我从二楼画室和纸艺坊借来颜料和油纸吗", "vo_xm_03", true),
            ("咦？云端上有微光", "vo_xm_04", true),
            ("金黄水粉到了！这下伞里的太阳", "vo_xm_05", true),
            ("防雨油纸也到了！再涂一层胶", "vo_xm_06", true),
            ("谢谢你，看不见的帮手！双人太阳伞完工啦", "vo_xm_07", true),
            ("啊！油纸还没干，不能现在被她看见", "vo_xm_08", true),
            ("好冷……我做了一辈子伞", "vo_xm_09", true),
            ("执灯人，帮帮我！是放飞檐下的纸飞机", "vo_xm_10", true),
            ("执灯人，是放飞纸飞机，还是点亮整街灯串", "vo_xm_10", true),
            ("太刺眼了！钟楼指针失控了", "vo_xm_11", true),
            ("太刺眼了！钟楼失控了", "vo_xm_11", true),
            ("呼……谢谢你放手。我们不用抢走整片天空", "vo_xm_12", true),
            ("我借不来整片天，但伞下这一平方米", "vo_xm_13", true),
            ("谢谢你，云端上的执灯人", "vo_xm_14", true),

            // ===== Xiaoxia (小夏) Dialogue (10 clips) =====
            ("嘘，看上面——云端里的执灯人已经入座啦", "vo_xx_01", true),
            ("午夜的车快开了……临走前", "vo_xx_02", true),
            ("午夜的车快开了……小满，你在里面吗", "vo_xx_02", true),
            ("小满，你在里面吗？我有话想对你说", "vo_xx_03", true),
            ("原来你连最后一次道别，都不愿见我一面吗", "vo_xx_04", true),
            ("午夜的雨越下越大了", "vo_xx_04", true),
            ("这是小满折的纸飞机", "vo_xx_05", true),
            ("整条街的灯都为我亮了起来", "vo_xx_06", true),
            ("傻瓜……你把晴天全留给我", "vo_xx_07", true),
            ("傻瓜……你的半边肩膀都湿透了", "vo_xx_07", true),
            ("走吧，穿过东边那条石板巷", "vo_xx_08", true),
            ("穿过东边石板巷登上拱桥", "vo_xx_08", true),
            ("零点了。谢谢你，这一平方米的晴天", "vo_xx_09", true),
            ("这一平方米的晴天，我们永远记得", "vo_xx_10", true),

            // ===== Narrator (旁白) (27 clips) =====
            ("剧场灯光渐暗，一平方米的微缩纸镇", "vo_nar_01", false),
            ("深红丝绒大幕缓缓向两侧收拢", "vo_nar_02", false),
            ("小满与小夏从左右幕侧走到舞台中央", "vo_nar_03", false),
            ("小满的 A01 小伞坊率先如立体书般升起", "vo_nar_04", false),
            ("珍珠弯月泛起银光，西侧街邻", "vo_nar_05", false),
            ("应小满所求，B01 红画室与 C01 纸艺坊", "vo_nar_06", false),
            ("应小满所求，B01 二楼红画室与 C01 纸艺坊", "vo_nar_06", false),
            ("制作晴天宽伞需要两样手艺材料", "vo_nar_06", false),
            ("中央集市与暖金灯串次第亮起", "vo_nar_07", false),
            ("中央集市苏醒后", "vo_nar_07", false),
            ("纸百叶哗啦合拢，远方午夜钟楼与三朵雨云", "vo_nar_08", false),
            ("空中飞杆、悬吊彩伞与纸飞机自顶棚垂降", "vo_nar_09", false),
            ("金太阳星盘与热气球在雨夜高空显露", "vo_nar_10", false),
            ("强行拉近太阳令剧场骤然失衡", "vo_nar_11", false),
            ("小满第一次踏进雨洼大步奔向小夏", "vo_nar_12", false),
            ("东侧民居、石阶与 BR1 木拱桥", "vo_nar_13", false),
            ("东侧民居 C02、石阶与 BR1 木拱桥", "vo_nar_13", false),
            ("零点钟声回荡，最高层远行露台次第升起", "vo_nar_14", false),
            ("拱桥上方只剩最后一朵轻柔的剪纸雨云", "vo_nar_15", false),
            ("最后一朵纸雨云被你轻轻提离剧场上空", "vo_nar_16", false),
            ("雨落在线上，晴天藏在伞里", "vo_nar_17", false),
            ("高处的执灯者俯身凝望这座微缩剧场", "vo_nar_18", false),
            ("小夏停在 A01 雨窗外", "vo_nar_19", false),
            ("叩叩两声！慌乱的小满", "vo_nar_20", false),
            ("你可以选择放飞小满的", "vo_nar_21", false),
            ("纸飞机乘着微光掠过开阔广场", "vo_nar_22", false),
            ("你挥手点亮了贯穿广场的暖金灯波", "vo_nar_23", false),
            ("太阳归位，深情暖夜重回纸镇", "vo_nar_24", false),
            ("云缝透出星辉，请用指尖点亮三颗温柔的折纸星", "vo_nar_25", false),
            ("两人已错步登上 BR1 拱木桥", "vo_nar_26", false),
            ("小夏已登上远方的 S5 高台回望", "vo_nar_27", false)
        };

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            EnsureAudioSource();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_audioSynth != null) _audioSynth.VoiceDuckMultiplier = 1f;
        }

        private void EnsureAudioSource()
        {
            if (_voiceSource == null)
            {
                _voiceHostGo = new GameObject("VO_AudioHost");
                _voiceHostGo.transform.SetParent(transform, false);
                _voiceSource = _voiceHostGo.AddComponent<AudioSource>();
                _voiceSource.playOnAwake = false;
                _voiceSource.loop = false;
                _voiceSource.spatialBlend = 0f;
                _voiceSource.priority = 20;
                _voiceSource.volume = 1.0f;
                _gainFilter = _voiceHostGo.AddComponent<VoiceMakeupGainFilter>();
                _gainFilter.LinearGain = 1.82f;
            }
            if (_audioSynth == null)
            {
                _audioSynth = FindFirstObjectByType<ProceduralAudioSynth>();
            }
            if (!_auditLogged)
            {
                _auditLogged = true;
                AudioClip probeXm = Resources.Load<AudioClip>("VoiceOver/vo_xm_01");
                AudioClip probeXx = Resources.Load<AudioClip>("VoiceOver/vo_xx_01");
                AudioClip probeNar = Resources.Load<AudioClip>("VoiceOver/vo_nar_01");
                Debug.Log($"[VoiceOverAudit] enabled={voiceoverEnabled} xm01={(probeXm != null ? probeXm.length.ToString("F2") + "s" : "MISSING")} xx01={(probeXx != null ? probeXx.length.ToString("F2") + "s" : "MISSING")} nar01={(probeNar != null ? probeNar.length.ToString("F2") + "s" : "MISSING")}");
            }
        }

        public static float GetClipDurationForText(string text)
        {
            if (string.IsNullOrEmpty(text) || Instance == null) return 0f;
            if (!TryMatchCatalog(text, out string clipId, out _)) return 0f;
            AudioClip c = Instance.LoadClip(clipId);
            return c != null ? c.length : 0f;
        }

        public static void TrySpeak(string speaker, string text, bool isDialogue = true)
        {
            TrySpeakSynced(speaker, text, isDialogue, null);
        }

        /// <summary>
        /// Enqueues a voice clip and invokes onStarted(clipLength) AT THE EXACT MILLISECOND AudioSource.Play() starts!
        /// Returns true if a matching voice clip was found (queued or played immediately), false if unvoiced.
        /// </summary>
        public static bool TrySpeakSynced(string speaker, string text, bool isDialogue, Action<float> onStarted)
        {
            if (string.IsNullOrEmpty(text)) return false;
            if (Instance == null)
            {
                var host = FindFirstObjectByType<TonightLetterStoryController>();
                if (host != null) Instance = host.gameObject.AddComponent<VoiceOverController>();
                else return false;
            }
            return Instance.SpeakInternal(speaker, text, isDialogue, onStarted);
        }

        public static void StopAll()
        {
            ActiveSpeaker = string.Empty;
            ActiveSpokenText = string.Empty;
            if (Instance != null)
            {
                Instance._speechQueue.Clear();
                Instance._queueGapTimer = 0f;
                Instance._silentElapsed = 10f;
                Instance._lastQueuedOrPlayedKey = string.Empty;
                if (Instance._voiceSource != null) Instance._voiceSource.Stop();
            }
        }

        private static bool TryMatchCatalog(string text, out string clipId, out bool isDialogue)
        {
            for (int i = 0; i < VoiceCatalog.Length; i++)
            {
                if (text.Contains(VoiceCatalog[i].key))
                {
                    clipId = VoiceCatalog[i].clipId;
                    isDialogue = VoiceCatalog[i].isDialogue;
                    return true;
                }
            }
            clipId = null;
            isDialogue = false;
            return false;
        }

        private AudioClip LoadClip(string clipId)
        {
            if (!_clipCache.TryGetValue(clipId, out AudioClip clip))
            {
                clip = Resources.Load<AudioClip>("VoiceOver/" + clipId);
                _clipCache[clipId] = clip;
            }
            return clip;
        }

        private void ApplyLiveVoiceGain()
        {
            float scale = WeatherTownUserSettings.EffectiveVoiceScale;
            if (_voiceSource != null) _voiceSource.volume = scale > 0.001f ? 1.0f : 0f;
            if (_gainFilter != null)
            {
                float baseBoost = _currentIsDialogue ? 1.88f : 1.76f;
                _gainFilter.LinearGain = Mathf.Clamp(scale * baseBoost, 0f, 2.85f);
            }
        }

        private void PlayItemNow(SpeechQueueItem item)
        {
            AudioClip clip = LoadClip(item.clipId);
            if (clip == null) return;
            _currentIsDialogue = item.isDialogue;
            _silentElapsed = 0f;
            ActiveSpeaker = item.speaker ?? string.Empty;
            ActiveSpokenText = item.text ?? string.Empty;
            _voiceSource.Stop();
            _voiceSource.clip = clip;
            ApplyLiveVoiceGain();
            _voiceSource.Play();
            item.onStarted?.Invoke(clip.length);
        }

        private bool SpeakInternal(string speaker, string text, bool isDialogue, Action<float> onStarted)
        {
            if (!voiceoverEnabled) return false;
            EnsureAudioSource();
            if (_voiceSource == null) return false;

            if (!TryMatchCatalog(text, out string matchedClip, out bool matchedIsDialogue)) return false;

            float now = Time.unscaledTime;
            if (matchedClip == _lastQueuedOrPlayedKey && (now - _lastQueuedOrPlayedTime) < 3.5f)
            {
                // If already playing this exact line right now, sync UI immediately; if still queued, let queued callback fire
                if (_voiceSource.isPlaying && _voiceSource.clip != null && _voiceSource.clip.name == matchedClip)
                {
                    onStarted?.Invoke(_voiceSource.clip.length);
                }
                return true;
            }

            _lastQueuedOrPlayedKey = matchedClip;
            _lastQueuedOrPlayedTime = now;

            var entry = new SpeechQueueItem
            {
                clipId = matchedClip,
                speaker = speaker,
                text = text,
                isDialogue = matchedIsDialogue,
                onStarted = onStarted
            };

            // Strict Audio-First Queue: NEVER cut off an active speaker OR pop the next subtitle/bubble early!
            if (_voiceSource.isPlaying || _speechQueue.Count > 0)
            {
                foreach (var item in _speechQueue)
                {
                    if (item.clipId == matchedClip) return true;
                }
                if (_speechQueue.Count < 10)
                {
                    _speechQueue.Enqueue(entry);
                }
                return true;
            }

            _queueGapTimer = 0f;
            PlayItemNow(entry);
            return true;
        }

        private void Update()
        {
            if (_audioSynth == null) _audioSynth = FindFirstObjectByType<ProceduralAudioSynth>();
            float udt = Time.unscaledDeltaTime;
            ApplyLiveVoiceGain();

            if (_voiceSource != null && !_voiceSource.isPlaying)
            {
                if (_speechQueue.Count > 0)
                {
                    _silentElapsed = 0f;
                    _queueGapTimer += udt;
                    if (_queueGapTimer >= 0.26f)
                    {
                        _queueGapTimer = 0f;
                        var next = _speechQueue.Dequeue();
                        PlayItemNow(next);
                    }
                }
                else
                {
                    _silentElapsed += udt;
                    if (_silentElapsed > 0.35f)
                    {
                        ActiveSpeaker = string.Empty;
                        ActiveSpokenText = string.Empty;
                    }
                }
            }
            else if (_voiceSource != null && _voiceSource.isPlaying)
            {
                _silentElapsed = 0f;
            }

            if (_audioSynth == null) return;

            bool speaking = IsSpeaking;
            float targetDuck = speaking ? 0.54f : 1.0f;
            _duckLevel = Mathf.MoveTowards(_duckLevel, targetDuck, udt * (speaking ? 3.2f : 1.15f));
            _audioSynth.VoiceDuckMultiplier = _duckLevel;
        }
    }
}
