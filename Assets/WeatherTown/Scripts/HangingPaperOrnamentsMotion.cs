using UnityEngine;

namespace WeatherTown
{
    public class HangingPaperOrnamentsMotion : MonoBehaviour
    {
        private struct PivotEntry
        {
            public Transform pivot;
            public Transform ornament;
            public Transform stringTransform;
            public Vector3 basePivotLocalPos;
            public Vector3 baseOrnamentLocalPos;
            public Quaternion baseOrnamentRot;
            public Vector3 baseOrnamentScale;
            public Vector3 baseStringLocalPos;
            public Vector3 baseStringLocalScale;
            public Quaternion baseStringLocalRot;
            public float phase;
            public float swaySpeed;
            public float swayAmpDeg;
            public float yawSpeed;
            public float yawAmpDeg;
            public bool isStar;
            public bool overrideActive;
            public Vector3 overrideStageLocalPos;
            public Quaternion overrideLocalRot;
            public float overrideScaleMul;
            public bool hideStringWhenOverridden;
            public float starBoostScale;
            public float swayImpulseDeg;
            public float swayImpulseVel;
            public float yawImpulseDeg;
            public float popScaleExtra;
            // #9 Elastic bungee drag & boing-spring state for every hanging star, crane & paper plane!
            public Vector3 elasticOffsetLocal;
            public Vector3 elasticVelLocal;
            public bool elasticGrabbed;
            public bool elasticGrabLeft;
            public bool elasticGrabRay;
            public float elasticRayDistWorld;
            public Vector3 elasticGrabOffsetWorld;
        }

        private PivotEntry[] _entries;
        private float _starGlobalScale = 1f;
        private VRHandGestureRig _handRig;
        private ProceduralAudioSynth _audioSynth;
        private int _activeElasticGrabIdx = -1;
        private float _elasticHapticCooldown;

        private void Awake()
        {
            CachePivots();
        }

        private void OnEnable()
        {
            if (_entries == null) CachePivots();
        }

        private void CachePivots()
        {
            int childCount = transform.childCount;
            _entries = new PivotEntry[childCount];
            for (int i = 0; i < childCount; i++)
            {
                Transform pv = transform.GetChild(i);
                Transform orn = null;
                Transform str = null;
                bool isStar = pv.name.Contains("Star");
                for (int c = 0; c < pv.childCount; c++)
                {
                    Transform ch = pv.GetChild(c);
                    if (ch == null) continue;
                    if (ch.name.Contains("String"))
                    {
                        str = ch;
                    }
                    else if (orn == null)
                    {
                        orn = ch;
                    }
                }
                float seed = (i + 1) * 1.6180339f;
                _entries[i] = new PivotEntry
                {
                    pivot = pv,
                    ornament = orn,
                    stringTransform = str,
                    basePivotLocalPos = pv != null ? pv.localPosition : Vector3.zero,
                    baseOrnamentLocalPos = orn != null ? orn.localPosition : Vector3.zero,
                    baseOrnamentRot = orn != null ? orn.localRotation : Quaternion.identity,
                    baseOrnamentScale = orn != null ? orn.localScale : Vector3.one,
                    baseStringLocalPos = str != null ? str.localPosition : Vector3.zero,
                    baseStringLocalScale = str != null ? str.localScale : Vector3.one,
                    baseStringLocalRot = str != null ? str.localRotation : Quaternion.identity,
                    phase = seed * 3.7f,
                    swaySpeed = 0.52f + (i % 5) * 0.09f,
                    swayAmpDeg = isStar ? 1.15f : 1.55f,
                    yawSpeed = 0.34f + (i % 4) * 0.08f,
                    yawAmpDeg = isStar ? 9.0f : 6.0f,
                    isStar = isStar,
                    overrideActive = false,
                    overrideStageLocalPos = Vector3.zero,
                    overrideLocalRot = Quaternion.identity,
                    overrideScaleMul = 1f,
                    hideStringWhenOverridden = false,
                    starBoostScale = 1f
                };
            }
        }

        private void EnsureCached()
        {
            if (_entries == null) CachePivots();
        }

        public Transform FindOrnamentTransform(string ornamentName)
        {
            if (string.IsNullOrEmpty(ornamentName)) return null;
            EnsureCached();
            for (int i = 0; i < _entries.Length; i++)
            {
                if (_entries[i].ornament != null && _entries[i].ornament.name == ornamentName)
                {
                    return _entries[i].ornament;
                }
            }
            return null;
        }

        public Transform FindPivotTransform(string ornamentName)
        {
            if (string.IsNullOrEmpty(ornamentName)) return null;
            EnsureCached();
            for (int i = 0; i < _entries.Length; i++)
            {
                if (_entries[i].ornament != null && _entries[i].ornament.name == ornamentName)
                {
                    return _entries[i].pivot;
                }
            }
            return null;
        }

        public Vector3 GetRestStageLocalPosition(string ornamentName)
        {
            if (string.IsNullOrEmpty(ornamentName)) return Vector3.zero;
            EnsureCached();
            for (int i = 0; i < _entries.Length; i++)
            {
                if (_entries[i].ornament != null && _entries[i].ornament.name == ornamentName)
                {
                    return _entries[i].basePivotLocalPos + _entries[i].baseOrnamentLocalPos;
                }
            }
            return Vector3.zero;
        }

        public void SetOrnamentOverride(string ornamentName, bool active, Vector3 stageLocalPos, Quaternion localRot, float scaleMul = 1f, bool hideString = false)
        {
            if (string.IsNullOrEmpty(ornamentName)) return;
            EnsureCached();
            for (int i = 0; i < _entries.Length; i++)
            {
                ref PivotEntry e = ref _entries[i];
                if (e.ornament == null || e.ornament.name != ornamentName) continue;

                e.overrideActive = active;
                if (active)
                {
                    e.overrideStageLocalPos = stageLocalPos;
                    e.overrideLocalRot = localRot;
                    e.overrideScaleMul = Mathf.Max(0.1f, scaleMul);
                    e.hideStringWhenOverridden = hideString;
                    ApplyOverrideTransform(ref e);
                }
                else
                {
                    RestoreEntryTransform(ref e);
                }
                return;
            }
        }

        public void SetStarGlobalScale(float mul)
        {
            EnsureCached();
            _starGlobalScale = Mathf.Clamp(mul, 0.35f, 2.0f);
            for (int i = 0; i < _entries.Length; i++)
            {
                ref PivotEntry e = ref _entries[i];
                if (e.isStar && e.ornament != null && !e.overrideActive)
                {
                    e.ornament.localScale = e.baseOrnamentScale * (_starGlobalScale * e.starBoostScale);
                }
            }
        }

        public void SetStarHighlight(string ornamentName, float boostScale)
        {
            if (string.IsNullOrEmpty(ornamentName)) return;
            EnsureCached();
            float clamped = Mathf.Clamp(boostScale, 0.35f, 2.5f);
            for (int i = 0; i < _entries.Length; i++)
            {
                ref PivotEntry e = ref _entries[i];
                if (e.ornament == null || e.ornament.name != ornamentName) continue;
                e.starBoostScale = clamped;
                if (!e.overrideActive)
                {
                    e.ornament.localScale = e.baseOrnamentScale * (_starGlobalScale * e.starBoostScale);
                }
                return;
            }
        }

        public void AddOrnamentImpulse(string ornamentName, float swayDegImpulse, float yawDegImpulse, float popScaleExtra = 0.28f)
        {
            if (string.IsNullOrEmpty(ornamentName)) return;
            EnsureCached();
            for (int i = 0; i < _entries.Length; i++)
            {
                ref PivotEntry e = ref _entries[i];
                if (e.ornament == null || e.ornament.name != ornamentName) continue;
                e.swayImpulseVel = Mathf.Clamp(e.swayImpulseVel + swayDegImpulse, -48f, 48f);
                e.yawImpulseDeg = Mathf.Clamp(e.yawImpulseDeg + yawDegImpulse, -75f, 75f);
                e.popScaleExtra = Mathf.Clamp(Mathf.Max(e.popScaleExtra, popScaleExtra), 0f, 0.55f);
                return;
            }
        }

        public string[] GetAllOrnamentNames()
        {
            EnsureCached();
            var names = new string[_entries.Length];
            for (int i = 0; i < _entries.Length; i++)
            {
                names[i] = _entries[i].ornament != null ? _entries[i].ornament.name : string.Empty;
            }
            return names;
        }

        public void ClearAllOverrides()
        {
            EnsureCached();
            _starGlobalScale = 1f;
            for (int i = 0; i < _entries.Length; i++)
            {
                ref PivotEntry e = ref _entries[i];
                e.overrideActive = false;
                e.overrideScaleMul = 1f;
                e.hideStringWhenOverridden = false;
                e.starBoostScale = 1f;
                RestoreEntryTransform(ref e);
            }
        }

        private static void ApplyOverrideTransform(ref PivotEntry e)
        {
            if (e.pivot != null)
            {
                e.pivot.localPosition = Vector3.zero;
                e.pivot.localRotation = Quaternion.identity;
            }
            if (e.ornament != null)
            {
                e.ornament.localPosition = e.overrideStageLocalPos;
                e.ornament.localRotation = e.overrideLocalRot;
                e.ornament.localScale = e.baseOrnamentScale * e.overrideScaleMul;
            }
            if (e.stringTransform != null)
            {
                bool shouldShow = !e.hideStringWhenOverridden;
                if (e.stringTransform.gameObject.activeSelf != shouldShow)
                {
                    e.stringTransform.gameObject.SetActive(shouldShow);
                }
            }
        }

        private static void RestoreEntryTransform(ref PivotEntry e)
        {
            if (e.pivot != null)
            {
                e.pivot.localPosition = e.basePivotLocalPos;
                e.pivot.localRotation = Quaternion.identity;
            }
            if (e.ornament != null)
            {
                e.ornament.localPosition = e.baseOrnamentLocalPos;
                e.ornament.localRotation = e.baseOrnamentRot;
                e.ornament.localScale = e.baseOrnamentScale;
            }
            if (e.stringTransform != null)
            {
                if (!e.stringTransform.gameObject.activeSelf) e.stringTransform.gameObject.SetActive(true);
                e.stringTransform.localPosition = e.baseStringLocalPos;
                e.stringTransform.localRotation = e.baseStringLocalRot;
                e.stringTransform.localScale = e.baseStringLocalScale;
            }
            e.elasticOffsetLocal = Vector3.zero;
            e.elasticVelLocal = Vector3.zero;
            e.elasticGrabbed = false;
        }

        private void Update()
        {
            if (_entries == null || _entries.Length == 0) return;
            float t = Time.time;
            float dt = Mathf.Clamp(Time.deltaTime, 0.0005f, 0.05f);
            UpdateElasticOrnamentGrab(dt);

            for (int i = 0; i < _entries.Length; i++)
            {
                ref PivotEntry e = ref _entries[i];
                if (e.pivot == null) continue;

                if (e.overrideActive)
                {
                    ApplyOverrideTransform(ref e);
                    continue;
                }

                // #9 Elastic bungee Hooke spring simulation on released ornaments (playful rubbery boing rebound!)
                if (!e.elasticGrabbed && (e.elasticOffsetLocal.sqrMagnitude > 1e-5f || e.elasticVelLocal.sqrMagnitude > 1e-5f))
                {
                    Vector3 acc = -34f * e.elasticOffsetLocal - 3.1f * e.elasticVelLocal;
                    e.elasticVelLocal += acc * dt;
                    e.elasticOffsetLocal += e.elasticVelLocal * dt;
                    if (e.elasticOffsetLocal.sqrMagnitude < 1e-5f && e.elasticVelLocal.sqrMagnitude < 1e-4f)
                    {
                        e.elasticOffsetLocal = Vector3.zero;
                        e.elasticVelLocal = Vector3.zero;
                    }
                }

                if (Mathf.Abs(e.swayImpulseDeg) > 0.001f || Mathf.Abs(e.swayImpulseVel) > 0.001f)
                {
                    e.swayImpulseVel += (-26f * e.swayImpulseDeg - 3.6f * e.swayImpulseVel) * dt;
                    e.swayImpulseDeg += e.swayImpulseVel * dt;
                }
                if (Mathf.Abs(e.yawImpulseDeg) > 0.001f)
                {
                    e.yawImpulseDeg = Mathf.Lerp(e.yawImpulseDeg, 0f, Mathf.Clamp01(dt * 3.8f));
                }
                if (e.popScaleExtra > 0.001f)
                {
                    e.popScaleExtra = Mathf.Lerp(e.popScaleExtra, 0f, Mathf.Clamp01(dt * 5.2f));
                }

                bool hasElastic = e.elasticGrabbed || e.elasticOffsetLocal.sqrMagnitude > 1e-5f;
                if (hasElastic)
                {
                    // Stretch the suspension string cleanly from top pivot (0,0,0) straight to the dragged ornament!
                    e.pivot.localRotation = Quaternion.identity;
                    Vector3 curOrnLocal = e.baseOrnamentLocalPos + e.elasticOffsetLocal;
                    if (e.ornament != null) e.ornament.localPosition = curOrnLocal;
                    if (e.stringTransform != null)
                    {
                        float restLen = Mathf.Max(0.25f, e.baseOrnamentLocalPos.magnitude);
                        float curLen = Mathf.Max(0.15f, curOrnLocal.magnitude);
                        float stretchRatio = curLen / restLen;
                        float thin = Mathf.Clamp(1f / Mathf.Sqrt(Mathf.Max(0.5f, stretchRatio)), 0.55f, 1.2f);
                        e.stringTransform.localPosition = curOrnLocal * 0.5f;
                        e.stringTransform.localRotation = Quaternion.FromToRotation(Vector3.down, curOrnLocal.normalized);
                        e.stringTransform.localScale = new Vector3(
                            e.baseStringLocalScale.x * thin,
                            e.baseStringLocalScale.y * stretchRatio,
                            e.baseStringLocalScale.z * thin);
                    }
                }
                else
                {
                    float sx = Mathf.Sin(t * e.swaySpeed + e.phase) * e.swayAmpDeg + e.swayImpulseDeg * 0.55f;
                    float sz = Mathf.Cos(t * (e.swaySpeed * 0.83f) + e.phase * 1.3f) * (e.swayAmpDeg * 0.85f) + e.swayImpulseDeg;
                    e.pivot.localRotation = Quaternion.Euler(sx, 0f, sz);
                    if (e.ornament != null) e.ornament.localPosition = e.baseOrnamentLocalPos;
                    if (e.stringTransform != null)
                    {
                        e.stringTransform.localPosition = e.baseStringLocalPos;
                        e.stringTransform.localRotation = e.baseStringLocalRot;
                        e.stringTransform.localScale = e.baseStringLocalScale;
                    }
                }

                if (e.ornament != null)
                {
                    float yaw = Mathf.Sin(t * e.yawSpeed + e.phase * 0.7f) * e.yawAmpDeg + e.yawImpulseDeg;
                    e.ornament.localRotation = e.baseOrnamentRot * Quaternion.Euler(0f, yaw, 0f);
                    if (e.isStar)
                    {
                        float pulse = 1.0f + 0.05f * Mathf.Sin(t * 2.1f + e.phase * 1.9f);
                        e.ornament.localScale = e.baseOrnamentScale * (pulse * _starGlobalScale * e.starBoostScale + e.popScaleExtra);
                    }
                    else if (e.popScaleExtra > 0.001f)
                    {
                        e.ornament.localScale = e.baseOrnamentScale * (1.0f + e.popScaleExtra);
                    }
                    else
                    {
                        e.ornament.localScale = e.baseOrnamentScale;
                    }
                }
            }
        }

        private void UpdateElasticOrnamentGrab(float dt)
        {
            if (_elasticHapticCooldown > 0f) _elasticHapticCooldown -= dt;
            if (_handRig == null) _handRig = FindFirstObjectByType<VRHandGestureRig>();
            if (_handRig == null || !_handRig.IsHandActiveAndVisible)
            {
                ReleaseActiveElasticOrnament();
                return;
            }

            if (_activeElasticGrabIdx >= 0 && _activeElasticGrabIdx < _entries.Length)
            {
                ref PivotEntry e = ref _entries[_activeElasticGrabIdx];
                bool stillHeld = e.elasticGrabRay
                    ? _handRig.IsPinchingOrGrabbing
                    : (e.elasticGrabLeft ? _handRig.IsLeftHandGrabbing : _handRig.IsRightHandGrabbing);
                if (!stillHeld || e.overrideActive || e.pivot == null)
                {
                    ReleaseActiveElasticOrnament();
                    return;
                }

                Vector3 targetW = e.elasticGrabRay
                    ? _handRig.ActiveAimRayWorld.GetPoint(e.elasticRayDistWorld) + e.elasticGrabOffsetWorld
                    : (e.elasticGrabLeft ? _handRig.LeftHandWorldPos : _handRig.RightHandWorldPos) + e.elasticGrabOffsetWorld;
                Vector3 targetLocal = e.pivot.InverseTransformPoint(targetW);
                Vector3 desiredOff = Vector3.ClampMagnitude(targetLocal - e.baseOrnamentLocalPos, 4.2f);
                Vector3 prevOff = e.elasticOffsetLocal;
                e.elasticOffsetLocal = Vector3.Lerp(prevOff, desiredOff, 1f - Mathf.Exp(-20f * dt));
                e.elasticVelLocal = (e.elasticOffsetLocal - prevOff) / Mathf.Max(0.004f, dt);

                if (e.elasticOffsetLocal.magnitude > 0.45f && _elasticHapticCooldown <= 0f)
                {
                    _elasticHapticCooldown = 0.10f;
                    float amp = Mathf.Lerp(0.08f, 0.30f, Mathf.Clamp01(e.elasticOffsetLocal.magnitude / 3.5f));
                    _handRig.SendHapticPulseForNode(e.elasticGrabLeft ? UnityEngine.XR.XRNode.LeftHand : UnityEngine.XR.XRNode.RightHand, amp, 0.022f);
                }
                return;
            }

            if (_handRig.IsGrabOccupied || _handRig.IsPointerOverVrMenu) return;
            bool leftGrab = _handRig.IsLeftHandGrabbing;
            bool rightGrab = _handRig.IsRightHandGrabbing;
            bool rayClick = _handRig.JustPinchedThisFrame && _handRig.HasActiveAimRay;
            if (!leftGrab && !rightGrab && !rayClick) return;

            int bestIdx = -1;
            float bestDist = 0.15f;
            bool chosenLeft = false, chosenRay = false;
            float chosenRayDist = 1.5f;

            for (int i = 0; i < _entries.Length; i++)
            {
                var e = _entries[i];
                if (e.overrideActive || e.ornament == null || !e.ornament.gameObject.activeInHierarchy) continue;
                Vector3 ornW = e.ornament.position;

                if (rightGrab && _handRig.RightHandWorldPos.sqrMagnitude > 1e-5f)
                {
                    float d = Vector3.Distance(_handRig.RightHandWorldPos, ornW);
                    if (d < bestDist) { bestDist = d; bestIdx = i; chosenLeft = false; chosenRay = false; }
                }
                if (leftGrab && _handRig.LeftHandWorldPos.sqrMagnitude > 1e-5f)
                {
                    float d = Vector3.Distance(_handRig.LeftHandWorldPos, ornW);
                    if (d < bestDist) { bestDist = d; bestIdx = i; chosenLeft = true; chosenRay = false; }
                }
                if (rayClick && bestIdx < 0)
                {
                    Ray ray = _handRig.ActiveAimRayWorld;
                    Vector3 toP = ornW - ray.origin;
                    float along = Vector3.Dot(toP, ray.direction);
                    if (along > 0.1f && along < 4.5f)
                    {
                        float perp = Vector3.Distance(ornW, ray.origin + ray.direction * along);
                        if (perp < 0.11f)
                        {
                            bestIdx = i; chosenLeft = !_handRig.IsRightHandActive; chosenRay = true; chosenRayDist = along;
                        }
                    }
                }
            }

            if (bestIdx >= 0)
            {
                ref PivotEntry e = ref _entries[bestIdx];
                _activeElasticGrabIdx = bestIdx;
                e.elasticGrabbed = true;
                e.elasticGrabLeft = chosenLeft;
                e.elasticGrabRay = chosenRay;
                e.elasticRayDistWorld = chosenRayDist;
                Vector3 ornW = e.ornament.position;
                Vector3 anchorW = chosenRay ? _handRig.ActiveAimRayWorld.GetPoint(chosenRayDist) : (chosenLeft ? _handRig.LeftHandWorldPos : _handRig.RightHandWorldPos);
                e.elasticGrabOffsetWorld = ornW - anchorW;
                _handRig.IsGrabOccupied = true;
                _handRig.SendHapticPulseForNode(chosenLeft ? UnityEngine.XR.XRNode.LeftHand : UnityEngine.XR.XRNode.RightHand, 0.22f, 0.03f);
            }
        }

        private void ReleaseActiveElasticOrnament()
        {
            if (_activeElasticGrabIdx < 0 || _activeElasticGrabIdx >= _entries.Length) return;
            ref PivotEntry e = ref _entries[_activeElasticGrabIdx];
            e.elasticGrabbed = false;
            float stretch = e.elasticOffsetLocal.magnitude;
            e.swayImpulseVel = Mathf.Clamp(e.swayImpulseVel + (e.elasticOffsetLocal.x >= 0f ? -26f : 26f) * Mathf.Clamp01(stretch / 2.2f), -44f, 44f);
            e.popScaleExtra = Mathf.Clamp01(stretch * 0.12f);
            if (stretch > 0.25f && e.ornament != null)
            {
                if (_audioSynth == null) _audioSynth = FindFirstObjectByType<ProceduralAudioSynth>();
                _audioSynth?.PlayPluckNote((_activeElasticGrabIdx + 2) % 8, e.ornament.position, Mathf.Lerp(0.28f, 0.58f, Mathf.Clamp01(stretch / 3f)));
            }
            _activeElasticGrabIdx = -1;
            if (_handRig != null) _handRig.IsGrabOccupied = false;
        }
    }
}
