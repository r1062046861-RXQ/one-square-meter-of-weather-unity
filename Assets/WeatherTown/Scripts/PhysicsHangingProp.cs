using UnityEngine;

namespace WeatherTown
{
    [ExecuteAlways]
    public class PhysicsHangingProp : MonoBehaviour
    {
        [Header("Stage & Anchor (StageLocal Units)")]
        public Transform stageRoot;
        public Vector3 anchorTopLocal = new Vector3(0f, 12.10f, -0.20f);
        public Vector3 eyeletLocalOffset = new Vector3(0f, 0.72f, 0f);
        public float ropeLength = 3.0f;
        [Range(6, 24)]
        public int segmentCount = 12;
        public float ropeThicknessStage = 0.022f;
        public Material ropeMaterial;

        [Header("Pendulum & Verlet Rope Physics")]
        public float gravity = 9.81f;
        public float propMass = 2.0f;
        [Range(0.95f, 0.999f)]
        public float ropeDamping = 0.986f;
        [Range(0.95f, 0.999f)]
        public float propDamping = 0.991f;
        public float breezeStrength = 0.24f;
        public float breezeFrequency = 0.65f;
        public float breezePhase = 0f;
        public float maxTiltDegrees = 20f;
        public bool syncSpinSpeed = false;
        public float spinDegPerSec = 0f;

        private WeatherPropInteractable _interactable;
        private VRHandGestureRig _handRig;
        private ProceduralAudioSynth _audioSynth;
        private LineRenderer _line;
        private Vector3[] _curr;
        private Vector3[] _prev;
        private float _segLen;
        private Quaternion _restStageLocalRot = Quaternion.identity;
        private Quaternion _smoothedSwingTilt = Quaternion.identity;
        private Vector3 _restStageLocalPos;
        private bool _initialized;
        private bool _wasGrabbed;
        private float _timeAccum;
        private Vector3? _pinnedTestPos;
        private float _spinAngle;
        // #9 Elastic bungee cord grab & spring-rebound state
        private bool _elasticVrGrabbed;
        private bool _elasticVrGrabLeft;
        private bool _elasticVrGrabRay;
        private float _elasticRayDistWorld;
        private Vector3 _elasticGrabOffsetWorld;
        private float _elasticStretchRatio;
        private float _elasticHapticTimer;
        private Vector3 _bungeeReleaseVelStage;

        public int RopeNodeCount => _curr != null ? _curr.Length : 0;

        public float CurrentSwingDisplacement
        {
            get
            {
                if (stageRoot == null) return 0f;
                Vector3 cur = StagePivotNormalizer.StageLocalPosition(stageRoot, transform);
                Vector2 d = new Vector2(cur.x - anchorTopLocal.x, cur.z - anchorTopLocal.z);
                return d.magnitude;
            }
        }

        public float MaxRopeCurveDeviation
        {
            get
            {
                if (_curr == null || _curr.Length < 3) return 0f;
                Vector3 a = _curr[0];
                Vector3 b = _curr[_curr.Length - 1];
                Vector3 ab = b - a;
                float abLenSq = ab.sqrMagnitude;
                if (abLenSq < 1e-6f) return 0f;

                float maxDev = 0f;
                for (int i = 1; i < _curr.Length - 1; i++)
                {
                    float proj = Mathf.Clamp01(Vector3.Dot(_curr[i] - a, ab) / abLenSq);
                    Vector3 closest = a + ab * proj;
                    float dev = Vector3.Distance(_curr[i], closest);
                    if (dev > maxDev) maxDev = dev;
                }
                return maxDev;
            }
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            EnsureInitialized();
            if (Application.isPlaying)
            {
                PreSettle(60);
            }
            UpdateLineRenderer();
        }

        public void EnsureInitialized(bool forceReinit = false)
        {
            if (_interactable == null) _interactable = GetComponent<WeatherPropInteractable>();
            if (stageRoot == null && _interactable != null) stageRoot = _interactable.stageRoot;
            if (stageRoot == null) return;

            int n = Mathf.Clamp(segmentCount, 6, 24) + 1;
            if (!forceReinit && _initialized && _curr != null && _curr.Length == n) return;

            _restStageLocalRot = Quaternion.Inverse(stageRoot.rotation) * transform.rotation;
            _restStageLocalPos = StagePivotNormalizer.StageLocalPosition(stageRoot, transform);

            Vector3 eyeletStage = _restStageLocalPos + (_restStageLocalRot * eyeletLocalOffset);
            float dist = Vector3.Distance(anchorTopLocal, eyeletStage);
            if (ropeLength <= 0.1f)
            {
                ropeLength = Mathf.Max(0.45f, dist);
            }
            _segLen = Mathf.Max(0.05f, ropeLength / (n - 1));

            _curr = new Vector3[n];
            _prev = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                float u = (float)i / (n - 1);
                Vector3 p = Vector3.Lerp(anchorTopLocal, eyeletStage, u);
                _curr[i] = p;
                _prev[i] = p;
            }

            string ropeObjName = $"{name}_PhysicsRope";
            Transform existing = transform.Find(ropeObjName);
            GameObject ropeGo = existing != null ? existing.gameObject : new GameObject(ropeObjName);
            if (existing == null) ropeGo.transform.SetParent(transform, false);

            _line = ropeGo.GetComponent<LineRenderer>();
            if (_line == null) _line = ropeGo.AddComponent<LineRenderer>();
            _line.positionCount = n;
            _line.useWorldSpace = true;
            _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _line.receiveShadows = false;
            _line.numCapVertices = 2;
            _line.numCornerVertices = 2;
            if (ropeMaterial != null) _line.sharedMaterial = ropeMaterial;

            _initialized = true;
        }

        public void ResetToRest()
        {
            _pinnedTestPos = null;
            EnsureInitialized(forceReinit: true);
            if (!_initialized || stageRoot == null) return;

            _restStageLocalPos = new Vector3(
                anchorTopLocal.x,
                Mathf.Max(2.2f, anchorTopLocal.y - ropeLength - (_restStageLocalRot * eyeletLocalOffset).y),
                anchorTopLocal.z
            );
            StagePivotNormalizer.SetStageLocalPosition(stageRoot, transform, _restStageLocalPos);
            _smoothedSwingTilt = Quaternion.identity;
            transform.rotation = stageRoot.rotation * _restStageLocalRot;

            Vector3 eyeletStage = _restStageLocalPos + (_restStageLocalRot * eyeletLocalOffset);
            int n = _curr.Length;
            for (int i = 0; i < n; i++)
            {
                float u = (float)i / (n - 1);
                Vector3 p = Vector3.Lerp(anchorTopLocal, eyeletStage, u);
                _curr[i] = p;
                _prev[i] = p;
            }
            PreSettle(80, forceReinit: false);
            UpdateLineRenderer();
        }

        public void PreSettle(int steps = 120, bool forceReinit = true)
        {
            EnsureInitialized(forceReinit: forceReinit);
            if (!_initialized) return;
            const float stepDt = 0.014f;
            for (int s = 0; s < steps; s++)
            {
                SimulateStep(stepDt, isGrabbed: false, includeBreeze: false);
            }
            ApplyEndPoseFromNodes(stepDt, isGrabbed: false);
            UpdateLineRenderer();
        }

        public void NotifyGrabStarted()
        {
            EnsureInitialized();
            _pinnedTestPos = null;
        }

        public void NotifyGrabEnded(Vector3 releaseVelocityStage)
        {
            EnsureInitialized();
            if (!_initialized || _curr == null) return;
            int last = _curr.Length - 1;
            Vector3 clampedVel = Vector3.ClampMagnitude(releaseVelocityStage, 7.5f);
            _prev[last] = _curr[last] - clampedVel * Time.fixedDeltaTime * 0.55f;
        }

        public void AddTouchImpulse(Vector3 stageLocalImpulse)
        {
            PokeImpulse(Vector3.ClampMagnitude(stageLocalImpulse, 4.5f));
            _spinAngle = Mathf.Repeat(_spinAngle + 18f, 360f);
        }

        public void PokeImpulse(Vector3 stageImpulse)
        {
            EnsureInitialized();
            if (!_initialized || _curr == null) return;
            int last = _curr.Length - 1;
            _prev[last] -= stageImpulse * Time.fixedDeltaTime * 0.5f;
            for (int i = 1; i < last; i++)
            {
                float u = (float)i / last;
                _prev[i] -= stageImpulse * (Time.fixedDeltaTime * 0.35f * u);
            }
        }

        public void SetPinnedTestPos(Vector3? stagePos)
        {
            EnsureInitialized();
            _pinnedTestPos = stagePos;
            if (stagePos.HasValue && stageRoot != null)
            {
                StagePivotNormalizer.SetStageLocalPosition(stageRoot, transform, stagePos.Value);
            }
        }

        private void Update()
        {
            if (!Application.isPlaying || !_initialized || stageRoot == null) return;
            UpdateVrElasticBungeeGrab(Mathf.Clamp(Time.deltaTime, 0.001f, 0.05f));
        }

        /// <summary>
        /// #9 Direct VR Hand Elastic Bungee Grab on ALL hanging sky props (Moon, Sun, Rain Clouds, Umbrellas, Balloons):
        /// Grab & stretch ANY hanging prop freely; feel progressive haptic tension and enjoy joyful spring bounce on release!
        /// </summary>
        private void UpdateVrElasticBungeeGrab(float dt)
        {
            if (_handRig == null) _handRig = FindFirstObjectByType<VRHandGestureRig>();
            if (_handRig == null || !_handRig.IsHandActiveAndVisible)
            {
                if (_elasticVrGrabbed) ReleaseVrElasticGrab();
                return;
            }
            if (_interactable != null && _interactable.IsGrabbed)
            {
                if (_elasticVrGrabbed) ReleaseVrElasticGrab();
                return;
            }

            Vector3 propWorld = transform.position;
            if (!_elasticVrGrabbed)
            {
                if (_handRig.IsGrabOccupied || _handRig.IsPointerOverVrMenu) return;
                float directR = 0.16f;
                bool rightNear = _handRig.IsRightHandGrabbing && _handRig.RightHandWorldPos.sqrMagnitude > 1e-5f &&
                                 (_handRig.RightHandWorldPos - propWorld).sqrMagnitude < directR * directR;
                bool leftNear = _handRig.IsLeftHandGrabbing && _handRig.LeftHandWorldPos.sqrMagnitude > 1e-5f &&
                                (_handRig.LeftHandWorldPos - propWorld).sqrMagnitude < directR * directR;
                float hitDist = 0f;
                bool rayNear = _handRig.JustPinchedThisFrame && _handRig.HasActiveAimRay &&
                               IsRayNearWorldPoint(_handRig.ActiveAimRayWorld, propWorld, 0.13f, out hitDist);

                if (rightNear || leftNear)
                {
                    _elasticVrGrabbed = true;
                    _elasticVrGrabLeft = leftNear && !rightNear;
                    _elasticVrGrabRay = false;
                    Vector3 hW = _elasticVrGrabLeft ? _handRig.LeftHandWorldPos : _handRig.RightHandWorldPos;
                    _elasticGrabOffsetWorld = propWorld - hW;
                    _handRig.IsGrabOccupied = true;
                    _handRig.SendHapticPulseForNode(_elasticVrGrabLeft ? UnityEngine.XR.XRNode.LeftHand : UnityEngine.XR.XRNode.RightHand, 0.22f, 0.03f);
                    NotifyGrabStarted();
                }
                else if (rayNear)
                {
                    _elasticVrGrabbed = true;
                    _elasticVrGrabLeft = !_handRig.IsRightHandActive;
                    _elasticVrGrabRay = true;
                    _elasticRayDistWorld = Mathf.Clamp(hitDist, 0.25f, 3.8f);
                    _elasticGrabOffsetWorld = propWorld - _handRig.ActiveAimRayWorld.GetPoint(_elasticRayDistWorld);
                    _handRig.IsGrabOccupied = true;
                    _handRig.SendHapticPulseForNode(_elasticVrGrabLeft ? UnityEngine.XR.XRNode.LeftHand : UnityEngine.XR.XRNode.RightHand, 0.22f, 0.03f);
                    NotifyGrabStarted();
                }
            }
            else
            {
                bool stillHeld = _elasticVrGrabRay
                    ? _handRig.IsPinchingOrGrabbing
                    : (_elasticVrGrabLeft ? _handRig.IsLeftHandGrabbing : _handRig.IsRightHandGrabbing);
                if (!stillHeld)
                {
                    ReleaseVrElasticGrab();
                    return;
                }

                Vector3 targetW = _elasticVrGrabRay
                    ? _handRig.ActiveAimRayWorld.GetPoint(_elasticRayDistWorld) + _elasticGrabOffsetWorld
                    : (_elasticVrGrabLeft ? _handRig.LeftHandWorldPos : _handRig.RightHandWorldPos) + _elasticGrabOffsetWorld;

                Vector3 targetStage = stageRoot.InverseTransformPoint(targetW);
                // Elastic leash allows stretching up to 2.25x rest length (with soft pull-back resistance feel!)
                Vector3 fromAnchor = targetStage - anchorTopLocal;
                float maxElasticLen = Mathf.Max(ropeLength * 2.25f, ropeLength + 3.2f);
                if (fromAnchor.magnitude > maxElasticLen)
                {
                    targetStage = anchorTopLocal + fromAnchor.normalized * maxElasticLen;
                }
                targetStage.y = Mathf.Clamp(targetStage.y, 1.4f, anchorTopLocal.y - 0.25f);
                Vector3 prevStage = StagePivotNormalizer.StageLocalPosition(stageRoot, transform);
                Vector3 nextStage = Vector3.Lerp(prevStage, targetStage, 1f - Mathf.Exp(-18f * dt));
                _bungeeReleaseVelStage = (nextStage - prevStage) / Mathf.Max(0.004f, dt);
                StagePivotNormalizer.SetStageLocalPosition(stageRoot, transform, nextStage);

                // Progressive elastic tension haptics as string stretches past natural length!
                float stretch = Mathf.Max(0f, (nextStage - anchorTopLocal).magnitude - ropeLength);
                _elasticStretchRatio = Mathf.Clamp01(stretch / Mathf.Max(0.6f, ropeLength));
                _elasticHapticTimer -= dt;
                if (_elasticStretchRatio > 0.08f && _elasticHapticTimer <= 0f)
                {
                    _elasticHapticTimer = 0.09f;
                    _handRig.SendHapticPulseForNode(_elasticVrGrabLeft ? UnityEngine.XR.XRNode.LeftHand : UnityEngine.XR.XRNode.RightHand,
                        Mathf.Lerp(0.08f, 0.36f, _elasticStretchRatio), 0.025f);
                }
            }
        }

        private void ReleaseVrElasticGrab()
        {
            _elasticVrGrabbed = false;
            if (_handRig != null) _handRig.IsGrabOccupied = false;
            NotifyGrabEnded(Vector3.ClampMagnitude(_bungeeReleaseVelStage, 9.5f));
            if (_elasticStretchRatio > 0.10f)
            {
                if (_audioSynth == null) _audioSynth = FindFirstObjectByType<ProceduralAudioSynth>();
                int note = Mathf.Clamp(Mathf.RoundToInt(_elasticStretchRatio * 6f), 0, 7);
                _audioSynth?.PlayPluckNote(note, transform.position, Mathf.Lerp(0.28f, 0.62f, _elasticStretchRatio));
            }
            _elasticStretchRatio = 0f;
        }

        private static bool IsRayNearWorldPoint(Ray ray, Vector3 pt, float maxDist, out float alongOut)
        {
            Vector3 toP = pt - ray.origin;
            float along = Vector3.Dot(toP, ray.direction);
            alongOut = along;
            if (along < 0.08f || along > 4.6f) return false;
            return Vector3.Distance(pt, ray.origin + ray.direction * along) <= maxDist;
        }

        private void FixedUpdate()
        {
            if (!Application.isPlaying) return;
            EnsureInitialized();
            if (!_initialized) return;

            float fdt = Time.fixedDeltaTime;
            if (fdt <= 1e-6f) return;

            bool grabbed = (_interactable != null && _interactable.IsGrabbed) || _elasticVrGrabbed || _pinnedTestPos.HasValue;
            if (grabbed && !_wasGrabbed) NotifyGrabStarted();
            _wasGrabbed = grabbed;

            const int subSteps = 2;
            float subDt = Mathf.Min(0.0125f, fdt / subSteps);
            for (int s = 0; s < subSteps; s++)
            {
                _timeAccum += subDt;
                SimulateStep(subDt, grabbed, includeBreeze: true);
            }

            ApplyEndPoseFromNodes(fdt, grabbed);
        }

        private void LateUpdate()
        {
            if (!_initialized) EnsureInitialized();
            if (Application.isPlaying && syncSpinSpeed && Mathf.Abs(spinDegPerSec) > 0.01f)
            {
                _spinAngle = Mathf.Repeat(_spinAngle + spinDegPerSec * Time.deltaTime, 360f);
                ApplyEndPoseFromNodes(Time.deltaTime, (_interactable != null && _interactable.IsGrabbed) || _elasticVrGrabbed || _pinnedTestPos.HasValue);
            }
            UpdateLineRenderer();
        }

        private void SimulateStep(float dt, bool isGrabbed, bool includeBreeze)
        {
            int n = _curr.Length;
            int last = n - 1;
            float dtSq = dt * dt;

            if (isGrabbed && stageRoot != null)
            {
                Vector3 propPos = _pinnedTestPos.HasValue
                    ? _pinnedTestPos.Value
                    : StagePivotNormalizer.StageLocalPosition(stageRoot, transform);
                Quaternion curStageRot = _smoothedSwingTilt * _restStageLocalRot;
                Vector3 eyeletStage = propPos + (curStageRot * eyeletLocalOffset);
                _curr[last] = eyeletStage;
                _prev[last] = eyeletStage;
            }

            // Integrate intermediate rope particles under gravity (+ mild air drift)
            for (int i = 1; i < last; i++)
            {
                Vector3 vel = (_curr[i] - _prev[i]) * ropeDamping;
                _prev[i] = _curr[i];

                Vector3 accel = new Vector3(0f, -gravity, 0f);
                if (includeBreeze && breezeStrength > 1e-4f)
                {
                    float u = (float)i / last;
                    float ph = _timeAccum * breezeFrequency + breezePhase + u * 2.2f;
                    accel.x += Mathf.Sin(ph) * breezeStrength * 0.45f;
                    accel.z += Mathf.Cos(ph * 0.81f) * breezeStrength * 0.45f;
                    Vector3 stageBreeze = AmbientStageLifeController.CurrentBreezeStageAccel;
                    accel.x += stageBreeze.x * 0.45f;
                    accel.z += stageBreeze.z * 0.45f;
                }
                _curr[i] += vel + accel * dtSq;
            }

            // Integrate end hanging prop particle when free-swinging
            if (!isGrabbed)
            {
                Vector3 vel = (_curr[last] - _prev[last]) * propDamping;
                _prev[last] = _curr[last];

                Vector3 accel = new Vector3(0f, -gravity, 0f);
                if (includeBreeze && breezeStrength > 1e-4f)
                {
                    float ph = _timeAccum * breezeFrequency + breezePhase;
                    accel.x += Mathf.Sin(ph) * breezeStrength * 0.65f;
                    accel.z += Mathf.Cos(ph * 0.77f) * breezeStrength * 0.55f;
                    Vector3 stageBreeze = AmbientStageLifeController.CurrentBreezeStageAccel;
                    accel.x += stageBreeze.x * 0.45f;
                    accel.z += stageBreeze.z * 0.45f;
                }
                _curr[last] += vel + accel * dtSq;
            }

            _curr[0] = anchorTopLocal;
            _prev[0] = anchorTopLocal;

            // Unilateral distance constraints (slack rope resists only tension, never compression!)
            float wMid = 1.0f;
            float wProp = isGrabbed ? 0f : (1.0f / Mathf.Max(0.4f, propMass * 3.5f));
            const int iters = 18;
            for (int iter = 0; iter < iters; iter++)
            {
                _curr[0] = anchorTopLocal;

                for (int i = 0; i < last; i++)
                {
                    Vector3 delta = _curr[i + 1] - _curr[i];
                    float dist = delta.magnitude;
                    if (dist <= _segLen || dist < 1e-6f) continue;

                    float diff = (dist - _segLen) / dist;
                    float wA = (i == 0) ? 0f : wMid;
                    float wB = (i + 1 == last) ? wProp : wMid;
                    float wSum = wA + wB;
                    if (wSum < 1e-6f) continue;

                    Vector3 corr = delta * diff;
                    if (wA > 0f) _curr[i] += corr * (wA / wSum);
                    if (wB > 0f) _curr[i + 1] -= corr * (wB / wSum);
                }

                // #9 Elastic Bungee Hooke Spring Restoring Force (replaces rigid hard leash -> joyful rubbery boing-boing bounce!)
                if (!isGrabbed)
                {
                    Vector3 span = _curr[last] - anchorTopLocal;
                    float spanLen = span.magnitude;
                    if (spanLen > ropeLength && spanLen > 1e-5f)
                    {
                        float excess = spanLen - ropeLength;
                        // Smooth elastic spring pulls stretched prop briskly back with underdamped overshoot bounce!
                        float springPull = Mathf.Min(excess, excess * 0.24f);
                        _curr[last] -= (span / spanLen) * springPull;
                    }
                }
            }
            // Gently relax intermediate cord nodes along the taut stretched cord when stretched past rest length
            {
                Vector3 span = _curr[last] - anchorTopLocal;
                float spanLen = span.magnitude;
                if (spanLen > ropeLength * 1.03f)
                {
                    float tautBlend = Mathf.Clamp01((spanLen - ropeLength) / Mathf.Max(0.4f, ropeLength * 0.6f));
                    for (int i = 1; i < last; i++)
                    {
                        float u = (float)i / last;
                        Vector3 linePt = Vector3.Lerp(anchorTopLocal, _curr[last], u);
                        _curr[i] = Vector3.Lerp(_curr[i], linePt, tautBlend * 0.72f);
                    }
                }
            }
        }

        private void ApplyEndPoseFromNodes(float dt, bool isGrabbed)
        {
            if (stageRoot == null || _curr == null) return;
            int last = _curr.Length - 1;
            Vector3 topSeg = _curr[Mathf.Max(0, last - 1)] - _curr[last];
            Vector3 ropeUp = topSeg.sqrMagnitude > 1e-5f ? topSeg.normalized : Vector3.up;
            if (ropeUp.y < 0.2f)
            {
                // When dragged above rope attachment height, gently settle orientation upright rather than inverting
                ropeUp = Vector3.Lerp(ropeUp, Vector3.up, 0.75f).normalized;
            }

            Vector3 clampedUp = Vector3.RotateTowards(Vector3.up, ropeUp, maxTiltDegrees * Mathf.Deg2Rad, 0f);
            Quaternion targetTilt = Quaternion.FromToRotation(Vector3.up, clampedUp);
            _smoothedSwingTilt = Quaternion.Slerp(_smoothedSwingTilt, targetTilt, Mathf.Clamp01(Mathf.Max(dt, 0.016f) * 8.5f));

            Quaternion spin = syncSpinSpeed ? Quaternion.AngleAxis(_spinAngle, Vector3.up) : Quaternion.identity;
            Quaternion localFinalRot = _smoothedSwingTilt * _restStageLocalRot * spin;
            transform.rotation = stageRoot.rotation * localFinalRot;

            if (!isGrabbed)
            {
                Vector3 propPos = _curr[last] - (localFinalRot * eyeletLocalOffset);
                StagePivotNormalizer.SetStageLocalPosition(stageRoot, transform, propPos);
            }
        }

        private void UpdateLineRenderer()
        {
            if (_line == null || _curr == null || stageRoot == null) return;
            if (ropeMaterial != null && _line.sharedMaterial != ropeMaterial)
            {
                _line.sharedMaterial = ropeMaterial;
            }

            float scale = Mathf.Max(0.01f, stageRoot.lossyScale.y);
            float curSpan = Vector3.Distance(_curr[0], _curr[_curr.Length - 1]);
            float stretchThin = curSpan > ropeLength ? Mathf.Lerp(1.0f, 0.58f, Mathf.Clamp01((curSpan - ropeLength) / Mathf.Max(0.5f, ropeLength))) : 1.0f;
            float w = Mathf.Clamp(ropeThicknessStage * scale * stretchThin, 0.0011f, 0.013f);
            _line.startWidth = w;
            _line.endWidth = w * 0.90f;
            _line.positionCount = _curr.Length;

            for (int i = 0; i < _curr.Length; i++)
            {
                _line.SetPosition(i, stageRoot.TransformPoint(_curr[i]));
            }
        }
    }
}
