using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

namespace WeatherTown
{
    public enum StageScaleMode
    {
        DioramaTable = 0,
        TheatreAudience = 1
    }

    [Serializable]
    public class ScaledLightEntry
    {
        public Light light;
        public float rangeAtDiorama;
        public float intensityAtDiorama;
    }

    public class WeatherTownVRStageController : MonoBehaviour
    {
        [Header("Scene References")]
        public Transform stageRoot;
        public Transform xrOriginRoot;
        public GameObject dioramaPedestal;
        public GameObject exhibitionRoom;
        public GameObject auditoriumEnclosure;
        public GameObject legacyAuditoriumObj;
        public List<Light> auditoriumOnlyLights = new List<Light>();
        public List<Light> dioramaOnlyLights = new List<Light>();

        [Header("Scale Presets")]
        public const float GlobalSceneScaleMultiplier = 0.80f; // Scene scaled down 20% overall
        public StageScaleMode currentMode = StageScaleMode.DioramaTable;
        public float dioramaScale = 0.085f;
        public float dioramaHallScaleMultiplier = 1.0f;
        public float dioramaStageY = 0.78f;
        public float theatreScale = 0.45f;
        public float theatreStageY = 0.6075f;

        public bool IsHallDoubleScaleActive => currentMode == StageScaleMode.DioramaTable && dioramaHallScaleMultiplier > 1.05f;

        [Header("VR Player Spawn Points")]
        public Vector3 dioramaSpawnPos = new Vector3(0f, 0f, -1.78f); // * 0.80 = -1.424m -> ~36cm seated reach to front console!
        public Vector3 theatreSpawnPos = new Vector3(0f, 0.08f, -8.8f);

        [Header("Photometric Scaled Lights & Fog")]
        public List<ScaledLightEntry> scaledLights = new List<ScaledLightEntry>();
        public float baseFogDensityDiorama = 0.020f;
        public float theatreFogDensityScale = 0.425f;

        [Header("Miniature Height Adjustment")]
        public float heightOffset = 0f;
        public float minHeightOffset = -0.45f;
        public float maxHeightOffset = 0.45f;

        [Header("VR Interactor References")]
        public List<XRRayInteractor> rayInteractors = new List<XRRayInteractor>();
        public List<XRInteractorLineVisual> lineVisuals = new List<XRInteractorLineVisual>();
        public bool manualHotkeyScaleEnabled = true;

        public event Action<StageScaleMode, float> OnScaleModeChanged;

        private InputAction _vrToggleAction;
        private bool _initialDesktopPoseApplied;
        private bool _hallScaleCacheReady;
        private Vector3 _pedestalOrigScale = Vector3.one;
        private Vector3 _exRoomOrigScale = Vector3.one;
        private Vector3 _audOrigScale = Vector3.one;
        private Vector3 _legacyAudOrigScale = Vector3.one;
        private float _lastShadowScale = -1f;
        private GameObject _voidTeleportFloor;
        private GameObject _voidStageHalo;
        private Material _voidHaloMat;
        private Texture2D _voidHaloTex;
        private Material _runtimeGradientSkyMat;
        private StagePedestalBuilder _pedestalBuilder;

        private void Awake()
        {
            // Sanitize coplanar two-material wall Z-fighting on hero workshops & theatre brass trims
            // BEFORE StageProgressiveRevealController scales/hides buildings in Start().
            if (stageRoot != null)
            {
                WallZFightSanitizer.ApplyAll(stageRoot);
            }
        }

        private void OnEnable()
        {
            _vrToggleAction = new InputAction("ToggleScale", InputActionType.Button);
            _vrToggleAction.AddBinding("<XRController>{LeftHand}/primaryButton");
            _vrToggleAction.AddBinding("<XRController>{RightHand}/primaryButton");
            _vrToggleAction.performed += OnVrTogglePerformed;
            _vrToggleAction.Enable();

            // P1: Explicitly enable embedded InputActions on TrackedPoseDriver & rebind hand controllers to OpenXR Aim Pose (pointerPosition/pointerRotation)
            if (xrOriginRoot != null)
            {
                foreach (var tpd in xrOriginRoot.GetComponentsInChildren<TrackedPoseDriver>(true))
                {
                    string goName = tpd.gameObject.name;
                    if (goName.IndexOf("LeftHand", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        var pa = new InputAction("LeftAimPos", InputActionType.Value, "<XRController>{LeftHand}/pointerPosition");
                        var ra = new InputAction("LeftAimRot", InputActionType.Value, "<XRController>{LeftHand}/pointerRotation");
                        tpd.positionInput = new InputActionProperty(pa);
                        tpd.rotationInput = new InputActionProperty(ra);
                    }
                    else if (goName.IndexOf("RightHand", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        var pa = new InputAction("RightAimPos", InputActionType.Value, "<XRController>{RightHand}/pointerPosition");
                        var ra = new InputAction("RightAimRot", InputActionType.Value, "<XRController>{RightHand}/pointerRotation");
                        tpd.positionInput = new InputActionProperty(pa);
                        tpd.rotationInput = new InputActionProperty(ra);
                    }
                    tpd.positionInput.action?.Enable();
                    tpd.rotationInput.action?.Enable();
                }
                // Permanently silence ALL legacy XRI RayInteractors & XRInteractorLineVisuals on XR Origin so
                // VRHandGestureRig renders strictly ONE crisp warm-gold aim ray (ZERO duplicate double lasers!).
                foreach (var ray in xrOriginRoot.GetComponentsInChildren<XRRayInteractor>(true))
                {
                    ray.enabled = false;
                }
                foreach (var lv in xrOriginRoot.GetComponentsInChildren<XRInteractorLineVisual>(true))
                {
                    lv.enabled = false;
                }
                foreach (var lr in xrOriginRoot.GetComponentsInChildren<LineRenderer>(true))
                {
                    lr.enabled = false;
                }
                foreach (var dir in xrOriginRoot.GetComponentsInChildren<XRDirectInteractor>(true))
                {
                    dir.selectInput?.inputActionPerformed?.Enable();
                    dir.selectInput?.inputActionValue?.Enable();
                }
            }
        }

        private void OnDisable()
        {
            if (_vrToggleAction != null)
            {
                _vrToggleAction.performed -= OnVrTogglePerformed;
                _vrToggleAction.Disable();
                _vrToggleAction.Dispose();
                _vrToggleAction = null;
            }
        }

        private void Start()
        {
            EnsureGradientVoidEnvironment();
            if (!XRSettings.isDeviceActive)
            {
                ApplyMode(StageScaleMode.DioramaTable, true);
                SetRayInteractorsVisible(false);
                return;
            }
            ApplyMode(currentMode, true);
            // Hide legacy XRI straight white/red line visuals so VRHandGestureRig renders ONE crisp accurate OpenXR Aim laser!
            SetRayInteractorsVisible(false);
        }

        private void OnDestroy()
        {
            if (_voidHaloMat != null) Destroy(_voidHaloMat);
            if (_voidHaloTex != null) Destroy(_voidHaloTex);
            if (_runtimeGradientSkyMat != null) Destroy(_runtimeGradientSkyMat);
        }

        /// <summary>
        /// Item 8: Replaces the enclosed dark room with an open 360° gradient void skybox,
        /// an invisible y=0 teleport floor collider, and a subtle luminous grounding halo under the floating miniature stage.
        /// </summary>
        private void EnsureGradientVoidEnvironment()
        {
            // 1. Ensure Main Camera renders the 360° gradient skybox instead of solid black
            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.Skybox;
            }

            // 2. Cohesive Hand-Painted Gouache Nocturnal Prussian-Teal & Warm Candlelight Mist Skybox (matches 《一平方米的天气》!)
            Shader skyShader = Shader.Find("WeatherTown/URP_TheatreGradientSky");
            if (skyShader != null)
            {
                Material skyMat = RenderSettings.skybox;
                if (skyMat == null || skyMat.shader != skyShader)
                {
                    _runtimeGradientSkyMat = new Material(skyShader) { name = "Runtime_GradientVoidSky" };
                    skyMat = _runtimeGradientSkyMat;
                    RenderSettings.skybox = skyMat;
                }
                // P1-07 Enriched 3-tier Prussian-Midnight -> Twilight-Cerulean -> Deep-Indigo Gouache Void (zero dusty grey wash!)
                skyMat.SetColor("_TopColor", new Color(0.016f, 0.044f, 0.122f, 1f));
                skyMat.SetColor("_MiddleColor", new Color(0.040f, 0.095f, 0.198f, 1f));
                skyMat.SetColor("_HorizonGlowColor", new Color(0.105f, 0.148f, 0.232f, 1f));
                skyMat.SetColor("_BottomColor", new Color(0.012f, 0.028f, 0.064f, 1f));
                skyMat.SetFloat("_Exposure", 1.18f);
            }

            // 3. Invisible flat ground plane at y=0 for physics & spatial grounding
            if (_voidTeleportFloor == null)
            {
                _voidTeleportFloor = GameObject.Find("VR_VoidTeleportFloor");
                if (_voidTeleportFloor == null)
                {
                    _voidTeleportFloor = new GameObject("VR_VoidTeleportFloor");
                    _voidTeleportFloor.transform.position = Vector3.zero;
                    var bc = _voidTeleportFloor.AddComponent<BoxCollider>();
                    bc.center = new Vector3(0f, -0.04f, 0f);
                    bc.size = new Vector3(44f, 0.08f, 44f);
                }
            }

            // 4. Warm Ink-Wash Floor Grounding Rug & Delicate Antique-Brass Compass Hairline beneath the Walnut Stage Pedestal
            if (_voidStageHalo == null)
            {
                _voidStageHalo = GameObject.Find("VR_VoidStageHalo");
                if (_voidStageHalo == null)
                {
                    _voidStageHalo = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    _voidStageHalo.name = "VR_VoidStageHalo";
                    var col = _voidStageHalo.GetComponent<Collider>();
                    if (col != null) Destroy(col);
                    _voidStageHalo.transform.position = new Vector3(0f, 0.003f, -0.03f);
                    _voidStageHalo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                    _voidStageHalo.transform.localScale = new Vector3(4.2f, 4.2f, 1f);

                    const int texSz = 128;
                    _voidHaloTex = new Texture2D(texSz, texSz, TextureFormat.RGBA32, false)
                    {
                        wrapMode = TextureWrapMode.Clamp,
                        filterMode = FilterMode.Bilinear
                    };
                    var px = new Color[texSz * texSz];
                    for (int y = 0; y < texSz; y++)
                    {
                        float ny = (y + 0.5f) / texSz * 2f - 1f;
                        for (int x = 0; x < texSz; x++)
                        {
                            float nx = (x + 0.5f) / texSz * 2f - 1f;
                            float r = Mathf.Sqrt(nx * nx + ny * ny);
                            // Soft indigo ink contact shadow under pedestal + understated hairline brass museum compass ring
                            float pool = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(r));
                            float innerShadow = Mathf.SmoothStep(0.56f, 0.12f, r) * 0.42f;
                            float brassRing = Mathf.Exp(-Mathf.Pow((r - 0.56f) * 58f, 2f)) * 0.24f;
                            float outerRing = Mathf.Exp(-Mathf.Pow((r - 0.78f) * 64f, 2f)) * 0.11f;
                            float alpha = Mathf.Clamp01(pool * pool * 0.26f + innerShadow + brassRing + outerRing);
                            Color inkCol = new Color(0.022f, 0.040f, 0.068f, alpha);
                            Color brassCol = new Color(0.84f, 0.68f, 0.38f, alpha);
                            px[y * texSz + x] = Color.Lerp(inkCol, brassCol, Mathf.Clamp01((brassRing + outerRing) * 2.4f));
                        }
                    }
                    _voidHaloTex.SetPixels(px);
                    _voidHaloTex.Apply(false, true);

                    Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                    _voidHaloMat = new Material(sh) { name = "VR_VoidStageHalo_Mat" };
                    if (_voidHaloMat.HasProperty("_Surface")) _voidHaloMat.SetFloat("_Surface", 1f);
                    if (_voidHaloMat.HasProperty("_SrcBlend")) _voidHaloMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    if (_voidHaloMat.HasProperty("_DstBlend")) _voidHaloMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    if (_voidHaloMat.HasProperty("_ZWrite")) _voidHaloMat.SetFloat("_ZWrite", 0f);
                    if (_voidHaloMat.HasProperty("_BaseMap")) _voidHaloMat.SetTexture("_BaseMap", _voidHaloTex);
                    if (_voidHaloMat.HasProperty("_MainTex")) _voidHaloMat.SetTexture("_MainTex", _voidHaloTex);
                    if (_voidHaloMat.HasProperty("_BaseColor")) _voidHaloMat.SetColor("_BaseColor", Color.white);
                    _voidHaloMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    _voidHaloMat.renderQueue = (int)RenderQueue.Transparent;

                    var mr = _voidStageHalo.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = _voidHaloMat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                }
            }
        }

        private void OnVrTogglePerformed(InputAction.CallbackContext _)
        {
            if (VRIntroSplashController.IsSplashActive) return;
            ToggleMode();
        }

        private float _nightSkyTime;
        private float _nightWeatherSeed = 1.7f;

        private void UpdateOuterNightSkyWeather(float dt)
        {
            Material skyMat = RenderSettings.skybox;
            if (skyMat == null || !skyMat.HasProperty("_CloudCover")) return;
            _nightSkyTime += Mathf.Clamp(dt, 0f, 0.05f);
            // Smooth nocturnal weather cycles: clear starry night <-> drifting cloud veil <-> rising silver moon
            float cloudCycle = 0.5f + 0.5f * Mathf.Sin(_nightSkyTime * 0.048f + _nightWeatherSeed) * 0.65f
                             + 0.35f * Mathf.Cos(_nightSkyTime * 0.019f + 2.1f);
            float cloudCover = Mathf.Clamp(Mathf.Lerp(0.16f, 0.78f, cloudCycle), 0.14f, 0.82f);
            float moonAz = -0.78f + Mathf.Sin(_nightSkyTime * 0.014f) * 1.15f;
            float moonEl = 0.12f + 0.38f * (0.5f + 0.5f * Mathf.Sin(_nightSkyTime * 0.022f - 0.5f));
            Vector3 moonDir = new Vector3(
                Mathf.Sin(moonAz) * Mathf.Cos(moonEl),
                Mathf.Sin(moonEl),
                Mathf.Cos(moonAz) * Mathf.Cos(moonEl)).normalized;
            float moonVis = Mathf.Clamp01(Mathf.SmoothStep(0.02f, 0.20f, moonEl) * 0.95f);

            skyMat.SetFloat("_CloudCover", cloudCover);
            skyMat.SetFloat("_CloudDrift", _nightSkyTime);
            skyMat.SetVector("_OuterMoonDir", new Vector4(moonDir.x, moonDir.y, moonDir.z, 1f));
            skyMat.SetFloat("_OuterMoonVis", moonVis);
        }

        private void Update()
        {
            UpdateOuterNightSkyWeather(Time.deltaTime);
            if (XRSettings.isDeviceActive) return; // #8 Disable legacy PC keyboard scale hotkeys in VR
            if (WeatherTownUserSettings.IsSettingsOpen || WeatherTownUserSettings.IsRebinding) return;
            var kb = Keyboard.current;
            if (kb == null || !manualHotkeyScaleEnabled) return;

            if (WeatherTownUserSettings.WasPressedThisFrame(GameAction.ToggleScale))
            {
                ToggleMode();
            }
            else if (kb.digit1Key.wasPressedThisFrame)
            {
                ApplyMode(StageScaleMode.DioramaTable, true);
            }
            else if (kb.digit2Key.wasPressedThisFrame)
            {
                ApplyMode(StageScaleMode.TheatreAudience, true);
            }
            else if (kb.rKey.wasPressedThisFrame)
            {
                heightOffset = 0f;
                ApplyMode(currentMode, false);
            }

            if (currentMode == StageScaleMode.DioramaTable)
            {
                float delta = 0f;
                if (kb.upArrowKey.isPressed || kb.pageUpKey.isPressed) delta += Time.deltaTime * 0.35f;
                if (kb.downArrowKey.isPressed || kb.pageDownKey.isPressed) delta -= Time.deltaTime * 0.35f;
                if (Mathf.Abs(delta) > 1e-5f)
                {
                    heightOffset = Mathf.Clamp(heightOffset + delta, minHeightOffset, maxHeightOffset);
                    ApplyMode(StageScaleMode.DioramaTable, false);
                }
            }
        }

        public void ToggleMode()
        {
            StageScaleMode next = currentMode == StageScaleMode.DioramaTable
                ? StageScaleMode.TheatreAudience
                : StageScaleMode.DioramaTable;
            ApplyMode(next, true);
        }

        private void EnsureHallScaleCache()
        {
            if (_hallScaleCacheReady) return;
            if (dioramaPedestal != null) _pedestalOrigScale = dioramaPedestal.transform.localScale;
            if (exhibitionRoom != null) _exRoomOrigScale = exhibitionRoom.transform.localScale;
            if (auditoriumEnclosure != null) _audOrigScale = auditoriumEnclosure.transform.localScale;
            if (legacyAuditoriumObj != null) _legacyAudOrigScale = legacyAuditoriumObj.transform.localScale;
            _hallScaleCacheReady = true;
        }

        public void SetDioramaHallDoubleScale(bool enableDouble)
        {
            float targetMul = enableDouble ? 2.0f : 1.0f;
            if (Mathf.Abs(dioramaHallScaleMultiplier - targetMul) < 1e-3f) return;

            EnsureHallScaleCache();
            dioramaHallScaleMultiplier = targetMul;
            ApplyModeInternal(currentMode, movePlayer: false, notifyListeners: false);
            Physics.SyncTransforms();

            var lightingDir = FindFirstObjectByType<TheatreLightingDirector>();
            if (lightingDir != null)
            {
                lightingDir.RefreshLiveActLighting();
            }
        }

        public void ApplyMode(StageScaleMode mode, bool movePlayer)
        {
            ApplyModeInternal(mode, movePlayer, notifyListeners: true);
        }

        private void ApplyModeInternal(StageScaleMode mode, bool movePlayer, bool notifyListeners)
        {
            if (stageRoot == null)
            {
                currentMode = mode;
                return;
            }

            EnsureHallScaleCache();

            float prevScale = stageRoot.localScale.x;
            Vector3 prevStagePos = stageRoot.position;
            bool isDesktopFree = !XRSettings.isDeviceActive && WeatherTownUserSettings.ViewMode == CameraViewMode.FreeRoam;

            currentMode = mode;
            bool isDiorama = mode == StageScaleMode.DioramaTable;
            float hallMul = isDiorama ? Mathf.Max(1.0f, dioramaHallScaleMultiplier) : 1.0f;
            float targetScale = (isDiorama ? (dioramaScale * hallMul) : theatreScale) * GlobalSceneScaleMultiplier;
            stageRoot.localScale = Vector3.one * targetScale;
            Shader.SetGlobalFloat("_WeatherStageScale", targetScale);

            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urpAsset)
            {
                if (XRSettings.isDeviceActive)
                    urpAsset.shadowDistance = isDiorama ? (6.5f * GlobalSceneScaleMultiplier) : (18.0f * GlobalSceneScaleMultiplier);
                else
                    urpAsset.shadowDistance = isDiorama ? (12.0f * hallMul * GlobalSceneScaleMultiplier) : (36.0f * GlobalSceneScaleMultiplier);
            }

            Vector3 nextStagePos;
            if (isDiorama)
            {
                if (XRSettings.isDeviceActive)
                {
                    // Standalone VR ergonomics: keep 20%-shrunk miniature stage at comfortable waist/tabletop height (0.78m default)
                    nextStagePos = new Vector3(0f, Mathf.Clamp(dioramaStageY + heightOffset, 0.28f, 1.35f), 0f);
                }
                else
                {
                    // PC gallery mode: seat stage deck & proscenium pillars flush on gallery floor (y = 0)
                    nextStagePos = new Vector3(0f, heightOffset + 1.35f * targetScale, 0f);
                }
            }
            else
            {
                nextStagePos = new Vector3(0f, theatreStageY * GlobalSceneScaleMultiplier, 0f);
            }
            stageRoot.position = nextStagePos;

            if (dioramaPedestal != null)
            {
                dioramaPedestal.transform.localScale = _pedestalOrigScale * GlobalSceneScaleMultiplier;
                dioramaPedestal.SetActive(false);
            }

            // Item 8: Permanently disable enclosed Exhibition_DarkRoom, AuditoriumEnclosure & enclosed room lights -> pure 360° gradient void!
            if (exhibitionRoom != null)
            {
                exhibitionRoom.SetActive(false);
            }
            if (auditoriumEnclosure != null)
            {
                auditoriumEnclosure.SetActive(false);
            }
            if (legacyAuditoriumObj != null)
            {
                legacyAuditoriumObj.SetActive(false);
            }
            if (auditoriumOnlyLights != null)
            {
                for (int i = 0; i < auditoriumOnlyLights.Count; i++)
                {
                    if (auditoriumOnlyLights[i] != null) auditoriumOnlyLights[i].enabled = false;
                }
            }
            if (dioramaOnlyLights != null)
            {
                for (int i = 0; i < dioramaOnlyLights.Count; i++)
                {
                    if (dioramaOnlyLights[i] != null) dioramaOnlyLights[i].enabled = false;
                }
            }
            if (Application.isPlaying)
            {
                EnsureGradientVoidEnvironment();
                if (_pedestalBuilder == null)
                {
                    _pedestalBuilder = GetComponent<StagePedestalBuilder>();
                    if (_pedestalBuilder == null) _pedestalBuilder = gameObject.AddComponent<StagePedestalBuilder>();
                }
                _pedestalBuilder.EnsureBuiltAndSync(stageRoot, currentMode);
                if (_voidStageHalo != null)
                {
                    float haloSize = isDiorama ? 4.4f * GlobalSceneScaleMultiplier : 19.0f * GlobalSceneScaleMultiplier;
                    _voidStageHalo.transform.localScale = new Vector3(haloSize, haloSize, 1f);
                    float floorY = XRSettings.isDeviceActive ? 0.003f : Mathf.Min(0.003f, nextStagePos.y - 0.66f * (isDiorama ? 1f : 4.2f) + 0.003f);
                    _voidStageHalo.transform.position = new Vector3(0f, floorY, -0.03f);
                }
            }

            if (movePlayer && xrOriginRoot != null)
            {
                Vector3 rawSpawn = mode == StageScaleMode.DioramaTable ? dioramaSpawnPos : theatreSpawnPos;
                // P0-03 seated reach guarantee: never let stale serialized scene spawn sit farther than -1.80 (-1.44m world) in VR!
                if (XRSettings.isDeviceActive && mode == StageScaleMode.DioramaTable && rawSpawn.z < -1.80f)
                {
                    rawSpawn.z = -1.78f;
                }
                Vector3 spawnPos = new Vector3(rawSpawn.x * GlobalSceneScaleMultiplier, rawSpawn.y, rawSpawn.z * GlobalSceneScaleMultiplier);
                if (Application.isPlaying && isDesktopFree)
                {
                    if (!_initialDesktopPoseApplied)
                    {
                        _initialDesktopPoseApplied = true;
                        xrOriginRoot.SetPositionAndRotation(spawnPos, Quaternion.identity);
                        var deskCam = xrOriginRoot.GetComponentInChildren<DesktopPreviewCamera>(true);
                        deskCam?.ApplyPresetForScale(currentMode, allowRotationOverride: true);
                    }
                    else if (prevScale > 0.001f && Mathf.Abs(targetScale - prevScale) > 1e-4f)
                    {
                        Vector3 rel = xrOriginRoot.position - prevStagePos;
                        float scaleMul = targetScale / prevScale;
                        xrOriginRoot.position = nextStagePos + rel * scaleMul;
                        var deskCam = xrOriginRoot.GetComponentInChildren<DesktopPreviewCamera>(true);
                        deskCam?.ResolveOverlapAtCurrentPosition();
                    }
                }
                else
                {
                    if (XRSettings.isDeviceActive || WeatherTownUserSettings.ViewMode == CameraViewMode.FreeRoam)
                    {
                        xrOriginRoot.SetPositionAndRotation(spawnPos, Quaternion.identity);
                        if (!XRSettings.isDeviceActive)
                        {
                            var deskCam = xrOriginRoot.GetComponentInChildren<DesktopPreviewCamera>(true);
                            deskCam?.ApplyPresetForScale(currentMode, allowRotationOverride: true);
                        }
                    }
                }
            }

            UpdatePhotometricLights();
            UpdateFogForScale();
            if (stageRoot != null)
            {
                Shader.SetGlobalVector("_WeatherStageCenterWS", new Vector4(stageRoot.position.x, stageRoot.position.y, stageRoot.position.z, targetScale));
                if (prevScale > 0.001f && Mathf.Abs(targetScale - prevScale) > 1e-4f)
                {
                    Transform dustRoot = stageRoot.Find("Stage_FloatingDustMotes");
                    if (dustRoot != null)
                    {
                        foreach (var ps in dustRoot.GetComponentsInChildren<ParticleSystem>(true))
                        {
                            if (ps == null) continue;
                            var m = ps.main;
                            m.simulationSpace = ParticleSystemSimulationSpace.Local;
                            m.scalingMode = ParticleSystemScalingMode.Hierarchy;
                            ps.Clear(true);
                            ps.Simulate(2.0f, true, true);
                            ps.Play(true);
                        }
                    }
                }
            }
            if (notifyListeners)
            {
                OnScaleModeChanged?.Invoke(currentMode, targetScale);
            }
        }

        public float CurrentScale => (currentMode == StageScaleMode.DioramaTable
            ? dioramaScale * Mathf.Max(1.0f, dioramaHallScaleMultiplier)
            : theatreScale) * GlobalSceneScaleMultiplier;

        public void UpdatePhotometricLights()
        {
            float targetScale = CurrentScale;
            float ratio = targetScale / Mathf.Max(0.001f, dioramaScale);
            float sq = ratio * ratio;
            foreach (var entry in scaledLights)
            {
                if (entry == null || entry.light == null) continue;
                entry.light.range = entry.rangeAtDiorama * ratio;
                entry.light.intensity = entry.intensityAtDiorama * sq;
            }
            if (stageRoot != null && Mathf.Abs(targetScale - _lastShadowScale) > 1e-4f)
            {
                _lastShadowScale = targetScale;
            }
        }

        public void SetActFog(Color fogColor, float densityAtDiorama)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = fogColor;
            baseFogDensityDiorama = densityAtDiorama;
            UpdateFogForScale();
        }

        public void UpdateFogForScale()
        {
            bool isDiorama = currentMode == StageScaleMode.DioramaTable;
            float hallMul = isDiorama ? Mathf.Max(1.0f, dioramaHallScaleMultiplier) : 1.0f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = isDiorama ? (0.0085f / Mathf.Lerp(1.0f, hallMul, 0.5f)) : 0.0042f;
        }

        private float _nextLegacyRaySweepTime;

        private void LateUpdate()
        {
            if (XRSettings.isDeviceActive && Time.unscaledTime >= _nextLegacyRaySweepTime)
            {
                _nextLegacyRaySweepTime = Time.unscaledTime + 0.5f;
                SetRayInteractorsVisible(false);
            }
        }

        public void SetRayInteractorsVisible(bool visible)
        {
            // #4 PERMANENTLY keep ALL legacy XRI RayInteractors & XRInteractorLineVisuals OFF!
            // VRHandGestureRig renders strictly ONE unified on-demand Trigger laser (zero always-on / double rays ever!).
            const bool show = false;
            foreach (var ray in rayInteractors)
            {
                if (ray != null)
                {
                    if (ray.enabled) ray.enabled = show;
                    foreach (var r in ray.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r != null && r.enabled) r.enabled = show;
                    }
                }
            }
            foreach (var lv in lineVisuals)
            {
                if (lv != null)
                {
                    if (lv.enabled) lv.enabled = show;
                    var lr = lv.GetComponent<LineRenderer>();
                    if (lr != null && lr.enabled) lr.enabled = show;
                }
            }
            // Exhaustive safety sweep across ALL descendants of xrOriginRoot so zero orphan XRI lasers ever sneak through!
            if (xrOriginRoot != null)
            {
                foreach (var ray in xrOriginRoot.GetComponentsInChildren<XRRayInteractor>(true))
                {
                    if (ray != null && ray.enabled) ray.enabled = false;
                }
                foreach (var lv in xrOriginRoot.GetComponentsInChildren<XRInteractorLineVisual>(true))
                {
                    if (lv != null && lv.enabled) lv.enabled = false;
                }
                foreach (var lr in xrOriginRoot.GetComponentsInChildren<LineRenderer>(true))
                {
                    if (lr != null && lr.enabled) lr.enabled = false;
                }
            }
        }
    }
}
