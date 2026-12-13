using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace WeatherTown
{
    public class FireflySwarmController : MonoBehaviour
    {
        private struct FireflyAgent
        {
            public Vector3 homePos;
            public float driftAmpX;
            public float driftAmpY;
            public float driftAmpZ;
            public float freqX;
            public float freqY;
            public float freqZ;
            public float phaseX;
            public float phaseY;
            public float phaseZ;
            public float blinkPeriod;
            public float blinkOffset;
            public float duty;
            public float sizeMul;
            public Color warmTint;
            public float appearAt;
        }

        private const float OverallDensityScale = 0.80f;

        [Header("Swarm Parameters")]
        public int fireflyCount = 48;
        public float baseSizeStage = 0.28f;
        public float blinkSpeedMul = 0.85f;
        public float windCoupling = 0.22f;
        public Material fireflyMaterial;

        public int FireflyCount => _agents != null ? _agents.Length : 0;
        public int ActiveFireflyCount { get; private set; }
        public int LitCount { get; private set; }
        public int LastAttractedCount { get; private set; }

        private ParticleSystem _ps;
        private ParticleSystemRenderer _psr;
        private FireflyAgent[] _agents;
        private Vector3[] _handOffsets;
        private ParticleSystem.Particle[] _particles;
        private float[] _lastGlows;
        private Vector3[] _lastPositions;
        private bool _initialized;

        private float _targetReveal01 = 1f;
        private float _currentReveal01 = 1f;

        private bool _handAttractorActive;
        private Vector3 _handStagePos;
        private Vector3 _handStageVel;
        private bool _handSwiping;

        public void SetStoryRevealProgress(float progress01, bool immediate = false)
        {
            _targetReveal01 = Mathf.Clamp01(progress01);
            if (immediate)
            {
                _currentReveal01 = _targetReveal01;
                if (_initialized)
                {
                    TickSimulation(Application.isPlaying ? Time.time : 1.25f);
                }
            }
        }

        public void SetHandAttractor(bool active, Vector3 stageLocalPos, Vector3 stageLocalVel, bool isSwiping)
        {
            _handAttractorActive = active;
            _handStagePos = stageLocalPos;
            _handStageVel = stageLocalVel;
            _handSwiping = isSwiping;
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            EnsureInitialized();
            TickSimulation(Application.isPlaying ? Time.time : 1.25f);
        }

        private int ComputeEffectiveCount()
        {
            return Mathf.Clamp(Mathf.RoundToInt(fireflyCount * OverallDensityScale), 8, 140);
        }

        public void EnsureInitialized(bool forceReinit = false)
        {
            int targetCount = ComputeEffectiveCount();
            if (_initialized && !forceReinit && _ps != null && _agents != null && _agents.Length == targetCount)
            {
                if (fireflyMaterial != null && _psr != null && _psr.sharedMaterial != fireflyMaterial)
                {
                    _psr.sharedMaterial = fireflyMaterial;
                }
                return;
            }

            _ps = GetComponent<ParticleSystem>();
            if (_ps == null) _ps = gameObject.AddComponent<ParticleSystem>();

            var main = _ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = 140;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startLifetime = 100f;
            main.startSpeed = 0f;

            var emission = _ps.emission;
            emission.enabled = false;

            _psr = GetComponent<ParticleSystemRenderer>();
            if (_psr != null)
            {
                _psr.renderMode = ParticleSystemRenderMode.Billboard;
                _psr.sortMode = ParticleSystemSortMode.Distance;
                _psr.shadowCastingMode = ShadowCastingMode.Off;
                _psr.receiveShadows = false;
                _psr.minParticleSize = 0.0040f;
                _psr.maxParticleSize = 0.028f;
                if (fireflyMaterial != null) _psr.sharedMaterial = fireflyMaterial;
            }

            int count = targetCount;
            _agents = new FireflyAgent[count];
            _handOffsets = new Vector3[count];
            _particles = new ParticleSystem.Particle[count];
            _lastGlows = new float[count];
            _lastPositions = new Vector3[count];

            var rng = new System.Random(35017);
            Color paleLemonGold = new Color(1.00f, 0.949f, 0.596f, 1f);
            Color warmAmberGold = new Color(1.00f, 0.741f, 0.282f, 1f);

            float Range(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            // Proportional 3-tier spatial spread mapped to story reveal progression (front plaza -> mid-town -> back forest)
            int zone1End = Mathf.Max(4, Mathf.RoundToInt(count * 0.36f));
            int zone2End = Mathf.Max(zone1End + 4, Mathf.RoundToInt(count * 0.69f));

            for (int i = 0; i < count; i++)
            {
                Vector3 home;
                float appearAt;
                if (i < zone1End)
                {
                    // Zone 1: Central plaza, A01 workshop frontage, Otter & Rabbit umbrella & front shops (Act 0 - Act 2)
                    home = new Vector3(Range(-6.6f, 6.6f), Range(0.95f, 4.3f), Range(-6.6f, 2.0f));
                    appearAt = Mathf.Lerp(0.01f, 0.34f, i / (float)Mathf.Max(1, zone1End - 1)) + Range(-0.015f, 0.015f);
                }
                else if (i < zone2End)
                {
                    // Zone 2: Mid-town rooftops, C01 stairs, bridge & clocktower air space (Act 2 - Act 5)
                    home = new Vector3(Range(-8.6f, 8.6f), Range(2.2f, 6.6f), Range(-3.0f, 6.2f));
                    appearAt = Mathf.Lerp(0.36f, 0.70f, (i - zone1End) / (float)Mathf.Max(1, zone2End - zone1End - 1)) + Range(-0.015f, 0.015f);
                }
                else
                {
                    // Zone 3: Inner paper forest backdrop & beneath crescent moon (Act 5 - Act 7 finale)
                    home = new Vector3(Range(-9.2f, 9.2f), Range(1.8f, 7.5f), Range(2.2f, 8.0f));
                    appearAt = Mathf.Lerp(0.72f, 0.92f, (i - zone2End) / (float)Mathf.Max(1, count - zone2End - 1)) + Range(-0.015f, 0.015f);
                }

                float period = Range(3.0f, 5.6f);
                _agents[i] = new FireflyAgent
                {
                    homePos = home,
                    driftAmpX = Range(0.30f, 0.85f),
                    driftAmpY = Range(0.18f, 0.52f),
                    driftAmpZ = Range(0.28f, 0.80f),
                    freqX = Range(0.28f, 0.68f),
                    freqY = Range(0.36f, 0.76f),
                    freqZ = Range(0.30f, 0.72f),
                    phaseX = Range(0f, Mathf.PI * 2f),
                    phaseY = Range(0f, Mathf.PI * 2f),
                    phaseZ = Range(0f, Mathf.PI * 2f),
                    blinkPeriod = period,
                    blinkOffset = Range(0f, period),
                    duty = Range(0.58f, 0.80f),
                    sizeMul = Range(0.76f, 1.38f),
                    warmTint = Color.Lerp(paleLemonGold, warmAmberGold, (float)rng.NextDouble()),
                    appearAt = Mathf.Clamp(appearAt, 0.005f, 0.94f)
                };
            }

            _initialized = true;
            if (Application.isPlaying)
            {
                _ps.Play();
            }
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying) return;
            EnsureInitialized();
            TickSimulation(Time.time);
        }

        public void TickSimulation(float simTime)
        {
            if (!_initialized || _ps == null || _agents == null) return;

            float t = simTime * Mathf.Max(0.1f, blinkSpeedMul);
            Vector2 windDrift = AmbientStageLifeController.CurrentWindDriftXZ * windCoupling;
            int count = _agents.Length;
            int activeCount = 0;
            int lit = 0;
            int attracted = 0;
            float dt = Mathf.Clamp(Time.deltaTime, 0.001f, 0.05f);
            if (Application.isPlaying)
            {
                _currentReveal01 = Mathf.MoveTowards(_currentReveal01, _targetReveal01, dt * 0.09f);
            }
            else
            {
                _currentReveal01 = _targetReveal01;
            }
            if (_handOffsets == null || _handOffsets.Length != count) _handOffsets = new Vector3[count];

            for (int i = 0; i < count; i++)
            {
                ref readonly FireflyAgent a = ref _agents[i];
                float revealAlpha = _currentReveal01 <= 0.001f
                    ? 0f
                    : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_currentReveal01 - a.appearAt) / 0.08f));
                if (revealAlpha <= 0.005f)
                {
                    _lastGlows[i] = 0f;
                    _lastPositions[i] = a.homePos;
                    continue;
                }

                float dx = Mathf.Sin(t * a.freqX + a.phaseX) * a.driftAmpX
                         + Mathf.Sin(t * (a.freqX * 0.47f) + a.phaseZ) * (a.driftAmpX * 0.32f);
                float dy = Mathf.Sin(t * a.freqY + a.phaseY) * a.driftAmpY
                         + Mathf.Cos(t * (a.freqY * 0.58f) + a.phaseX) * (a.driftAmpY * 0.26f);
                float dz = Mathf.Cos(t * a.freqZ + a.phaseZ) * a.driftAmpZ;

                float gustSway = 0.5f + 0.5f * Mathf.Sin(t * 0.45f + a.phaseX);
                Vector3 basePos = a.homePos + new Vector3(dx + windDrift.x * gustSway, dy, dz + windDrift.y * gustSway);

                float handGlowBoost = 0f;
                if (_handAttractorActive && attracted < 24)
                {
                    Vector3 toHand = _handStagePos - basePos;
                    float dist = toHand.magnitude;
                    if (dist < 4.9f)
                    {
                        attracted++;
                        if (_handSwiping)
                        {
                            Vector3 burstDir = _handStageVel.sqrMagnitude > 0.01f ? _handStageVel.normalized : (-toHand.normalized);
                            _handOffsets[i] = Vector3.Lerp(_handOffsets[i], burstDir * 1.9f + Vector3.up * 0.5f, Mathf.Clamp01(dt * 9f));
                            handGlowBoost = 0.45f;
                        }
                        else
                        {
                            float orbAngle = t * 1.65f + a.phaseX * 2.1f;
                            float orbR = 0.65f + (i % 5) * 0.14f;
                            Vector3 orbitGoal = _handStagePos + new Vector3(Mathf.Cos(orbAngle) * orbR, Mathf.Sin(orbAngle * 1.4f) * 0.35f, Mathf.Sin(orbAngle) * orbR) - basePos;
                            _handOffsets[i] = Vector3.Lerp(_handOffsets[i], orbitGoal * 0.72f, Mathf.Clamp01(dt * 3.4f));
                            handGlowBoost = 0.32f;
                        }
                    }
                    else
                    {
                        _handOffsets[i] = Vector3.Lerp(_handOffsets[i], Vector3.zero, Mathf.Clamp01(dt * 1.6f));
                    }
                }
                else
                {
                    _handOffsets[i] = Vector3.Lerp(_handOffsets[i], Vector3.zero, Mathf.Clamp01(dt * 1.6f));
                }

                Vector3 pos = basePos + _handOffsets[i];

                // Hard stage-interior confinement: never allow any firefly outside proscenium or circular rim
                pos.x = Mathf.Clamp(pos.x, -9.5f, 9.5f);
                pos.y = Mathf.Clamp(pos.y, 0.70f, 7.8f);
                pos.z = Mathf.Clamp(pos.z, -7.0f, 8.3f);
                if (pos.z < -0.8f)
                {
                    Vector2 frontOff = new Vector2(pos.x, pos.z + 0.8f);
                    if (frontOff.magnitude > 8.4f)
                    {
                        frontOff = frontOff.normalized * 8.4f;
                        pos.x = frontOff.x;
                        pos.z = frontOff.y - 0.8f;
                    }
                }

                float u = Mathf.Repeat((t + a.blinkOffset) / a.blinkPeriod, 1f);
                float glow;
                if (u < a.duty)
                {
                    float w = u / a.duty;
                    const float riseSplit = 0.28f;
                    if (w < riseSplit)
                    {
                        float r = w / riseSplit;
                        glow = r * r * (3f - 2f * r);
                    }
                    else
                    {
                        float f = (w - riseSplit) / (1f - riseSplit);
                        glow = Mathf.Pow(1f - Mathf.Clamp01(f), 1.6f);
                    }
                    float shimmer = 1f + 0.07f * Mathf.Sin(t * 9.5f + a.phaseY);
                    glow = Mathf.Clamp01(Mathf.Max(0.14f, glow * shimmer));
                }
                else
                {
                    glow = 0.14f;
                }

                glow = Mathf.Clamp01(glow + handGlowBoost) * revealAlpha;
                if (glow > 0.35f) lit++;
                _lastGlows[i] = glow;
                _lastPositions[i] = pos;

                Color col = new Color(
                    a.warmTint.r,
                    a.warmTint.g,
                    a.warmTint.b,
                    Mathf.Clamp01((0.14f + 0.86f * glow) * revealAlpha));

                _particles[activeCount].position = pos;
                _particles[activeCount].velocity = Vector3.zero;
                _particles[activeCount].startSize = baseSizeStage * a.sizeMul * (0.62f + 0.58f * glow) * (0.35f + 0.65f * revealAlpha);
                _particles[activeCount].startColor = col;
                _particles[activeCount].remainingLifetime = 100f;
                _particles[activeCount].startLifetime = 100f;
                activeCount++;
            }

            ActiveFireflyCount = activeCount;
            LitCount = lit;
            LastAttractedCount = attracted;
            _ps.SetParticles(_particles, activeCount);
        }

        public void GetBlinkSnapshot(out float[] glows, out Vector3[] positions)
        {
            if (_lastGlows == null || _lastPositions == null)
            {
                glows = Array.Empty<float>();
                positions = Array.Empty<Vector3>();
                return;
            }
            glows = (float[])_lastGlows.Clone();
            positions = (Vector3[])_lastPositions.Clone();
        }
    }
}
