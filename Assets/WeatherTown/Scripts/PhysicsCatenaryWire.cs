using System;
using System.Collections.Generic;
using UnityEngine;

namespace WeatherTown
{
    [ExecuteAlways]
    public class PhysicsCatenaryWire : MonoBehaviour
    {
        [Serializable]
        public class AttachedOrnament
        {
            [Range(0.05f, 0.95f)]
            public float normalizedT = 0.5f;
            public Transform target;
            public float dropOffsetY = 0.10f;
            public float extraMass = 0.28f;
        }

        [Header("Stage Anchors (StageLocal Units)")]
        public Transform stageRoot;
        public Vector3 anchorALocal = new Vector3(-11.4f, 12.08f, -0.20f);
        public Vector3 anchorBLocal = new Vector3(11.4f, 12.08f, -0.20f);
        [Range(6, 40)]
        public int segmentCount = 20;
        [Range(1.001f, 1.15f)]
        public float slackRatio = 1.0075f;
        public float wireThicknessStage = 0.020f;

        [Header("Verlet Gravity Solver")]
        public float gravity = 9.81f;
        [Range(0.95f, 0.999f)]
        public float damping = 0.992f;
        public float airBreezeAmplitude = 0.14f;
        public float airBreezeFrequency = 0.58f;
        public float breezePhase = 0f;
        [Range(6, 28)]
        public int constraintIterations = 16;

        [Header("Line Appearance & Ornaments")]
        public Material wireMaterial;
        public List<AttachedOrnament> ornaments = new List<AttachedOrnament>();

        private LineRenderer _line;
        private Vector3[] _curr;
        private Vector3[] _prev;
        private float[] _invMass;
        private float _segLen;
        private bool _initialized;
        private float _timeAccum;

        public float GravityY => -gravity;
        public int NodeCount => _curr != null ? _curr.Length : 0;

        public float MaxMidSag
        {
            get
            {
                if (_curr == null || _curr.Length < 3) return 0f;
                float maxSag = 0f;
                int n = _curr.Length;
                for (int i = 1; i < n - 1; i++)
                {
                    float u = (float)i / (n - 1);
                    float chordY = Mathf.Lerp(anchorALocal.y, anchorBLocal.y, u);
                    float sag = chordY - _curr[i].y;
                    if (sag > maxSag) maxSag = sag;
                }
                return maxSag;
            }
        }

        private void OnEnable()
        {
            EnsureInitialized();
            if (_curr != null && MaxMidSag < 0.05f)
            {
                PreSettle(160);
            }
            UpdateVisuals();
        }

        public void EnsureInitialized(bool forceReinit = false)
        {
            int n = Mathf.Clamp(segmentCount, 6, 40) + 1;
            if (!forceReinit && _initialized && _curr != null && _curr.Length == n) return;

            _curr = new Vector3[n];
            _prev = new Vector3[n];
            _invMass = new float[n];

            float span = Vector3.Distance(anchorALocal, anchorBLocal);
            float totalLen = Mathf.Max(span + 0.02f, span * Mathf.Max(1.001f, slackRatio));
            _segLen = totalLen / (n - 1);

            float estSag = Mathf.Sqrt(Mathf.Max(0.01f, 3f * span * span * Mathf.Max(0.0005f, slackRatio - 1f) / 8f));
            for (int i = 0; i < n; i++)
            {
                float u = (float)i / (n - 1);
                Vector3 p = Vector3.Lerp(anchorALocal, anchorBLocal, u);
                // Seed slight parabolic sag so constraint solver immediately settles smoothly without collinear lock
                p.y -= 4f * u * (1f - u) * estSag * 0.65f;
                _curr[i] = p;
                _prev[i] = p;
                _invMass[i] = (i == 0 || i == n - 1) ? 0f : 1f;
            }

            if (ornaments != null)
            {
                for (int oi = 0; oi < ornaments.Count; oi++)
                {
                    var o = ornaments[oi];
                    if (o == null || o.extraMass <= 0f) continue;
                    int idx = Mathf.Clamp(Mathf.RoundToInt(o.normalizedT * (n - 1)), 1, n - 2);
                    float m = 1f + o.extraMass;
                    _invMass[idx] = 1f / m;
                }
            }

            _line = GetComponent<LineRenderer>();
            if (_line == null) _line = gameObject.AddComponent<LineRenderer>();
            _line.positionCount = n;
            _line.useWorldSpace = true;
            _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _line.receiveShadows = false;
            _line.numCapVertices = 2;
            _line.numCornerVertices = 2;
            if (wireMaterial != null) _line.sharedMaterial = wireMaterial;

            _initialized = true;
        }

        public void PreSettle(int steps = 160)
        {
            EnsureInitialized(forceReinit: true);
            const float stepDt = 0.014f;
            for (int s = 0; s < steps; s++)
            {
                SimulateStep(stepDt, includeBreeze: false);
            }
            UpdateVisuals();
        }

        public void ApplyImpulse(Vector3 stagePos, Vector3 stageImpulse, float radiusStage = 4.5f)
        {
            if (!_initialized || _curr == null) return;
            float rSq = Mathf.Max(0.25f, radiusStage * radiusStage);
            int n = _curr.Length;
            for (int i = 1; i < n - 1; i++)
            {
                float dSq = (_curr[i] - stagePos).sqrMagnitude;
                if (dSq > rSq) continue;
                float w = 1f - Mathf.Sqrt(dSq) / Mathf.Sqrt(rSq);
                _prev[i] -= stageImpulse * (w * 0.018f);
            }
        }

        private void FixedUpdate()
        {
            if (!Application.isPlaying) return;
            EnsureInitialized();
            float fdt = Time.fixedDeltaTime;
            if (fdt <= 1e-6f) return;

            const int subSteps = 2;
            float subDt = Mathf.Min(0.0125f, fdt / subSteps);
            for (int s = 0; s < subSteps; s++)
            {
                _timeAccum += subDt;
                SimulateStep(subDt, includeBreeze: true);
            }
        }

        private void LateUpdate()
        {
            if (!_initialized) EnsureInitialized();
            UpdateVisuals();
        }

        private void SimulateStep(float dt, bool includeBreeze)
        {
            int n = _curr.Length;
            float dtSq = dt * dt;

            for (int i = 1; i < n - 1; i++)
            {
                Vector3 vel = (_curr[i] - _prev[i]) * damping;
                _prev[i] = _curr[i];

                Vector3 accel = new Vector3(0f, -gravity, 0f);
                if (includeBreeze && airBreezeAmplitude > 1e-4f)
                {
                    float u = (float)i / (n - 1);
                    float phase = _timeAccum * airBreezeFrequency + breezePhase + u * 3.1f;
                    accel.z += Mathf.Sin(phase) * airBreezeAmplitude;
                    accel.x += Mathf.Cos(phase * 0.73f) * (airBreezeAmplitude * 0.35f);
                    Vector3 stageBreeze = AmbientStageLifeController.CurrentBreezeStageAccel;
                    accel.x += stageBreeze.x * 0.42f;
                    accel.z += stageBreeze.z * 0.58f;
                }

                // Weighted particles experience stronger net gravitational pull when supporting attached beads
                float massScale = _invMass[i] > 1e-5f ? (1f / _invMass[i]) : 1f;
                accel.y *= Mathf.Lerp(1f, massScale, 0.35f);
                _curr[i] += vel + accel * dtSq;
            }

            _curr[0] = anchorALocal;
            _prev[0] = anchorALocal;
            _curr[n - 1] = anchorBLocal;
            _prev[n - 1] = anchorBLocal;

            for (int iter = 0; iter < constraintIterations; iter++)
            {
                _curr[0] = anchorALocal;
                _curr[n - 1] = anchorBLocal;

                for (int i = 0; i < n - 1; i++)
                {
                    Vector3 a = _curr[i];
                    Vector3 b = _curr[i + 1];
                    Vector3 delta = b - a;
                    float dist = delta.magnitude;
                    if (dist <= _segLen || dist < 1e-6f) continue;

                    float diff = (dist - _segLen) / dist;
                    float wA = _invMass[i];
                    float wB = _invMass[i + 1];
                    float wSum = wA + wB;
                    if (wSum < 1e-6f) continue;

                    Vector3 corr = delta * diff;
                    if (wA > 0f) _curr[i] += corr * (wA / wSum);
                    if (wB > 0f) _curr[i + 1] -= corr * (wB / wSum);
                }
            }
        }

        private void UpdateVisuals()
        {
            if (_line == null || _curr == null || stageRoot == null) return;
            if (wireMaterial != null && _line.sharedMaterial != wireMaterial)
            {
                _line.sharedMaterial = wireMaterial;
            }

            float scale = Mathf.Max(0.01f, stageRoot.lossyScale.y);
            float w = Mathf.Clamp(wireThicknessStage * scale, 0.0014f, 0.014f);
            _line.startWidth = w;
            _line.endWidth = w;
            _line.positionCount = _curr.Length;

            for (int i = 0; i < _curr.Length; i++)
            {
                _line.SetPosition(i, stageRoot.TransformPoint(_curr[i]));
            }

            if (ornaments != null)
            {
                int last = _curr.Length - 1;
                for (int i = 0; i < ornaments.Count; i++)
                {
                    var o = ornaments[i];
                    if (o == null || o.target == null) continue;
                    float fIdx = Mathf.Clamp01(o.normalizedT) * last;
                    int i0 = Mathf.Clamp(Mathf.FloorToInt(fIdx), 0, last);
                    int i1 = Mathf.Clamp(i0 + 1, 0, last);
                    Vector3 p = Vector3.Lerp(_curr[i0], _curr[i1], fIdx - i0);
                    Vector3 stagePos = p + Vector3.down * o.dropOffsetY;
                    o.target.position = stageRoot.TransformPoint(stagePos);
                }
            }
        }
    }
}
