using System;
using System.Collections.Generic;
using UnityEngine;

namespace WeatherTown
{
    public class AmbientStageLifeController : MonoBehaviour
    {
        private struct ForestCardEntry
        {
            public Transform transform;
            public Vector3 restLocalPos;
            public Quaternion restLocalRot;
            public Vector3 bottomAnchorLocal;
            public float halfHeight;
            public float phase;
            public float freqMul;
        }

        private struct FestoonBulbEntry
        {
            public MeshRenderer renderer;
            public Color baseEmission;
            public float phase;
        }

        [Header("Core References")]
        public Transform stageRoot;
        public TheatreLightingDirector lightingDirector;
        public WeatherTownStoryDirector storyDirector;
        public Transform paperForestBackdropRoot;
        public Transform cleanSkyRigRoot;
        public Transform chimneyWispsRoot;

        [Header("Global Stage Wind")]
        public float windSpeed = 1.0f;
        public Vector2 baseWindDirectionXZ = new Vector2(0.86f, 0.51f);
        public float gustMin = 0.68f;
        public float gustMax = 1.38f;
        public float tipFlutterAmp = 0.085f;

        [Header("Far Backdrop & Subtle Micro-Motions")]
        public float farForestMaxRollDeg = 2.65f;
        public float farForestMaxPitchDeg = 1.15f;
        public float clockMinuteDegPerSec = 3.2f;
        public float lampBreathAmp = 0.045f;
        public float festoonBreathAmp = 0.14f;

        public static Vector3 CurrentBreezeStageAccel { get; private set; }
        public static Vector2 CurrentWindDriftXZ { get; private set; }

        public float WindTime => _windTime;
        public float CurrentGustStrength => _currentGust;
        public int FarForestCardCount => _forestCards.Count;
        public float MaxFarForestTiltDeg { get; private set; }
        public int ChimneyEmitterCount => _chimneySystems.Count;

        public int ActiveChimneyParticleCount
        {
            get
            {
                int total = 0;
                for (int i = 0; i < _chimneySystems.Count; i++)
                {
                    if (_chimneySystems[i] != null) total += _chimneySystems[i].particleCount;
                }
                return total;
            }
        }

        private static readonly int WindParamsId = Shader.PropertyToID("_WeatherWindParams");
        private static readonly int WindGustId = Shader.PropertyToID("_WeatherWindGust");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private readonly List<ForestCardEntry> _forestCards = new List<ForestCardEntry>(12);
        private readonly List<FestoonBulbEntry> _festoonBulbs = new List<FestoonBulbEntry>(16);
        private readonly List<ParticleSystem> _chimneySystems = new List<ParticleSystem>(4);
        private MaterialPropertyBlock _bulbMpb;
        private bool _initialized;
        private float _windTime;
        private float _currentGust = 1.0f;
        private double _clockElapsedSec;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            EnsureInitialized();
            PushWindGlobals(0f);
        }

        public void EnsureInitialized(bool forceReinit = false)
        {
            if (_initialized && !forceReinit) return;

            if (stageRoot == null)
            {
                var ctrl = FindFirstObjectByType<WeatherTownVRStageController>();
                if (ctrl != null) stageRoot = ctrl.stageRoot;
            }
            if (lightingDirector == null) lightingDirector = FindFirstObjectByType<TheatreLightingDirector>();
            if (storyDirector == null) storyDirector = FindFirstObjectByType<WeatherTownStoryDirector>();

            if (stageRoot != null)
            {
                if (paperForestBackdropRoot == null) paperForestBackdropRoot = stageRoot.Find("Stage_PaperForest_Backdrop");
                if (cleanSkyRigRoot == null) cleanSkyRigRoot = stageRoot.Find("Stage_CleanSkyRig");
                if (chimneyWispsRoot == null) chimneyWispsRoot = stageRoot.Find("Stage_ChimneyWisps");
            }

            _forestCards.Clear();
            if (paperForestBackdropRoot != null)
            {
                for (int i = 0; i < paperForestBackdropRoot.childCount; i++)
                {
                    Transform ch = paperForestBackdropRoot.GetChild(i);
                    if (ch == null || !ch.name.StartsWith("PaperForestFar_", StringComparison.Ordinal)) continue;
                    float halfH = ch.localScale.y * 0.5f;
                    Quaternion restRot = ch.localRotation;
                    Vector3 restPos = ch.localPosition;
                    Vector3 bottomAnchor = restPos - (restRot * Vector3.up) * halfH;
                    float seed = Mathf.Abs(Mathf.Sin((i + 1) * 19.37f) * 43758.5453f);
                    float frac = seed - Mathf.Floor(seed);
                    _forestCards.Add(new ForestCardEntry
                    {
                        transform = ch,
                        restLocalPos = restPos,
                        restLocalRot = restRot,
                        bottomAnchorLocal = bottomAnchor,
                        halfHeight = halfH,
                        phase = frac * Mathf.PI * 2f,
                        freqMul = Mathf.Lerp(0.78f, 1.22f, (i * 0.6180339f) % 1f)
                    });
                }
            }

            _festoonBulbs.Clear();
            if (cleanSkyRigRoot != null)
            {
                var renderers = cleanSkyRigRoot.GetComponentsInChildren<MeshRenderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    var mr = renderers[i];
                    if (mr == null || !mr.name.StartsWith("CatenaryFestoon_", StringComparison.Ordinal) || !mr.name.Contains("_Bulb_")) continue;
                    Color baseEmit = new Color(1.0f, 0.72f, 0.28f) * 1.15f;
                    if (mr.sharedMaterial != null && mr.sharedMaterial.HasProperty(EmissionColorId))
                    {
                        baseEmit = mr.sharedMaterial.GetColor(EmissionColorId);
                    }
                    _festoonBulbs.Add(new FestoonBulbEntry
                    {
                        renderer = mr,
                        baseEmission = baseEmit,
                        phase = _festoonBulbs.Count * 1.17f
                    });
                }
            }

            _chimneySystems.Clear();
            if (chimneyWispsRoot != null)
            {
                var systems = chimneyWispsRoot.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < systems.Length; i++)
                {
                    if (systems[i] != null) _chimneySystems.Add(systems[i]);
                }
            }

            if (_bulbMpb == null) _bulbMpb = new MaterialPropertyBlock();
            _initialized = true;
        }

        private void Update()
        {
            if (!Application.isPlaying) return;
            EnsureInitialized();
            PushWindGlobals(Time.deltaTime);
        }

        private float _festoonWaveTimer = -1f;
        private Vector3 _festoonWaveOrigin;
        private float _forestGustTimer = -1f;
        private Vector3 _forestGustOrigin;
        private float _forestGustSign = 1f;
        private TonightLetterStoryController _tonightStory;
        private VRHandGestureRig _handRig;
        private ProceduralAudioSynth _audioSynth;
        private readonly ParticleSystem.Particle[] _smokeBuf = new ParticleSystem.Particle[64];
        private float _smokeAudioCooldown;

        public void TriggerFestoonWave(Vector3 stageLocalOrigin)
        {
            _festoonWaveOrigin = stageLocalOrigin;
            _festoonWaveTimer = 0f;
        }

        public void TriggerForestWindGust(Vector3 stageLocalOrigin, Vector3 swipeDir)
        {
            _forestGustOrigin = stageLocalOrigin;
            _forestGustSign = swipeDir.x >= 0f ? 1f : -1f;
            _forestGustTimer = 1.45f;
        }

        public void TriggerChimneyPuff(Vector3 stageLocalPos)
        {
            EnsureInitialized();
            if (_chimneySystems.Count == 0 || stageRoot == null) return;
            ParticleSystem best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < _chimneySystems.Count; i++)
            {
                var ps = _chimneySystems[i];
                if (ps == null) continue;
                float d = Vector3.Distance(stageRoot.InverseTransformPoint(ps.transform.position), stageLocalPos);
                if (d < bestDist) { bestDist = d; best = ps; }
            }
            if (best != null) best.Emit(8);
        }

        private void PushWindGlobals(float dt)
        {
            _windTime += Mathf.Max(0f, dt) * Mathf.Max(0.05f, windSpeed);

            float gustWave = 0.5f + 0.5f * (Mathf.Sin(_windTime * 0.41f) * 0.62f + Mathf.Sin(_windTime * 0.19f + 1.35f) * 0.38f);
            float gust = Mathf.Lerp(gustMin, gustMax, gustWave);
            _currentGust = gust;

            Vector2 baseDir = baseWindDirectionXZ.sqrMagnitude > 1e-4f
                ? baseWindDirectionXZ.normalized
                : new Vector2(0.86f, 0.51f);
            float wanderRad = Mathf.Sin(_windTime * 0.23f + 0.8f) * (16f * Mathf.Deg2Rad);
            float c = Mathf.Cos(wanderRad);
            float s = Mathf.Sin(wanderRad);
            Vector2 dirXZ = new Vector2(baseDir.x * c - baseDir.y * s, baseDir.x * s + baseDir.y * c).normalized;

            float stageScale = stageRoot != null ? Mathf.Max(0.01f, stageRoot.lossyScale.x) : 0.085f;
            Shader.SetGlobalVector(WindParamsId, new Vector4(dirXZ.x, dirXZ.y, gust, _windTime));
            Shader.SetGlobalVector(WindGustId, new Vector4(gustWave, tipFlutterAmp, stageScale, 1.0f));

            CurrentBreezeStageAccel = new Vector3(dirXZ.x, 0f, dirXZ.y) * (0.24f * gust);
            CurrentWindDriftXZ = dirXZ * (0.28f * gust);

            if (_festoonWaveTimer >= 0f)
            {
                _festoonWaveTimer += Mathf.Max(0f, dt);
                if (_festoonWaveTimer > 1.8f) _festoonWaveTimer = -1f;
            }
            if (_forestGustTimer > 0f)
            {
                _forestGustTimer = Mathf.Max(0f, _forestGustTimer - Mathf.Max(0f, dt));
            }
            if (_tonightStory == null) _tonightStory = FindFirstObjectByType<TonightLetterStoryController>();

            UpdateFarForestSway(gust);
            UpdateFestoonBulbs();
            UpdateChimneyWind(dirXZ, gust);
            UpdateChimneySmokeHandInteraction(dt);

            if (lightingDirector != null)
            {
                lightingDirector.ApplyFlameLightFlicker(_windTime, gust);
                bool storyRunning = (storyDirector != null && storyDirector.storyModeEnabled) ||
                                    (_tonightStory != null && _tonightStory.IsStoryActive);
                if (!storyRunning)
                {
                    _clockElapsedSec += Mathf.Max(0f, dt);
                    double beats = _clockElapsedSec * 2.0;
                    double beatFloor = Math.Floor(beats);
                    float f = (float)(beats - beatFloor);
                    float stepProgress = Mathf.Clamp01(f / 0.09f);
                    float smoothStep = stepProgress * stepProgress * (3f - 2f * stepProgress);
                    float bounce = (f < 0.22f && _clockElapsedSec > 0.01) ? 0.48f * Mathf.Exp(-24f * f) * Mathf.Sin(34f * f) : 0f;
                    float secondDeg = (float)((180.0 + (beatFloor + smoothStep) * 3.0) % 360.0) + bounce;

                    double totalMin = 8.5 + _clockElapsedSec / 60.0;
                    float minuteDeg = (float)((totalMin * 6.0) % 360.0);
                    float hourDeg = (float)((300.0 + totalMin * 0.5) % 360.0);
                    lightingDirector.UpdateClockHands(hourDeg, minuteDeg, secondDeg);
                }
            }
        }

        private void UpdateFarForestSway(float gust)
        {
            float maxTilt = 0f;
            for (int i = 0; i < _forestCards.Count; i++)
            {
                var card = _forestCards[i];
                if (card.transform == null) continue;

                float extraRoll = 0f;
                if (_forestGustTimer > 0f && stageRoot != null)
                {
                    float d = Vector3.Distance(stageRoot.InverseTransformPoint(card.transform.position), _forestGustOrigin);
                    if (d < 8.5f)
                    {
                        float atten = (1f - d / 8.5f) * (_forestGustTimer / 1.45f);
                        extraRoll = Mathf.Sin(_forestGustTimer * 11f + card.phase) * 9.5f * atten * _forestGustSign;
                    }
                }

                float roll = (Mathf.Sin(_windTime * 0.92f * card.freqMul + card.phase) * 0.72f
                            + Mathf.Sin(_windTime * 0.43f * card.freqMul + card.phase * 0.6f) * 0.28f)
                           * farForestMaxRollDeg * gust + extraRoll;
                float pitch = Mathf.Cos(_windTime * 0.74f * card.freqMul + card.phase * 1.2f)
                            * farForestMaxPitchDeg * gust;

                Quaternion offsetRot = Quaternion.Euler(pitch, 0f, roll);
                Quaternion newRot = card.restLocalRot * offsetRot;
                card.transform.localRotation = newRot;
                card.transform.localPosition = card.bottomAnchorLocal + (newRot * Vector3.up) * card.halfHeight;

                float tilt = Quaternion.Angle(card.restLocalRot, newRot);
                if (tilt > maxTilt) maxTilt = tilt;
            }
            MaxFarForestTiltDeg = maxTilt;
        }

        private void UpdateFestoonBulbs()
        {
            if (_bulbMpb == null) return;
            for (int i = 0; i < _festoonBulbs.Count; i++)
            {
                var b = _festoonBulbs[i];
                if (b.renderer == null) continue;
                float mul = 1f + festoonBreathAmp * (0.65f * Mathf.Sin(_windTime * 1.45f + b.phase)
                                                   + 0.35f * Mathf.Sin(_windTime * 2.70f + b.phase * 1.6f));
                if (_festoonWaveTimer >= 0f && stageRoot != null)
                {
                    float dist = Vector3.Distance(stageRoot.InverseTransformPoint(b.renderer.transform.position), _festoonWaveOrigin);
                    float waveFront = _festoonWaveTimer * 9.5f;
                    float band = Mathf.Exp(-Mathf.Pow((dist - waveFront) * 0.55f, 2f));
                    mul += band * 1.35f;
                }
                _bulbMpb.SetColor(EmissionColorId, b.baseEmission * Mathf.Max(0.55f, mul));
                b.renderer.SetPropertyBlock(_bulbMpb);
            }
        }

        private void UpdateChimneyWind(Vector2 dirXZ, float gust)
        {
            for (int i = 0; i < _chimneySystems.Count; i++)
            {
                var ps = _chimneySystems[i];
                if (ps == null) continue;
                var vel = ps.velocityOverLifetime;
                if (!vel.enabled) continue;
                vel.x = dirXZ.x * (0.22f * gust);
                vel.z = dirXZ.y * (0.22f * gust);
            }
        }

        /// <summary>
        /// #10 Physical VR Hand Interaction with Rising Chimney Smoke Wisps:
        /// Reaches into A01/C01 chimney plumes to physically part, swirl, and curl smoke particles with zero per-frame GC!
        /// </summary>
        private void UpdateChimneySmokeHandInteraction(float dt)
        {
            if (_chimneySystems.Count == 0 || stageRoot == null) return;
            if (_smokeAudioCooldown > 0f) _smokeAudioCooldown -= dt;
            if (_handRig == null) _handRig = FindFirstObjectByType<VRHandGestureRig>();
            if (_handRig == null || !_handRig.IsHandActiveAndVisible) return;

            float stageScale = Mathf.Max(0.01f, stageRoot.lossyScale.x);
            Vector3 handVelStage = _handRig.ActiveHandStageVelocity;
            Vector3 handA = _handRig.RightHandStagePos.sqrMagnitude > 1e-4f ? _handRig.RightHandStagePos : _handRig.ActiveHandStageLocalPos;
            Vector3 handB = _handRig.LeftHandStagePos.sqrMagnitude > 1e-4f ? _handRig.LeftHandStagePos : handA;
            bool stirredAny = false;
            Vector3 stirredWorld = Vector3.zero;

            for (int s = 0; s < _chimneySystems.Count; s++)
            {
                var ps = _chimneySystems[s];
                if (ps == null || !ps.gameObject.activeInHierarchy || ps.particleCount <= 0) continue;

                Vector3 psOriginStage = stageRoot.InverseTransformPoint(ps.transform.position);
                if (Vector3.Distance(psOriginStage, handA) > 4.6f && Vector3.Distance(psOriginStage, handB) > 4.6f) continue;

                int count = ps.GetParticles(_smokeBuf, _smokeBuf.Length);
                if (count <= 0) continue;

                bool modified = false;
                bool isWorldSpace = ps.main.simulationSpace == ParticleSystemSimulationSpace.World;
                Transform psTf = ps.transform;
                const float interactRadius = 1.65f;
                float rSq = interactRadius * interactRadius;

                for (int i = 0; i < count; i++)
                {
                    Vector3 pStage = isWorldSpace
                        ? stageRoot.InverseTransformPoint(_smokeBuf[i].position)
                        : stageRoot.InverseTransformPoint(psTf.TransformPoint(_smokeBuf[i].position));

                    Vector3 deltaA = pStage - handA;
                    Vector3 deltaB = pStage - handB;
                    Vector3 delta = deltaA.sqrMagnitude <= deltaB.sqrMagnitude ? deltaA : deltaB;
                    float dSq = delta.sqrMagnitude;
                    if (dSq >= rSq || dSq < 1e-5f) continue;

                    float d = Mathf.Sqrt(dSq);
                    float falloff = 1f - d / interactRadius;
                    Vector3 radial = delta / d;
                    // Real fluid swirl: tangential curl + gentle radial parting + hand swipe carry!
                    Vector3 swirl = Vector3.Cross(Vector3.up, radial) * (1.85f * falloff);
                    Vector3 impulseStage = (radial * 1.45f + swirl + Vector3.ClampMagnitude(handVelStage * 0.65f, 3.8f)) * falloff;

                    Vector3 impulseSim = isWorldSpace
                        ? stageRoot.TransformVector(impulseStage)
                        : psTf.InverseTransformVector(stageRoot.TransformVector(impulseStage));

                    _smokeBuf[i].velocity += impulseSim * (dt * 11.5f);
                    modified = true;
                    stirredAny = true;
                    stirredWorld = stageRoot.TransformPoint(pStage);
                }

                if (modified)
                {
                    ps.SetParticles(_smokeBuf, count);
                }
            }

            if (stirredAny && _smokeAudioCooldown <= 0f && handVelStage.magnitude > 0.65f)
            {
                _smokeAudioCooldown = 0.65f;
                if (_audioSynth == null) _audioSynth = FindFirstObjectByType<ProceduralAudioSynth>();
                _audioSynth?.PlayPaperRustle(stirredWorld, 0.22f);
                _handRig?.SendHapticPulse(0.10f, 0.025f);
            }
        }
    }
}
