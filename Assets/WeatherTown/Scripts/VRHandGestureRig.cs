using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.XR;
using UnityEngine.XR.Hands;
using XrInputDevice = UnityEngine.XR.InputDevice;
using XrCommonUsages = UnityEngine.XR.CommonUsages;

namespace WeatherTown
{
    public struct UnifiedAimHitResult
    {
        public bool hasHit;
        public float distance;
        public Vector3 pointWorld;
        public Vector3 normalWorld;
        public Collider collider;
    }

    public enum VRGesturePose
    {
        OpenPalm = 0,
        PinchGrab = 1,
        IndexPoke = 2,
        PalmSwipe = 3
    }

    /// <summary>
    /// Unified VR hand gesture & grab input layer.
    /// - In real XR headsets (OpenXR / PICO): reads LeftHand/RightHand controller transforms, grip/trigger pinch, and lateral swipe velocity.
    /// - In PC 1st-person VR preview mode: renders an articulated stylized miniature-theatre 3D hand controlled by mouse + scroll depth + left-pinch/grab + fast swipe + 1-4/G gesture preview.
    /// </summary>
    public class VRHandGestureRig : MonoBehaviour
    {
        public bool IsXrActive => XRSettings.isDeviceActive;
        public bool IsHandActiveAndVisible { get; private set; }
        public Vector3 ActiveHandWorldPos { get; private set; }
        public Vector3 ActiveHandStageLocalPos { get; private set; }
        public Vector3 ActiveHandStageVelocity { get; private set; }
        public VRGesturePose CurrentPose { get; private set; } = VRGesturePose.OpenPalm;
        public bool IsPinchingOrGrabbing { get; private set; }
        public bool JustPinchedThisFrame { get; private set; }
        public bool JustReleasedThisFrame { get; private set; }
        public bool JustSwipedThisFrame { get; private set; }
        public Vector3 LastSwipeDirStage { get; private set; }
        public float SwipeSpeedStage { get; private set; }
        public bool IsOpenPalmSummoning { get; private set; }
        public bool JustClappedThisFrame { get; private set; }
        public Vector3 ReleaseVelocityStage { get; private set; }
        public bool IsGrabOccupied { get; set; }
        public float ReachDepthWorld { get; private set; } = 2.65f;
        public bool AllowFreeSandboxHand { get; set; } = true;
        public Vector2 CurrentMouseScreenPos { get; private set; }
        public bool IsPointerOverTopUi { get; private set; }
        public bool IsPointerOverVrMenu { get; set; }
        public Ray ActiveAimRayWorld { get; private set; }
        public bool HasActiveAimRay { get; private set; }
        public UnifiedAimHitResult CurrentAimHit { get; private set; }
        public bool IsHandInCloseTableReach { get; private set; }
        public Ray LeftAimRayWorld { get; private set; }
        public bool HasLeftAimRay { get; private set; }
        public Vector3 LeftHandWorldPos { get; private set; }
        public Vector3 RightHandWorldPos { get; private set; }
        public Vector3 LeftHandStagePos { get; private set; }
        public Vector3 RightHandStagePos { get; private set; }
        public bool IsLeftHandGrabbing { get; private set; }
        public bool IsRightHandGrabbing { get; private set; }
        public float LeftTriggerValue { get; private set; }
        public float RightTriggerValue { get; private set; }
        public bool IsRightHandActive { get; private set; } = true;

        // Classic articulated 3D Left & Right Physics VR Hands + smart aim laser for standalone Quest 3 / PICO
        private GameObject _xrVisRoot;
        private VRPhysicsHand _xrLeftPhysHand;
        private VRPhysicsHand _xrRightPhysHand;
        private LineRenderer _xrAimLine;
        private Transform _xrAimDot;
        private Material _xrRayMat;
        private Mesh _xrSphereMesh;
        private bool _xrVisBuilt;

        private Transform _stageRoot;
        private ObserverCharacterController _observerController;
        private HangingPaperOrnamentsMotion _ornamentsMotion;
        private FireflySwarmController _fireflySwarm;
        private bool _auditForceHide;

        // Real XR references & input actions (use OpenXR /input/aim/pose pointerPosition & pointerRotation!)
        private Transform _xrLeftHand;
        private Transform _xrRightHand;
        private InputAction _xrLeftPinch;
        private InputAction _xrRightPinch;
        private InputAction _xrLeftAimPos;
        private InputAction _xrLeftAimRot;
        private InputAction _xrRightAimPos;
        private InputAction _xrRightAimRot;
        private InputAction _xrLeftGripPos;
        private InputAction _xrLeftGripRot;
        private InputAction _xrRightGripPos;
        private InputAction _xrRightGripRot;
        private bool _xrPreferLeftHand;
        private bool _prevPinching;
        private Vector3 _prevHandStagePos;
        private bool _hasPrevHandPos;
        private float _swipeCooldown;
        private float _swipePoseTimer;
        private float _palmStillTimer;
        private float _clapCooldown;
        private float _prevBothPalmsDist = 99f;
        private bool _xrLeftBarePinch;
        private bool _xrRightBarePinch;
        private float _nextHandSubsystemProbeTime;
        private bool _loggedHandPoseSource;
        private StageFrontConsoleController _frontConsole;
        private VRStandaloneController _vrStandalone;
        private readonly List<XRHandSubsystem> _handSubsystems = new List<XRHandSubsystem>(2);
        private XRHandSubsystem _xrHandSubsystem;
        private bool _auditClapQueued;
        private bool _auditPalmSummonActive;

        // Story / context hints
        private bool _storyModeActive;
        private VRGesturePose _suggestedPose = VRGesturePose.OpenPalm;
        private bool _hasSuggestedPose;
        private bool _hasMagneticTarget;
        private Vector3 _magneticTargetStagePos;
        private VRGesturePose? _manualTestPoseOverride;
        private float _manualPoseTimer;

        // Audit deterministic override
        private bool _auditOverrideActive;
        private bool _auditHandVisible;
        private Vector3 _auditTargetStagePos;
        private VRGesturePose _auditPose;

        // PC 3D stylized articulated hand hierarchy
        private GameObject _pcHandRoot;
        private Transform _wristPivot;
        private Transform _palmPivot;
        private Transform[] _fingerProx = new Transform[5]; // 0=Thumb, 1=Index, 2=Middle, 3=Ring, 4=Pinky
        private Transform[] _fingerDist = new Transform[5];
        private Transform _fingertipHalo;
        private Material _handPaperMat;
        private Material _handCuffMat;
        private Material _handGlowMat;
        private Mesh _boxMesh;
        private Mesh _haloRingMesh;
        private bool _pcHandBuilt;

        // Smooth finger curl state (0=straight, 1=curled)
        private readonly float[] _curProxCurl = new float[5];
        private readonly float[] _curDistCurl = new float[5];
        private float _curThumbOppose;
        private Vector3 _smoothHandWorldPos;
        private bool _smoothPosInit;
        private Vector2 _prevMousePos;
        private bool _hasPrevMousePos;

        private void Awake()
        {
            _stageRoot = transform;
        }

        private void OnEnable()
        {
            _xrLeftPinch = new InputAction("XrLeftPinch", InputActionType.Button);
            _xrLeftPinch.AddBinding("<XRController>{LeftHand}/triggerPressed");
            _xrLeftPinch.AddBinding("<XRController>{LeftHand}/gripPressed");
            _xrLeftPinch.Enable();

            _xrRightPinch = new InputAction("XrRightPinch", InputActionType.Button);
            _xrRightPinch.AddBinding("<XRController>{RightHand}/triggerPressed");
            _xrRightPinch.AddBinding("<XRController>{RightHand}/gripPressed");
            _xrRightPinch.Enable();

            // True OpenXR Aim Pose (points dead-straight forward along Quest 3 Touch Plus & PICO trigger pointer!)
            _xrLeftAimPos = new InputAction("XrLeftAimPos", InputActionType.Value, "<XRController>{LeftHand}/pointerPosition");
            _xrLeftAimPos.Enable();
            _xrLeftAimRot = new InputAction("XrLeftAimRot", InputActionType.Value, "<XRController>{LeftHand}/pointerRotation");
            _xrLeftAimRot.Enable();
            _xrRightAimPos = new InputAction("XrRightAimPos", InputActionType.Value, "<XRController>{RightHand}/pointerPosition");
            _xrRightAimPos.Enable();
            _xrRightAimRot = new InputAction("XrRightAimRot", InputActionType.Value, "<XRController>{RightHand}/pointerRotation");
            _xrRightAimRot.Enable();

            // True OpenXR Grip Pose (hardware-calibrated palm grip handle pose for 1:1 natural 3D VR hand alignment!)
            _xrLeftGripPos = new InputAction("XrLeftGripPos", InputActionType.Value, "<XRController>{LeftHand}/devicePosition");
            _xrLeftGripPos.Enable();
            _xrLeftGripRot = new InputAction("XrLeftGripRot", InputActionType.Value, "<XRController>{LeftHand}/deviceRotation");
            _xrLeftGripRot.Enable();
            _xrRightGripPos = new InputAction("XrRightGripPos", InputActionType.Value, "<XRController>{RightHand}/devicePosition");
            _xrRightGripPos.Enable();
            _xrRightGripRot = new InputAction("XrRightGripRot", InputActionType.Value, "<XRController>{RightHand}/deviceRotation");
            _xrRightGripRot.Enable();
        }

        private void OnDisable()
        {
            if (_xrLeftPinch != null) { _xrLeftPinch.Disable(); _xrLeftPinch.Dispose(); _xrLeftPinch = null; }
            if (_xrRightPinch != null) { _xrRightPinch.Disable(); _xrRightPinch.Dispose(); _xrRightPinch = null; }
            if (_xrLeftAimPos != null) { _xrLeftAimPos.Disable(); _xrLeftAimPos.Dispose(); _xrLeftAimPos = null; }
            if (_xrLeftAimRot != null) { _xrLeftAimRot.Disable(); _xrLeftAimRot.Dispose(); _xrLeftAimRot = null; }
            if (_xrRightAimPos != null) { _xrRightAimPos.Disable(); _xrRightAimPos.Dispose(); _xrRightAimPos = null; }
            if (_xrRightAimRot != null) { _xrRightAimRot.Disable(); _xrRightAimRot.Dispose(); _xrRightAimRot = null; }
            if (_xrLeftGripPos != null) { _xrLeftGripPos.Disable(); _xrLeftGripPos.Dispose(); _xrLeftGripPos = null; }
            if (_xrLeftGripRot != null) { _xrLeftGripRot.Disable(); _xrLeftGripRot.Dispose(); _xrLeftGripRot = null; }
            if (_xrRightGripPos != null) { _xrRightGripPos.Disable(); _xrRightGripPos.Dispose(); _xrRightGripPos = null; }
            if (_xrRightGripRot != null) { _xrRightGripRot.Disable(); _xrRightGripRot.Dispose(); _xrRightGripRot = null; }
            if (_pcHandRoot != null) _pcHandRoot.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_pcHandRoot != null) Destroy(_pcHandRoot);
            if (_xrVisRoot != null) Destroy(_xrVisRoot);
            if (_xrRayMat != null) Destroy(_xrRayMat);
            if (_xrSphereMesh != null) Destroy(_xrSphereMesh);
            if (_boxMesh != null) Destroy(_boxMesh);
            if (_haloRingMesh != null) Destroy(_haloRingMesh);
            if (_handPaperMat != null) Destroy(_handPaperMat);
            if (_handCuffMat != null) Destroy(_handCuffMat);
            if (_handGlowMat != null) Destroy(_handGlowMat);
        }

        private void EnsureReferences()
        {
            if (_stageRoot == null) _stageRoot = transform;
            if (_observerController == null) _observerController = FindFirstObjectByType<ObserverCharacterController>();
            if (_ornamentsMotion == null && _stageRoot != null)
            {
                _ornamentsMotion = _stageRoot.GetComponentInChildren<HangingPaperOrnamentsMotion>(true);
            }
            if (_fireflySwarm == null && _stageRoot != null)
            {
                _fireflySwarm = _stageRoot.GetComponentInChildren<FireflySwarmController>(true);
            }
            if (XRSettings.isDeviceActive)
            {
                if (_xrLeftHand == null)
                {
                    var go = GameObject.Find("LeftHand Controller");
                    if (go != null) _xrLeftHand = go.transform;
                }
                if (_xrRightHand == null)
                {
                    var go = GameObject.Find("RightHand Controller");
                    if (go != null) _xrRightHand = go.transform;
                }
            }
        }

        public void SetAuditForceHidden(bool hidden)
        {
            _auditForceHide = hidden;
            if (hidden && _pcHandRoot != null) _pcHandRoot.SetActive(false);
            if (hidden) _fireflySwarm?.SetHandAttractor(false, Vector3.zero, Vector3.zero, false);
        }

        public void SetStoryModeActive(bool active)
        {
            _storyModeActive = active;
            if (!active)
            {
                _hasMagneticTarget = false;
                _hasSuggestedPose = false;
                _manualTestPoseOverride = null;
                if (!AllowFreeSandboxHand && _pcHandRoot != null) _pcHandRoot.SetActive(false);
            }
        }

        public void SetSuggestedContextPose(VRGesturePose pose, Vector3? magneticTargetStagePos)
        {
            _suggestedPose = pose;
            _hasSuggestedPose = true;
            if (magneticTargetStagePos.HasValue)
            {
                _hasMagneticTarget = true;
                _magneticTargetStagePos = magneticTargetStagePos.Value;
            }
            else
            {
                _hasMagneticTarget = false;
            }
        }

        public void SetAuditHandPose(bool visible, Vector3 targetStageLocalPos, VRGesturePose pose)
        {
            EnsureReferences();
            _auditOverrideActive = true;
            _auditHandVisible = visible;
            _auditTargetStagePos = targetStageLocalPos;
            _auditPose = pose;
            ApplyAuditHandImmediate();
        }

        public void TriggerAuditClap()
        {
            _auditClapQueued = true;
        }

        public void SetAuditPalmSummon(bool active, Vector3 stageLocalPos)
        {
            _auditPalmSummonActive = active;
            if (active)
            {
                SetAuditHandPose(true, stageLocalPos, VRGesturePose.OpenPalm);
                IsOpenPalmSummoning = true;
            }
            else
            {
                IsOpenPalmSummoning = false;
            }
        }

        public void ClearAuditHandOverride()
        {
            _auditOverrideActive = false;
            _auditHandVisible = false;
            _auditPalmSummonActive = false;
            IsOpenPalmSummoning = false;
            if (!_storyModeActive && _pcHandRoot != null)
            {
                _pcHandRoot.SetActive(false);
            }
        }

        private void Update()
        {
            EnsureReferences();
            float dt = Mathf.Max(0.0005f, Time.deltaTime);

            JustPinchedThisFrame = false;
            JustReleasedThisFrame = false;
            JustSwipedThisFrame = false;
            JustClappedThisFrame = false;
            if (_auditClapQueued)
            {
                JustClappedThisFrame = true;
                _auditClapQueued = false;
            }
            if (_swipeCooldown > 0f) _swipeCooldown -= dt;
            if (_swipePoseTimer > 0f) _swipePoseTimer -= dt;
            if (_clapCooldown > 0f) _clapCooldown -= dt;
            if (_manualPoseTimer > 0f)
            {
                _manualPoseTimer -= dt;
                if (_manualPoseTimer <= 0f) _manualTestPoseOverride = null;
            }

            if (_auditOverrideActive)
            {
                ApplyAuditHandImmediate();
                IsOpenPalmSummoning = _auditPalmSummonActive;
                return;
            }

            if (XRSettings.isDeviceActive)
            {
                UpdateRealXrInput(dt);
                if (_pcHandRoot != null && _pcHandRoot.activeSelf) _pcHandRoot.SetActive(false);
                return;
            }

            UpdatePcSimulatedHand(dt);
        }

        public void SendHapticPulse(float amplitude = 0.25f, float duration = 0.055f)
        {
            SendHapticPulseForNode(IsRightHandActive ? XRNode.RightHand : XRNode.LeftHand, amplitude, duration);
        }

        public void SendHapticPulseForNode(XRNode node, float amplitude = 0.25f, float duration = 0.055f)
        {
            if (!XRSettings.isDeviceActive) return;
            XrInputDevice dev = InputDevices.GetDeviceAtXRNode(node);
            if (dev.isValid && dev.TryGetHapticCapabilities(out HapticCapabilities caps) && caps.supportsImpulse)
            {
                dev.SendHapticImpulse(0u, Mathf.Clamp01(amplitude), Mathf.Clamp(duration, 0.01f, 0.25f));
            }
        }

        /// <summary>
        /// Unified VR target check: accepts EITHER direct hand proximity OR active controller/bare-hand aim ray!
        /// Allows comfortable seated/standing reach of high moons, clouds, stars, windmills & story beacons.
        /// </summary>
        public bool TryAimNearStagePoint(Vector3 targetStagePos, float maxDirectDistStage, float maxRayAngleDeg = 7.5f, float maxRayWorldDist = 8.0f)
        {
            if (Vector3.Distance(ActiveHandStageLocalPos, targetStagePos) <= maxDirectDistStage)
                return true;
            if (!HasActiveAimRay || _stageRoot == null) return false;
            Vector3 targetW = _stageRoot.TransformPoint(targetStagePos);
            Vector3 toTarget = targetW - ActiveAimRayWorld.origin;
            float distW = toTarget.magnitude;
            if (distW < 0.02f || distW > maxRayWorldDist) return false;
            float angle = Vector3.Angle(ActiveAimRayWorld.direction, toTarget / distW);
            return angle <= maxRayAngleDeg;
        }

        private void EnsureXrVisualsBuilt()
        {
            if (_xrVisBuilt) return;
            _xrVisBuilt = true;
            var tmpSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _xrSphereMesh = Instantiate(tmpSphere.GetComponent<MeshFilter>().sharedMesh);
            Destroy(tmpSphere);

            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _xrRayMat = new Material(sh) { name = "VR_HandAimRay_Mat" };
            if (_xrRayMat.HasProperty("_BaseColor")) _xrRayMat.SetColor("_BaseColor", new Color(1.0f, 0.84f, 0.44f, 0.85f));
            if (_xrRayMat.HasProperty("_Color")) _xrRayMat.SetColor("_Color", new Color(1.0f, 0.84f, 0.44f, 0.85f));

            _xrVisRoot = new GameObject("VR_StandaloneHandVisuals");

            // Item 4: Dual articulated 5-finger 3D VR Hands with kinematic Rigidbodies + physical scene collision!
            var leftHandGo = new GameObject("VR_PhysicsHand_Left");
            leftHandGo.transform.SetParent(_xrVisRoot.transform, false);
            _xrLeftPhysHand = leftHandGo.AddComponent<VRPhysicsHand>();
            _xrLeftPhysHand.Initialize(isLeft: true, _stageRoot, this);

            var rightHandGo = new GameObject("VR_PhysicsHand_Right");
            rightHandGo.transform.SetParent(_xrVisRoot.transform, false);
            _xrRightPhysHand = rightHandGo.AddComponent<VRPhysicsHand>();
            _xrRightPhysHand.Initialize(isLeft: false, _stageRoot, this);

            _xrAimDot = CreateXrHandOrb("VR_AimReticleDot", _xrVisRoot.transform, 0.013f);

            var lineGo = new GameObject("VR_AimLaser");
            lineGo.transform.SetParent(_xrVisRoot.transform, false);
            _xrAimLine = lineGo.AddComponent<LineRenderer>();
            _xrAimLine.useWorldSpace = true;
            _xrAimLine.positionCount = 2;
            _xrAimLine.startWidth = 0.0034f;
            _xrAimLine.endWidth = 0.0014f;
            _xrAimLine.sharedMaterial = _xrRayMat;
            _xrAimLine.startColor = new Color(1.0f, 0.88f, 0.56f, 0.45f);
            _xrAimLine.endColor = new Color(1.0f, 0.84f, 0.46f, 0.08f);
            _xrAimLine.shadowCastingMode = ShadowCastingMode.Off;
            _xrAimLine.receiveShadows = false;
        }

        private Transform CreateXrHandOrb(string orbName, Transform parent, float scale)
        {
            var go = new GameObject(orbName);
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = _xrSphereMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _xrRayMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go.transform;
        }

        private void UpdateRealXrInput(float dt)
        {
            EnsureXrVisualsBuilt();
            IsHandActiveAndVisible = _storyModeActive || AllowFreeSandboxHand;
            IsOpenPalmSummoning = false;
            HasActiveAimRay = false;

            Transform originTf = Camera.main != null ? Camera.main.transform.parent : null;
            Vector3 ToWorld(Vector3 localP) => originTf != null ? originTf.TransformPoint(localP) : localP;
            Quaternion ToWorldRot(Quaternion localR) => originTf != null ? originTf.rotation * localR : localR;

            // 1. Try OpenXR Bare-Hand Tracking (Quest 3 & PICO 4/4 Ultra XR Hands) — throttled to once every 2.0s when absent (0 GC/frame)
            if ((_xrHandSubsystem == null || !_xrHandSubsystem.running) && Time.unscaledTime >= _nextHandSubsystemProbeTime)
            {
                _nextHandSubsystemProbeTime = Time.unscaledTime + 2.0f;
                _handSubsystems.Clear();
                SubsystemManager.GetSubsystems(_handSubsystems);
                for (int i = 0; i < _handSubsystems.Count; i++)
                {
                    if (_handSubsystems[i] != null && _handSubsystems[i].running)
                    {
                        _xrHandSubsystem = _handSubsystems[i];
                        break;
                    }
                }
            }

            bool usedBareHands = false;
            bool pinchNow = false;
            bool bareIndexPoke = false;
            bool barePalmUp = false;
            Vector3 leftPosW = Vector3.zero, rightPosW = Vector3.zero;
            Quaternion leftHandRotW = Quaternion.identity, rightHandRotW = Quaternion.identity;
            float leftTrigVal = 0f, leftGripVal = 0f, leftThumbTouch = 0f;
            float rightTrigVal = 0f, rightGripVal = 0f, rightThumbTouch = 0f;
            bool leftVis = false, rightVis = false;
            Vector3 aimOriginW = Vector3.zero, aimDirW = Vector3.forward;
            HasLeftAimRay = false;
            IsLeftHandGrabbing = false;
            IsRightHandGrabbing = false;

            if (_xrHandSubsystem != null && _xrHandSubsystem.running)
            {
                XRHand rHand = _xrHandSubsystem.rightHand;
                XRHand lHand = _xrHandSubsystem.leftHand;
                bool rTracked = rHand.isTracked;
                bool lTracked = lHand.isTracked;

                if (rTracked || lTracked)
                {
                    usedBareHands = true;
                    if (rTracked && rHand.GetJoint(XRHandJointID.Palm).TryGetPose(out Pose rPalmPose))
                    {
                        rightPosW = ToWorld(rPalmPose.position);
                        rightHandRotW = ToWorldRot(rPalmPose.rotation);
                        rightVis = true;
                    }
                    else if (rTracked && rHand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out Pose rTipP))
                    {
                        rightPosW = ToWorld(rTipP.position);
                        rightVis = true;
                    }
                    if (lTracked && lHand.GetJoint(XRHandJointID.Palm).TryGetPose(out Pose lPalmPose))
                    {
                        leftPosW = ToWorld(lPalmPose.position);
                        leftHandRotW = ToWorldRot(lPalmPose.rotation);
                        leftVis = true;
                    }
                    else if (lTracked && lHand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out Pose lTipP))
                    {
                        leftPosW = ToWorld(lTipP.position);
                        leftVis = true;
                    }

                    // Two-hand clap detection
                    if (rTracked && lTracked &&
                        rHand.GetJoint(XRHandJointID.Palm).TryGetPose(out Pose rPalm) &&
                        lHand.GetJoint(XRHandJointID.Palm).TryGetPose(out Pose lPalm))
                    {
                        float dist = Vector3.Distance(ToWorld(rPalm.position), ToWorld(lPalm.position));
                        float closingSpeed = (_prevBothPalmsDist - dist) / dt;
                        if (dist < 0.115f && closingSpeed > 0.55f && _clapCooldown <= 0f)
                        {
                            JustClappedThisFrame = true;
                            _clapCooldown = 1.25f;
                        }
                        _prevBothPalmsDist = dist;
                    }
                    else
                    {
                        _prevBothPalmsDist = 99f;
                    }

                    bool rPinch = CheckBareHandPinch(rHand, rTracked, _xrRightBarePinch);
                    bool lPinch = CheckBareHandPinch(lHand, lTracked, _xrLeftBarePinch);
                    _xrRightBarePinch = rPinch;
                    _xrLeftBarePinch = lPinch;
                    IsLeftHandGrabbing = lPinch;
                    IsRightHandGrabbing = rPinch;
                    leftTrigVal = lPinch ? 0.9f : 0.1f;
                    rightTrigVal = rPinch ? 0.9f : 0.1f;
                    LeftTriggerValue = leftTrigVal;
                    RightTriggerValue = rightTrigVal;
                    leftGripVal = lPinch ? 0.7f : 0.1f;
                    rightGripVal = rPinch ? 0.7f : 0.1f;
                    bool pickLeft = (lPinch && !rPinch) || (!rTracked && lTracked);
                    IsRightHandActive = !pickLeft;
                    XRHand activeHand = pickLeft ? lHand : rHand;
                    pinchNow = rPinch || lPinch;

                    if (activeHand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out Pose idxPose) &&
                        activeHand.GetJoint(XRHandJointID.Palm).TryGetPose(out Pose palmPose))
                    {
                        Vector3 tipW = ToWorld(idxPose.position);
                        Vector3 palmW = ToWorld(palmPose.position);
                        ActiveHandWorldPos = pinchNow ? Vector3.Lerp(tipW, palmW, 0.35f) : tipW;
                        ActiveHandStageLocalPos = _stageRoot != null
                            ? _stageRoot.InverseTransformPoint(ActiveHandWorldPos)
                            : ActiveHandWorldPos;

                        aimOriginW = tipW;
                        if (activeHand.GetJoint(XRHandJointID.IndexProximal).TryGetPose(out Pose idxProxPose))
                        {
                            Vector3 proxW = ToWorld(idxProxPose.position);
                            aimDirW = (tipW - proxW).sqrMagnitude > 1e-5f ? (tipW - proxW).normalized : ToWorldRot(palmPose.rotation) * Vector3.forward;
                        }
                        else
                        {
                            aimDirW = (tipW - palmW).sqrMagnitude > 1e-5f ? (tipW - palmW).normalized : ToWorldRot(palmPose.rotation) * Vector3.forward;
                        }
                        ActiveAimRayWorld = new Ray(aimOriginW, aimDirW);
                        HasActiveAimRay = true;

                        if (!pinchNow && activeHand.GetJoint(XRHandJointID.MiddleTip).TryGetPose(out Pose midPose))
                        {
                            float idxExt = Vector3.Distance(idxPose.position, palmPose.position);
                            float midExt = Vector3.Distance(midPose.position, palmPose.position);
                            if (idxExt > 0.085f && midExt < 0.068f) bareIndexPoke = true;
                        }
                        Quaternion palmWRot = ToWorldRot(palmPose.rotation);
                        Vector3 palmNormalUp = -(palmWRot * Vector3.up);
                        if (!pinchNow && !bareIndexPoke && Vector3.Dot(palmNormalUp, Vector3.up) > 0.45f)
                        {
                            barePalmUp = true;
                        }
                    }
                }
            }

            if (!usedBareHands)
            {
                // OpenXR Aim Pose (pointerPosition/pointerRotation) first -> dead-straight forward on Quest 3 Touch Plus & PICO!
                XrInputDevice leftDev = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
                XrInputDevice rightDev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);

                bool leftDown = _xrLeftPinch != null && _xrLeftPinch.IsPressed();
                bool rightDown = _xrRightPinch != null && _xrRightPinch.IsPressed();
                if (leftDev.isValid)
                {
                    if (leftDev.TryGetFeatureValue(XrCommonUsages.trigger, out float ltv)) leftTrigVal = ltv;
                    if (leftDev.TryGetFeatureValue(XrCommonUsages.grip, out float lgv)) leftGripVal = lgv;
                    if (leftDev.TryGetFeatureValue(XrCommonUsages.primaryTouch, out bool lpt) && lpt) leftThumbTouch = 1f;
                    if (leftDev.TryGetFeatureValue(XrCommonUsages.primary2DAxisTouch, out bool lat) && lat) leftThumbTouch = 1f;
                    if (leftTrigVal > 0.68f || (leftDev.TryGetFeatureValue(XrCommonUsages.triggerButton, out bool lt) && lt)) { leftDown = true; leftTrigVal = Mathf.Max(leftTrigVal, 0.95f); }
                    if (leftGripVal > 0.68f || (leftDev.TryGetFeatureValue(XrCommonUsages.gripButton, out bool lg) && lg)) { leftDown = true; leftGripVal = Mathf.Max(leftGripVal, 0.95f); }
                }
                if (rightDev.isValid)
                {
                    if (rightDev.TryGetFeatureValue(XrCommonUsages.trigger, out float rtv)) rightTrigVal = rtv;
                    if (rightDev.TryGetFeatureValue(XrCommonUsages.grip, out float rgv)) rightGripVal = rgv;
                    if (rightDev.TryGetFeatureValue(XrCommonUsages.primaryTouch, out bool rpt) && rpt) rightThumbTouch = 1f;
                    if (rightDev.TryGetFeatureValue(XrCommonUsages.primary2DAxisTouch, out bool rat) && rat) rightThumbTouch = 1f;
                    if (rightTrigVal > 0.68f || (rightDev.TryGetFeatureValue(XrCommonUsages.triggerButton, out bool rt) && rt)) { rightDown = true; rightTrigVal = Mathf.Max(rightTrigVal, 0.95f); }
                    if (rightGripVal > 0.68f || (rightDev.TryGetFeatureValue(XrCommonUsages.gripButton, out bool rg) && rg)) { rightDown = true; rightGripVal = Mathf.Max(rightGripVal, 0.95f); }
                }
                IsLeftHandGrabbing = leftDown;
                IsRightHandGrabbing = rightDown;
                LeftTriggerValue = leftTrigVal;
                RightTriggerValue = rightTrigVal;

                // #5 True 1:1 Meta Quest 3 Touch Plus & PICO 4 Hand + Laser Alignment:
                // - OpenXR Aim Pose (`pointerRotation`) is factory-calibrated so +Z points dead-straight along the user's outstretched index finger & laser ray!
                // - OpenXR Grip Pose (`devicePosition`) sits 1:1 at the physical palm grip center (while `deviceRotation` tilts ~36° upward along the handle!).
                // Therefore: anchor palm POSITION on Grip Pose (1:1 physical palm), orient hand ROTATION from Aim Pose (+ natural ±62° handshake roll),
                // and shoot the on-demand Trigger Laser strictly along Aim Pose +Z from the virtual index fingertip — ZERO pitch mismatch!
                Quaternion leftAimToHand = Quaternion.Euler(-4f, 0f, 62f);
                Quaternion rightAimToHand = Quaternion.Euler(-4f, 0f, -62f);
                Quaternion leftGripFallbackToHand = Quaternion.Euler(34f, 0f, 62f);
                Quaternion rightGripFallbackToHand = Quaternion.Euler(34f, 0f, -62f);
                Vector3 handPalmToWristLocal = new Vector3(0f, -0.010f, -0.088f);

                Vector3 leftAimPosW = Vector3.zero, rightAimPosW = Vector3.zero;
                Quaternion leftRotW = Quaternion.identity, rightRotW = Quaternion.identity;
                bool leftHasAimRot = false, rightHasAimRot = false;
                bool leftHasGripPose = false, rightHasGripPose = false;

                // A. Read OpenXR Aim Pose (factory-calibrated forward pointer axis for BOTH hand orientation & on-demand trigger laser!)
                if (_xrLeftAimPos != null && _xrLeftAimRot != null)
                {
                    Vector3 ap = _xrLeftAimPos.ReadValue<Vector3>();
                    Quaternion ar = _xrLeftAimRot.ReadValue<Quaternion>();
                    if (ap.sqrMagnitude > 1e-6f && (ar.x * ar.x + ar.y * ar.y + ar.z * ar.z + ar.w * ar.w) > 0.5f)
                    {
                        leftAimPosW = ToWorld(ap);
                        leftRotW = ToWorldRot(ar);
                        leftHasAimRot = true;
                        LeftAimRayWorld = new Ray(leftAimPosW, (leftRotW * Vector3.forward).normalized);
                        HasLeftAimRay = true;
                    }
                }
                if (_xrRightAimPos != null && _xrRightAimRot != null)
                {
                    Vector3 ap = _xrRightAimPos.ReadValue<Vector3>();
                    Quaternion ar = _xrRightAimRot.ReadValue<Quaternion>();
                    if (ap.sqrMagnitude > 1e-6f && (ar.x * ar.x + ar.y * ar.y + ar.z * ar.z + ar.w * ar.w) > 0.5f)
                    {
                        rightAimPosW = ToWorld(ap);
                        rightRotW = ToWorldRot(ar);
                        rightHasAimRot = true;
                    }
                }

                // B. Read OpenXR Grip Pose for true 1:1 physical palm position (and fallback rotation if Aim Pose unavailable)
                bool ReadGripPose(InputAction posAct, InputAction rotAct, XrInputDevice dev, out Vector3 pOut, out Quaternion rOut)
                {
                    if (posAct != null && rotAct != null)
                    {
                        Vector3 gp = posAct.ReadValue<Vector3>();
                        Quaternion gr = rotAct.ReadValue<Quaternion>();
                        if (gp.sqrMagnitude > 1e-6f && (gr.x * gr.x + gr.y * gr.y + gr.z * gr.z + gr.w * gr.w) > 0.5f)
                        {
                            pOut = gp; rOut = gr; return true;
                        }
                    }
                    if (dev.isValid &&
                        dev.TryGetFeatureValue(XrCommonUsages.devicePosition, out Vector3 dp) && dp.sqrMagnitude > 1e-6f &&
                        dev.TryGetFeatureValue(XrCommonUsages.deviceRotation, out Quaternion dr))
                    {
                        pOut = dp; rOut = dr; return true;
                    }
                    pOut = Vector3.zero; rOut = Quaternion.identity; return false;
                }

                if (ReadGripPose(_xrLeftGripPos, _xrLeftGripRot, leftDev, out Vector3 lp, out Quaternion lr))
                {
                    Vector3 gripPosW = ToWorld(lp);
                    Quaternion gripRotW = ToWorldRot(lr);
                    if (!leftHasAimRot)
                    {
                        leftRotW = gripRotW * Quaternion.Euler(38f, 0f, 0f);
                        leftHasAimRot = true;
                        LeftAimRayWorld = new Ray(gripPosW, (leftRotW * Vector3.forward).normalized);
                        HasLeftAimRay = true;
                        leftHandRotW = gripRotW * leftGripFallbackToHand;
                    }
                    else
                    {
                        leftHandRotW = leftRotW * leftAimToHand;
                    }
                    leftPosW = gripPosW + leftHandRotW * handPalmToWristLocal;
                    leftVis = true;
                    leftHasGripPose = true;
                }
                if (ReadGripPose(_xrRightGripPos, _xrRightGripRot, rightDev, out Vector3 rp, out Quaternion rr))
                {
                    Vector3 gripPosW = ToWorld(rp);
                    Quaternion gripRotW = ToWorldRot(rr);
                    if (!rightHasAimRot)
                    {
                        rightRotW = gripRotW * Quaternion.Euler(38f, 0f, 0f);
                        rightHasAimRot = true;
                        rightHandRotW = gripRotW * rightGripFallbackToHand;
                    }
                    else
                    {
                        rightHandRotW = rightRotW * rightAimToHand;
                    }
                    rightPosW = gripPosW + rightHandRotW * handPalmToWristLocal;
                    rightVis = true;
                    rightHasGripPose = true;
                }

                // C. Fallback ONLY if Grip Pose unavailable -> anchor directly from Aim Pose
                if (!leftHasGripPose && leftHasAimRot)
                {
                    leftHandRotW = leftRotW * leftAimToHand;
                    leftPosW = leftAimPosW + leftHandRotW * new Vector3(0f, -0.014f, -0.112f);
                    leftVis = true;
                }
                if (!rightHasGripPose && rightHasAimRot)
                {
                    rightHandRotW = rightRotW * rightAimToHand;
                    rightPosW = rightAimPosW + rightHandRotW * new Vector3(0f, -0.014f, -0.112f);
                    rightVis = true;
                }

                if (!leftVis && _xrLeftHand != null)
                {
                    leftRotW = _xrLeftHand.rotation;
                    leftHandRotW = leftRotW * leftAimToHand;
                    leftPosW = _xrLeftHand.position + leftHandRotW * new Vector3(0f, -0.014f, -0.112f);
                    leftVis = true;
                    leftHasAimRot = true;
                    LeftAimRayWorld = new Ray(_xrLeftHand.position, (leftRotW * Vector3.forward).normalized);
                    HasLeftAimRay = true;
                }
                if (!rightVis && _xrRightHand != null)
                {
                    rightRotW = _xrRightHand.rotation;
                    rightHandRotW = rightRotW * rightAimToHand;
                    rightPosW = _xrRightHand.position + rightHandRotW * new Vector3(0f, -0.014f, -0.112f);
                    rightVis = true;
                    rightHasAimRot = true;
                }

                if (!_loggedHandPoseSource && (leftVis || rightVis))
                {
                    _loggedHandPoseSource = true;
                    Debug.Log($"[VRHandPoseAudit] leftGrip={leftHasGripPose} rightGrip={rightHasGripPose} leftAim={leftHasAimRot} rightAim={rightHasAimRot}");
                }

                bool leftTriggerAiming = leftTrigVal > 0.14f;
                bool rightTriggerAiming = rightTrigVal > 0.14f;
                if ((leftDown || leftTriggerAiming) && !rightDown && !rightTriggerAiming && leftVis) _xrPreferLeftHand = true;
                else if ((rightDown || rightTriggerAiming) && !leftDown && !leftTriggerAiming && rightVis) _xrPreferLeftHand = false;
                else if (!rightVis && leftVis) _xrPreferLeftHand = true;
                else if (rightVis && !leftVis) _xrPreferLeftHand = false;

                bool pickLeft = _xrPreferLeftHand && leftVis;
                IsRightHandActive = !pickLeft;

                // Expose both physical hands' positions & velocities
                LeftHandWorldPos = leftVis && _xrLeftPhysHand != null ? _xrLeftPhysHand.IndexTipWorldPos : leftPosW;
                RightHandWorldPos = rightVis && _xrRightPhysHand != null ? _xrRightPhysHand.IndexTipWorldPos : rightPosW;
                LeftHandStagePos = _stageRoot != null ? _stageRoot.InverseTransformPoint(LeftHandWorldPos) : LeftHandWorldPos;
                RightHandStagePos = _stageRoot != null ? _stageRoot.InverseTransformPoint(RightHandWorldPos) : RightHandWorldPos;

                ActiveHandWorldPos = pickLeft ? leftPosW : rightPosW;
                ActiveHandStageLocalPos = _stageRoot != null
                    ? _stageRoot.InverseTransformPoint(ActiveHandWorldPos)
                    : ActiveHandWorldPos;

                bool hasRot = pickLeft ? leftHasAimRot : rightHasAimRot;
                Quaternion chosenRotW = pickLeft ? leftRotW : rightRotW;
                if ((leftVis || rightVis) && hasRot)
                {
                    aimOriginW = pickLeft
                        ? (leftAimPosW.sqrMagnitude > 1e-6f ? leftAimPosW : leftPosW)
                        : (rightAimPosW.sqrMagnitude > 1e-6f ? rightAimPosW : rightPosW);
                    aimDirW = (chosenRotW * Vector3.forward).normalized;
                    ActiveAimRayWorld = new Ray(aimOriginW, aimDirW);
                    HasActiveAimRay = true;
                }
                pinchNow = leftDown || rightDown;
            }

            // Update classic articulated 3D Left & Right Physics VR Hands + smart subtle aim laser
            if (_xrVisRoot != null)
            {
                _xrVisRoot.SetActive(IsHandActiveAndVisible);
                if (_xrLeftPhysHand != null)
                {
                    _xrLeftPhysHand.gameObject.SetActive(leftVis);
                    if (leftVis) _xrLeftPhysHand.UpdatePoseAndPhysics(leftPosW, leftHandRotW, leftTrigVal, leftGripVal, leftThumbTouch, dt);
                }
                if (_xrRightPhysHand != null)
                {
                    _xrRightPhysHand.gameObject.SetActive(rightVis);
                    if (rightVis) _xrRightPhysHand.UpdatePoseAndPhysics(rightPosW, rightHandRotW, rightTrigVal, rightGripVal, rightThumbTouch, dt);
                }
                // Refresh index-tip active world/stage positions after hand pose update for pinpoint grab precision
                if (leftVis && _xrLeftPhysHand != null)
                {
                    LeftHandWorldPos = _xrLeftPhysHand.IndexTipWorldPos;
                    LeftHandStagePos = _stageRoot != null ? _stageRoot.InverseTransformPoint(LeftHandWorldPos) : LeftHandWorldPos;
                }
                if (rightVis && _xrRightPhysHand != null)
                {
                    RightHandWorldPos = _xrRightPhysHand.IndexTipWorldPos;
                    RightHandStagePos = _stageRoot != null ? _stageRoot.InverseTransformPoint(RightHandWorldPos) : RightHandWorldPos;
                }
                if (!usedBareHands)
                {
                    ActiveHandWorldPos = IsRightHandActive ? RightHandWorldPos : LeftHandWorldPos;
                    ActiveHandStageLocalPos = IsRightHandActive ? RightHandStagePos : LeftHandStagePos;
                }

                // Unified single fingertip ray & single Physics.Raycast result shared by visual beam and interaction commits!
                CurrentAimHit = default;
                IsHandInCloseTableReach = false;
                if (HasActiveAimRay)
                {
                    Vector3 unifiedStart = ActiveHandWorldPos.sqrMagnitude > 1e-6f ? ActiveHandWorldPos : ActiveAimRayWorld.origin;
                    ActiveAimRayWorld = new Ray(unifiedStart, ActiveAimRayWorld.direction);

                    if (_frontConsole == null) _frontConsole = FindFirstObjectByType<StageFrontConsoleController>();
                    bool nearFrontConsole = _frontConsole != null && _frontConsole.IsHandNearConsole(unifiedStart, 0.24f);
                    bool nearStageInterior = _stageRoot != null &&
                                             ActiveHandStageLocalPos.y > -2.2f && ActiveHandStageLocalPos.y < 14.5f &&
                                             new Vector2(ActiveHandStageLocalPos.x, ActiveHandStageLocalPos.z + 1.35f).magnitude < 16.0f;
                    IsHandInCloseTableReach = nearFrontConsole || nearStageInterior;

                    if (Physics.Raycast(ActiveAimRayWorld, out RaycastHit rh, 6.0f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        CurrentAimHit = new UnifiedAimHitResult
                        {
                            hasHit = true,
                            distance = rh.distance,
                            pointWorld = rh.point,
                            normalWorld = rh.normal,
                            collider = rh.collider
                        };
                    }
                }

                if (_xrAimLine != null)
                {
                    // #4 STRICT SINGLE TRIGGER-ONLY ON-DEMAND LASER:
                    // Hidden 100% by default (and hidden when gripping!), appears ONLY while squeezing Trigger (> 0.16)
                    // when not holding an object, OR automatically while the B/Y World-Space VR Menu is open!
                    if (_vrStandalone == null) _vrStandalone = FindFirstObjectByType<VRStandaloneController>();
                    bool vrMenuOpen = _vrStandalone != null && _vrStandalone.IsVrMenuOpen;
                    float activeTrigVal = IsRightHandActive ? rightTrigVal : leftTrigVal;
                    float activeGripVal = IsRightHandActive ? rightGripVal : leftGripVal;
                    bool triggerHeldForLaser = activeTrigVal > 0.16f && activeGripVal < 0.55f;
                    bool showRay = HasActiveAimRay && (vrMenuOpen || IsPointerOverVrMenu || (triggerHeldForLaser && !IsGrabOccupied));
                    _xrAimLine.enabled = showRay;
                    if (showRay)
                    {
                        float rayLen = CurrentAimHit.hasHit ? Mathf.Clamp(CurrentAimHit.distance, 0.08f, 4.5f) : 2.6f;
                        Vector3 endPt = ActiveAimRayWorld.GetPoint(rayLen);
                        _xrAimLine.SetPosition(0, ActiveAimRayWorld.origin);
                        _xrAimLine.SetPosition(1, endPt);
                        if (_xrAimDot != null)
                        {
                            _xrAimDot.gameObject.SetActive(true);
                            _xrAimDot.position = endPt;
                            _xrAimDot.localScale = Vector3.one * (pinchNow ? 0.018f : 0.012f);
                        }
                    }
                    else if (_xrAimDot != null) _xrAimDot.gameObject.SetActive(false);
                }
            }

            if (_hasPrevHandPos)
            {
                Vector3 instVel = (ActiveHandStageLocalPos - _prevHandStagePos) / dt;
                ActiveHandStageVelocity = Vector3.Lerp(ActiveHandStageVelocity, instVel, Mathf.Clamp01(dt * 14f));
            }
            _prevHandStagePos = ActiveHandStageLocalPos;
            _hasPrevHandPos = true;

            JustPinchedThisFrame = pinchNow && !_prevPinching;
            JustReleasedThisFrame = !pinchNow && _prevPinching;
            if (JustReleasedThisFrame) ReleaseVelocityStage = ActiveHandStageVelocity;
            IsPinchingOrGrabbing = pinchNow;
            _prevPinching = pinchNow;

            float worldSpeed = ActiveHandStageVelocity.magnitude * (_stageRoot != null ? _stageRoot.lossyScale.x : 1f);
            SwipeSpeedStage = ActiveHandStageVelocity.magnitude;
            if (worldSpeed > 0.65f && _swipeCooldown <= 0f)
            {
                JustSwipedThisFrame = true;
                LastSwipeDirStage = ActiveHandStageVelocity.normalized;
                _swipeCooldown = 0.42f;
                _swipePoseTimer = 0.45f;
            }

            if (barePalmUp && worldSpeed < 0.25f)
            {
                _palmStillTimer += dt;
                if (_palmStillTimer > 0.55f) IsOpenPalmSummoning = true;
            }
            else
            {
                _palmStillTimer = 0f;
            }

            if (IsPinchingOrGrabbing) CurrentPose = VRGesturePose.PinchGrab;
            else if (_swipePoseTimer > 0f) CurrentPose = VRGesturePose.PalmSwipe;
            else if (bareIndexPoke) CurrentPose = VRGesturePose.IndexPoke;
            else if (_hasSuggestedPose) CurrentPose = _suggestedPose;
            else CurrentPose = VRGesturePose.OpenPalm;

            _fireflySwarm?.SetHandAttractor(IsHandActiveAndVisible, ActiveHandStageLocalPos, ActiveHandStageVelocity, JustSwipedThisFrame);
        }

        private static bool CheckBareHandPinch(XRHand hand, bool tracked, bool wasPinching)
        {
            if (!tracked) return false;
            if (hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out Pose idx) &&
                hand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out Pose thm))
            {
                float d = Vector3.Distance(idx.position, thm.position);
                return wasPinching ? (d < 0.042f) : (d < 0.028f);
            }
            return false;
        }

        private void UpdatePcSimulatedHand(float dt)
        {
            Camera cam = Camera.main;
            bool is1P = WeatherTownUserSettings.ViewMode == CameraViewMode.ObserverFirstPerson;
            bool blocked = WeatherTownUserSettings.IsSettingsOpen || WeatherTownUserSettings.IsRebinding;
            bool shouldShow = (_storyModeActive || AllowFreeSandboxHand) && is1P && cam != null && !_auditForceHide;

            IsHandActiveAndVisible = shouldShow;
            if (!shouldShow)
            {
                if (_pcHandRoot != null && _pcHandRoot.activeSelf) _pcHandRoot.SetActive(false);
                _fireflySwarm?.SetHandAttractor(false, Vector3.zero, Vector3.zero, false);
                _prevPinching = false;
                IsPinchingOrGrabbing = false;
                return;
            }

            EnsurePcHandBuilt();
            if (_pcHandRoot != null && !_pcHandRoot.activeSelf) _pcHandRoot.SetActive(true);

            var mouse = Mouse.current;
            var kb = Keyboard.current;

            // Optional explicit PC gesture preview keys while in story mode
            if (!blocked && kb != null)
            {
                if (kb.gKey.wasPressedThisFrame)
                {
                    int next = ((int)CurrentPose + 1) % 4;
                    _manualTestPoseOverride = (VRGesturePose)next;
                    _manualPoseTimer = 1.6f;
                }
            }

            bool inTown = _observerController != null && _observerController.zoneMode == ObserverZoneMode.InsideTown;
            float minDepth = inTown ? 0.48f : 1.35f;
            float maxDepth = inTown ? 1.75f : 4.65f;

            Vector2 mPos = mouse != null ? mouse.position.ReadValue() : new Vector2(Screen.width * 0.55f, Screen.height * 0.45f);
            bool overTopBar = mPos.y > Screen.height - 56f;
            CurrentMouseScreenPos = mPos;
            IsPointerOverTopUi = overTopBar;

            if (!blocked && mouse != null)
            {
                float scrollY = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.01f && !WeatherPropInteractable.IsAnyMouseDragging)
                {
                    ReachDepthWorld = Mathf.Clamp(ReachDepthWorld + Mathf.Sign(scrollY) * (inTown ? 0.10f : 0.22f), minDepth, maxDepth);
                }
            }

            // Compute desired 3D fingertip position
            Ray ray = cam.ScreenPointToRay(new Vector3(mPos.x, mPos.y, 0f));
            float targetDepth = Mathf.Clamp(ReachDepthWorld, minDepth, maxDepth);
            Vector3 desiredWorldPos = ray.origin + ray.direction * targetDepth;

            if (_hasMagneticTarget && _stageRoot != null)
            {
                Vector3 magWorld = _stageRoot.TransformPoint(_magneticTargetStagePos);
                float magDist = Vector3.Dot(magWorld - cam.transform.position, cam.transform.forward);
                if (magDist > 0.35f)
                {
                    float clampedMag = Mathf.Clamp(magDist - (inTown ? 0.10f : 0.18f), minDepth, maxDepth + 0.8f);
                    Vector3 magPlanePoint = ray.origin + ray.direction * clampedMag;
                    desiredWorldPos = Vector3.Lerp(magPlanePoint, magWorld - cam.transform.forward * (inTown ? 0.08f : 0.14f), 0.52f);
                }
            }

            if (!_smoothPosInit)
            {
                _smoothHandWorldPos = desiredWorldPos;
                _smoothPosInit = true;
            }
            else
            {
                _smoothHandWorldPos = Vector3.Lerp(_smoothHandWorldPos, desiredWorldPos, Mathf.Clamp01(dt * 18f));
            }

            ActiveHandWorldPos = _smoothHandWorldPos;
            ActiveHandStageLocalPos = _stageRoot != null
                ? _stageRoot.InverseTransformPoint(ActiveHandWorldPos)
                : ActiveHandWorldPos;

            if (_hasPrevHandPos)
            {
                Vector3 instVel = (ActiveHandStageLocalPos - _prevHandStagePos) / dt;
                ActiveHandStageVelocity = Vector3.Lerp(ActiveHandStageVelocity, instVel, Mathf.Clamp01(dt * 14f));
            }
            _prevHandStagePos = ActiveHandStageLocalPos;
            _hasPrevHandPos = true;

            // Mouse left button -> Pinch/Grab; F -> Two-Hand Clap; Right-hold or H -> Open-Palm Bird Summon
            bool pinchNow = !blocked && !overTopBar && mouse != null && mouse.leftButton.isPressed;
            JustPinchedThisFrame = pinchNow && !_prevPinching;
            JustReleasedThisFrame = !pinchNow && _prevPinching;
            if (JustReleasedThisFrame) ReleaseVelocityStage = ActiveHandStageVelocity;
            IsPinchingOrGrabbing = pinchNow;
            _prevPinching = pinchNow;

            if (!blocked && kb != null && kb.fKey.wasPressedThisFrame && _clapCooldown <= 0f)
            {
                JustClappedThisFrame = true;
                _clapCooldown = 1.0f;
            }

            bool explicitPalmHold = !blocked && !pinchNow && ((mouse != null && mouse.rightButton.isPressed) || (kb != null && kb.hKey.isPressed));
            if (explicitPalmHold)
            {
                IsOpenPalmSummoning = true;
                _palmStillTimer = 1.0f;
            }
            else if (!pinchNow && !blocked && _hasPrevMousePos && Vector2.Distance(mPos, _prevMousePos) / dt < 35f)
            {
                _palmStillTimer += dt;
                IsOpenPalmSummoning = _palmStillTimer > 1.35f;
            }
            else
            {
                _palmStillTimer = 0f;
                IsOpenPalmSummoning = false;
            }

            // Fast lateral mouse sweep -> VR PalmSwipe gesture
            if (!blocked && _hasPrevMousePos)
            {
                Vector2 mouseVel = (mPos - _prevMousePos) / dt;
                if (mouseVel.magnitude > 980f && _swipeCooldown <= 0f && !overTopBar)
                {
                    JustSwipedThisFrame = true;
                    LastSwipeDirStage = ActiveHandStageVelocity.sqrMagnitude > 1e-4f
                        ? ActiveHandStageVelocity.normalized
                        : Vector3.right * Mathf.Sign(mouseVel.x);
                    SwipeSpeedStage = ActiveHandStageVelocity.magnitude;
                    _swipeCooldown = 0.42f;
                    _swipePoseTimer = 0.48f;
                }
            }
            _prevMousePos = mPos;
            _hasPrevMousePos = true;

            if (_manualTestPoseOverride.HasValue) CurrentPose = _manualTestPoseOverride.Value;
            else if (IsPinchingOrGrabbing) CurrentPose = VRGesturePose.PinchGrab;
            else if (_swipePoseTimer > 0f) CurrentPose = VRGesturePose.PalmSwipe;
            else if (_hasSuggestedPose) CurrentPose = _suggestedPose;
            else CurrentPose = VRGesturePose.OpenPalm;

            PositionAndPosePcHand(cam, ActiveHandWorldPos, CurrentPose, inTown, dt, immediate: false);
            _fireflySwarm?.SetHandAttractor(true, ActiveHandStageLocalPos, ActiveHandStageVelocity, JustSwipedThisFrame);
        }

        private void ApplyAuditHandImmediate()
        {
            Camera cam = Camera.main;
            IsHandActiveAndVisible = _auditHandVisible && cam != null;
            if (!IsHandActiveAndVisible)
            {
                if (_pcHandRoot != null && _pcHandRoot.activeSelf) _pcHandRoot.SetActive(false);
                return;
            }

            EnsurePcHandBuilt();
            if (_pcHandRoot != null && !_pcHandRoot.activeSelf) _pcHandRoot.SetActive(true);

            bool inTown = _observerController != null && _observerController.zoneMode == ObserverZoneMode.InsideTown;
            Vector3 worldTarget = _stageRoot != null
                ? _stageRoot.TransformPoint(_auditTargetStagePos)
                : _auditTargetStagePos;

            // Offset hand slightly toward lower-right of target so the hand gracefully frames the target without covering it
            Vector3 handWorldPos = inTown
                ? cam.transform.position + cam.transform.forward * 0.58f + cam.transform.right * 0.24f - cam.transform.up * 0.17f
                : worldTarget + cam.transform.right * 0.22f - cam.transform.up * 0.14f - cam.transform.forward * 0.24f;

            ActiveHandWorldPos = handWorldPos;
            ActiveHandStageLocalPos = _stageRoot != null ? _stageRoot.InverseTransformPoint(handWorldPos) : handWorldPos;
            CurrentPose = _auditPose;
            PositionAndPosePcHand(cam, handWorldPos, _auditPose, inTown, 1f, immediate: true);
        }

        private void PositionAndPosePcHand(Camera cam, Vector3 fingertipWorldPos, VRGesturePose pose, bool inTown, float dt, bool immediate)
        {
            if (_pcHandRoot == null || cam == null) return;

            float camDist = Vector3.Distance(cam.transform.position, fingertipWorldPos);
            float handScale = inTown
                ? 0.56f
                : Mathf.Clamp(camDist * 0.34f, 0.55f, 1.32f);

            // Aim wrist from bottom-right shoulder of the viewer toward the fingertip target
            Vector3 shoulderOrigin = cam.transform.position + cam.transform.right * 0.42f - cam.transform.up * 0.36f;
            Vector3 reachDir = (fingertipWorldPos - shoulderOrigin).normalized;
            if (reachDir.sqrMagnitude < 1e-4f) reachDir = cam.transform.forward;

            Quaternion baseRot = Quaternion.LookRotation(reachDir, cam.transform.up);
            float rollDeg = pose == VRGesturePose.PalmSwipe ? -34f : (pose == VRGesturePose.OpenPalm ? -14f : -22f);
            float pitchDeg = pose == VRGesturePose.OpenPalm ? -12f : 6f;
            Quaternion handRot = baseRot * Quaternion.Euler(pitchDeg, -8f, rollDeg);

            // Place palm slightly behind fingertipWorldPos along reachDir so fingertip sits right on target
            Vector3 palmWorld = fingertipWorldPos - reachDir * (0.145f * handScale);
            _pcHandRoot.transform.position = palmWorld;
            _pcHandRoot.transform.rotation = handRot;
            _pcHandRoot.transform.localScale = Vector3.one * handScale;

            // Target curls for 5 fingers (0=Thumb, 1=Index, 2=Middle, 3=Ring, 4=Pinky)
            float[] tProx = new float[5];
            float[] tDist = new float[5];
            float tThumbOpp = 0.25f;

            switch (pose)
            {
                case VRGesturePose.OpenPalm:
                    tProx = new[] { 0.10f, 0.08f, 0.10f, 0.12f, 0.15f };
                    tDist = new[] { 0.08f, 0.10f, 0.12f, 0.14f, 0.16f };
                    tThumbOpp = 0.18f;
                    break;
                case VRGesturePose.PinchGrab:
                    tProx = new[] { 0.52f, 0.48f, 0.82f, 0.88f, 0.90f };
                    tDist = new[] { 0.38f, 0.46f, 0.85f, 0.90f, 0.92f };
                    tThumbOpp = 0.78f;
                    break;
                case VRGesturePose.IndexPoke:
                    tProx = new[] { 0.58f, 0.03f, 0.86f, 0.90f, 0.92f };
                    tDist = new[] { 0.48f, 0.04f, 0.88f, 0.92f, 0.94f };
                    tThumbOpp = 0.65f;
                    break;
                case VRGesturePose.PalmSwipe:
                    tProx = new[] { 0.05f, 0.02f, 0.02f, 0.03f, 0.05f };
                    tDist = new[] { 0.05f, 0.04f, 0.04f, 0.05f, 0.06f };
                    tThumbOpp = 0.10f;
                    break;
            }

            float blend = immediate ? 1f : Mathf.Clamp01(dt * 16f);
            _curThumbOppose = Mathf.Lerp(_curThumbOppose, tThumbOpp, blend);
            for (int i = 0; i < 5; i++)
            {
                _curProxCurl[i] = Mathf.Lerp(_curProxCurl[i], tProx[i], blend);
                _curDistCurl[i] = Mathf.Lerp(_curDistCurl[i], tDist[i], blend);

                if (_fingerProx[i] != null)
                {
                    if (i == 0)
                    {
                        _fingerProx[i].localRotation = Quaternion.Euler(
                            Mathf.Lerp(12f, 44f, _curProxCurl[i]),
                            Mathf.Lerp(-36f, 18f, _curThumbOppose),
                            Mathf.Lerp(-24f, -52f, _curThumbOppose));
                    }
                    else
                    {
                        float spread = (i - 2) * (pose == VRGesturePose.OpenPalm ? 6.5f : 2.2f);
                        _fingerProx[i].localRotation = Quaternion.Euler(_curProxCurl[i] * 78f, spread, 0f);
                    }
                }
                if (_fingerDist[i] != null)
                {
                    _fingerDist[i].localRotation = Quaternion.Euler(_curDistCurl[i] * 74f, 0f, 0f);
                }
            }

            if (_fingertipHalo != null)
            {
                float haloScale = pose == VRGesturePose.PinchGrab ? 1.25f : (pose == VRGesturePose.IndexPoke ? 1.10f : 0.92f);
                _fingertipHalo.localScale = Vector3.one * (haloScale * (1f + 0.08f * Mathf.Sin(Time.time * 4.2f)));
                _fingertipHalo.localRotation = Quaternion.Euler(0f, Time.time * 65f, 0f);
            }
        }

        private void EnsurePcHandBuilt()
        {
            if (_pcHandBuilt) return;
            _pcHandBuilt = true;

            _boxMesh = BuildBeveledUnitBox();
            _haloRingMesh = BuildSmallHaloRing();

            // Clone existing URP/Lit scene materials so zero pink shader risk
            Material srcCream = null;
            Material srcGlow = null;
            if (_ornamentsMotion != null)
            {
                Transform planeT = _ornamentsMotion.FindOrnamentTransform("PaperPlane_01");
                if (planeT != null) srcCream = planeT.GetComponent<MeshRenderer>()?.sharedMaterial;
                Transform starT = _ornamentsMotion.FindOrnamentTransform("Star_01");
                if (starT != null) srcGlow = starT.GetComponent<MeshRenderer>()?.sharedMaterial;
            }

            Shader litFallback = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _handPaperMat = srcCream != null ? new Material(srcCream) : new Material(litFallback);
            _handPaperMat.name = "PC_VRHand_PaperCream";
            if (_handPaperMat.HasProperty("_BaseColor"))
                _handPaperMat.SetColor("_BaseColor", new Color(0.95f, 0.89f, 0.78f, 1f));
            if (_handPaperMat.HasProperty("_EmissionColor"))
            {
                _handPaperMat.EnableKeyword("_EMISSION");
                _handPaperMat.SetColor("_EmissionColor", new Color(0.32f, 0.26f, 0.18f, 1f));
            }

            _handCuffMat = srcCream != null ? new Material(srcCream) : new Material(litFallback);
            _handCuffMat.name = "PC_VRHand_BrassCuff";
            if (_handCuffMat.HasProperty("_BaseColor"))
                _handCuffMat.SetColor("_BaseColor", new Color(0.76f, 0.56f, 0.30f, 1f));
            if (_handCuffMat.HasProperty("_EmissionColor"))
            {
                _handCuffMat.EnableKeyword("_EMISSION");
                _handCuffMat.SetColor("_EmissionColor", new Color(0.28f, 0.19f, 0.08f, 1f));
            }

            _handGlowMat = srcGlow != null ? new Material(srcGlow) : new Material(litFallback);
            _handGlowMat.name = "PC_VRHand_GoldAura";
            if (_handGlowMat.HasProperty("_BaseColor"))
                _handGlowMat.SetColor("_BaseColor", new Color(1.00f, 0.88f, 0.54f, 1f));
            if (_handGlowMat.HasProperty("_EmissionColor"))
            {
                _handGlowMat.EnableKeyword("_EMISSION");
                _handGlowMat.SetColor("_EmissionColor", new Color(2.8f, 2.05f, 0.78f, 1f));
            }

            _pcHandRoot = new GameObject("PC_SimulatedVRHandRoot");
            _wristPivot = new GameObject("Wrist").transform;
            _wristPivot.SetParent(_pcHandRoot.transform, false);

            // Warm brass cuff + sleeve collar
            CreateHandPart("WristCuff", _wristPivot, new Vector3(0f, -0.004f, -0.072f), new Vector3(0.078f, 0.036f, 0.056f), _handCuffMat);
            CreateHandPart("CuffGoldTrim", _wristPivot, new Vector3(0f, -0.004f, -0.044f), new Vector3(0.084f, 0.040f, 0.010f), _handGlowMat);

            // Sculpted palm
            _palmPivot = new GameObject("Palm").transform;
            _palmPivot.SetParent(_wristPivot, false);
            CreateHandPart("PalmMesh", _palmPivot, new Vector3(0f, 0f, 0.015f), new Vector3(0.086f, 0.026f, 0.092f), _handPaperMat);

            // 5 Articulated Fingers (Thumb, Index, Middle, Ring, Pinky)
            Vector3[] knucklePos =
            {
                new Vector3(-0.045f, -0.005f, 0.012f), // Thumb
                new Vector3(-0.031f,  0.002f, 0.060f), // Index
                new Vector3(-0.010f,  0.004f, 0.064f), // Middle
                new Vector3( 0.012f,  0.003f, 0.060f), // Ring
                new Vector3( 0.032f,  0.000f, 0.052f)  // Pinky
            };
            float[] proxLen = { 0.036f, 0.044f, 0.049f, 0.045f, 0.036f };
            float[] distLen = { 0.030f, 0.034f, 0.038f, 0.034f, 0.028f };
            float[] width = { 0.019f, 0.016f, 0.0165f, 0.0155f, 0.014f };

            for (int i = 0; i < 5; i++)
            {
                var pGo = new GameObject($"FingerProx_{i}");
                pGo.transform.SetParent(_palmPivot, false);
                pGo.transform.localPosition = knucklePos[i];
                _fingerProx[i] = pGo.transform;
                CreateHandPart($"ProxMesh_{i}", pGo.transform, new Vector3(0f, 0f, proxLen[i] * 0.5f), new Vector3(width[i], width[i] * 0.88f, proxLen[i]), _handPaperMat);

                var dGo = new GameObject($"FingerDist_{i}");
                dGo.transform.SetParent(pGo.transform, false);
                dGo.transform.localPosition = new Vector3(0f, 0f, proxLen[i]);
                _fingerDist[i] = dGo.transform;
                CreateHandPart($"DistMesh_{i}", dGo.transform, new Vector3(0f, 0f, distLen[i] * 0.5f), new Vector3(width[i] * 0.84f, width[i] * 0.78f, distLen[i]), _handPaperMat);

                if (i == 1)
                {
                    var haloGo = new GameObject("IndexFingertipHalo");
                    haloGo.transform.SetParent(dGo.transform, false);
                    haloGo.transform.localPosition = new Vector3(0f, 0f, distLen[i] + 0.008f);
                    var mf = haloGo.AddComponent<MeshFilter>();
                    mf.sharedMesh = _haloRingMesh;
                    var mr = haloGo.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = _handGlowMat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                    _fingertipHalo = haloGo.transform;
                }
            }

            _pcHandRoot.SetActive(false);
        }

        private void CreateHandPart(string partName, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            var go = new GameObject(partName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = _boxMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
        }

        private static Mesh BuildBeveledUnitBox()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Mesh src = go.GetComponent<MeshFilter>().sharedMesh;
            Mesh copy = Instantiate(src);
            copy.name = "VRHandUnitBox";
            Destroy(go);
            return copy;
        }

        private static Mesh BuildSmallHaloRing()
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var tris = new List<int>();
            const float majorR = 0.022f;
            const float minorR = 0.0035f;
            const int segM = 20;
            const int segm = 6;
            for (int i = 0; i <= segM; i++)
            {
                float u = (float)i / segM * Mathf.PI * 2f;
                float cu = Mathf.Cos(u), su = Mathf.Sin(u);
                for (int j = 0; j <= segm; j++)
                {
                    float v = (float)j / segm * Mathf.PI * 2f;
                    float cv = Mathf.Cos(v), sv = Mathf.Sin(v);
                    float r = majorR + minorR * cv;
                    verts.Add(new Vector3(r * cu, minorR * sv, r * su));
                    norms.Add(new Vector3(cv * cu, sv, cv * su).normalized);
                }
            }
            int stride = segm + 1;
            for (int i = 0; i < segM; i++)
            {
                for (int j = 0; j < segm; j++)
                {
                    int a = i * stride + j;
                    int b = (i + 1) * stride + j;
                    int c = (i + 1) * stride + (j + 1);
                    int d = i * stride + (j + 1);
                    tris.Add(a); tris.Add(b); tris.Add(c);
                    tris.Add(a); tris.Add(c); tris.Add(d);
                }
            }
            var mesh = new Mesh { name = "VRHandFingertipHalo" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
