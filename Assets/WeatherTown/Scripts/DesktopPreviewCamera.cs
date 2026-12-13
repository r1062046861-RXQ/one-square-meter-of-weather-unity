using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace WeatherTown
{
    public class DesktopPreviewCamera : MonoBehaviour
    {
        public Transform xrOriginRoot;
        public WeatherTownVRStageController stageController;
        public WeatherTownStoryDirector storyDirector;
        public Transform stageRoot;
        public ObserverCharacterController observerController;

        public float standingEyeHeight = 1.60f;
        public float moveSpeed = 2.6f;
        public float fastMultiplier = 2.5f;
        public float lookSensitivity = 0.14f;

        private struct TrackWaypoint
        {
            public Vector3 pos;
            public Vector3 look;
            public TrackWaypoint(Vector3 p, Vector3 l) { pos = p; look = l; }
        }

        private static readonly TrackWaypoint[] FullTownWaypoints =
        {
            new TrackWaypoint(new Vector3(0.0f, 6.2f, -17.8f), new Vector3(0.0f, 2.2f, -1.8f)),
            new TrackWaypoint(new Vector3(-9.4f, 2.8f, -12.6f), new Vector3(-5.6f, 1.4f, -5.8f)),
            new TrackWaypoint(new Vector3(-1.6f, 1.9f, -12.8f), new Vector3(-0.4f, 2.0f, -3.5f)),
            new TrackWaypoint(new Vector3(8.2f, 3.2f, -11.4f), new Vector3(4.8f, 1.8f, -4.5f)),
            new TrackWaypoint(new Vector3(10.6f, 6.8f, -5.2f), new Vector3(2.2f, 3.2f, 2.4f)),
            new TrackWaypoint(new Vector3(4.2f, 10.6f, -13.2f), new Vector3(0.0f, 1.8f, -1.2f)),
            new TrackWaypoint(new Vector3(-6.8f, 9.2f, -13.8f), new Vector3(0.2f, 2.6f, 0.2f)),
            new TrackWaypoint(new Vector3(-2.5f, 6.4f, -17.5f), new Vector3(0.0f, 2.2f, -1.8f))
        };

        private static readonly TrackWaypoint[][] ActTracks =
        {
            // Act 1: A01 Workshop lantern & town front
            new[]
            {
                new TrackWaypoint(new Vector3(-9.2f, 2.2f, -11.4f), new Vector3(-6.6f, 1.1f, -5.8f)),
                new TrackWaypoint(new Vector3(-6.8f, 1.5f, -10.2f), new Vector3(-6.5f, 1.0f, -5.8f)),
                new TrackWaypoint(new Vector3(-3.2f, 2.6f, -12.6f), new Vector3(-3.6f, 1.0f, -5.6f)),
                new TrackWaypoint(new Vector3(0.8f, 3.8f, -14.8f), new Vector3(-1.2f, 1.4f, -3.5f))
            },
            // Act 2: Plaza warm spot & front street trace
            new[]
            {
                new TrackWaypoint(new Vector3(-3.8f, 2.8f, -13.2f), new Vector3(-1.0f, 1.2f, -5.6f)),
                new TrackWaypoint(new Vector3(-1.2f, 2.5f, -12.2f), new Vector3(-0.5f, 1.2f, -5.5f)),
                new TrackWaypoint(new Vector3(2.2f, 3.0f, -12.4f), new Vector3(1.6f, 1.3f, -5.2f)),
                new TrackWaypoint(new Vector3(5.0f, 4.2f, -13.2f), new Vector3(0.2f, 2.0f, -3.6f))
            },
            // Act 3: Overexposed imbalance & C01 scrolls & clock tower
            new[]
            {
                new TrackWaypoint(new Vector3(-1.5f, 4.0f, -14.2f), new Vector3(0.8f, 2.2f, -2.5f)),
                new TrackWaypoint(new Vector3(2.8f, 3.6f, -12.2f), new Vector3(4.6f, 2.4f, -4.5f)),
                new TrackWaypoint(new Vector3(5.8f, 4.2f, -10.8f), new Vector3(5.8f, 3.2f, -4.8f)),
                new TrackWaypoint(new Vector3(1.2f, 5.8f, -15.5f), new Vector3(0.5f, 4.8f, 3.5f))
            },
            // Act 4: BR1 stone arch bridge & warm lamps
            new[]
            {
                new TrackWaypoint(new Vector3(1.2f, 3.8f, -10.8f), new Vector3(4.2f, 2.6f, 1.5f)),
                new TrackWaypoint(new Vector3(4.2f, 3.6f, -5.8f), new Vector3(5.3f, 3.4f, 2.1f)),
                new TrackWaypoint(new Vector3(6.8f, 4.8f, -4.2f), new Vector3(4.6f, 3.2f, 2.4f)),
                new TrackWaypoint(new Vector3(1.8f, 5.2f, -13.2f), new Vector3(1.2f, 3.0f, 3.2f))
            },
            // Act 5: One square meter warm dry circle & wet reflections
            new[]
            {
                new TrackWaypoint(new Vector3(-3.4f, 1.6f, -12.4f), new Vector3(-1.2f, 1.2f, -7.8f)),
                new TrackWaypoint(new Vector3(-0.8f, 1.3f, -11.9f), new Vector3(-1.2f, 1.2f, -7.8f)),
                new TrackWaypoint(new Vector3(2.4f, 1.8f, -12.2f), new Vector3(-1.2f, 1.2f, -7.6f)),
                new TrackWaypoint(new Vector3(0.0f, 4.6f, -15.6f), new Vector3(-0.4f, 1.8f, -3.5f))
            },
            // Act 6: Finale sun umbrella overhead & whole town
            new[]
            {
                new TrackWaypoint(new Vector3(-3.2f, 2.8f, -16.8f), new Vector3(0.0f, 3.5f, -2.5f)),
                new TrackWaypoint(new Vector3(0.0f, 2.4f, -17.4f), new Vector3(0.0f, 4.0f, -1.8f)),
                new TrackWaypoint(new Vector3(3.6f, 3.2f, -16.6f), new Vector3(0.0f, 3.5f, -2.2f)),
                new TrackWaypoint(new Vector3(0.2f, 6.2f, -18.0f), new Vector3(0.0f, 2.4f, -0.5f))
            }
        };

        private const float BlendDuration = 0.65f;
        private const float BaseFov = 60f;
        private const float LoopCycleSeconds = 40f;
        private const float ActCycleSeconds = 18f;

        private Camera _cam;
        private float _yaw;
        private float _pitch = 16f;
        private bool _initialized;

        private float _trackProgress;
        private float _trackFov = BaseFov;
        private float _peekYawOffset;
        private float _peekPitchOffset;

        private float _blendTimer = BlendDuration;
        private Vector3 _blendStartCamPos;
        private Quaternion _blendStartCamRot = Quaternion.identity;
        private StoryAct _lastTrackedAct = StoryAct.Act1_Opening;
        private float _freeDollyVelocity;

        public float TrackProgress
        {
            get => _trackProgress;
            set => _trackProgress = Mathf.Repeat(value, 1f);
        }

        public string CurrentTrackStatusText
        {
            get
            {
                bool useFullLoop = storyDirector == null || !storyDirector.storyModeEnabled ||
                                   WeatherTownUserSettings.TrackStyle == CameraTrackStyle.FullTownLoop;
                string styleName = useFullLoop
                    ? "全镇巡游轨"
                    : $"剧情分幕轨 · 第{GetActNumber()}幕";
                string playState = WeatherTownUserSettings.TrackPlaying ? "播放中" : "已暂停";
                return $"{styleName} · {playState} ({Mathf.RoundToInt(_trackProgress * 100f)}%)";
            }
        }

        private void Awake()
        {
            EnsureReferences();
        }

        private void Start()
        {
            if (XRSettings.isDeviceActive) return;
            EnsureReferences();
            InitDesktopPose();
            if (storyDirector != null) _lastTrackedAct = storyDirector.currentAct;
            if (WeatherTownUserSettings.ViewMode != CameraViewMode.FreeRoam)
            {
                SetViewMode(WeatherTownUserSettings.ViewMode, immediate: true);
            }
        }

        private void EnsureReferences()
        {
            if (_cam == null) _cam = GetComponent<Camera>();
            if (stageController == null) stageController = FindFirstObjectByType<WeatherTownVRStageController>();
            if (storyDirector == null) storyDirector = FindFirstObjectByType<WeatherTownStoryDirector>();
            if (observerController == null) observerController = FindFirstObjectByType<ObserverCharacterController>();
            if (stageRoot == null && stageController != null) stageRoot = stageController.stageRoot;
            if (xrOriginRoot == null && stageController != null) xrOriginRoot = stageController.xrOriginRoot;
        }

        private void InitDesktopPose()
        {
            if (_initialized) return;
            _initialized = true;
            transform.localPosition = new Vector3(0f, standingEyeHeight, 0f);
            transform.localRotation = Quaternion.Euler(_pitch, _yaw, 0f);
        }

        public (float pitch, float yaw) GetPitchYaw()
        {
            return (_pitch, _yaw);
        }

        public void SetPitchYaw(float pitchDeg, float yawDeg)
        {
            _initialized = true;
            _pitch = Mathf.Clamp(pitchDeg, -80f, 80f);
            _yaw = yawDeg;
            transform.localPosition = new Vector3(0f, standingEyeHeight, 0f);
            transform.localRotation = Quaternion.Euler(_pitch, _yaw, 0f);
        }

        public void LookAtWorldPoint(Vector3 worldTarget)
        {
            Vector3 dir = worldTarget - transform.position;
            if (dir.sqrMagnitude < 1e-5f) return;

            Transform refParent = transform.parent;
            Vector3 localDir = refParent != null ? refParent.InverseTransformDirection(dir.normalized) : dir.normalized;
            Quaternion look = Quaternion.LookRotation(localDir, Vector3.up);
            Vector3 e = look.eulerAngles;
            float p = e.x > 180f ? e.x - 360f : e.x;
            float y = e.y;
            SetPitchYaw(p, y);
        }

        public void ApplyPresetForScale(StageScaleMode mode, bool allowRotationOverride = false)
        {
            if (XRSettings.isDeviceActive) return;
            if (WeatherTownUserSettings.ViewMode == CameraViewMode.TrackOrbit)
            {
                // Keep track continuity when stage scale changes; start brief blend from current pose
                _blendStartCamPos = transform.position;
                _blendStartCamRot = transform.rotation;
                _blendTimer = 0f;
                return;
            }
            if (!allowRotationOverride) return;
            if (WeatherTownUserSettings.ViewMode != CameraViewMode.FreeRoam) return;
            if (mode == StageScaleMode.DioramaTable)
            {
                SetPitchYaw(18f, 0f);
            }
            else
            {
                SetPitchYaw(-4f, 0f);
            }
        }

        public void ToggleViewMode()
        {
            CameraViewMode cur = WeatherTownUserSettings.ViewMode;
            CameraViewMode next;
            switch (cur)
            {
                case CameraViewMode.ObserverThirdPerson:
                    next = CameraViewMode.ObserverFirstPerson;
                    break;
                case CameraViewMode.ObserverFirstPerson:
                    next = CameraViewMode.FreeRoam;
                    break;
                case CameraViewMode.FreeRoam:
                    next = CameraViewMode.TrackOrbit;
                    break;
                default:
                    next = CameraViewMode.ObserverThirdPerson;
                    break;
            }
            SetViewMode(next, immediate: false);
        }

        public void ToggleObserverPerspective()
        {
            CameraViewMode cur = WeatherTownUserSettings.ViewMode;
            CameraViewMode next = cur == CameraViewMode.ObserverFirstPerson
                ? CameraViewMode.ObserverThirdPerson
                : CameraViewMode.ObserverFirstPerson;
            if (cur != CameraViewMode.ObserverThirdPerson && cur != CameraViewMode.ObserverFirstPerson)
            {
                next = CameraViewMode.ObserverThirdPerson;
            }
            SetViewMode(next, immediate: false);
        }

        public void SetTrackStyle(CameraTrackStyle style)
        {
            if (WeatherTownUserSettings.TrackStyle == style) return;
            WeatherTownUserSettings.TrackStyle = style;
            _blendStartCamPos = transform.position;
            _blendStartCamRot = transform.rotation;
            _blendTimer = 0f;
        }

        public void SetViewMode(CameraViewMode mode, bool immediate = false)
        {
            EnsureReferences();
            _freeDollyVelocity = 0f;
            CameraViewMode prev = WeatherTownUserSettings.ViewMode;
            WeatherTownUserSettings.ViewMode = mode;

            if (mode == CameraViewMode.TrackOrbit)
            {
                _peekYawOffset = 0f;
                _peekPitchOffset = 0f;
                _blendStartCamPos = transform.position;
                _blendStartCamRot = transform.rotation;
                _blendTimer = immediate ? BlendDuration : 0f;
                if (prev != mode && immediate)
                {
                    ApplyTrackCameraPose(Time.deltaTime);
                }
            }
            else if (mode == CameraViewMode.ObserverThirdPerson || mode == CameraViewMode.ObserverFirstPerson)
            {
                _peekYawOffset = 0f;
                _peekPitchOffset = 0f;
                observerController?.OnCameraViewModeChanged(mode, immediate);
            }
            else
            {
                // Inherit exact camera world orientation cleanly so FreeRoam never snaps or jumps
                Transform refParent = transform.parent;
                Vector3 localDir = refParent != null
                    ? refParent.InverseTransformDirection(transform.forward)
                    : transform.forward;
                if (localDir.sqrMagnitude > 1e-5f)
                {
                    Quaternion look = Quaternion.LookRotation(localDir.normalized, Vector3.up);
                    Vector3 e = look.eulerAngles;
                    _pitch = Mathf.Clamp(e.x > 180f ? e.x - 360f : e.x, -80f, 80f);
                    _yaw = e.y;
                }
                _peekYawOffset = 0f;
                _peekPitchOffset = 0f;
                transform.localPosition = new Vector3(0f, standingEyeHeight, 0f);
                transform.localRotation = Quaternion.Euler(_pitch, _yaw, 0f);
            }

            if (mode == CameraViewMode.TrackOrbit || mode == CameraViewMode.FreeRoam)
            {
                observerController?.OnCameraViewModeChanged(mode, immediate);
            }
        }

        private void Update()
        {
            if (XRSettings.isDeviceActive) return;
            EnsureReferences();
            if (!_initialized) InitDesktopPose();

            var kb = Keyboard.current;
            if (kb != null && !Application.isEditor && kb.enterKey.wasPressedThisFrame &&
                (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed))
            {
                Screen.fullScreen = !Screen.fullScreen;
            }

            if (WeatherTownUserSettings.WasPressedThisFrame(GameAction.ToggleCameraMode))
            {
                SetViewMode(WeatherTownUserSettings.ViewMode == CameraViewMode.ObserverFirstPerson
                    ? CameraViewMode.FreeRoam
                    : CameraViewMode.ObserverFirstPerson, immediate: false);
            }
            if (WeatherTownUserSettings.WasPressedThisFrame(GameAction.ToggleObserverShrink) && observerController != null)
            {
                CameraViewMode vmNow = WeatherTownUserSettings.ViewMode;
                if (vmNow != CameraViewMode.ObserverThirdPerson && vmNow != CameraViewMode.ObserverFirstPerson)
                {
                    SetViewMode(CameraViewMode.ObserverFirstPerson, immediate: false);
                }
                observerController.ToggleZoneMode();
            }

            CameraViewMode vm = WeatherTownUserSettings.ViewMode;
            if (vm == CameraViewMode.TrackOrbit)
            {
                UpdateTrackOrbit(Time.deltaTime);
            }
            else if (vm == CameraViewMode.ObserverThirdPerson && observerController != null)
            {
                UpdateObserverCameraFov(Time.deltaTime);
                observerController.TickObserver(Time.deltaTime, false);
            }
            else if (vm == CameraViewMode.ObserverFirstPerson && observerController != null)
            {
                UpdateObserverCameraFov(Time.deltaTime);
                observerController.TickObserver(Time.deltaTime, true);
            }
            else
            {
                UpdateFreeRoam(Time.deltaTime);
            }
        }

        private void UpdateObserverCameraFov(float dt)
        {
            float targetFov = observerController != null ? observerController.DesiredCameraFov : BaseFov;
            if (_cam != null && Mathf.Abs(_cam.fieldOfView - targetFov) > 0.05f)
            {
                _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, targetFov, Mathf.Clamp01(dt * 8f));
                _trackFov = _cam.fieldOfView;
            }
        }

        public float GetDioramaStepScale()
        {
            bool isDiorama = stageController == null || stageController.currentMode == StageScaleMode.DioramaTable;
            return isDiorama ? 0.50f : 1.0f;
        }

        public float GetEffectiveFreeMoveSpeed()
        {
            float fastMul = WeatherTownUserSettings.IsPressed(GameAction.MoveFast) ? fastMultiplier : 1f;
            return WeatherTownUserSettings.FreeMoveSpeed * GetDioramaStepScale() * fastMul;
        }

        public bool DollyFreeCamera(float signedAmount)
        {
            EnsureReferences();
            if (xrOriginRoot == null || Mathf.Abs(signedAmount) < 1e-6f) return false;
            Vector3 fwd = transform.forward;
            if (fwd.sqrMagnitude < 1e-5f) fwd = Vector3.forward;
            return MoveFreeCameraWithCollision(fwd.normalized * signedAmount);
        }

        public bool ElevateFreeCamera(float signedAmount)
        {
            EnsureReferences();
            if (xrOriginRoot == null || Mathf.Abs(signedAmount) < 1e-6f) return false;
            return MoveFreeCameraWithCollision(Vector3.up * signedAmount);
        }

        private void UpdateFreeRoam(float dt)
        {
            SyncSafeNearClip();

            if (_cam != null && Mathf.Abs(_cam.fieldOfView - BaseFov) > 0.05f)
            {
                _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, BaseFov, Mathf.Clamp01(dt * 8f));
                _trackFov = _cam.fieldOfView;
            }

            if (WeatherTownUserSettings.IsSettingsOpen || WeatherTownUserSettings.IsRebinding)
            {
                _freeDollyVelocity = 0f;
                return;
            }

            bool isDiorama = stageController == null || stageController.currentMode == StageScaleMode.DioramaTable;
            bool fast = WeatherTownUserSettings.IsPressed(GameAction.MoveFast);
            float sens = WeatherTownUserSettings.LookSensitivity;
            var mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.rightButton.isPressed)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    _yaw += delta.x * sens;
                    _pitch = Mathf.Clamp(_pitch - delta.y * sens, -80f, 80f);
                    transform.localRotation = Quaternion.Euler(_pitch, _yaw, 0f);
                }

                if (xrOriginRoot != null && mouse.middleButton.isPressed)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    if (delta.sqrMagnitude > 1e-6f)
                    {
                        float panScale = 0.0028f * (isDiorama ? 0.55f : 1.35f) * (fast ? 1.8f : 1f);
                        Vector3 panRight = transform.right;
                        panRight.y = 0f;
                        if (panRight.sqrMagnitude > 1e-4f) panRight.Normalize();
                        MoveFreeCameraWithCollision((panRight * delta.x + Vector3.up * delta.y) * panScale);
                    }
                }

                if (!mouse.leftButton.isPressed && !WeatherPropInteractable.IsAnyMouseDragging)
                {
                    float scrollY = mouse.scroll.ReadValue().y;
                    if (Mathf.Abs(scrollY) > 0.01f)
                    {
                        float step = (isDiorama ? 0.22f : 0.72f) * (fast ? 2.0f : 1f);
                        float maxVel = isDiorama ? 1.2f : 3.5f;
                        _freeDollyVelocity = Mathf.Clamp(_freeDollyVelocity + Mathf.Sign(scrollY) * step, -maxVel, maxVel);
                    }
                }
            }

            if (Mathf.Abs(_freeDollyVelocity) > 1e-4f)
            {
                float consume = _freeDollyVelocity * Mathf.Clamp01(dt * 12f);
                bool hit = DollyFreeCamera(consume);
                _freeDollyVelocity -= consume;
                if (hit) _freeDollyVelocity *= 0.25f;
            }

            if (xrOriginRoot == null) return;

            Vector3 move = Vector3.zero;
            Vector3 fwd3D = transform.forward;
            if (fwd3D.sqrMagnitude > 1e-4f) fwd3D.Normalize();
            Vector3 right = transform.right;
            right.y = 0f;
            if (right.sqrMagnitude > 1e-4f) right.Normalize();

            var kb = Keyboard.current;
            if (WeatherTownUserSettings.IsPressed(GameAction.MoveForward)) move += fwd3D;
            if (WeatherTownUserSettings.IsPressed(GameAction.MoveBackward)) move -= fwd3D;
            if (WeatherTownUserSettings.IsPressed(GameAction.CameraDollyIn) ||
                (kb != null && (kb.equalsKey.isPressed || kb.numpadPlusKey.isPressed))) move += fwd3D;
            if (WeatherTownUserSettings.IsPressed(GameAction.CameraDollyOut) ||
                (kb != null && (kb.minusKey.isPressed || kb.numpadMinusKey.isPressed))) move -= fwd3D;
            if (WeatherTownUserSettings.IsPressed(GameAction.MoveRight)) move += right;
            if (WeatherTownUserSettings.IsPressed(GameAction.MoveLeft)) move -= right;
            if (WeatherTownUserSettings.IsPressed(GameAction.MoveUp) ||
                (kb != null && (kb.pageUpKey.isPressed || kb.rKey.isPressed))) move += Vector3.up;
            if (WeatherTownUserSettings.IsPressed(GameAction.MoveDown) ||
                (kb != null && (kb.pageDownKey.isPressed || kb.qKey.isPressed || kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed || kb.cKey.isPressed))) move += Vector3.down;

            if (move.sqrMagnitude > 1e-4f)
            {
                MoveFreeCameraWithCollision(move.normalized * (GetEffectiveFreeMoveSpeed() * dt));
            }
        }

        public string LastHitColliderName { get; private set; } = "";

        private float GetCollisionRadius()
        {
            bool isDiorama = stageController == null || stageController.currentMode == StageScaleMode.DioramaTable;
            return isDiorama ? 0.045f : 0.22f;
        }

        private void SyncSafeNearClip()
        {
            if (_cam == null) return;
            bool isDiorama = stageController == null || stageController.currentMode == StageScaleMode.DioramaTable;
            float targetNear = isDiorama ? 0.015f : 0.04f;
            if (Mathf.Abs(_cam.nearClipPlane - targetNear) > 1e-4f)
            {
                _cam.nearClipPlane = targetNear;
            }
        }

        public void FocusOnStagePoint(Vector3 camStageLocalPos, Vector3 lookAtStageLocalPos)
        {
            EnsureReferences();
            if (xrOriginRoot == null || stageController == null || stageController.stageRoot == null) return;
            SetViewMode(CameraViewMode.FreeRoam, true);
            Transform sr = stageController.stageRoot;
            Vector3 worldCam = sr.TransformPoint(camStageLocalPos);
            Vector3 worldLook = sr.TransformPoint(lookAtStageLocalPos);
            Vector3 camOffset = transform.position - xrOriginRoot.position;
            xrOriginRoot.position = worldCam - camOffset;
            LookAtWorldPoint(worldLook);
            _freeDollyVelocity = 0f;
        }

        private bool ShouldIgnoreCollider(Collider col)
        {
            if (col == null || !col.enabled || col.isTrigger) return true;
            if (xrOriginRoot != null && col.transform.IsChildOf(xrOriginRoot)) return true;
            if (observerController != null && col.transform.IsChildOf(observerController.transform)) return true;
            if (col.GetComponentInParent<WeatherPropInteractable>() != null) return true;
            if (col.GetComponentInParent<PaperPuppetActor>() != null) return true;
            if (col.GetComponentInParent<PhysicsHangingProp>() != null) return true;
            if (col.GetComponentInParent<OpeningRedCurtainController>() != null) return true;

            // Never block forward camera movement on proscenium arches, curtains, beams, cut-edges, or sky backdrops!
            string n = col.name;
            if (n == "02_Stage_Curtains_And_Cyc" ||
                n == "01_Stage_Deck_And_Portal" ||
                n == "01b_Stage_RoofDeck_NoShadow" ||
                n == "04_Stage_Lighting_Rig" ||
                n == "04b_Stage_Spot_Beams" ||
                n.StartsWith("V40_MainDrape", StringComparison.Ordinal) ||
                n.StartsWith("V40_GrandValance", StringComparison.Ordinal) ||
                n.StartsWith("V40_BorderTeaser", StringComparison.Ordinal) ||
                n.StartsWith("V40_WingLeg", StringComparison.Ordinal) ||
                n.StartsWith("V40_SideMaskBacking", StringComparison.Ordinal) ||
                n.StartsWith("RedCurtain_", StringComparison.Ordinal) ||
                n.StartsWith("VolSpotBeam", StringComparison.Ordinal) ||
                n.StartsWith("RevealEdge_", StringComparison.Ordinal) ||
                n.StartsWith("PaperForestFar_", StringComparison.Ordinal) ||
                n.StartsWith("V25_08_Scenery", StringComparison.Ordinal) ||
                n.StartsWith("V25_A01_PaperShutter", StringComparison.Ordinal) ||
                n.StartsWith("RevealTerrace_FrontCurb", StringComparison.Ordinal) ||
                n.StartsWith("HangingRaindrop_", StringComparison.Ordinal))
            {
                return true;
            }
            return false;
        }

        public bool MoveFreeCameraWithCollision(Vector3 desiredDelta)
        {
            EnsureReferences();
            if (xrOriginRoot == null) return false;
            SyncSafeNearClip();
            LastHitColliderName = "";

            if (!WeatherTownUserSettings.EnableCameraCollision)
            {
                xrOriginRoot.position += desiredDelta;
                return false;
            }

            float radius = GetCollisionRadius();
            float skin = radius * 0.12f;
            Vector3 camPos = transform.position;
            Vector3 camOffset = camPos - xrOriginRoot.position;

            bool hitAny = false;
            float maxStep = Mathf.Max(0.01f, radius * 0.5f);
            int subSteps = Mathf.Clamp(Mathf.CeilToInt(desiredDelta.magnitude / maxStep), 1, 24);
            Vector3 stepVec = desiredDelta / subSteps;

            bool prevBackfaces = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = false;
            try
            {
                for (int s = 0; s < subSteps; s++)
                {
                    Vector3 rem = stepVec;
                    for (int iter = 0; iter < 4; iter++)
                    {
                        float dist = rem.magnitude;
                        if (dist < 1e-5f) break;
                        Vector3 dir = rem / dist;

                        RaycastHit[] hits = Physics.SphereCastAll(camPos, radius, dir, dist + skin, ~0, QueryTriggerInteraction.Ignore);
                        bool found = false;
                        RaycastHit best = default;
                        float bestDist = float.MaxValue;
                        for (int hi = 0; hi < hits.Length; hi++)
                        {
                            if (ShouldIgnoreCollider(hits[hi].collider)) continue;
                            if (hits[hi].distance < bestDist)
                            {
                                bestDist = hits[hi].distance;
                                best = hits[hi];
                                found = true;
                            }
                        }

                        if (!found)
                        {
                            camPos += rem;
                            break;
                        }

                        hitAny = true;
                        LastHitColliderName = best.collider != null ? best.collider.name : "Unknown";
                        float safeAdvance = Mathf.Max(0f, best.distance - skin);
                        camPos += dir * safeAdvance;

                        Vector3 leftover = rem - dir * safeAdvance;
                        rem = Vector3.ProjectOnPlane(leftover, best.normal);
                        if (Vector3.Dot(rem, best.normal) < 0f)
                        {
                            rem -= best.normal * Vector3.Dot(rem, best.normal);
                        }
                    }
                }
            }
            finally
            {
                Physics.queriesHitBackfaces = prevBackfaces;
            }

            camPos.x = Mathf.Clamp(camPos.x, -13.4f, 13.4f);
            camPos.z = Mathf.Clamp(camPos.z, -13.4f, 13.4f);
            camPos.y = Mathf.Clamp(camPos.y, 0.02f, 13.4f);

            xrOriginRoot.position = camPos - camOffset;
            return hitAny;
        }

        public void ResolveOverlapAtCurrentPosition()
        {
            EnsureReferences();
            if (xrOriginRoot == null || !WeatherTownUserSettings.EnableCameraCollision) return;
            SyncSafeNearClip();

            float radius = GetCollisionRadius();
            Vector3 camPos = transform.position;
            Vector3 camOffset = camPos - xrOriginRoot.position;

            bool prevBackfaces = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = false;
            try
            {
                Vector3[] dirs = { Vector3.up, Vector3.down, Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
                for (int pass = 0; pass < 3; pass++)
                {
                    Collider[] overlaps = Physics.OverlapSphere(camPos, radius * 0.96f, ~0, QueryTriggerInteraction.Ignore);
                    bool anyValid = false;
                    for (int i = 0; i < overlaps.Length; i++)
                    {
                        if (!ShouldIgnoreCollider(overlaps[i])) { anyValid = true; break; }
                    }
                    if (!anyValid) break;

                    Vector3 push = Vector3.zero;
                    for (int d = 0; d < dirs.Length; d++)
                    {
                        RaycastHit[] hits = Physics.RaycastAll(camPos, dirs[d], radius * 1.1f, ~0, QueryTriggerInteraction.Ignore);
                        float nearDist = float.MaxValue;
                        for (int h = 0; h < hits.Length; h++)
                        {
                            if (ShouldIgnoreCollider(hits[h].collider)) continue;
                            if (hits[h].distance < nearDist) nearDist = hits[h].distance;
                        }
                        if (nearDist < radius)
                        {
                            push -= dirs[d] * (radius - nearDist + 0.01f);
                        }
                    }
                    if (push.sqrMagnitude < 1e-6f) push = Vector3.up * (radius * 0.5f);
                    camPos += push;
                }
            }
            finally
            {
                Physics.queriesHitBackfaces = prevBackfaces;
            }

            camPos.x = Mathf.Clamp(camPos.x, -13.4f, 13.4f);
            camPos.z = Mathf.Clamp(camPos.z, -13.4f, 13.4f);
            camPos.y = Mathf.Clamp(camPos.y, 0.02f, 13.4f);
            xrOriginRoot.position = camPos - camOffset;
        }

        private void UpdateTrackOrbit(float dt)
        {
            SyncSafeNearClip();
            if (storyDirector != null && storyDirector.currentAct != _lastTrackedAct)
            {
                _lastTrackedAct = storyDirector.currentAct;
                if (WeatherTownUserSettings.TrackStyle == CameraTrackStyle.StoryActTrack)
                {
                    _blendStartCamPos = transform.position;
                    _blendStartCamRot = transform.rotation;
                    _blendTimer = 0f;
                }
            }

            bool settingsBlocked = WeatherTownUserSettings.IsSettingsOpen || WeatherTownUserSettings.IsRebinding;
            float cycleSec = WeatherTownUserSettings.TrackStyle == CameraTrackStyle.FullTownLoop
                ? LoopCycleSeconds
                : ActCycleSeconds;

            if (WeatherTownUserSettings.TrackPlaying && !settingsBlocked)
            {
                _trackProgress = Mathf.Repeat(_trackProgress + (dt * WeatherTownUserSettings.TrackSpeed) / cycleSec, 1f);
            }

            if (!settingsBlocked)
            {
                float manualScrub = 0f;
                if (WeatherTownUserSettings.IsPressed(GameAction.MoveRight)) manualScrub += 1f;
                if (WeatherTownUserSettings.IsPressed(GameAction.MoveLeft)) manualScrub -= 1f;
                if (Mathf.Abs(manualScrub) > 0.01f)
                {
                    float mul = WeatherTownUserSettings.IsPressed(GameAction.MoveFast) ? 0.36f : 0.18f;
                    _trackProgress = Mathf.Repeat(_trackProgress + manualScrub * mul * dt, 1f);
                }

                var mouse = Mouse.current;
                if (mouse != null)
                {
                    if (mouse.rightButton.isPressed)
                    {
                        Vector2 delta = mouse.delta.ReadValue();
                        float sens = WeatherTownUserSettings.LookSensitivity;
                        _peekYawOffset = Mathf.Clamp(_peekYawOffset + delta.x * sens, -35f, 35f);
                        _peekPitchOffset = Mathf.Clamp(_peekPitchOffset - delta.y * sens, -22f, 22f);
                    }
                    else
                    {
                        _peekYawOffset = Mathf.Lerp(_peekYawOffset, 0f, Mathf.Clamp01(dt * 4.5f));
                        _peekPitchOffset = Mathf.Lerp(_peekPitchOffset, 0f, Mathf.Clamp01(dt * 4.5f));
                    }

                    // Adjust optical FOV when mouse left button is not dragging scene props
                    if (!mouse.leftButton.isPressed)
                    {
                        float scrollY = mouse.scroll.ReadValue().y;
                        if (Mathf.Abs(scrollY) > 0.01f)
                        {
                            _trackFov = Mathf.Clamp(_trackFov - Mathf.Sign(scrollY) * 2.5f, 36f, 64f);
                        }
                    }
                }
            }

            if (_cam != null)
            {
                _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, _trackFov, Mathf.Clamp01(dt * 10f));
            }

            ApplyTrackCameraPose(dt);
        }

        private void ApplyTrackCameraPose(float dt)
        {
            if (stageRoot == null || xrOriginRoot == null) return;

            EvaluateTrackWorldPose(out Vector3 targetCamWorld, out Vector3 targetLookWorld);
            Vector3 dir = targetLookWorld - targetCamWorld;
            if (dir.sqrMagnitude < 1e-5f) dir = Vector3.forward;
            Quaternion baseLook = Quaternion.LookRotation(dir.normalized, Vector3.up);
            Quaternion targetRot = baseLook * Quaternion.Euler(_peekPitchOffset, _peekYawOffset, 0f);

            Vector3 finalCamPos = targetCamWorld;
            Quaternion finalCamRot = targetRot;
            if (_blendTimer < BlendDuration)
            {
                _blendTimer = Mathf.Min(BlendDuration, _blendTimer + Mathf.Max(0f, dt));
                float u = Mathf.SmoothStep(0f, 1f, _blendTimer / BlendDuration);
                finalCamPos = Vector3.Lerp(_blendStartCamPos, targetCamWorld, u);
                finalCamRot = Quaternion.Slerp(_blendStartCamRot, targetRot, u);
            }

            transform.localPosition = new Vector3(0f, standingEyeHeight, 0f);
            Vector3 camWorldOffset = transform.parent != null
                ? transform.parent.TransformPoint(transform.localPosition) - xrOriginRoot.position
                : Vector3.up * standingEyeHeight;
            xrOriginRoot.position = finalCamPos - camWorldOffset;

            Transform refParent = transform.parent;
            Vector3 localFwd = refParent != null ? refParent.InverseTransformDirection(finalCamRot * Vector3.forward) : (finalCamRot * Vector3.forward);
            if (localFwd.sqrMagnitude > 1e-5f)
            {
                Quaternion localLook = Quaternion.LookRotation(localFwd.normalized, Vector3.up);
                Vector3 e = localLook.eulerAngles;
                _pitch = Mathf.Clamp(e.x > 180f ? e.x - 360f : e.x, -80f, 80f);
                _yaw = e.y;
                transform.localRotation = localLook;
            }
        }

        private int GetActNumber()
        {
            if (storyDirector == null) return 1;
            return Mathf.Clamp((int)storyDirector.currentAct, 1, 6);
        }

        private void EvaluateTrackWorldPose(out Vector3 worldPos, out Vector3 worldLook)
        {
            Vector3 localPos;
            Vector3 localLook;

            bool useFullLoop = storyDirector == null || !storyDirector.storyModeEnabled ||
                               WeatherTownUserSettings.TrackStyle == CameraTrackStyle.FullTownLoop;
            if (useFullLoop)
            {
                SampleClosedSpline(FullTownWaypoints, _trackProgress, out localPos, out localLook);
            }
            else
            {
                TrackWaypoint[] actPts = ActTracks[GetActNumber() - 1];
                // Smooth ping-pong along the 4 waypoints so every act dolly motion glides seamlessly without cuts
                float pingPongU = 0.5f - 0.5f * Mathf.Cos(_trackProgress * Mathf.PI * 2f);
                SampleOpenSpline(actPts, pingPongU, out localPos, out localLook);
            }

            worldPos = stageRoot.TransformPoint(localPos);
            worldLook = stageRoot.TransformPoint(localLook);
        }

        private static void SampleClosedSpline(TrackWaypoint[] pts, float t01, out Vector3 pos, out Vector3 look)
        {
            int n = pts.Length;
            float scaled = Mathf.Repeat(t01, 1f) * n;
            int seg = Mathf.FloorToInt(scaled) % n;
            float u = scaled - Mathf.FloorToInt(scaled);

            TrackWaypoint p0 = pts[(seg - 1 + n) % n];
            TrackWaypoint p1 = pts[seg];
            TrackWaypoint p2 = pts[(seg + 1) % n];
            TrackWaypoint p3 = pts[(seg + 2) % n];

            pos = CatmullRom(p0.pos, p1.pos, p2.pos, p3.pos, u);
            look = CatmullRom(p0.look, p1.look, p2.look, p3.look, u);
        }

        private static void SampleOpenSpline(TrackWaypoint[] pts, float t01, out Vector3 pos, out Vector3 look)
        {
            int n = pts.Length;
            float clamped = Mathf.Clamp01(t01);
            float scaled = clamped * (n - 1);
            int seg = Mathf.Min(n - 2, Mathf.FloorToInt(scaled));
            float u = scaled - seg;

            TrackWaypoint p0 = pts[Mathf.Max(0, seg - 1)];
            TrackWaypoint p1 = pts[seg];
            TrackWaypoint p2 = pts[Mathf.Min(n - 1, seg + 1)];
            TrackWaypoint p3 = pts[Mathf.Min(n - 1, seg + 2)];

            pos = CatmullRom(p0.pos, p1.pos, p2.pos, p3.pos, u);
            look = CatmullRom(p0.look, p1.look, p2.look, p3.look, u);
        }

        private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * (
                (2f * p1) +
                (-p0 + p2) * t +
                (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                (-p0 + 3f * p1 - 3f * p2 + p3) * t3
            );
        }
    }
}
