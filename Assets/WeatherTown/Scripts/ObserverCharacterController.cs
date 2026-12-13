using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.XR;

namespace WeatherTown
{
    public enum ObserverZoneMode
    {
        RoomHall = 0,
        InsideTown = 1
    }

    public class ObserverCharacterController : MonoBehaviour
    {
        [Header("Scene & Rig References")]
        public Transform stageRoot;
        public WeatherTownVRStageController stageController;
        public DesktopPreviewCamera previewCamera;
        public WeatherTownStoryDirector storyDirector;

        [Header("Articulated Puppet Joints")]
        public Transform bodyPivot;
        public Transform torsoPivot;
        public Transform coatSkirtPivot;
        public Transform capePivot;
        public Transform scarfPivot;
        public Transform headPivot;
        public Transform armLPivot;
        public Transform armRPivot;
        public Transform legLPivot;
        public Transform legRPivot;
        public Transform lanternSwingPivot;
        public Light lanternLight;

        [Header("Renderers for 1P/3P Visibility")]
        public List<MeshRenderer> bodyRenderers = new List<MeshRenderer>();
        public MeshRenderer lanternGlassRenderer;

        [Header("Custom Tripo Character Support")]
        public List<Renderer> customBodyRenderers = new List<Renderer>();
        public Transform customModelRoot;
        public Transform tripoHips;
        public Transform tripoSpine;
        public Transform tripoHead;
        public Transform tripoArmL;
        public Transform tripoArmR;
        public Transform tripoLegL;
        public Transform tripoLegR;

        private bool _tripoRestCaptured;
        private Vector3 _tripoModelRestPos;
        private Quaternion _tripoModelRestRot;
        private Vector3 _tripoHipsRestPos;
        private Quaternion _tripoHipsRestRot;
        private Quaternion _tripoSpineRestRot;
        private Quaternion _tripoHeadRestRot;
        private Quaternion _tripoArmLRestRot;
        private Quaternion _tripoArmRRestRot;
        private Quaternion _tripoLegLRestRot;
        private Quaternion _tripoLegRRestRot;

        [Header("Observer Spatial State")]
        public ObserverZoneMode zoneMode = ObserverZoneMode.RoomHall;

        private const float BaseHeight = 1.66f;
        private const float TownCharacterScale = 0.466f;

        private StageScaleMode _returnScaleMode = StageScaleMode.DioramaTable;
        private float _camYaw;
        private float _camPitch = 16f;
        private float _armRoom = 2.05f;
        private float _armTown = 1.38f;
        private float _currentArmDist = 2.05f;
        private bool _useShowcasePivot;
        private float _showcaseShoulderOffset = -1.48f;
        private float _showcaseAnchorHeight = 1.54f;
        private float _showcaseFov = 51.0f;

        public float DesiredCameraFov => (zoneMode == ObserverZoneMode.RoomHall && (_isFirstPerson || _useShowcasePivot)) ? _showcaseFov : 60f;

        private float _verticalVel;
        private float _eyeHeightOffset;
        public float EyeHeightOffset => _eyeHeightOffset;

        public void StepVerticalCameraAdjust(float dir, float dt, bool fast = false)
        {
            if (Mathf.Abs(dir) < 1e-4f || dt <= 0f) return;
            float speed = (zoneMode == ObserverZoneMode.InsideTown ? 0.55f : 1.15f) * (fast ? 1.6f : 1f);
            float minOff = zoneMode == ObserverZoneMode.InsideTown ? -0.35f : -0.98f;
            float maxOff = zoneMode == ObserverZoneMode.InsideTown ? 0.95f : 1.45f;
            _eyeHeightOffset = Mathf.Clamp(_eyeHeightOffset + Mathf.Sign(dir) * speed * dt, minOff, maxOff);
            SyncCameraPose(1f, immediate: true);
        }
        private bool _isGrounded = true;
        private float _walkCycle;
        private float _moveSpeedSmooth;
        private Vector3 _prevHorizVel;
        private float _lanternPitch;
        private float _lanternPitchVel;
        private float _lanternRoll;
        private float _lanternRollVel;
        private float _landingSquash;

        private bool _initialized;
        private bool _isFirstPerson;
        private bool _isVisibleInActiveMode;
        private bool _auditHidden;
        private bool _isZoneTransitioning;
        private bool _hasLastGroundHit;
        private string _lastGroundColliderName = "";
        private float _lastGroundY;

        public bool IsZoneTransitioning => _isZoneTransitioning;
        public float LastMoveSpeed => _moveSpeedSmooth;
        public bool IsGrounded => _isGrounded;
        public float LastGroundY => _lastGroundY;
        public string LastGroundColliderName => _lastGroundColliderName;
        public Vector3 ObserverWorldPos => transform.position;

        public float CharacterScale => zoneMode == ObserverZoneMode.InsideTown ? TownCharacterScale : 1.0f;
        public float EffectiveHeight => BaseHeight * CharacterScale;

        private float CapsuleRadius => zoneMode == ObserverZoneMode.InsideTown ? 0.135f : 0.24f;
        private float StepHeight => zoneMode == ObserverZoneMode.InsideTown ? 0.26f : 0.38f;
        private float WalkSpeed => zoneMode == ObserverZoneMode.InsideTown ? 1.45f : 2.50f;
        private float RunSpeed => zoneMode == ObserverZoneMode.InsideTown ? 2.65f : 4.80f;
        private float JumpVelocity => zoneMode == ObserverZoneMode.InsideTown ? 3.20f : 4.60f;
        private float GravityAccel => zoneMode == ObserverZoneMode.InsideTown ? -10.5f : -14.5f;
        private float EyeHeight => zoneMode == ObserverZoneMode.InsideTown ? 0.70f : 1.54f;
        private float AnchorHeight => zoneMode == ObserverZoneMode.InsideTown ? 0.62f : 1.36f;
        private float ShoulderRightOffset => zoneMode == ObserverZoneMode.InsideTown ? 0.15f : 0.22f;

        private void Awake()
        {
            if (XRSettings.isDeviceActive)
            {
                gameObject.SetActive(false);
                return;
            }
            EnsureReferences();
        }

        private void Start()
        {
            EnsureReferences();
            if (XRSettings.isDeviceActive)
            {
                gameObject.SetActive(false);
                return;
            }
            if (stageController != null)
            {
                stageController.OnScaleModeChanged += HandleStageScaleModeChanged;
            }

            CameraViewMode vm = WeatherTownUserSettings.ViewMode;
            bool isObs = vm == CameraViewMode.ObserverThirdPerson || vm == CameraViewMode.ObserverFirstPerson;
            _isFirstPerson = vm == CameraViewMode.ObserverFirstPerson;
            _isVisibleInActiveMode = isObs;

            SyncHallDoubleScale();
            ApplyVisualScaleAndLantern();
            if (!_initialized)
            {
                PlaceAtDefaultSpawn(keepYaw: false);
            }
            RefreshVisibilityAndShadows();
            if (isObs)
            {
                SyncCameraPose(1f, immediate: true);
            }
        }

        private void OnDestroy()
        {
            if (stageController != null)
            {
                stageController.OnScaleModeChanged -= HandleStageScaleModeChanged;
            }
        }

        private void EnsureReferences()
        {
            if (stageController == null) stageController = FindFirstObjectByType<WeatherTownVRStageController>();
            if (storyDirector == null) storyDirector = FindFirstObjectByType<WeatherTownStoryDirector>();
            if (previewCamera == null) previewCamera = FindFirstObjectByType<DesktopPreviewCamera>();
            if (stageRoot == null && stageController != null) stageRoot = stageController.stageRoot;
        }

        private void SyncHallDoubleScale()
        {
            if (stageController == null) return;
            bool wantDouble = !_auditHidden &&
                              _isVisibleInActiveMode &&
                              zoneMode == ObserverZoneMode.RoomHall &&
                              stageController.currentMode == StageScaleMode.DioramaTable;
            stageController.SetDioramaHallDoubleScale(wantDouble);
        }

        private void HandleStageScaleModeChanged(StageScaleMode mode, float _)
        {
            if (_isZoneTransitioning) return;

            if (zoneMode == ObserverZoneMode.InsideTown && mode != StageScaleMode.TheatreAudience)
            {
                zoneMode = ObserverZoneMode.RoomHall;
                _returnScaleMode = mode;
                ApplyVisualScaleAndLantern();
            }

            SyncHallDoubleScale();

            if (WeatherTownUserSettings.ViewMode == CameraViewMode.ObserverThirdPerson ||
                WeatherTownUserSettings.ViewMode == CameraViewMode.ObserverFirstPerson)
            {
                PlaceAtDefaultSpawn(keepYaw: false);
                SyncCameraPose(1f, immediate: true);
            }
        }

        public void OnCameraViewModeChanged(CameraViewMode mode, bool immediate)
        {
            EnsureReferences();
            bool prevFirstPerson = _isFirstPerson;
            bool isObs = mode == CameraViewMode.ObserverThirdPerson || mode == CameraViewMode.ObserverFirstPerson;
            _isFirstPerson = mode == CameraViewMode.ObserverFirstPerson;
            _isVisibleInActiveMode = isObs;
            SyncHallDoubleScale();

            if (isObs)
            {
                if (!_initialized || (zoneMode == ObserverZoneMode.RoomHall && prevFirstPerson != _isFirstPerson))
                {
                    PlaceAtDefaultSpawn(keepYaw: false);
                }
                else if (!immediate && Camera.main != null)
                {
                    Vector3 e = Camera.main.transform.rotation.eulerAngles;
                    _camYaw = e.y;
                    float p = e.x > 180f ? e.x - 360f : e.x;
                    _camPitch = Mathf.Clamp(p, -70f, 72f);
                }
                ApplyVisualScaleAndLantern();
                RefreshVisibilityAndShadows();
                SyncCameraPose(1f, immediate: immediate);
            }
            else
            {
                RefreshVisibilityAndShadows();
            }
        }

        public void SetAuditHidden(bool hidden)
        {
            _auditHidden = hidden;
            SyncHallDoubleScale();
            RefreshVisibilityAndShadows();
        }

        public void SetFirstPersonVisuals(bool isFirstPerson)
        {
            _isFirstPerson = isFirstPerson;
            RefreshVisibilityAndShadows();
        }

        public void SetZoneMode(ObserverZoneMode targetZone)
        {
            EnsureReferences();
            if (zoneMode == targetZone && _initialized)
            {
                SyncHallDoubleScale();
                return;
            }

            _isZoneTransitioning = true;
            try
            {
                if (targetZone == ObserverZoneMode.InsideTown)
                {
                    _useShowcasePivot = false;
                    zoneMode = ObserverZoneMode.InsideTown;
                    if (stageController != null)
                    {
                        stageController.SetDioramaHallDoubleScale(false);
                        _returnScaleMode = stageController.currentMode;
                        if (stageController.currentMode != StageScaleMode.TheatreAudience)
                        {
                            stageController.ApplyMode(StageScaleMode.TheatreAudience, false);
                        }
                    }
                    Physics.SyncTransforms();
                    ApplyVisualScaleAndLantern();
                    PlaceAtDefaultSpawn(keepYaw: false);
                }
                else
                {
                    zoneMode = ObserverZoneMode.RoomHall;
                    if (stageController != null && stageController.currentMode != _returnScaleMode)
                    {
                        stageController.ApplyMode(_returnScaleMode, false);
                    }
                    SyncHallDoubleScale();
                    Physics.SyncTransforms();
                    ApplyVisualScaleAndLantern();
                    PlaceAtDefaultSpawn(keepYaw: false);
                }
            }
            finally
            {
                _isZoneTransitioning = false;
            }

            RefreshVisibilityAndShadows();
            if (WeatherTownUserSettings.ViewMode == CameraViewMode.ObserverThirdPerson ||
                WeatherTownUserSettings.ViewMode == CameraViewMode.ObserverFirstPerson)
            {
                SyncCameraPose(1f, immediate: true);
            }
        }

        public void ToggleZoneMode()
        {
            SetZoneMode(zoneMode == ObserverZoneMode.RoomHall ? ObserverZoneMode.InsideTown : ObserverZoneMode.RoomHall);
        }

        public void PlaceAtDefaultSpawn(bool keepYaw = false)
        {
            EnsureReferences();
            _initialized = true;
            _verticalVel = 0f;
            _eyeHeightOffset = 0f;
            _isGrounded = true;
            _moveSpeedSmooth = 0f;
            _prevHorizVel = Vector3.zero;
            _useShowcasePivot = false;
            float spawnBodyYaw = _camYaw;
            Physics.SyncTransforms();

            if (zoneMode == ObserverZoneMode.InsideTown && stageRoot != null)
            {
                Vector3 localStart = new Vector3(-2.45f, 0.02f, -8.85f);
                if (TrySampleGroundY(stageRoot.TransformPoint(localStart), out float hitY, out string hitName))
                {
                    Vector3 wp = stageRoot.TransformPoint(localStart);
                    transform.position = new Vector3(wp.x, hitY, wp.z);
                    _lastGroundY = hitY;
                    _lastGroundColliderName = hitName;
                    _hasLastGroundHit = true;
                }
                else
                {
                    transform.position = stageRoot.TransformPoint(localStart);
                }
                if (!keepYaw)
                {
                    _camYaw = 24f;
                    _camPitch = 9f;
                }
                _currentArmDist = _armTown;
                spawnBodyYaw = _camYaw;
            }
            else if (stageController != null && stageController.currentMode == StageScaleMode.TheatreAudience)
            {
                Vector3 wp = new Vector3(0.0f, 0.0f, -8.80f);
                if (TrySampleGroundY(wp, out float hitY, out string hitName))
                {
                    wp.y = hitY;
                    _lastGroundY = hitY;
                    _lastGroundColliderName = hitName;
                    _hasLastGroundHit = true;
                }
                transform.position = wp;
                if (!keepYaw)
                {
                    _camYaw = 0f;
                    _camPitch = 2f;
                }
                _currentArmDist = _armRoom;
                spawnBodyYaw = _camYaw;
            }
            else
            {
                bool hallDouble = stageController != null && stageController.IsHallDoubleScaleActive;
                Vector3 wp = _isFirstPerson
                    ? (hallDouble ? new Vector3(0.0f, 0.0f, -4.35f) : new Vector3(0.0f, 0.0f, -2.30f))
                    : (hallDouble ? new Vector3(2.60f, 0.0f, -2.55f) : new Vector3(0.0f, 0.0f, -2.20f));
                if (TrySampleGroundY(wp, out float hitY, out string hitName))
                {
                    wp.y = hitY;
                    _lastGroundY = hitY;
                    _lastGroundColliderName = hitName;
                    _hasLastGroundHit = true;
                }
                transform.position = wp;
                if (!keepYaw)
                {
                    if (_isFirstPerson)
                    {
                        _camYaw = 0.0f;
                        _camPitch = 1.5f;
                        spawnBodyYaw = 0.0f;
                        _useShowcasePivot = false;
                        _showcaseFov = 56.0f;
                    }
                    else if (hallDouble)
                    {
                        _camYaw = -22.0f;
                        _camPitch = 16.4f;
                        spawnBodyYaw = -44.0f;
                        _useShowcasePivot = true;
                        _showcaseShoulderOffset = -1.48f;
                        _showcaseAnchorHeight = 1.54f;
                        _showcaseFov = 51.0f;
                    }
                    else
                    {
                        _camYaw = 0f;
                        _camPitch = 12f;
                        spawnBodyYaw = _camYaw;
                    }
                }
                else
                {
                    spawnBodyYaw = transform.eulerAngles.y;
                }
                _armRoom = hallDouble ? 2.75f : 2.00f;
                _currentArmDist = _armRoom;
            }

            transform.rotation = Quaternion.Euler(0f, spawnBodyYaw, 0f);
            UpdateProceduralAnimation(0f, Vector3.zero);
        }

        public void SetHallShowcasePose(
            Vector3 worldPos,
            float owlYawDeg,
            float camYawDeg,
            float camPitchDeg,
            float armDist,
            float shoulderRightOffset,
            float anchorHeight,
            float showcaseFov = 51.0f)
        {
            EnsureReferences();
            _initialized = true;
            _verticalVel = 0f;
            _eyeHeightOffset = 0f;
            _isGrounded = true;
            _moveSpeedSmooth = 0f;
            _prevHorizVel = Vector3.zero;
            Physics.SyncTransforms();

            Vector3 wp = worldPos;
            if (TrySampleGroundY(wp, out float hitY, out string hitName))
            {
                wp.y = hitY;
                _lastGroundY = hitY;
                _lastGroundColliderName = hitName;
                _hasLastGroundHit = true;
            }
            transform.position = wp;
            transform.rotation = Quaternion.Euler(0f, owlYawDeg, 0f);

            _camYaw = camYawDeg;
            _camPitch = Mathf.Clamp(camPitchDeg, -70f, 72f);
            _armRoom = Mathf.Clamp(armDist, 1.10f, 4.80f);
            _currentArmDist = _armRoom;
            _useShowcasePivot = true;
            _showcaseShoulderOffset = shoulderRightOffset;
            _showcaseAnchorHeight = anchorHeight;
            _showcaseFov = Mathf.Clamp(showcaseFov, 35f, 65f);

            UpdateProceduralAnimation(0f, Vector3.zero);
            SyncCameraPose(1f, immediate: true);
        }

        public void SetHallFirstPersonVrPose(Vector3 worldPos, float camYawDeg, float camPitchDeg, float fovDeg = 55.0f)
        {
            EnsureReferences();
            _initialized = true;
            _isFirstPerson = true;
            _verticalVel = 0f;
            _eyeHeightOffset = 0f;
            _isGrounded = true;
            _moveSpeedSmooth = 0f;
            _prevHorizVel = Vector3.zero;
            Physics.SyncTransforms();

            Vector3 wp = worldPos;
            if (TrySampleGroundY(wp, out float hitY, out string hitName))
            {
                wp.y = hitY;
                _lastGroundY = hitY;
                _lastGroundColliderName = hitName;
                _hasLastGroundHit = true;
            }
            transform.position = wp;
            transform.rotation = Quaternion.Euler(0f, camYawDeg, 0f);

            _camYaw = camYawDeg;
            _camPitch = Mathf.Clamp(camPitchDeg, -70f, 72f);
            _useShowcasePivot = false;
            _showcaseFov = Mathf.Clamp(fovDeg, 35f, 70f);

            RefreshVisibilityAndShadows();
            SyncCameraPose(1f, immediate: true);
        }

        private void ApplyVisualScaleAndLantern()
        {
            if (bodyPivot != null)
            {
                bodyPivot.localScale = Vector3.one * CharacterScale;
            }
            if (lanternLight != null)
            {
                bool inTown = zoneMode == ObserverZoneMode.InsideTown;
                bool hallDouble = !inTown && stageController != null && stageController.IsHallDoubleScaleActive;
                lanternLight.range = inTown ? 1.25f : (hallDouble ? 3.00f : 2.60f);
                float urpScale = inTown ? 1.85f : 2.35f;
                lanternLight.intensity = (inTown ? 0.14f : 0.55f) * urpScale;
            }
            _currentArmDist = zoneMode == ObserverZoneMode.InsideTown ? _armTown : _armRoom;
        }

        private void RefreshVisibilityAndShadows()
        {
            bool activeRoot = !_auditHidden && _isVisibleInActiveMode;
            if (lanternLight != null)
            {
                lanternLight.enabled = activeRoot && (!_isFirstPerson || zoneMode == ObserverZoneMode.InsideTown);
            }

            bool showBody = activeRoot && !_isFirstPerson;
            ShadowCastingMode mode = showBody ? ShadowCastingMode.On : ShadowCastingMode.Off;

            for (int i = 0; i < bodyRenderers.Count; i++)
            {
                var r = bodyRenderers[i];
                if (r == null) continue;
                r.enabled = showBody;
                r.shadowCastingMode = mode;
            }

            for (int i = 0; i < customBodyRenderers.Count; i++)
            {
                var r = customBodyRenderers[i];
                if (r == null) continue;
                r.enabled = showBody;
                r.shadowCastingMode = mode;
            }

            if (lanternGlassRenderer != null)
            {
                lanternGlassRenderer.enabled = showBody;
                lanternGlassRenderer.shadowCastingMode = mode;
            }
        }

        public void TickObserver(float dt, bool isFirstPerson)
        {
            EnsureReferences();
            if (!_initialized) PlaceAtDefaultSpawn(keepYaw: false);
            if (_isFirstPerson != isFirstPerson)
            {
                SetFirstPersonVisuals(isFirstPerson);
            }

            dt = Mathf.Clamp(dt, 0.0005f, 0.05f);
            SyncNearClip();

            bool blocked = WeatherTownUserSettings.IsSettingsOpen || WeatherTownUserSettings.IsRebinding;
            Vector2 moveInput = Vector2.zero;
            bool run = false;
            bool wantJump = false;

            if (!blocked)
            {
                var mouse = Mouse.current;
                if (mouse != null)
                {
                    if (mouse.rightButton.isPressed)
                    {
                        Vector2 delta = mouse.delta.ReadValue();
                        if (delta.sqrMagnitude > 0.01f) _useShowcasePivot = false;
                        float sens = WeatherTownUserSettings.LookSensitivity;
                        _camYaw += delta.x * sens;
                        _camPitch = Mathf.Clamp(_camPitch - delta.y * sens, -70f, 72f);
                    }
                    if (!mouse.leftButton.isPressed && !WeatherPropInteractable.IsAnyMouseDragging)
                    {
                        float scrollY = mouse.scroll.ReadValue().y;
                        if (Mathf.Abs(scrollY) > 0.01f)
                        {
                            if (!isFirstPerson)
                            {
                                float step = zoneMode == ObserverZoneMode.InsideTown ? 0.14f : 0.24f;
                                if (zoneMode == ObserverZoneMode.InsideTown)
                                    _armTown = Mathf.Clamp(_armTown - Mathf.Sign(scrollY) * step, 0.48f, 2.80f);
                                else
                                    _armRoom = Mathf.Clamp(_armRoom - Mathf.Sign(scrollY) * step, 0.55f, 4.80f);
                            }
                            else
                            {
                                // Allow intuitive mouse-wheel zoom/dolly right up to and into the miniature town in 1P mode!
                                _useShowcasePivot = false;
                                moveInput.y += Mathf.Sign(scrollY) * 1.45f;
                                float pitchRad = _camPitch * Mathf.Deg2Rad;
                                float vertStep = -Mathf.Sin(pitchRad) * Mathf.Sign(scrollY) * 0.14f;
                                float minOff = zoneMode == ObserverZoneMode.InsideTown ? -0.35f : -1.05f;
                                float maxOff = zoneMode == ObserverZoneMode.InsideTown ? 1.15f : 1.55f;
                                _eyeHeightOffset = Mathf.Clamp(_eyeHeightOffset + vertStep, minOff, maxOff);
                            }
                        }
                    }
                }

                if (WeatherTownUserSettings.IsPressed(GameAction.MoveForward)) moveInput.y += 1f;
                if (WeatherTownUserSettings.IsPressed(GameAction.MoveBackward)) moveInput.y -= 1f;
                if (WeatherTownUserSettings.IsPressed(GameAction.MoveRight)) moveInput.x += 1f;
                if (WeatherTownUserSettings.IsPressed(GameAction.MoveLeft)) moveInput.x -= 1f;
                run = WeatherTownUserSettings.IsPressed(GameAction.MoveFast);

                bool storyBlockSpace = storyDirector != null && storyDirector.storyModeEnabled;
                var kb = Keyboard.current;
                if (!_isFirstPerson && !storyBlockSpace && kb != null && kb.spaceKey.wasPressedThisFrame)
                {
                    wantJump = true;
                }

                // Allow smooth vertical camera descent (Q / Ctrl / C / PgDn) & ascent (R / PgUp / Space in 1P) while watching!
                bool wantDown = WeatherTownUserSettings.IsPressed(GameAction.MoveDown) ||
                                (kb != null && (kb.qKey.isPressed || kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed || kb.cKey.isPressed || kb.pageDownKey.isPressed));
                bool wantUp = (kb != null && (kb.rKey.isPressed || kb.pageUpKey.isPressed)) ||
                              (_isFirstPerson && kb != null && kb.spaceKey.isPressed);
                if (wantDown != wantUp)
                {
                    float vDir = wantUp ? 1f : -1f;
                    float vSpeed = (zoneMode == ObserverZoneMode.InsideTown ? 0.55f : 1.15f) * (run ? 1.6f : 1f);
                    float minOff = zoneMode == ObserverZoneMode.InsideTown ? -0.35f : -0.98f;
                    float maxOff = zoneMode == ObserverZoneMode.InsideTown ? 0.95f : 1.45f;
                    _eyeHeightOffset = Mathf.Clamp(_eyeHeightOffset + vDir * vSpeed * dt, minOff, maxOff);
                    _useShowcasePivot = false;
                }
            }

            if (moveInput.sqrMagnitude > 0.01f) _useShowcasePivot = false;
            StepCharacter(moveInput, run, wantJump, dt);
            SyncCameraPose(dt, immediate: false);
        }

        public void StepSimulatedInput(Vector2 moveInput, float dt, bool run = false)
        {
            EnsureReferences();
            if (!_initialized) PlaceAtDefaultSpawn(keepYaw: false);
            if (moveInput.sqrMagnitude > 0.0001f) _useShowcasePivot = false;
            int subSteps = Mathf.Max(1, Mathf.CeilToInt(dt / 0.02f));
            float stepDt = dt / subSteps;
            for (int i = 0; i < subSteps; i++)
            {
                StepCharacter(moveInput, run, false, stepDt);
            }
            SyncCameraPose(1f, immediate: true);
        }

        private void StepCharacter(Vector2 moveInput, bool run, bool wantJump, float dt)
        {
            if (moveInput.sqrMagnitude > 1f) moveInput.Normalize();

            Quaternion yawRot = Quaternion.Euler(0f, _camYaw, 0f);
            Vector3 wishDir = yawRot * new Vector3(moveInput.x, 0f, moveInput.y);
            float targetSpeed = wishDir.sqrMagnitude > 1e-4f ? (run ? RunSpeed : WalkSpeed) : 0f;
            float accel = targetSpeed > _moveSpeedSmooth ? 14f : 16f;
            _moveSpeedSmooth = Mathf.MoveTowards(_moveSpeedSmooth, targetSpeed, accel * dt);

            Vector3 horizDelta = Vector3.zero;
            if (wishDir.sqrMagnitude > 1e-4f)
            {
                horizDelta = wishDir.normalized * (_moveSpeedSmooth * dt);
                if (!_isFirstPerson)
                {
                    Quaternion targetRot = Quaternion.LookRotation(wishDir.normalized, Vector3.up);
                    transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Mathf.Clamp01(dt * 12f));
                }
            }
            if (_isFirstPerson)
            {
                transform.rotation = Quaternion.Euler(0f, _camYaw, 0f);
            }

            Vector3 pos = transform.position;
            if (horizDelta.sqrMagnitude > 1e-8f)
            {
                pos = MoveHorizontalWithStepUp(pos, horizDelta);
            }

            if (wantJump && _isGrounded)
            {
                _verticalVel = JumpVelocity;
                _isGrounded = false;
            }

            if (!_isGrounded)
            {
                _verticalVel += GravityAccel * dt;
                pos.y += _verticalVel * dt;
            }

            // Ground probe & snap
            float probeUp = StepHeight + 0.06f;
            float probeDown = _isGrounded ? (StepHeight + 0.32f) : (Mathf.Max(0.06f, -_verticalVel * dt + 0.06f));
            if (TrySampleGroundRange(pos, probeUp, probeDown, out float groundY, out string gName))
            {
                if (_isGrounded || _verticalVel <= 0f)
                {
                    if (!_isGrounded && _verticalVel < -1.5f)
                    {
                        _landingSquash = Mathf.Clamp01(-_verticalVel / 6f);
                    }
                    pos.y = groundY;
                    _verticalVel = 0f;
                    _isGrounded = true;
                    _lastGroundY = groundY;
                    _lastGroundColliderName = gName;
                    _hasLastGroundHit = true;
                }
            }
            else
            {
                _isGrounded = false;
            }

            pos = ClampToZoneBounds(pos);
            Vector3 actualHorizVel = dt > 1e-5f ? new Vector3(pos.x - transform.position.x, 0f, pos.z - transform.position.z) / dt : Vector3.zero;
            transform.position = pos;

            UpdateProceduralAnimation(dt, actualHorizVel);
        }

        private Vector3 MoveHorizontalWithStepUp(Vector3 pos, Vector3 desiredXZ)
        {
            float rad = CapsuleRadius;
            float skin = Mathf.Clamp(rad * 0.12f, 0.012f, 0.03f);
            float h = EffectiveHeight;
            float bottomOffset = rad + skin;
            float topOffset = Mathf.Max(bottomOffset + 0.02f, h - rad);

            Vector3 rem = desiredXZ;
            for (int iter = 0; iter < 3; iter++)
            {
                float dist = rem.magnitude;
                if (dist < 1e-5f) break;
                Vector3 dir = rem / dist;

                Vector3 c0 = pos + Vector3.up * bottomOffset;
                Vector3 c1 = pos + Vector3.up * topOffset;

                if (!TryFindClosestCapsuleHit(c0, c1, rad, dir, dist + skin, out RaycastHit best))
                {
                    pos += rem;
                    break;
                }

                float safeAdvance = Mathf.Max(0f, best.distance - skin);
                pos += dir * safeAdvance;
                Vector3 leftover = rem - dir * safeAdvance;

                // Attempt stair / curb step-up if leftover horizontal motion remains
                bool steppedUp = false;
                if (leftover.sqrMagnitude > 1e-7f)
                {
                    float lift = StepHeight;
                    Vector3 l0 = pos + Vector3.up * (bottomOffset + lift);
                    Vector3 l1 = pos + Vector3.up * (topOffset + lift);
                    float remLen = leftover.magnitude;
                    Vector3 remDir = leftover / remLen;

                    if (!TryFindClosestCapsuleHit(l0, l1, rad * 0.94f, remDir, remLen + skin, out _))
                    {
                        Vector3 steppedCand = pos + Vector3.up * lift + leftover;
                        if (TrySampleGroundRange(steppedCand, 0.04f, lift + 0.08f, out float stepGroundY, out string sgName))
                        {
                            if (stepGroundY >= pos.y - 0.02f && stepGroundY <= pos.y + lift + 0.03f)
                            {
                                Vector3 finalCand = new Vector3(steppedCand.x, stepGroundY, steppedCand.z);
                                if (!HasSolidCapsuleOverlap(finalCand, rad * 0.90f, h))
                                {
                                    pos = finalCand;
                                    _lastGroundY = stepGroundY;
                                    _lastGroundColliderName = sgName;
                                    _hasLastGroundHit = true;
                                    _isGrounded = true;
                                    _verticalVel = 0f;
                                    steppedUp = true;
                                }
                            }
                        }
                    }
                }

                if (steppedUp) break;

                Vector3 flatNormal = new Vector3(best.normal.x, 0f, best.normal.z);
                if (flatNormal.sqrMagnitude > 1e-5f)
                {
                    flatNormal.Normalize();
                    rem = Vector3.ProjectOnPlane(leftover, flatNormal);
                    rem.y = 0f;
                }
                else
                {
                    rem = Vector3.zero;
                }
            }
            return pos;
        }

        private bool TryFindClosestCapsuleHit(Vector3 c0, Vector3 c1, float rad, Vector3 dir, float maxDist, out RaycastHit bestHit)
        {
            bestHit = default;
            float bestDist = float.MaxValue;
            bool found = false;
            RaycastHit[] hits = Physics.CapsuleCastAll(c0, c1, rad, dir, maxDist, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                if (ShouldIgnoreCollider(hits[i].collider)) continue;
                if (hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    bestHit = hits[i];
                    found = true;
                }
            }
            return found;
        }

        private bool HasSolidCapsuleOverlap(Vector3 basePos, float rad, float height)
        {
            Vector3 c0 = basePos + Vector3.up * (rad + 0.02f);
            Vector3 c1 = basePos + Vector3.up * Mathf.Max(rad + 0.05f, height - rad);
            Collider[] cols = Physics.OverlapCapsule(c0, c1, rad, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < cols.Length; i++)
            {
                if (!ShouldIgnoreCollider(cols[i])) return true;
            }
            return false;
        }

        private bool TrySampleGroundY(Vector3 worldPos, out float groundY, out string colName)
        {
            return TrySampleGroundRange(worldPos, StepHeight + 0.35f, StepHeight + 0.85f, out groundY, out colName);
        }

        private bool TrySampleGroundRange(Vector3 worldPos, float upOffset, float downDist, out float groundY, out string colName)
        {
            groundY = worldPos.y;
            colName = "";
            Vector3 origin = worldPos + Vector3.up * upOffset;
            float maxY = worldPos.y + upOffset;

            bool prevBack = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = false;
            RaycastHit[] hits;
            try
            {
                hits = Physics.RaycastAll(origin, Vector3.down, upOffset + downDist, ~0, QueryTriggerInteraction.Ignore);
            }
            finally
            {
                Physics.queriesHitBackfaces = prevBack;
            }

            bool found = false;
            float bestY = float.MinValue;
            string bestName = "";
            for (int i = 0; i < hits.Length; i++)
            {
                var h = hits[i];
                if (h.normal.y <= 0.45f) continue;
                if (!IsWalkableGroundCollider(h.collider)) continue;
                if (h.point.y <= maxY && h.point.y > bestY)
                {
                    bestY = h.point.y;
                    bestName = h.collider != null ? h.collider.name : "";
                    found = true;
                }
            }

            if (found)
            {
                groundY = bestY;
                colName = bestName;
            }
            return found;
        }

        private bool IsWalkableGroundCollider(Collider col)
        {
            if (col == null || !col.enabled || col.isTrigger) return false;
            if (col.transform.IsChildOf(transform)) return false;
            string n = col.name;
            if (zoneMode == ObserverZoneMode.InsideTown)
            {
                return PaperPuppetActor.IsWalkableGroundCollider(col) || n == "01_Stage_Deck_And_Portal";
            }
            return n == "ExhibitionFloor" || n == "03_Stage_Auditorium" || n == "Rear_ExtendedFloor" ||
                   n == "01_Stage_Deck_And_Portal" || n == "RevealGround_FlatPlaza" || n == "05_Town_Ground_And_Terraces";
        }

        private bool ShouldIgnoreCollider(Collider col)
        {
            if (col == null || !col.enabled || col.isTrigger) return true;
            if (col.transform.IsChildOf(transform)) return true;
            if (previewCamera != null && previewCamera.xrOriginRoot != null && col.transform.IsChildOf(previewCamera.xrOriginRoot)) return true;
            if (col.GetComponentInParent<WeatherPropInteractable>() != null) return true;
            if (col.GetComponentInParent<PaperPuppetActor>() != null) return true;
            if (col.GetComponentInParent<PhysicsHangingProp>() != null) return true;
            if (col.GetComponentInParent<OpeningRedCurtainController>() != null) return true;

            string n = col.name;
            if (n.StartsWith("10a_", StringComparison.Ordinal) ||
                n.StartsWith("10b_", StringComparison.Ordinal) ||
                n.StartsWith("10c_", StringComparison.Ordinal) ||
                n == "04b_Stage_Spot_Beams" ||
                n == "02_Stage_Curtains_And_Cyc" ||
                n == "01_Stage_Deck_And_Portal" ||
                n == "01b_Stage_RoofDeck_NoShadow" ||
                n == "04_Stage_Lighting_Rig" ||
                n.StartsWith("V40_", StringComparison.Ordinal) ||
                n.StartsWith("RedCurtain_", StringComparison.Ordinal) ||
                n.StartsWith("RevealEdge_", StringComparison.Ordinal) ||
                n.StartsWith("RevealTerrace_FrontCurb", StringComparison.Ordinal) ||
                n.StartsWith("V25_08_Scenery", StringComparison.Ordinal) ||
                n.StartsWith("V25_A01_PaperShutter", StringComparison.Ordinal) ||
                n.StartsWith("VolSpotBeam", StringComparison.Ordinal))
            {
                return true;
            }
            if (zoneMode == ObserverZoneMode.RoomHall)
            {
                // Let the audience/VR viewer lean right up over & into the diorama stage without hitting miniature wall colliders!
                if (n.StartsWith("06", StringComparison.Ordinal) ||
                    n.StartsWith("Reveal", StringComparison.Ordinal) ||
                    n.StartsWith("07_", StringComparison.Ordinal) ||
                    n.StartsWith("08_", StringComparison.Ordinal) ||
                    n.StartsWith("09_", StringComparison.Ordinal) ||
                    n == "05_Town_Ground_And_Terraces")
                {
                    return true;
                }
            }
            return false;
        }

        private Vector3 ClampToZoneBounds(Vector3 worldPos)
        {
            if (zoneMode == ObserverZoneMode.InsideTown && stageRoot != null)
            {
                Vector3 lp = stageRoot.InverseTransformPoint(worldPos);
                lp.x = Mathf.Clamp(lp.x, -14.6f, 14.6f);
                lp.z = Mathf.Clamp(lp.z, -13.2f, 12.2f);
                if (lp.y < -0.18f)
                {
                    lp.y = -0.14f;
                    _verticalVel = 0f;
                    _isGrounded = true;
                }
                return stageRoot.TransformPoint(lp);
            }

            bool isCozyDioramaRoom = stageController == null || stageController.currentMode == StageScaleMode.DioramaTable;
            bool isHallDouble = stageController != null && stageController.IsHallDoubleScaleActive;
            float maxRoomX = isHallDouble ? 8.5f : (isCozyDioramaRoom ? 5.2f : 13.2f);
            float maxRoomZ = isHallDouble ? 9.5f : (isCozyDioramaRoom ? 5.8f : 13.2f);
            worldPos.x = Mathf.Clamp(worldPos.x, -maxRoomX, maxRoomX);
            worldPos.z = Mathf.Clamp(worldPos.z, -maxRoomZ, maxRoomZ);
            if (worldPos.y < 0.0f)
            {
                worldPos.y = 0.0f;
                _verticalVel = 0f;
                _isGrounded = true;
            }
            return worldPos;
        }

        private void UpdateProceduralAnimation(float dt, Vector3 actualHorizVel)
        {
            float speed = actualHorizVel.magnitude;
            float normSpeed = Mathf.Clamp01(speed / Mathf.Max(0.1f, WalkSpeed));

            if (normSpeed > 0.04f && _isGrounded)
            {
                _walkCycle += dt * Mathf.Lerp(5.5f, 11.2f, Mathf.Clamp01(speed / Mathf.Max(0.1f, RunSpeed)));
            }
            else if (normSpeed <= 0.04f)
            {
                _walkCycle = Mathf.Lerp(_walkCycle, Mathf.Round(_walkCycle / Mathf.PI) * Mathf.PI, Mathf.Clamp01(dt * 8f));
            }

            _landingSquash = Mathf.MoveTowards(_landingSquash, 0f, dt * 4.5f);

            float s = Mathf.Sin(_walkCycle);
            float c = Mathf.Cos(_walkCycle);
            float bobY = (Mathf.Abs(s) * 0.032f * normSpeed) - (_landingSquash * 0.06f) + Mathf.Sin(Time.time * 1.9f) * 0.005f;
            float torsoLean = normSpeed * 7.5f + _landingSquash * 6f;

            if (torsoPivot != null)
            {
                torsoPivot.localPosition = new Vector3(0f, 0.90f + bobY, 0f);
                torsoPivot.localRotation = Quaternion.Euler(torsoLean, 0f, -s * 2.2f * normSpeed);
            }
            if (coatSkirtPivot != null)
            {
                coatSkirtPivot.localPosition = new Vector3(0f, 0.90f + bobY * 0.85f, 0f);
                coatSkirtPivot.localRotation = Quaternion.Euler(normSpeed * 3.5f, 0f, s * 2.6f * normSpeed);
            }

            float legSwing = s * 32f * normSpeed;
            if (legLPivot != null) legLPivot.localRotation = Quaternion.Euler(legSwing, 0f, 0f);
            if (legRPivot != null) legRPivot.localRotation = Quaternion.Euler(-legSwing, 0f, 0f);

            float armSwing = s * 24f * normSpeed;
            if (armLPivot != null) armLPivot.localRotation = Quaternion.Euler(-22f - armSwing * 0.45f, 0f, -3f);
            if (armRPivot != null) armRPivot.localRotation = Quaternion.Euler(armSwing * 0.85f, 0f, 4f);

            if (capePivot != null)
            {
                float capeLag = 6f + normSpeed * 12f + Mathf.Abs(c) * 4f * normSpeed + Mathf.Sin(Time.time * 2.3f) * 1.4f;
                capePivot.localRotation = Quaternion.Euler(capeLag, 0f, -s * 3.5f * normSpeed);
            }
            if (scarfPivot != null)
            {
                float scarfFlutter = 8f + normSpeed * 18f + Mathf.Sin(Time.time * 3.6f + _walkCycle) * (2.5f + normSpeed * 6.5f);
                scarfPivot.localRotation = Quaternion.Euler(scarfFlutter, 0f, Mathf.Cos(Time.time * 2.9f) * (1.8f + normSpeed * 4f));
            }

            if (headPivot != null)
            {
                if (_isFirstPerson)
                {
                    headPivot.localRotation = Quaternion.identity;
                }
                else
                {
                    float relYaw = _useShowcasePivot ? -4f : Mathf.DeltaAngle(transform.eulerAngles.y, _camYaw);
                    float targetHeadYaw = Mathf.Clamp(relYaw, -42f, 42f) * (1f - normSpeed * 0.55f);
                    float targetHeadPitch = Mathf.Clamp(_camPitch * 0.45f, -20f, 22f);
                    Quaternion targetHead = Quaternion.Euler(targetHeadPitch, targetHeadYaw, 0f);
                    headPivot.localRotation = Quaternion.Slerp(headPivot.localRotation, targetHead, Mathf.Clamp01(dt * 8f));
                }
            }

            // Custom Tripo Owl Character procedural storybook animation
            if (customModelRoot != null)
            {
                if (!_tripoRestCaptured)
                {
                    _tripoModelRestPos = customModelRoot.localPosition;
                    _tripoModelRestRot = customModelRoot.localRotation;
                    if (tripoHips != null) { _tripoHipsRestPos = tripoHips.localPosition; _tripoHipsRestRot = tripoHips.localRotation; }
                    if (tripoSpine != null) _tripoSpineRestRot = tripoSpine.localRotation;
                    if (tripoHead != null) _tripoHeadRestRot = tripoHead.localRotation;
                    if (tripoArmL != null) _tripoArmLRestRot = tripoArmL.localRotation;
                    if (tripoArmR != null) _tripoArmRRestRot = tripoArmR.localRotation;
                    if (tripoLegL != null) _tripoLegLRestRot = tripoLegL.localRotation;
                    if (tripoLegR != null) _tripoLegRRestRot = tripoLegR.localRotation;
                    _tripoRestCaptured = true;
                }

                if (tripoLegL != null && tripoLegR != null)
                {
                    float stride = s * 20f * normSpeed;
                    tripoLegL.localRotation = _tripoLegLRestRot * Quaternion.Euler(stride, 0f, 0f);
                    tripoLegR.localRotation = _tripoLegRRestRot * Quaternion.Euler(-stride, 0f, 0f);

                    if (tripoArmR != null)
                    {
                        tripoArmR.localRotation = _tripoArmRRestRot * Quaternion.Euler(s * 14f * normSpeed, 0f, 0f);
                    }
                    if (tripoArmL != null)
                    {
                        tripoArmL.localRotation = _tripoArmLRestRot * Quaternion.Euler(-10f - s * 6f * normSpeed, 0f, 0f);
                    }
                    if (tripoSpine != null)
                    {
                        tripoSpine.localRotation = _tripoSpineRestRot * Quaternion.Euler(normSpeed * 4.5f, 0f, -s * 2.2f * normSpeed);
                    }
                    if (tripoHips != null)
                    {
                        tripoHips.localPosition = _tripoHipsRestPos + Vector3.up * (bobY * 0.45f);
                    }
                    if (tripoHead != null && !_isFirstPerson)
                    {
                        float relYaw = _useShowcasePivot ? -4f : Mathf.DeltaAngle(transform.eulerAngles.y, _camYaw);
                        float tYaw = Mathf.Clamp(relYaw, -30f, 30f) * (1f - normSpeed * 0.6f);
                        float tPitch = Mathf.Clamp(_camPitch * 0.30f, -14f, 16f);
                        Quaternion tgt = _tripoHeadRestRot * Quaternion.Euler(tPitch, tYaw, 0f);
                        tripoHead.localRotation = Quaternion.Slerp(tripoHead.localRotation, tgt, Mathf.Clamp01(dt * 8f));
                    }
                }
                else
                {
                    customModelRoot.localPosition = _tripoModelRestPos + Vector3.up * bobY;
                    customModelRoot.localRotation = _tripoModelRestRot * Quaternion.Euler(normSpeed * 6.0f, 0f, -s * 3.8f * normSpeed);
                }
            }

            // Damped second-order pendulum physics on left-hand brass lantern
            Vector3 accelWorld = dt > 1e-4f ? (actualHorizVel - _prevHorizVel) / dt : Vector3.zero;
            _prevHorizVel = actualHorizVel;
            Vector3 accelLocal = transform.InverseTransformDirection(accelWorld);

            float targetLPitch = Mathf.Clamp(-accelLocal.z * 2.8f + normSpeed * 5.5f + s * 6f * normSpeed, -24f, 24f);
            float targetLRoll = Mathf.Clamp(accelLocal.x * 2.8f + c * 4.5f * normSpeed + Mathf.Sin(Time.time * 1.6f) * 2.2f, -22f, 22f);

            const float springK = 52f;
            const float springDamp = 6.8f;
            _lanternPitchVel += ((targetLPitch - _lanternPitch) * springK - _lanternPitchVel * springDamp) * dt;
            _lanternPitch = Mathf.Clamp(_lanternPitch + _lanternPitchVel * dt, -26f, 26f);

            _lanternRollVel += ((targetLRoll - _lanternRoll) * springK - _lanternRollVel * springDamp) * dt;
            _lanternRoll = Mathf.Clamp(_lanternRoll + _lanternRollVel * dt, -26f, 26f);

            if (lanternSwingPivot != null)
            {
                lanternSwingPivot.localRotation = Quaternion.Euler(_lanternPitch + 22f, 0f, _lanternRoll);
            }
        }

        private void SyncCameraPose(float dt, bool immediate)
        {
            if (previewCamera == null || previewCamera.xrOriginRoot == null || Camera.main == null) return;

            Transform xr = previewCamera.xrOriginRoot;
            Camera cam = Camera.main;
            Vector3 camWorldTarget;

            if (_isFirstPerson)
            {
                float walkBob = Mathf.Sin(_walkCycle * 2f) * 0.012f * Mathf.Clamp01(_moveSpeedSmooth / Mathf.Max(0.1f, WalkSpeed));
                camWorldTarget = transform.position + Vector3.up * (EyeHeight + _eyeHeightOffset + walkBob);
                camWorldTarget.y = Mathf.Max(0.22f, camWorldTarget.y);
            }
            else
            {
                Quaternion camRot = Quaternion.Euler(_camPitch, _camYaw, 0f);
                Vector3 camFwd = camRot * Vector3.forward;
                bool useShowcase = _useShowcasePivot && zoneMode == ObserverZoneMode.RoomHall && !_isFirstPerson;
                float anchorH = (useShowcase ? _showcaseAnchorHeight : AnchorHeight) + _eyeHeightOffset;
                float shoulderOff = useShowcase ? _showcaseShoulderOffset : ShoulderRightOffset;
                Vector3 headCenter = transform.position + Vector3.up * Mathf.Max(0.28f, anchorH);
                Vector3 horizRight = Quaternion.Euler(0f, _camYaw, 0f) * Vector3.right;
                Vector3 desiredPivot = headCenter + horizRight * shoulderOff;

                Vector3 pivot = desiredPivot;
                Vector3 shDir = desiredPivot - headCenter;
                float shDist = shDir.magnitude;
                if (!useShowcase && shDist > 1e-4f && TrySphereCastObstacle(headCenter, zoneMode == ObserverZoneMode.InsideTown ? 0.03f : 0.06f, shDir / shDist, shDist, out float shHit))
                {
                    pivot = headCenter + (shDir / shDist) * Mathf.Max(0.02f, shHit - 0.02f);
                }

                float desiredArm = zoneMode == ObserverZoneMode.InsideTown ? _armTown : _armRoom;
                float probeRad = zoneMode == ObserverZoneMode.InsideTown ? 0.045f : 0.09f;
                float targetArm = desiredArm;

                if (TrySphereCastObstacle(pivot, probeRad, -camFwd, desiredArm + 0.06f, out float hitDist))
                {
                    targetArm = Mathf.Clamp(hitDist - 0.04f, 0.24f, desiredArm);
                }

                if (immediate)
                {
                    _currentArmDist = targetArm;
                }
                else
                {
                    float armRate = targetArm < _currentArmDist ? 22f : 8f;
                    _currentArmDist = Mathf.Lerp(_currentArmDist, targetArm, Mathf.Clamp01(dt * armRate));
                }

                camWorldTarget = pivot - camFwd * _currentArmDist;
            }

            Vector3 camLocalOffset = cam.transform.position - xr.position;
            xr.position = camWorldTarget - camLocalOffset;
            previewCamera.SetPitchYaw(_camPitch, _camYaw);
        }

        private bool TrySphereCastObstacle(Vector3 origin, float rad, Vector3 dir, float maxDist, out float closestDist)
        {
            closestDist = maxDist;
            bool found = false;
            bool prevBack = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            try
            {
                RaycastHit[] hits = Physics.SphereCastAll(origin, rad, dir, maxDist, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hits.Length; i++)
                {
                    if (ShouldIgnoreCollider(hits[i].collider)) continue;
                    if (hits[i].distance < closestDist)
                    {
                        closestDist = hits[i].distance;
                        found = true;
                    }
                }
            }
            finally
            {
                Physics.queriesHitBackfaces = prevBack;
            }
            return found;
        }

        private void SyncNearClip()
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            float desired = zoneMode == ObserverZoneMode.InsideTown ? 0.015f : 0.025f;
            if (Mathf.Abs(cam.nearClipPlane - desired) > 1e-4f)
            {
                cam.nearClipPlane = desired;
            }
        }
    }
}
