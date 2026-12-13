using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;

namespace WeatherTown
{
    /// <summary>
    /// Octopath HD-2D inspired Full-Resolution Tilt-Shift / Miniature Bokeh controller.
    /// Keeps the active subject plane (observer + diorama characters/props) tack-sharp using Manual ranges,
    /// while melting extreme foreground and deep background into creamy miniature bokeh. Toggleable via T.
    /// </summary>
    public class TiltShiftLensController : MonoBehaviour
    {
        public WeatherTownVRStageController stageController;
        public Transform stageRoot;
        public Transform mainCameraTransform;
        public Volume globalVolume;
        public ObserverCharacterController observerController;
        public bool enableTiltShift = true;

        private float _smoothedFocusDist = 2.6f;
        private bool _focusInit;
        private float _smoothedFixedEv = -0.68f;
        private bool _evInit;

        private void Awake()
        {
            if (stageController == null) stageController = FindFirstObjectByType<WeatherTownVRStageController>();
            if (stageRoot == null && stageController != null) stageRoot = stageController.stageRoot;
            if (mainCameraTransform == null && Camera.main != null) mainCameraTransform = Camera.main.transform;
            if (globalVolume == null) globalVolume = FindFirstObjectByType<Volume>();
            if (observerController == null) observerController = FindFirstObjectByType<ObserverCharacterController>();
        }

        private void Update()
        {
            if (XRSettings.isDeviceActive) return;
            if (WeatherTownUserSettings.WasPressedThisFrame(GameAction.ToggleDof))
            {
                enableTiltShift = !enableTiltShift;
                ApplyDofParams(_smoothedFocusDist, enableTiltShift, IsObserverThirdPersonActive());
            }
        }

        private bool IsObserverThirdPersonActive()
        {
            if (observerController == null) observerController = FindFirstObjectByType<ObserverCharacterController>();
            return WeatherTownUserSettings.ViewMode == CameraViewMode.ObserverThirdPerson &&
                   observerController != null &&
                   observerController.lanternLight != null &&
                   observerController.lanternLight.enabled;
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying) return;
            bool isObserver3P = IsObserverThirdPersonActive();
            if (XRSettings.isDeviceActive || !enableTiltShift)
            {
                ApplyDofParams(_smoothedFocusDist, false, isObserver3P);
                return;
            }

            if (mainCameraTransform == null && Camera.main != null) mainCameraTransform = Camera.main.transform;
            if (mainCameraTransform == null || stageRoot == null) return;

            float targetDist;
            if (isObserver3P)
            {
                if (observerController.zoneMode == ObserverZoneMode.RoomHall)
                {
                    bool hallDouble = stageController != null && stageController.IsHallDoubleScaleActive;
                    Vector3 midPoint = Vector3.Lerp(
                        observerController.transform.position + Vector3.up * 1.15f,
                        stageRoot.position + Vector3.up * (hallDouble ? 1.15f : 1.00f),
                        hallDouble ? 0.38f : 0.45f);
                    targetDist = Vector3.Distance(mainCameraTransform.position, midPoint);
                }
                else
                {
                    Vector3 focusPt = observerController.transform.position +
                                      observerController.transform.forward * 0.55f +
                                      Vector3.up * 0.55f;
                    targetDist = Vector3.Distance(mainCameraTransform.position, focusPt) * 1.18f;
                }
            }
            else
            {
                Vector3 heroZoneWS = stageRoot.TransformPoint(new Vector3(-0.3f, 1.3f, -4.5f));
                float fallbackDist = Vector3.Distance(mainCameraTransform.position, heroZoneWS);
                targetDist = fallbackDist;

                Ray ray = new Ray(mainCameraTransform.position, mainCameraTransform.forward);
                if (Physics.Raycast(ray, out RaycastHit hit, 60f) && hit.distance > 0.25f)
                {
                    targetDist = Mathf.Lerp(hit.distance, fallbackDist, 0.22f);
                }
            }

            targetDist = Mathf.Clamp(targetDist, 0.45f, 45f);
            if (!_focusInit || Mathf.Abs(targetDist - _smoothedFocusDist) > 1.5f)
            {
                _smoothedFocusDist = targetDist;
                _focusInit = true;
            }
            else
            {
                _smoothedFocusDist = Mathf.Lerp(_smoothedFocusDist, targetDist, Mathf.Clamp01(Time.deltaTime * 6f));
            }

            ApplyDofParams(_smoothedFocusDist, true, isObserver3P);
        }

        public void SetManualFocusForShot(float focusDistance, bool enabled)
        {
            _smoothedFocusDist = Mathf.Max(0.45f, focusDistance);
            _focusInit = true;
            ApplyDofParams(_smoothedFocusDist, enabled && enableTiltShift, IsObserverThirdPersonActive());
        }

        private void ApplyDofParams(float focusDistance, bool enabled, bool isObserver3P)
        {
            Camera cam = mainCameraTransform != null ? mainCameraTransform.GetComponent<Camera>() : Camera.main;
            if (cam == null) cam = Camera.main;
            if (cam != null && cam.usePhysicalProperties)
            {
                cam.usePhysicalProperties = false;
            }

            if (globalVolume == null) globalVolume = FindFirstObjectByType<Volume>();
            if (globalVolume == null) return;
            VolumeProfile prof = Application.isPlaying ? globalVolume.profile : globalVolume.sharedProfile;
            if (prof == null) return;

            UpdateDistanceExposureAndVignette(prof);

            if (!prof.TryGet<DepthOfField>(out var dof))
            {
                dof = prof.Add<DepthOfField>(true);
            }

            if (!enabled || XRSettings.isDeviceActive)
            {
                dof.mode.Override(DepthOfFieldMode.Off);
                dof.active = false;
                return;
            }

            float d = Mathf.Clamp(focusDistance, 0.45f, 45f);
            dof.active = true;
            dof.mode.Override(DepthOfFieldMode.Gaussian);
            dof.highQualitySampling.Override(false);

            if (isObserver3P)
            {
                bool hallDouble = observerController != null &&
                                  observerController.zoneMode == ObserverZoneMode.RoomHall &&
                                  stageController != null &&
                                  stageController.IsHallDoubleScaleActive;
                if (hallDouble)
                {
                    dof.gaussianStart.Override(d * 2.15f);
                    dof.gaussianEnd.Override(d * 3.60f);
                    dof.gaussianMaxRadius.Override(0.45f);
                }
                else
                {
                    dof.gaussianStart.Override(d * 1.45f);
                    dof.gaussianEnd.Override(d * 2.75f);
                    dof.gaussianMaxRadius.Override(0.68f);
                }
            }
            else
            {
                dof.gaussianStart.Override(d * 1.38f);
                dof.gaussianEnd.Override(d * 2.55f);
                dof.gaussianMaxRadius.Override(0.65f);
            }
        }

        private void UpdateDistanceExposureAndVignette(VolumeProfile prof)
        {
            if (mainCameraTransform == null && Camera.main != null) mainCameraTransform = Camera.main.transform;
            if (mainCameraTransform == null || stageRoot == null) return;

            float curScale = stageController != null
                ? Mathf.Max(0.01f, stageController.CurrentScale)
                : Mathf.Max(0.01f, stageRoot.lossyScale.x);
            Vector3 townCenterWS = stageRoot.TransformPoint(new Vector3(0f, 2.2f, -3.0f));
            float distStageLocal = Vector3.Distance(mainCameraTransform.position, townCenterWS) / curScale;
            float close01 = Mathf.Clamp01(Mathf.InverseLerp(17.5f, 8.2f, distStageLocal));

            bool inTownObserver = observerController != null &&
                                  observerController.zoneMode == ObserverZoneMode.InsideTown &&
                                  (WeatherTownUserSettings.ViewMode == CameraViewMode.ObserverThirdPerson ||
                                   WeatherTownUserSettings.ViewMode == CameraViewMode.ObserverFirstPerson);
            if (inTownObserver) close01 = Mathf.Max(close01, 0.95f);

            // Calibrated URP post-exposure for smooth warm midtones across Wide/Hall & Town/Closeup
            float targetEv = Mathf.Lerp(0.08f, -0.06f, close01);
            if (!_evInit || !Application.isPlaying || Mathf.Abs(targetEv - _smoothedFixedEv) > 0.30f)
            {
                _smoothedFixedEv = targetEv;
                _evInit = true;
            }
            else
            {
                _smoothedFixedEv = Mathf.Lerp(_smoothedFixedEv, targetEv, Mathf.Clamp01(Time.deltaTime * 5f));
            }

            if (prof.TryGet<ColorAdjustments>(out var ca))
            {
                ca.active = true;
                ca.postExposure.Override(_smoothedFixedEv);
            }
            if (prof.TryGet<Vignette>(out var vig))
            {
                vig.active = true;
                vig.intensity.Override(Mathf.Lerp(0.065f, 0.035f, close01));
            }
        }
    }
}
