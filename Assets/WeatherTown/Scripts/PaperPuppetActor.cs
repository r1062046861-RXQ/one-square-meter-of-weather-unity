using System;
using System.Collections.Generic;
using UnityEngine;

namespace WeatherTown
{
    public enum PuppetMotionState
    {
        IdleCraft = 0,
        WalkFlat = 1,
        WalkStair = 2,
        KnockWindow = 3,
        LookUp = 4,
        StandWatch = 5,
        Frozen = 6,
        WaveGreet = 7,
        CheerJump = 8,
        BowThanks = 9,
        SadHuddle = 10,
        PointSky = 11,
        ClapHappy = 12,
        OfferGift = 13,
        ShyFidget = 14
    }

    [Serializable]
    public class PuppetPoseCardSlot
    {
        public string poseKey;
        public GameObject cardObject;
        public Vector3 handLocalPos;
        public float umbrellaTiltZDeg;
    }

    public class PaperPuppetActor : MonoBehaviour
    {
        [Header("References")]
        public Transform stageRoot;
        public Transform visualRoot;
        public Transform umbrellaSocket;
        public string characterId = "xiaoman";

        [Header("Replacement Animation Pose Deck")]
        public List<PuppetPoseCardSlot> poseCards = new List<PuppetPoseCardSlot>();
        public float stopMotionFps = 12f;
        public string activePoseKey = "";
        public string forcedPoseKey = "";

        [Header("Motion Settings")]
        public PuppetMotionState motionState = PuppetMotionState.StandWatch;
        public bool facingRight = true;
        [Range(0f, 1.5f)]
        public float speedMultiplier = 1f;
        public float baseStageAngle = 14f;

        [Header("Terrain Grounding")]
        public bool snapToGround = true;

        [Header("Custom 3D Tripo Puppet")]
        public bool useCustom3DModel;
        public Animator tripoAnimator;
        public Transform tripoModelRoot;
        public Transform tripoHips;
        public Transform tripoSpine;
        public Transform tripoHead;
        public Transform tripoArmL;
        public Transform tripoForearmL;
        public Transform tripoHandL;
        public Transform tripoArmR;
        public Transform tripoForearmR;
        public Transform tripoLegL;
        public Transform tripoLegR;
        public Transform tripoKneeL;
        public Transform tripoKneeR;
        public Transform tripoFootL;
        public Transform tripoFootR;
        public Vector3 customUmbrellaHandLocalPos = new Vector3(0.36f, 0.96f, -0.14f);
        public Vector3 tripoHandUmbrellaOffset = new Vector3(0.015f, -0.05f, -0.015f);
        public float customUmbrellaTiltZDeg = -5f;

        private bool _tripoRestCaptured;
        private Vector3 _tripoHipsRestPos;
        private Quaternion _tripoHipsRestRot;
        private Quaternion _tripoSpineRestRot;
        private Quaternion _tripoHeadRestRot;
        private Quaternion _tripoArmLRestRot;
        private Quaternion _tripoForearmLRestRot;
        private Quaternion _tripoArmRRestRot;
        private Quaternion _tripoForearmRRestRot;
        private Quaternion _tripoLegLRestRot;
        private Quaternion _tripoLegRRestRot;
        private Quaternion _tripoKneeLRestRot;
        private Quaternion _tripoKneeRRestRot;
        private Quaternion _tripoFootLRestRot;
        private Quaternion _tripoFootRRestRot;

        private float _stridePhase;
        private float _walkBlend01;
        private float _currentStageYawDeg;
        private float _targetStageYawDeg;
        private int _lastFootstepHalfCycle = -1;
        private float _lastFootstepSoundTime = -10f;
        private ProceduralAudioSynth _cachedAudioSynth;
        private PuppetMotionState _lastAnimClipState = (PuppetMotionState)(-1);
        private bool _isDrivingTripoAnimatorClip;
        private static readonly int WalkFlatStateHash = Animator.StringToHash(nameof(PuppetMotionState.WalkFlat));
        private static readonly int WalkStairStateHash = Animator.StringToHash(nameof(PuppetMotionState.WalkStair));
        private Vector3 _prevMeasuredStagePos;
        private bool _hasMeasuredStagePos;
        private float _measuredHorizSpeed;
        private float _stuckTimer;
        private float _bypassObstacleTimer;
        private static readonly Collider[] ObstacleScratch = new Collider[12];

        private readonly List<Vector3> _route = new List<Vector3>();
        private int _routeIndex;
        private float _routeSpeed = 0.85f;
        private Action _onRouteComplete;
        private bool _routeActive;

        private Vector3 _baseLocalPos;
        private Vector3 _routePos;
        private float _animTime;
        private float _stepAccum;
        private float _quantizedAnimTime;
        private float _knockTimer;
        private float _flipVisualYaw;
        private float _targetVisualYaw;
        private float _flipVelocity;
        private bool _hasGroundedY;
        private float _smoothedGroundY;

        private static readonly string[] WalkableGroundPrefixes =
        {
            "RevealGround_",
            "RevealTerrace_",
            "RevealRoute_",
            "05_Town_Ground_And_Terraces",
            "07_Town_Upper_Routes",
            "LowerStreet_ContinuousWetSlate",
            "ClockPlaza_ContinuousWetSlate",
            "WestHigh_ContinuousWetSlate",
            "EastMid_ContinuousWetSlate"
        };

        public static bool IsWalkableGroundCollider(Collider col)
        {
            if (col == null || !col.enabled || col.isTrigger) return false;
            string n = col.name;
            for (int i = 0; i < WalkableGroundPrefixes.Length; i++)
            {
                if (n.StartsWith(WalkableGroundPrefixes[i], StringComparison.Ordinal)) return true;
            }
            return false;
        }

        public static bool TrySampleWalkableGroundY(Transform stageRoot, Vector3 stageLocalPos, out float hitLocalY)
        {
            hitLocalY = stageLocalPos.y;
            if (stageRoot == null) return false;

            Vector3 up = stageRoot.up;
            float scaleY = Mathf.Max(0.001f, stageRoot.TransformVector(Vector3.up).magnitude);
            Vector3 origin = stageRoot.TransformPoint(stageLocalPos + Vector3.up * 0.245f);
            int count = Physics.RaycastNonAlloc(origin, -up, GroundHits, 1.195f * scaleY,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var hits = GroundHits;
            if (count == GroundHits.Length)
            {
                hits = Physics.RaycastAll(origin, -up, 1.195f * scaleY,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            bool found = false;
            float best = float.NegativeInfinity;
            for (int i = 0; i < count; ++i)
            {
                var hit = hits[i];
                if (Vector3.Dot(hit.normal, up) <= 0.45f || !IsWalkableGroundCollider(hit.collider)) continue;
                if (!hit.transform.IsChildOf(stageRoot)) continue;
                if (hit.collider.TryGetComponent<MeshRenderer>(out var surface) && !surface.enabled) continue;
                float y = stageRoot.InverseTransformPoint(hit.point).y;
                if (y <= best) continue;
                best = y;
                found = true;
            }
            if (found) hitLocalY = best;
            return found;
        }

        private static readonly RaycastHit[] GroundHits = new RaycastHit[24];

        private Transform _attachedUmbrellaPivot;
        private Vector3 _umbrellaAttachLocalOffset = new Vector3(0.44f, 1.02f, 0.10f);
        private Quaternion _umbrellaBaseLocalRot = Quaternion.identity;
        private float _umbrellaDroop01;

        public Vector3 StageLocalPos
        {
            get => StagePivotNormalizer.StageLocalPosition(stageRoot, transform);
            set
            {
                _baseLocalPos = value;
                _routePos = value;
                StagePivotNormalizer.SetStageLocalPosition(stageRoot, transform, value);
            }
        }

        public bool IsMovingOnRoute => _routeActive && _routeIndex < _route.Count;

        private void Awake()
        {
            if (visualRoot == null && transform.childCount > 0)
            {
                visualRoot = transform.GetChild(0);
            }
            if (umbrellaSocket == null)
            {
                Transform socketParent = visualRoot != null ? visualRoot : transform;
                var sock = new GameObject("UmbrellaSocket");
                sock.transform.SetParent(socketParent, false);
                sock.transform.localPosition = _umbrellaAttachLocalOffset;
                umbrellaSocket = sock.transform;
            }
            _baseLocalPos = StagePivotNormalizer.StageLocalPosition(stageRoot, transform);
            _routePos = _baseLocalPos;
            _targetVisualYaw = facingRight ? -baseStageAngle : baseStageAngle;
            _flipVisualYaw = _targetVisualYaw;
            // Capture clean bind-pose rest rotations BEFORE Animator evaluates any clip frame!
            if (useCustom3DModel && tripoModelRoot != null && !_tripoRestCaptured)
            {
                if (tripoHips != null) { _tripoHipsRestPos = tripoHips.localPosition; _tripoHipsRestRot = tripoHips.localRotation; }
                if (tripoSpine != null) _tripoSpineRestRot = tripoSpine.localRotation;
                if (tripoHead != null) _tripoHeadRestRot = tripoHead.localRotation;
                if (tripoArmL != null) _tripoArmLRestRot = tripoArmL.localRotation;
                if (tripoForearmL != null) _tripoForearmLRestRot = tripoForearmL.localRotation;
                if (tripoArmR != null) _tripoArmRRestRot = tripoArmR.localRotation;
                if (tripoForearmR != null) _tripoForearmRRestRot = tripoForearmR.localRotation;
                if (tripoLegL != null) _tripoLegLRestRot = tripoLegL.localRotation;
                if (tripoLegR != null) _tripoLegRRestRot = tripoLegR.localRotation;
                if (tripoKneeL != null) _tripoKneeLRestRot = tripoKneeL.localRotation;
                if (tripoKneeR != null) _tripoKneeRRestRot = tripoKneeR.localRotation;
                if (tripoFootL != null) _tripoFootLRestRot = tripoFootL.localRotation;
                if (tripoFootR != null) _tripoFootRRestRot = tripoFootR.localRotation;
                _tripoRestCaptured = true;
            }
            RefreshPoseCardDeck();
            DisableBrokenSquareContactShadows();
        }

        private void OnEnable()
        {
            // Unity resets Animator to defaultState when SetActive(false/true) runs; clear cached state so first Update syncs cleanly!
            _lastAnimClipState = (PuppetMotionState)(-1);
            _measuredHorizSpeed = 0f;
            _netWindowSpeed = 0f;
            _windowCount = 0;
            _hasMeasuredStagePos = false;
            _walkBlend01 = 0f;
        }

        private void DisableBrokenSquareContactShadows()
        {
            var renderers = GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var mr = renderers[i];
                if (mr == null) continue;
                bool isContact = mr.gameObject.name.IndexOf("ContactShadow", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isContact && mr.sharedMaterial != null)
                {
                    string mn = mr.sharedMaterial.name;
                    if (!string.IsNullOrEmpty(mn) && mn.IndexOf("ContactBlob", StringComparison.OrdinalIgnoreCase) >= 0)
                        isContact = true;
                }
                if (isContact)
                {
                    mr.enabled = false;
                    mr.gameObject.SetActive(false);
                }
            }
        }

        // Sliding-window net horizontal displacement ring buffer (permanently eliminates walk-in-place!)
        private const int MotionWindowSlots = 8;
        private readonly Vector2[] _windowXz = new Vector2[MotionWindowSlots];
        private readonly float[] _windowTime = new float[MotionWindowSlots];
        private int _windowHead;
        private int _windowCount;
        private float _netWindowSpeed;

        public void SetRoute(Vector3[] localWaypoints, float speed, Action onArrive = null)
        {
            _route.Clear();
            if (localWaypoints != null && localWaypoints.Length > 0)
            {
                _route.AddRange(localWaypoints);
            }
            _routeIndex = 0;
            _routeSpeed = Mathf.Max(0.05f, speed);
            _onRouteComplete = onArrive;
            _routeActive = _route.Count > 0;
            _stuckTimer = 0f;
            _bypassObstacleTimer = 0f;
            if (_routeActive)
            {
                _baseLocalPos = StagePivotNormalizer.StageLocalPosition(stageRoot, transform);
                _routePos = _baseLocalPos;
                // Skip leading waypoint if already standing right on top of it (prevents 1-frame walk twitch)
                while (_routeIndex < _route.Count)
                {
                    Vector3 d0 = _route[_routeIndex] - _routePos;
                    float h0 = new Vector2(d0.x, d0.z).magnitude;
                    if (h0 < 0.08f && Mathf.Abs(d0.y) < 0.35f) _routeIndex++;
                    else break;
                }
                if (_routeIndex >= _route.Count)
                {
                    _routeActive = false;
                    if (motionState == PuppetMotionState.WalkFlat || motionState == PuppetMotionState.WalkStair)
                        motionState = PuppetMotionState.StandWatch;
                    var cb = _onRouteComplete;
                    _onRouteComplete = null;
                    cb?.Invoke();
                }
            }
        }

        public void StopRoute()
        {
            _routeActive = false;
            _route.Clear();
            _onRouteComplete = null;
            _measuredHorizSpeed = 0f;
            _netWindowSpeed = 0f;
            _windowCount = 0;
            _walkBlend01 = 0f;
            _stuckTimer = 0f;
            if (motionState == PuppetMotionState.WalkFlat || motionState == PuppetMotionState.WalkStair)
            {
                motionState = PuppetMotionState.StandWatch;
            }
        }

        public void TriggerKnock()
        {
            motionState = PuppetMotionState.KnockWindow;
            _knockTimer = 1.6f;
        }

        private MaterialPropertyBlock _wetMpb;
        private float _wetShoulder01;

        public void SetWetShoulder(float damp01)
        {
            _wetShoulder01 = Mathf.Clamp01(damp01);
            if (poseCards == null) return;
            if (_wetMpb == null) _wetMpb = new MaterialPropertyBlock();
            for (int i = 0; i < poseCards.Count; i++)
            {
                var slot = poseCards[i];
                if (slot?.cardObject == null) continue;
                var mr = slot.cardObject.GetComponent<MeshRenderer>();
                if (mr == null) continue;
                mr.GetPropertyBlock(_wetMpb);
                _wetMpb.SetFloat("_WetShoulder", _wetShoulder01);
                mr.SetPropertyBlock(_wetMpb);
            }
        }

        public void ForcePose(string poseKey)
        {
            forcedPoseKey = poseKey ?? "";
            RefreshPoseCardDeck();
        }

        public string CycleNextDebugPose()
        {
            if (poseCards == null || poseCards.Count == 0) return "";
            if (string.IsNullOrEmpty(forcedPoseKey))
            {
                ForcePose(poseCards[0].poseKey);
                return forcedPoseKey;
            }
            int idx = poseCards.FindIndex(p => p.poseKey == forcedPoseKey);
            int nextIdx = (idx + 1) % (poseCards.Count + 1);
            ForcePose(nextIdx >= poseCards.Count ? "" : poseCards[nextIdx].poseKey);
            return string.IsNullOrEmpty(forcedPoseKey) ? "AutoFSM" : forcedPoseKey;
        }

        public void AttachUmbrella(Transform umbrellaPivot, Vector3 localOffset)
        {
            if (umbrellaPivot == null) return;
            _attachedUmbrellaPivot = umbrellaPivot;
            _umbrellaAttachLocalOffset = localOffset;
            if (umbrellaSocket == null)
            {
                Transform socketParent = visualRoot != null ? visualRoot : transform;
                var sock = new GameObject("UmbrellaSocket");
                sock.transform.SetParent(socketParent, false);
                umbrellaSocket = sock.transform;
            }
            if (useCustom3DModel)
            {
                SyncTripoUmbrellaSocket();
            }
            else
            {
                PuppetPoseCardSlot activeSlot = FindSlot(activePoseKey);
                umbrellaSocket.localPosition = activeSlot != null ? activeSlot.handLocalPos : localOffset;
            }
            umbrellaPivot.SetParent(umbrellaSocket, false);
            umbrellaPivot.localRotation = Quaternion.identity;
            umbrellaPivot.localScale = Vector3.one;
            // Auto-align bottom tip of umbrella shaft cleanly to Xiaoman's gripping paw (never poking into ground cobblestones!)
            float minLocalY = 0f;
            var mf = umbrellaPivot.GetComponentInChildren<MeshFilter>(true);
            if (mf != null && mf.sharedMesh != null)
            {
                Bounds b = mf.sharedMesh.bounds;
                Vector3 wc = mf.transform.TransformPoint(b.center);
                Vector3 lp = umbrellaPivot.InverseTransformPoint(wc);
                float extY = b.extents.y * (mf.transform.lossyScale.y / Mathf.Max(0.001f, umbrellaPivot.lossyScale.y));
                minLocalY = lp.y - extY;
            }
            umbrellaPivot.localPosition = minLocalY < -0.14f ? new Vector3(0.02f, -minLocalY - 0.08f, 0f) : Vector3.zero;
            _umbrellaBaseLocalRot = Quaternion.identity;
            SetUmbrellaDroop(_umbrellaDroop01);
        }

        public void DetachUmbrella(Transform newParent, Vector3 newStageLocalPos)
        {
            if (_attachedUmbrellaPivot == null) return;
            _attachedUmbrellaPivot.SetParent(newParent, false);
            StagePivotNormalizer.SetStageLocalPosition(stageRoot, _attachedUmbrellaPivot, newStageLocalPos);
            _attachedUmbrellaPivot.localRotation = Quaternion.identity;
            _attachedUmbrellaPivot.localScale = Vector3.one;
            _attachedUmbrellaPivot = null;
            _umbrellaDroop01 = 0f;
        }

        public void SetUmbrellaDroop(float droop01)
        {
            _umbrellaDroop01 = Mathf.Clamp01(droop01);
            if (_attachedUmbrellaPivot == null) return;

            float uniScale = Mathf.Lerp(1.0f, 0.78f, _umbrellaDroop01);
            _attachedUmbrellaPivot.localScale = Vector3.one * uniScale;
            float pitch = Mathf.Lerp(0f, 34f, _umbrellaDroop01);
            float roll = Mathf.Lerp(-3f, 12f, _umbrellaDroop01);
            _attachedUmbrellaPivot.localRotation = _umbrellaBaseLocalRot * Quaternion.Euler(pitch, 0f, roll);
        }

        public void LookAtStageLocalPoint(Vector3 stageLocalTarget)
        {
            Vector3 cur = StageLocalPos;
            float dx = stageLocalTarget.x - cur.x;
            float dz = stageLocalTarget.z - cur.z;
            if (dx * dx + dz * dz > 1e-4f)
            {
                _targetStageYawDeg = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
                facingRight = dx >= 0f;
            }
        }

        public void SnapToPose(Vector3 stageLocalPos, bool faceRight, PuppetMotionState state, float phase = 0f, float? overrideYaw = null, string forcePose = null)
        {
            StopRoute();
            facingRight = faceRight;
            motionState = state;
            forcedPoseKey = forcePose ?? "";
            _animTime = phase;
            _quantizedAnimTime = phase;
            _baseLocalPos = stageLocalPos;
            _routePos = stageLocalPos;
            if (Application.isPlaying && snapToGround && state != PuppetMotionState.IdleCraft)
            {
                Physics.SyncTransforms();
                if (TrySampleWalkableGroundY(stageRoot, stageLocalPos, out float snapY))
                {
                    _baseLocalPos.y = snapY + 0.015f;
                    _routePos.y = _baseLocalPos.y;
                    _smoothedGroundY = _baseLocalPos.y;
                    _hasGroundedY = true;
                }
                else
                {
                    _smoothedGroundY = _baseLocalPos.y;
                    _hasGroundedY = false;
                }
            }
            else
            {
                _smoothedGroundY = _baseLocalPos.y;
                _hasGroundedY = false;
            }
            _targetVisualYaw = overrideYaw.HasValue ? overrideYaw.Value : (facingRight ? -baseStageAngle : baseStageAngle);
            _flipVisualYaw = _targetVisualYaw;
            _targetStageYawDeg = overrideYaw.HasValue ? overrideYaw.Value : (facingRight ? 154f : -154f);
            _currentStageYawDeg = _targetStageYawDeg;
            // Never freeze a stationary snapped puppet into a walking-in-place state when no route is active
            if (state == PuppetMotionState.WalkFlat || state == PuppetMotionState.WalkStair)
            {
                motionState = PuppetMotionState.StandWatch;
            }
            _walkBlend01 = 0f;
            _measuredHorizSpeed = 0f;
            _netWindowSpeed = 0f;
            _windowCount = 0;
            _hasMeasuredStagePos = false;
            _stridePhase = phase;
            RefreshPoseCardDeck();
            ApplyAnimatedTransform(_baseLocalPos, 0f);
        }

        private PuppetPoseCardSlot FindSlot(string poseKey)
        {
            if (string.IsNullOrEmpty(poseKey) || poseCards == null) return null;
            for (int i = 0; i < poseCards.Count; i++)
            {
                if (poseCards[i] != null && poseCards[i].poseKey == poseKey) return poseCards[i];
            }
            return null;
        }

        private string ResolveTargetPoseKey()
        {
            if (!string.IsNullOrEmpty(forcedPoseKey) && FindSlot(forcedPoseKey) != null)
            {
                return forcedPoseKey;
            }
            if (poseCards == null || poseCards.Count == 0) return "";

            bool isXiaoman = string.Equals(characterId, "xiaoman", StringComparison.OrdinalIgnoreCase);
            if (motionState == PuppetMotionState.WalkFlat || motionState == PuppetMotionState.WalkStair)
            {
                int idx = Mathf.FloorToInt(Mathf.Repeat(_quantizedAnimTime * 2.2f, 4f)) + 1;
                string wk = (isXiaoman ? "xm_walk_" : "xx_walk_") + idx;
                if (FindSlot(wk) != null) return wk;
            }
            if (isXiaoman)
            {
                if (motionState == PuppetMotionState.IdleCraft && FindSlot("xm_craft") != null) return "xm_craft";
                if (motionState == PuppetMotionState.IdleCraft) return "xm_idle";
                if (motionState == PuppetMotionState.LookUp) return "xm_raise";
                if (motionState == PuppetMotionState.Frozen) return _attachedUmbrellaPivot != null ? "xm_raise" : "xm_idle";
                return _attachedUmbrellaPivot != null ? "xm_shelter" : "xm_idle";
            }
            else
            {
                if (motionState == PuppetMotionState.KnockWindow) return "xx_wait_rain";
                if (motionState == PuppetMotionState.Frozen || motionState == PuppetMotionState.LookUp) return "xx_surprise";
                if (motionState == PuppetMotionState.StandWatch) return FindSlot("xx_shelter") != null ? "xx_shelter" : "xx_wait_rain";
                return "xx_wait_rain";
            }
        }

        public void RefreshPoseCardDeck()
        {
            if (useCustom3DModel)
            {
                if (poseCards != null)
                {
                    for (int i = 0; i < poseCards.Count; i++)
                    {
                        var s = poseCards[i];
                        if (s != null && s.cardObject != null && s.cardObject.activeSelf)
                        {
                            s.cardObject.SetActive(false);
                        }
                    }
                }
                if (umbrellaSocket != null)
                {
                    SyncTripoUmbrellaSocket();
                    if (_attachedUmbrellaPivot != null)
                    {
                        float swayRoll = (motionState == PuppetMotionState.WalkFlat || motionState == PuppetMotionState.WalkStair)
                            ? 1.5f * Mathf.Sin(_quantizedAnimTime * 9.0f)
                            : (motionState == PuppetMotionState.StandWatch ? 1.15f * Mathf.Sin(_quantizedAnimTime * 1.45f) : 0f);
                        _umbrellaBaseLocalRot = Quaternion.Euler(0f, 0f, customUmbrellaTiltZDeg + swayRoll);
                        SetUmbrellaDroop(_umbrellaDroop01);
                    }
                }
                return;
            }

            if (poseCards == null || poseCards.Count == 0) return;
            string desired = ResolveTargetPoseKey();
            PuppetPoseCardSlot chosen = FindSlot(desired) ?? poseCards[0];
            if (chosen == null) return;

            activePoseKey = chosen.poseKey;
            for (int i = 0; i < poseCards.Count; i++)
            {
                var s = poseCards[i];
                if (s != null && s.cardObject != null)
                {
                    s.cardObject.SetActive(s == chosen);
                }
            }
            if (umbrellaSocket != null)
            {
                // Snap umbrella grip socket to exact painted handUV of the active intact card
                umbrellaSocket.localPosition = chosen.handLocalPos;
                if (_attachedUmbrellaPivot != null)
                {
                    float swayRoll = (motionState == PuppetMotionState.WalkFlat || motionState == PuppetMotionState.WalkStair)
                        ? 1.5f * Mathf.Sin(_quantizedAnimTime * 9.0f)
                        : (motionState == PuppetMotionState.StandWatch ? 1.15f * Mathf.Sin(_quantizedAnimTime * 1.45f) : 0f);
                    _umbrellaBaseLocalRot = Quaternion.Euler(0f, 0f, chosen.umbrellaTiltZDeg * Mathf.Rad2Deg + swayRoll);
                    SetUmbrellaDroop(_umbrellaDroop01);
                }
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_routeActive && _routeIndex < _route.Count && motionState != PuppetMotionState.Frozen)
            {
                Vector3 target = _route[_routeIndex];
                Vector3 delta = target - _routePos;
                float dist = delta.magnitude;
                float horDistCheck = new Vector2(delta.x, delta.z).magnitude;

                // Accept arrival on XZ proximity + reasonable Y tolerance so ground-snap height differences NEVER cause infinite walk-in-place!
                if (dist < 0.08f || (horDistCheck < 0.09f && Mathf.Abs(delta.y) < 0.40f))
                {
                    _routePos = target;
                    _routeIndex++;
                    _stuckTimer = 0f;
                    if (_routeIndex >= _route.Count)
                    {
                        _routeActive = false;
                        _measuredHorizSpeed = 0f;
                        _netWindowSpeed = 0f;
                        _windowCount = 0;
                        if (motionState == PuppetMotionState.WalkFlat || motionState == PuppetMotionState.WalkStair)
                        {
                            motionState = PuppetMotionState.StandWatch;
                        }
                        var cb = _onRouteComplete;
                        _onRouteComplete = null;
                        cb?.Invoke();
                    }
                }
                else
                {
                    float horDist = horDistCheck;
                    bool isStair = horDist > 0.02f && (Mathf.Abs(delta.y) / horDist) > 0.18f;
                    motionState = isStair ? PuppetMotionState.WalkStair : PuppetMotionState.WalkFlat;

                    if (Mathf.Abs(delta.x) > 0.05f)
                    {
                        facingRight = delta.x > 0f;
                    }
                    if (horDist > 0.02f)
                    {
                        _targetStageYawDeg = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
                    }

                    // Natural foot-plant step cadence (gentle surge on push-off instead of robotic sliding!)
                    float cadenceMul = useCustom3DModel ? (0.82f + 0.36f * Mathf.Abs(Mathf.Sin(_stridePhase))) : 1f;
                    float step = _routeSpeed * speedMultiplier * cadenceMul * dt;
                    Vector3 prevPos = _routePos;
                    Vector3 nextPos = Vector3.MoveTowards(_routePos, target, step);

                    // Lightweight horizontal obstacle avoidance around streetlamps only (skip near target endpoint so it NEVER oscillates!)
                    if (stageRoot != null && !isStair && _bypassObstacleTimer <= 0f && horDist > 0.45f)
                    {
                        float s = Mathf.Max(0.02f, stageRoot.lossyScale.x);
                        Vector3 probeWorld = stageRoot.TransformPoint(nextPos + Vector3.up * 0.72f);
                        int hitCnt = Physics.OverlapSphereNonAlloc(probeWorld, 0.28f * s, ObstacleScratch, ~0, QueryTriggerInteraction.Ignore);
                        for (int oi = 0; oi < hitCnt; oi++)
                        {
                            Collider oc = ObstacleScratch[oi];
                            if (oc == null || !oc.enabled || oc.transform.IsChildOf(transform)) continue;
                            string on = oc.name;
                            bool isLamp = on.IndexOf("Lamp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                          on.IndexOf("StreetPost", StringComparison.OrdinalIgnoreCase) >= 0;
                            if (!isLamp) continue;
                            Vector3 closestStage = stageRoot.InverseTransformPoint(oc.ClosestPoint(probeWorld));
                            Vector2 away = new Vector2(nextPos.x - closestStage.x, nextPos.z - closestStage.z);
                            float d = away.magnitude;
                            if (d < 0.38f)
                            {
                                Vector2 pushDir = d > 0.001f ? (away / d) : new Vector2(-delta.z, delta.x).normalized;
                                nextPos.x += pushDir.x * (0.38f - d) * 0.55f;
                                nextPos.z += pushDir.y * (0.38f - d) * 0.55f;
                            }
                        }
                    }
                    if (_bypassObstacleTimer > 0f) _bypassObstacleTimer -= dt;
                    _routePos = nextPos;

                    // Advance stride phase strictly proportional to actual ground distance walked (ZERO foot skating!)
                    float movedHoriz = new Vector2(_routePos.x - prevPos.x, _routePos.z - prevPos.z).magnitude;
                    float movedTotal = Vector3.Distance(_routePos, prevPos);
                    if (movedHoriz < 0.003f * dt * 60f)
                    {
                        _stuckTimer += dt;
                        if (_stuckTimer > 0.30f)
                        {
                            _bypassObstacleTimer = 1.10f;
                            if (_stuckTimer > 0.85f)
                            {
                                // Force-advance stuck waypoint instead of walking in place forever!
                                _routePos = target;
                                _routeIndex++;
                                _stuckTimer = 0f;
                                if (_routeIndex >= _route.Count)
                                {
                                    _routeActive = false;
                                    motionState = PuppetMotionState.StandWatch;
                                    var cb = _onRouteComplete;
                                    _onRouteComplete = null;
                                    cb?.Invoke();
                                }
                            }
                        }
                    }
                    else
                    {
                        _stuckTimer = 0f;
                    }
                    float strideDist = isStair ? 0.72f : 0.88f;
                    _stridePhase += Mathf.Max(movedHoriz, movedTotal * 0.75f) * (Mathf.PI * 2f / strideDist);

                    int halfCycle = Mathf.FloorToInt(_stridePhase / Mathf.PI);
                    if (useCustom3DModel && halfCycle != _lastFootstepHalfCycle && movedHoriz > 0.008f && (Time.time - _lastFootstepSoundTime) >= 0.45f)
                    {
                        _lastFootstepHalfCycle = halfCycle;
                        _lastFootstepSoundTime = Time.time;
                        if (_cachedAudioSynth == null) _cachedAudioSynth = FindFirstObjectByType<ProceduralAudioSynth>();
                        if (_cachedAudioSynth != null && stageRoot != null)
                        {
                            _cachedAudioSynth.PlayPaperRustle(stageRoot.TransformPoint(_routePos), 0.045f);
                        }
                    }
                }
                _baseLocalPos = _routePos;
            }
            else
            {
                _routePos = _baseLocalPos;
                // Hard safety invariant: NEVER keep WalkFlat/WalkStair when not advancing along an active route!
                if (motionState == PuppetMotionState.WalkFlat || motionState == PuppetMotionState.WalkStair)
                {
                    motionState = PuppetMotionState.StandWatch;
                }
            }

            if (motionState != PuppetMotionState.Frozen)
            {
                float animRate = (motionState == PuppetMotionState.WalkFlat || motionState == PuppetMotionState.WalkStair)
                    ? Mathf.Max(0.15f, speedMultiplier)
                    : 1f;
                _animTime += dt * animRate;

                // True Laika / stop-motion 12fps stepping on pose transitions & breathing!
                float stepDur = 1f / Mathf.Max(4f, stopMotionFps);
                _stepAccum += dt * animRate;
                if (_stepAccum >= stepDur)
                {
                    _stepAccum %= stepDur;
                    _quantizedAnimTime = _animTime;
                    RefreshPoseCardDeck();
                }
            }

            // Terrain grounding keeps characters planted cleanly across cobblestone steps, S1-S5 stairs & BR1 planks
            if (Application.isPlaying && snapToGround && motionState != PuppetMotionState.IdleCraft && motionState != PuppetMotionState.Frozen)
            {
                if (TrySampleWalkableGroundY(stageRoot, _routePos, out float gy))
                {
                    float targetY = gy + 0.015f;
                    if (!_hasGroundedY)
                    {
                        _smoothedGroundY = targetY;
                        _hasGroundedY = true;
                    }
                    else
                    {
                        float groundRate = (motionState == PuppetMotionState.WalkStair) ? 18.0f : 10.5f;
                        _smoothedGroundY = Mathf.MoveTowards(_smoothedGroundY, targetY, dt * groundRate);
                    }
                    _baseLocalPos.y = _smoothedGroundY;
                }
            }

            if (_knockTimer > 0f)
            {
                _knockTimer = Mathf.Max(0f, _knockTimer - dt);
            }

            bool isWalkingNow = motionState == PuppetMotionState.WalkFlat || motionState == PuppetMotionState.WalkStair;
            _walkBlend01 = Mathf.MoveTowards(_walkBlend01, isWalkingNow ? 1f : 0f, dt * 6.5f);
            _currentStageYawDeg = Mathf.MoveTowardsAngle(_currentStageYawDeg, _targetStageYawDeg, dt * 340f);

            // Smooth 0.26s stage-facing card flip for legacy 2D standee mode
            _targetVisualYaw = facingRight ? -baseStageAngle : baseStageAngle;
            _flipVisualYaw = Mathf.SmoothDampAngle(_flipVisualYaw, _targetVisualYaw, ref _flipVelocity, 0.09f, 1800f, dt);

            ApplyAnimatedTransform(_baseLocalPos, dt);
        }

        private void ApplyAnimatedTransform(Vector3 baseLocalPos, float dt)
        {
            float qt = useCustom3DModel ? _animTime : _quantizedAnimTime;
            float hopY = 0f;
            float pitchX = 0f;
            float rollZ = 0f;
            float breathScale = 1f;

            // Measure BOTH instantaneous and 0.16s sliding-window NET horizontal speed so WalkFlat/WalkStair NEVER plays in place!
            Vector2 curXZ = new Vector2(_baseLocalPos.x, _baseLocalPos.z);
            if (!_hasMeasuredStagePos || dt <= 0.0001f)
            {
                _prevMeasuredStagePos = _baseLocalPos;
                _hasMeasuredStagePos = true;
                _measuredHorizSpeed = 0f;
                _netWindowSpeed = 0f;
                _windowCount = 1;
                _windowHead = 0;
                _windowXz[0] = curXZ;
                _windowTime[0] = Time.time;
            }
            else
            {
                float rawHorizSpd = Vector2.Distance(curXZ, new Vector2(_prevMeasuredStagePos.x, _prevMeasuredStagePos.z)) / Mathf.Max(0.0005f, dt);
                _measuredHorizSpeed = Mathf.Lerp(_measuredHorizSpeed, rawHorizSpd, Mathf.Clamp01(dt * 16f));
                _prevMeasuredStagePos = _baseLocalPos;

                float nowT = Time.time;
                _windowHead = (_windowHead + 1) % MotionWindowSlots;
                _windowXz[_windowHead] = curXZ;
                _windowTime[_windowHead] = nowT;
                if (_windowCount < MotionWindowSlots) _windowCount++;

                // Find oldest sample within ~0.16s window to measure TRUE net displacement (ignores jitter/oscillation!)
                int oldestIdx = (_windowHead - (_windowCount - 1) + MotionWindowSlots) % MotionWindowSlots;
                float winDt = nowT - _windowTime[oldestIdx];
                if (winDt > 0.04f)
                {
                    _netWindowSpeed = Vector2.Distance(curXZ, _windowXz[oldestIdx]) / winDt;
                }
                else
                {
                    _netWindowSpeed = _measuredHorizSpeed;
                }
            }

            PuppetMotionState effectiveClipState = motionState;
            bool genuinelyTranslating = _routeActive && _routeIndex < _route.Count && speedMultiplier > 0.05f &&
                                        _measuredHorizSpeed >= 0.14f && _netWindowSpeed >= 0.14f;
            if ((motionState == PuppetMotionState.WalkFlat || motionState == PuppetMotionState.WalkStair) && !genuinelyTranslating)
            {
                effectiveClipState = PuppetMotionState.StandWatch;
            }
            // Route ALL Tripo 3D puppet states onto planted, clean Humanoid Animator clips so arms NEVER twist
            // and walking-root Tripo clips (greet_01, depressed) NEVER march/pace in place!
            if (useCustom3DModel && tripoAnimator != null && tripoAnimator.runtimeAnimatorController != null)
            {
                switch (effectiveClipState)
                {
                    case PuppetMotionState.IdleCraft: effectiveClipState = PuppetMotionState.StandWatch; break;
                    case PuppetMotionState.WaveGreet: effectiveClipState = PuppetMotionState.CheerJump; break;
                    case PuppetMotionState.KnockWindow: effectiveClipState = PuppetMotionState.StandWatch; break;
                    case PuppetMotionState.SadHuddle: effectiveClipState = PuppetMotionState.ShyFidget; break;
                    case PuppetMotionState.OfferGift: effectiveClipState = PuppetMotionState.BowThanks; break;
                    case PuppetMotionState.PointSky: effectiveClipState = PuppetMotionState.LookUp; break;
                }
            }

            bool willDriveTripoClip = useCustom3DModel && tripoModelRoot != null && tripoAnimator != null &&
                                      tripoAnimator.runtimeAnimatorController != null && effectiveClipState != PuppetMotionState.Frozen &&
                                      tripoAnimator.HasState(0, Animator.StringToHash(effectiveClipState.ToString()));

            switch (motionState)
            {
                case PuppetMotionState.IdleCraft:
                    pitchX = willDriveTripoClip ? 0f : 2.2f * Mathf.Sin(qt * 2.0f);
                    breathScale = 1f + 0.012f * Mathf.Sin(qt * 2.2f);
                    break;
                case PuppetMotionState.WalkFlat:
                    hopY = willDriveTripoClip ? 0f : (useCustom3DModel
                        ? 0.068f * Mathf.Abs(Mathf.Sin(_stridePhase)) * _walkBlend01
                        : 0.045f * Mathf.Abs(Mathf.Sin(qt * 9.0f)));
                    rollZ = willDriveTripoClip ? 0f : (useCustom3DModel
                        ? 4.2f * Mathf.Sin(_stridePhase) * _walkBlend01
                        : 1.6f * Mathf.Sin(qt * 9.0f));
                    pitchX = willDriveTripoClip ? 0f : (useCustom3DModel ? 4.5f * _walkBlend01 : 0f);
                    break;
                case PuppetMotionState.WalkStair:
                    hopY = willDriveTripoClip ? 0f : (useCustom3DModel
                        ? 0.095f * Mathf.Abs(Mathf.Sin(_stridePhase)) * _walkBlend01
                        : 0.065f * Mathf.Abs(Mathf.Sin(qt * 11.5f)));
                    rollZ = willDriveTripoClip ? 0f : (useCustom3DModel
                        ? 5.0f * Mathf.Sin(_stridePhase) * _walkBlend01
                        : 2.0f * Mathf.Sin(qt * 11.5f));
                    pitchX = willDriveTripoClip ? 0f : (useCustom3DModel ? 9.0f * _walkBlend01 : 3.5f);
                    break;
                case PuppetMotionState.KnockWindow:
                    float k = Mathf.Sin(qt * 9.5f);
                    pitchX = willDriveTripoClip ? 0f : (k > 0f ? k : 0f) * 5.0f;
                    hopY = willDriveTripoClip ? 0f : 0.015f * Mathf.Abs(k);
                    break;
                case PuppetMotionState.LookUp:
                    pitchX = willDriveTripoClip ? 0f : -4.5f;
                    breathScale = 1f + 0.010f * Mathf.Sin(qt * 1.6f);
                    break;
                case PuppetMotionState.StandWatch:
                    pitchX = willDriveTripoClip ? 0f : -1.2f * Mathf.Sin(qt * 1.5f);
                    breathScale = 1f + 0.012f * Mathf.Sin(qt * 1.8f);
                    break;
                case PuppetMotionState.Frozen:
                    pitchX = 8.0f;
                    break;
                case PuppetMotionState.WaveGreet:
                    hopY = willDriveTripoClip ? 0f : 0.042f * Mathf.Abs(Mathf.Sin(qt * 5.2f));
                    rollZ = willDriveTripoClip ? 0f : 5.5f * Mathf.Sin(qt * 5.2f);
                    pitchX = willDriveTripoClip ? 0f : -3.0f;
                    break;
                case PuppetMotionState.CheerJump:
                    float jumpWave = Mathf.Max(0f, Mathf.Sin(qt * 5.8f));
                    hopY = willDriveTripoClip ? 0f : 0.24f * jumpWave * jumpWave;
                    pitchX = willDriveTripoClip ? 0f : -5.5f * jumpWave;
                    rollZ = willDriveTripoClip ? 0f : 4.0f * Mathf.Sin(qt * 5.8f);
                    break;
                case PuppetMotionState.BowThanks:
                    float bowT = 0.5f - 0.5f * Mathf.Cos(Mathf.Clamp01((qt % 3.2f) / 1.4f) * Mathf.PI * 2f);
                    pitchX = willDriveTripoClip ? 0f : 24.0f * bowT;
                    hopY = willDriveTripoClip ? 0f : -0.02f * bowT;
                    break;
                case PuppetMotionState.SadHuddle:
                    pitchX = willDriveTripoClip ? 0f : 10.5f + 1.5f * Mathf.Sin(qt * 1.8f);
                    rollZ = willDriveTripoClip ? 0f : 2.8f * Mathf.Sin(qt * 6.5f);
                    break;
                case PuppetMotionState.PointSky:
                    pitchX = willDriveTripoClip ? 0f : -7.5f;
                    rollZ = willDriveTripoClip ? 0f : -3.5f;
                    hopY = willDriveTripoClip ? 0f : 0.025f * Mathf.Abs(Mathf.Sin(qt * 2.8f));
                    break;
                case PuppetMotionState.ClapHappy:
                    hopY = willDriveTripoClip ? 0f : 0.055f * Mathf.Abs(Mathf.Sin(qt * 7.6f));
                    rollZ = willDriveTripoClip ? 0f : 3.8f * Mathf.Sin(qt * 3.8f);
                    break;
                case PuppetMotionState.OfferGift:
                    pitchX = willDriveTripoClip ? 0f : 8.5f + 2.0f * Mathf.Sin(qt * 2.6f);
                    break;
                case PuppetMotionState.ShyFidget:
                    rollZ = willDriveTripoClip ? 0f : 4.5f * Mathf.Sin(qt * 2.4f);
                    pitchX = willDriveTripoClip ? 0f : 3.5f;
                    break;
            }

            Vector3 animatedPos = baseLocalPos + new Vector3(0f, hopY, 0f);
            StagePivotNormalizer.SetStageLocalPosition(stageRoot, transform, animatedPos);

            if (useCustom3DModel)
            {
                Quaternion stageWorldRot = stageRoot != null ? stageRoot.rotation : Quaternion.identity;
                Quaternion desiredWorld = stageWorldRot * Quaternion.Euler(pitchX, _currentStageYawDeg, rollZ);
                transform.localRotation = transform.parent != null
                    ? Quaternion.Inverse(transform.parent.rotation) * desiredWorld
                    : desiredWorld;
            }
            else
            {
                float flipProgress = Mathf.InverseLerp(-baseStageAngle, baseStageAngle, _flipVisualYaw);
                float cardFlipTilt = Mathf.Sin(flipProgress * Mathf.PI) * 3.5f;
                transform.localRotation = Quaternion.Euler(pitchX, _flipVisualYaw, rollZ + cardFlipTilt);
            }

            if (visualRoot != null)
            {
                visualRoot.localScale = useCustom3DModel ? Vector3.one : new Vector3(1f, breathScale, 1f);
            }

            if (useCustom3DModel && tripoModelRoot != null)
            {
                if (!_tripoRestCaptured)
                {
                    if (tripoHips != null) { _tripoHipsRestPos = tripoHips.localPosition; _tripoHipsRestRot = tripoHips.localRotation; }
                    if (tripoSpine != null) _tripoSpineRestRot = tripoSpine.localRotation;
                    if (tripoHead != null) _tripoHeadRestRot = tripoHead.localRotation;
                    if (tripoArmL != null) _tripoArmLRestRot = tripoArmL.localRotation;
                    if (tripoForearmL != null) _tripoForearmLRestRot = tripoForearmL.localRotation;
                    if (tripoArmR != null) _tripoArmRRestRot = tripoArmR.localRotation;
                    if (tripoForearmR != null) _tripoForearmRRestRot = tripoForearmR.localRotation;
                    if (tripoLegL != null) _tripoLegLRestRot = tripoLegL.localRotation;
                    if (tripoLegR != null) _tripoLegRRestRot = tripoLegR.localRotation;
                    if (tripoKneeL != null) _tripoKneeLRestRot = tripoKneeL.localRotation;
                    if (tripoKneeR != null) _tripoKneeRRestRot = tripoKneeR.localRotation;
                    if (tripoFootL != null) _tripoFootLRestRot = tripoFootL.localRotation;
                    if (tripoFootR != null) _tripoFootRRestRot = tripoFootR.localRotation;
                    _tripoRestCaptured = true;
                }

                // Hybrid Tripo Animator clip playback vs procedural bone choreography fallback
                if (willDriveTripoClip)
                {
                    if (!tripoAnimator.enabled) tripoAnimator.enabled = true;
                    bool isWalkClip = effectiveClipState == PuppetMotionState.WalkFlat || effectiveClipState == PuppetMotionState.WalkStair;
                    if (effectiveClipState == PuppetMotionState.WalkStair)
                        tripoAnimator.speed = Mathf.Clamp(_netWindowSpeed / 1.65f, 0.35f, 1.10f);
                    else if (effectiveClipState == PuppetMotionState.WalkFlat)
                        tripoAnimator.speed = Mathf.Clamp(_netWindowSpeed / 1.32f, 0.35f, 1.65f);
                    else
                        tripoAnimator.speed = 1.0f;

                    int desiredHash = Animator.StringToHash(effectiveClipState.ToString());
                    var curInfo = tripoAnimator.GetCurrentAnimatorStateInfo(0);
                    bool stuckInWalkClip = !isWalkClip &&
                                           (curInfo.shortNameHash == WalkFlatStateHash || curInfo.shortNameHash == WalkStairStateHash) &&
                                           (!tripoAnimator.IsInTransition(0) || tripoAnimator.GetNextAnimatorStateInfo(0).shortNameHash != desiredHash);
                    if (_lastAnimClipState != effectiveClipState || stuckInWalkClip)
                    {
                        bool stoppingWalk = (_lastAnimClipState == PuppetMotionState.WalkFlat || _lastAnimClipState == PuppetMotionState.WalkStair || stuckInWalkClip) && !isWalkClip;
                        _lastAnimClipState = effectiveClipState;
                        tripoAnimator.CrossFadeInFixedTime(desiredHash, stoppingWalk ? 0.06f : 0.18f, 0);
                    }
                    _isDrivingTripoAnimatorClip = true;
                    return;
                }

                _isDrivingTripoAnimatorClip = false;
                if (tripoAnimator != null && tripoAnimator.enabled)
                {
                    tripoAnimator.enabled = false;
                    _lastAnimClipState = (PuppetMotionState)(-1);
                }

                Transform actorFrame = visualRoot != null ? visualRoot : transform;
                bool isStair = motionState == PuppetMotionState.WalkStair;
                float wb = _walkBlend01;
                float sinP = Mathf.Sin(_stridePhase);
                float cosP = Mathf.Cos(_stridePhase);

                float thighAmp = isStair ? 42f : 34f;
                float kneeAmp = isStair ? 64f : 46f;

                // Standard Unity +Z forward in actorFrame: -X swings hanging -Y limbs forward, +X bends shins backward!
                float thighL = -sinP * thighAmp * wb;
                float thighR = sinP * thighAmp * wb;
                float kneeL = Mathf.Max(0f, cosP) * kneeAmp * wb;
                float kneeR = Mathf.Max(0f, -cosP) * kneeAmp * wb;
                if (motionState == PuppetMotionState.CheerJump)
                {
                    float jw = Mathf.Max(0f, Mathf.Sin(qt * 5.8f));
                    kneeL += 28f * jw;
                    kneeR += 28f * jw;
                }
                else if (motionState == PuppetMotionState.ShyFidget)
                {
                    thighR += -10f * Mathf.Max(0f, Mathf.Sin(qt * 4.2f));
                    kneeR += 18f * Mathf.Max(0f, Mathf.Sin(qt * 4.2f));
                }

                if (tripoHips != null)
                {
                    float hipYaw = sinP * 8.5f * wb;
                    if (motionState == PuppetMotionState.ShyFidget) hipYaw += 11f * Mathf.Sin(qt * 2.4f);
                    else if (motionState == PuppetMotionState.WaveGreet) hipYaw += 7f * Mathf.Sin(qt * 3.0f);
                    ApplyActorSpaceBoneDelta(tripoHips, _tripoHipsRestRot, actorFrame, Quaternion.Euler(0f, hipYaw, 0f));
                }
                if (tripoSpine != null)
                {
                    float breathPitch = Mathf.Sin(qt * 1.8f) * 1.6f;
                    float statePitch = isStair ? 8f * wb : 4f * wb;
                    float spineRoll = sinP * 3.0f * wb;
                    switch (motionState)
                    {
                        case PuppetMotionState.Frozen: statePitch = 14f; break;
                        case PuppetMotionState.BowThanks: statePitch = 28f * (0.5f - 0.5f * Mathf.Cos(Mathf.Clamp01((qt % 3.2f) / 1.4f) * Mathf.PI * 2f)); break;
                        case PuppetMotionState.SadHuddle: statePitch = 18f; spineRoll = 4.5f * Mathf.Sin(qt * 6.5f); break;
                        case PuppetMotionState.IdleCraft: statePitch = 5.5f + 1.8f * Mathf.Sin(qt * 3.4f); break;
                        case PuppetMotionState.CheerJump: statePitch = -8f; break;
                        case PuppetMotionState.OfferGift: statePitch = 14f; break;
                        case PuppetMotionState.PointSky: statePitch = -9f; spineRoll = -5f; break;
                    }
                    ApplyActorSpaceBoneDelta(tripoSpine, _tripoSpineRestRot, actorFrame, Quaternion.Euler(breathPitch + statePitch, -sinP * 7.5f * wb, spineRoll));
                }
                if (tripoHead != null)
                {
                    float glanceYaw = Mathf.Sin(qt * 0.9f) * 5.0f;
                    float lookPitch = 0f;
                    float headRoll = 0f;
                    switch (motionState)
                    {
                        case PuppetMotionState.LookUp: lookPitch = -22f; glanceYaw = Mathf.Sin(qt * 1.1f) * 10f; break;
                        case PuppetMotionState.PointSky: lookPitch = -26f; glanceYaw = 8f; break;
                        case PuppetMotionState.Frozen: lookPitch = 14f; break;
                        case PuppetMotionState.SadHuddle: lookPitch = 22f; headRoll = 7f * Mathf.Sin(qt * 2.2f); break;
                        case PuppetMotionState.WaveGreet: lookPitch = -6f; headRoll = 8f * Mathf.Sin(qt * 5.2f); break;
                        case PuppetMotionState.IdleCraft: lookPitch = 8.5f; glanceYaw = 5f * Mathf.Sin(qt * 2.4f); break;
                        case PuppetMotionState.ShyFidget: lookPitch = 10f; headRoll = 11f * Mathf.Sin(qt * 2.4f); break;
                        case PuppetMotionState.CheerJump: lookPitch = -14f; break;
                    }
                    ApplyActorSpaceBoneDelta(tripoHead, _tripoHeadRestRot, actorFrame, Quaternion.Euler(lookPitch, glanceYaw, headRoll));
                }

                if (tripoLegL != null) ApplyActorSpaceBoneDelta(tripoLegL, _tripoLegLRestRot, actorFrame, Quaternion.Euler(thighL, 0f, 0f));
                if (tripoLegR != null) ApplyActorSpaceBoneDelta(tripoLegR, _tripoLegRRestRot, actorFrame, Quaternion.Euler(thighR, 0f, 0f));
                if (tripoKneeL != null) ApplyActorSpaceBoneDelta(tripoKneeL, _tripoKneeLRestRot, actorFrame, Quaternion.Euler(kneeL, 0f, 0f));
                if (tripoKneeR != null) ApplyActorSpaceBoneDelta(tripoKneeR, _tripoKneeRRestRot, actorFrame, Quaternion.Euler(kneeR, 0f, 0f));
                if (tripoFootL != null) ApplyActorSpaceBoneDelta(tripoFootL, _tripoFootLRestRot, actorFrame, Quaternion.Euler(-kneeL * 0.35f, 0f, 0f));
                if (tripoFootR != null) ApplyActorSpaceBoneDelta(tripoFootR, _tripoFootRRestRot, actorFrame, Quaternion.Euler(-kneeR * 0.35f, 0f, 0f));

                float armRX = -sinP * 30f * wb, armRY = 0f, armRZ = 0f;
                float faRX = -22f * wb, faRY = 0f, faRZ = 0f;
                float armLX = sinP * 30f * wb, armLY = 0f, armLZ = 0f;
                float faLX = -22f * wb, faLY = 0f, faLZ = 0f;

                switch (motionState)
                {
                    case PuppetMotionState.KnockWindow:
                        // Unity left-handed (+Z forward): right arm (+X,-Y) forward = -Y, up = +Z; left arm (-X,-Y) forward = +Y, down = +Z
                        armRX = -18f; armRY = -46f; armRZ = 14f + 12f * Mathf.Sin(qt * 11f); faRX = -26f; faRY = -22f; break;
                    case PuppetMotionState.IdleCraft:
                        armRX = -10f; armRY = -44f - 8f * Mathf.Sin(qt * 4.4f); armRZ = -16f + 3f * Mathf.Cos(qt * 4.4f);
                        faRX = -18f; faRY = -22f - 5f * Mathf.Sin(qt * 4.4f);
                        armLX = -8f; armLY = 38f; armLZ = 16f;
                        faLX = -16f; faLY = 20f; break;
                    case PuppetMotionState.WaveGreet:
                        armRX = -14f; armRY = -22f; armRZ = 56f + 18f * Mathf.Sin(qt * 8.5f); faRX = -12f; faRZ = 14f * Mathf.Sin(qt * 8.5f);
                        armLX = 0f; armLZ = 22f; break;
                    case PuppetMotionState.CheerJump:
                        float cw = Mathf.Sin(qt * 5.8f);
                        armRX = -12f; armRY = -12f; armRZ = 68f + 12f * cw; faRX = -10f;
                        armLX = -12f; armLY = 12f; armLZ = -68f - 12f * cw; faLX = -10f; break;
                    case PuppetMotionState.PointSky:
                        armRX = -22f; armRY = -24f; armRZ = 62f; faRX = -8f;
                        armLX = 0f; armLZ = 22f; break;
                    case PuppetMotionState.ClapHappy:
                        float cl = Mathf.Abs(Mathf.Sin(qt * 9.5f));
                        armRX = -14f; armRY = -46f - 12f * cl; armRZ = -14f; faRX = -20f; faRY = -20f;
                        armLX = -14f; armLY = 46f + 12f * cl; armLZ = 14f; faLX = -20f; faLY = 20f; break;
                    case PuppetMotionState.OfferGift:
                        armRX = -20f; armRY = -42f; armRZ = -10f; faRX = -14f; faRY = -14f;
                        armLX = -20f; armLY = 42f; armLZ = 10f; faLX = -14f; faLY = 14f; break;
                    case PuppetMotionState.SadHuddle:
                        armRX = -10f; armRY = -44f; armRZ = -24f; faRX = -28f; faRY = -24f;
                        armLX = -10f; armLY = 44f; armLZ = 24f; faLX = -28f; faLY = 24f; break;
                    case PuppetMotionState.BowThanks:
                        armRX = 8f; armRZ = -22f; armLX = 8f; armLZ = 22f; break;
                }

                if (tripoArmR != null) ApplyActorSpaceBoneDelta(tripoArmR, _tripoArmRRestRot, actorFrame, Quaternion.Euler(armRX, armRY, armRZ));
                if (tripoForearmR != null) ApplyActorSpaceBoneDelta(tripoForearmR, _tripoForearmRRestRot, actorFrame, Quaternion.Euler(faRX, faRY, faRZ));
                if (tripoArmL != null)
                {
                    if (_attachedUmbrellaPivot != null)
                        ApplyActorSpaceBoneDelta(tripoArmL, _tripoArmLRestRot, actorFrame, Quaternion.Euler(0f, 28f, 34f + 2.0f * Mathf.Sin(_stridePhase)));
                    else
                        ApplyActorSpaceBoneDelta(tripoArmL, _tripoArmLRestRot, actorFrame, Quaternion.Euler(armLX, armLY, armLZ));
                }
                if (tripoForearmL != null)
                {
                    if (_attachedUmbrellaPivot != null)
                        ApplyActorSpaceBoneDelta(tripoForearmL, _tripoForearmLRestRot, actorFrame, Quaternion.Euler(0f, 18f, 52f));
                    else
                        ApplyActorSpaceBoneDelta(tripoForearmL, _tripoForearmLRestRot, actorFrame, Quaternion.Euler(faLX, faLY, faLZ));
                }

                SyncTripoUmbrellaSocket();
            }
        }

        private void LateUpdate()
        {
            if (!useCustom3DModel || tripoModelRoot == null) return;
            if (_isDrivingTripoAnimatorClip && _attachedUmbrellaPivot != null && _tripoRestCaptured)
            {
                Transform actorFrame = visualRoot != null ? visualRoot : transform;
                if (tripoArmL != null)
                    ApplyActorSpaceBoneDelta(tripoArmL, _tripoArmLRestRot, actorFrame, Quaternion.Euler(0f, 22f, 26f + 1.8f * Mathf.Sin(_stridePhase)));
                if (tripoForearmL != null)
                    ApplyActorSpaceBoneDelta(tripoForearmL, _tripoForearmLRestRot, actorFrame, Quaternion.Euler(0f, 14f, 38f));
            }
            else if (_isDrivingTripoAnimatorClip && motionState == PuppetMotionState.IdleCraft && tripoHead != null)
            {
                // Gentle downward drafting-table gaze during IdleCraft (zero arm twist!)
                tripoHead.localRotation = tripoHead.localRotation * Quaternion.Euler(7f + 2f * Mathf.Sin(Time.time * 2.2f), 0f, 0f);
            }
            SyncTripoUmbrellaSocket();
        }

        private static void ApplyActorSpaceBoneDelta(Transform bone, Quaternion restLocalRot, Transform actorFrame, Quaternion deltaActorRot)
        {
            if (bone == null || bone.parent == null || actorFrame == null) return;
            Quaternion frameRot = actorFrame.rotation;
            Quaternion deltaWorldRot = frameRot * deltaActorRot * Quaternion.Inverse(frameRot);
            Quaternion parentWorldRot = bone.parent.rotation;
            Quaternion targetWorldRot = deltaWorldRot * (parentWorldRot * restLocalRot);
            bone.localRotation = Quaternion.Inverse(parentWorldRot) * targetWorldRot;
        }

        private void SyncTripoUmbrellaSocket()
        {
            if (!useCustom3DModel || umbrellaSocket == null) return;
            if (tripoHandL != null && umbrellaSocket.parent != null)
            {
                umbrellaSocket.localPosition = umbrellaSocket.parent.InverseTransformPoint(tripoHandL.position) + tripoHandUmbrellaOffset;
            }
            else
            {
                umbrellaSocket.localPosition = customUmbrellaHandLocalPos;
            }
        }
    }
}
