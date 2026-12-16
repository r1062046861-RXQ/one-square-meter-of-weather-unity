using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

namespace WeatherTown.V42VrUrp.Editor
{
    /// <summary>
    /// Non-destructive PICO Space Program 2026 & VibeLab build configurator.
    /// Step 1 (SetPicoOpenXrDefineFromCLI): enables ENABLE_PICO_OPENXR_SDK + required Android PlayerSettings.
    /// Step 2 (ConfigureForPicoVibeLabFromCLI): activates official PICO Unity OpenXR features & profiles,
    /// disables Meta/Oculus/Foveation features, and enforces strict VibeLab export contract.
    /// </summary>
    public static class PicoVibeLabConfigurator
    {
        [MenuItem("WeatherTown/V42 VR-URP/PICO VibeLab Step 1: Set ENABLE_PICO_OPENXR_SDK")]
        public static void SetPicoOpenXrDefineFromCLI()
        {
            Debug.Log("[PicoVibeLabConfigurator] === Step 1: Setting ENABLE_PICO_OPENXR_SDK & Android Entry ===");
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            }

            PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android, out string[] existing);
            var defs = new HashSet<string>(existing ?? Array.Empty<string>(), StringComparer.Ordinal);
            defs.Add("ENABLE_PICO_OPENXR_SDK");
            defs.Remove("ENABLE_PICO_XR_SDK");
            defs.Remove("PICO_MS_SDK");
            PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.Android, defs.ToArray());

            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;
            PlayerSettings.Android.forceSDCardPermission = false;

            AssetDatabase.SaveAssets();
            Debug.Log("[PicoVibeLabConfigurator] Step 1 DONE. Android defines: " + string.Join(";", defs));
        }

        [MenuItem("WeatherTown/V42 VR-URP/PICO VibeLab Step 2: Configure OpenXR + API 35")]
        public static void ConfigureForPicoVibeLabFromCLI()
        {
            Debug.Log("[PicoVibeLabConfigurator] === Step 2: Starting PICO OpenXR + VibeLab Configuration ===");

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            }

            // 1. PlayerSettings strict VibeLab + PICO Project Validation contract
            PlayerSettings.productName = "一平方米的天气";
            PlayerSettings.bundleVersion = "1.0.3";
            PlayerSettings.Android.bundleVersionCode = 103;
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.weathertown.vr.urp");

            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;
            PlayerSettings.Android.forceSDCardPermission = false;

            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)35;
            PlayerSettings.Android.useCustomKeystore = false;
            PlayerSettings.Android.keystoreName = string.Empty;
            PlayerSettings.Android.keyaliasName = string.Empty;

            EditorUserBuildSettings.androidCreateSymbols = AndroidCreateSymbols.Disabled;
            UserBuildSettings.DebugSymbols.level = Unity.Android.Types.DebugSymbolLevel.None;

            Debug.Log($"[PicoVibeLabConfigurator] PlayerSettings: product='{PlayerSettings.productName}' version='{PlayerSettings.bundleVersion}'({PlayerSettings.Android.bundleVersionCode}) appId='{PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.Android)}' minSdk={PlayerSettings.Android.minSdkVersion} targetSdk={PlayerSettings.Android.targetSdkVersion} arch={PlayerSettings.Android.targetArchitectures} entry={PlayerSettings.Android.applicationEntry} orient={PlayerSettings.defaultInterfaceOrientation} customKeystore={PlayerSettings.Android.useCustomKeystore} debugSymbols={UserBuildSettings.DebugSymbols.level}");

            // 1b. Ensure PXR_Settings asset exists & is registered in EditorBuildSettings (prevents PXR_BuildProcessor NRE)
            const string pxrSettingsKey = "ByteDance.PICO.XR.Settings";
            const string pxrSettingsPath = "Assets/XR/Settings/PXR_Settings.asset";
            if (!EditorBuildSettings.TryGetConfigObject(pxrSettingsKey, out UnityEngine.Object existingPxr) || existingPxr == null)
            {
                var pxrType = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(a => a.GetType("ByteDance.PICO.XR.PXR_Settings"))
                    .FirstOrDefault(t => t != null);
                if (pxrType != null)
                {
                    var asset = AssetDatabase.LoadAssetAtPath(pxrSettingsPath, pxrType);
                    if (asset == null)
                    {
                        if (!AssetDatabase.IsValidFolder("Assets/XR/Settings"))
                        {
                            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(Application.dataPath, "XR/Settings"));
                        }
                        asset = ScriptableObject.CreateInstance(pxrType);
                        AssetDatabase.CreateAsset(asset, pxrSettingsPath);
                    }
                    EditorBuildSettings.AddConfigObject(pxrSettingsKey, asset, true);
                    Debug.Log($"[PicoVibeLabConfigurator] Registered {pxrSettingsKey} -> {pxrSettingsPath}");
                }
            }

            // 1b-2. Ensure Assets/Resources/PICOProjectSetting.asset exists BEFORE build (prevents runtime Resources.Load null NRE in OpenXR CreateSessionIfNeeded!)
            //       and enable ControllersAndHands so PICO OS 6 launches cleanly in both controller and eye-hand modes.
            var openXrProjType = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("ByteDance.PICO.OpenXR.PXR_OpenXRProjectSetting"))
                .FirstOrDefault(t => t != null);
            if (openXrProjType != null)
            {
                var getCfg = openXrProjType.GetMethod("GetProjectConfig", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                var cfgObj = getCfg?.Invoke(null, null) as UnityEngine.Object;
                if (cfgObj != null)
                {
                    var cfgSo = new SerializedObject(cfgObj);
                    var pHand = cfgSo.FindProperty("isHandTracking");
                    if (pHand != null) pHand.boolValue = true;
                    var pHandType = cfgSo.FindProperty("handTrackingSupportType");
                    if (pHandType != null) pHandType.intValue = 0; // HandTrackingSupport.ControllersAndHands
                    var pHighFreq = cfgSo.FindProperty("highFrequencyHand");
                    if (pHighFreq != null) pHighFreq.boolValue = false;
                    var pDispFreq = cfgSo.FindProperty("displayFrequency");
                    if (pDispFreq != null) pDispFreq.intValue = 0; // SystemDisplayFrequency.Default
                    var pFov = cfgSo.FindProperty("foveationEnable");
                    if (pFov != null) pFov.boolValue = false;
                    var pSub = cfgSo.FindProperty("isSubsampledEnabled");
                    if (pSub != null) pSub.boolValue = false;
                    var pEye = cfgSo.FindProperty("isEyeTracking");
                    if (pEye != null) pEye.boolValue = false;
                    var pMr = cfgSo.FindProperty("MRSafeguard");
                    if (pMr != null) pMr.boolValue = false;
                    cfgSo.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(cfgObj);
                    Debug.Log("[PicoVibeLabConfigurator] Configured Assets/Resources/PICOProjectSetting.asset (ControllersAndHands + HandTracking=true + Foveation=false + DisplayFreq=Default).");
                }
            }

            // 1b-3. Enforce PICO Unity OpenXR Known Issue #1: disable URP HDR under Vulkan to prevent Swan/Adreno rendering/black-screen issues
            const string urpAssetPath = "Assets/WeatherTown/VR_URP/Settings/URP_AndroidVR_Asset.asset";
            var urpObj = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.RenderPipelineAsset>(urpAssetPath);
            if (urpObj != null)
            {
                var urpSo = new SerializedObject(urpObj);
                var pHdr = urpSo.FindProperty("m_SupportsHDR");
                if (pHdr != null) pHdr.boolValue = false;
                var pGrading = urpSo.FindProperty("m_ColorGradingMode");
                if (pGrading != null) pGrading.intValue = 0; // ColorGradingMode.LowDynamicRange
                urpSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(urpObj);
                Debug.Log("[PicoVibeLabConfigurator] Updated URP_AndroidVR_Asset: m_SupportsHDR=false, m_ColorGradingMode=LDR (PICO Vulkan+URP Known Issue #1 fix).");
            }
            else
            {
                Debug.LogWarning($"[PicoVibeLabConfigurator] Could not find URP asset at {urpAssetPath}!");
            }

            // Disable VSync in QualitySettings per PICO OpenXR best practices
            QualitySettings.vSyncCount = 0;

            // 1c. Clean stale Assets/XR/Temp leftovers so ARFoundation SimulationSettingsBuildProcessor moves cleanly
            if (AssetDatabase.IsValidFolder("Assets/XR/Temp"))
            {
                AssetDatabase.DeleteAsset("Assets/XR/Temp");
                Debug.Log("[PicoVibeLabConfigurator] Cleaned stale Assets/XR/Temp folder.");
            }

            // 2. XR Plug-in Management: OpenXRLoader ONLY for Android
            var xrGeneral = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
            if (xrGeneral == null || xrGeneral.AssignedSettings == null)
            {
                throw new Exception("[PicoVibeLabConfigurator] Android XRGeneralSettings / AssignedSettings is null!");
            }

            xrGeneral.InitManagerOnStart = true;
            var mgr = xrGeneral.AssignedSettings;
            mgr.automaticLoading = true;
            mgr.automaticRunning = true;

            var existingLoaders = mgr.activeLoaders != null ? mgr.activeLoaders.ToList() : new List<XRLoader>();
            foreach (var l in existingLoaders)
            {
                if (l != null && l.GetType().FullName != typeof(OpenXRLoader).FullName)
                {
                    Debug.Log($"[PicoVibeLabConfigurator] Removing non-OpenXR Android loader: {l.GetType().FullName}");
                    XRPackageMetadataStore.RemoveLoader(mgr, l.GetType().FullName, BuildTargetGroup.Android);
                }
            }
            if (!mgr.activeLoaders.Any(l => l is OpenXRLoader))
            {
                XRPackageMetadataStore.AssignLoader(mgr, typeof(OpenXRLoader).FullName, BuildTargetGroup.Android);
            }
            EditorUtility.SetDirty(mgr);
            EditorUtility.SetDirty(xrGeneral);

            // 3. OpenXR Feature Set & Individual Features
            var featureSet = OpenXRFeatureSetManager.GetFeatureSetWithId(BuildTargetGroup.Android, "com.picoxr.openxr.features");
            if (featureSet != null)
            {
                featureSet.isEnabled = true;
                OpenXRFeatureSetManager.SetFeaturesFromEnabledFeatureSets(BuildTargetGroup.Android);
                Debug.Log("[PicoVibeLabConfigurator] Enabled OpenXR FeatureSet: com.picoxr.openxr.features");
            }
            else
            {
                Debug.LogWarning("[PicoVibeLabConfigurator] OpenXR FeatureSet 'com.picoxr.openxr.features' not found (check ENABLE_PICO_OPENXR_SDK)!");
            }

            var openXr = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if (openXr == null)
            {
                throw new Exception("[PicoVibeLabConfigurator] OpenXRSettings for Android is null!");
            }

            openXr.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
            openXr.depthSubmissionMode = OpenXRSettings.DepthSubmissionMode.Depth24Bit;

            var oxrSo = new SerializedObject(openXr);
            var fovApi = oxrSo.FindProperty("m_foveatedRenderingApi");
            if (fovApi != null) fovApi.intValue = 0;
            oxrSo.ApplyModifiedPropertiesWithoutUndo();

            var features = openXr.GetFeatures<OpenXRFeature>();
            var enabledNames = new List<string>();
            var disabledNames = new List<string>();

            // Explicit allowlist of exact PICO-validated + standard OpenXR features
            // (NO KHRSimpleControllerProfile! DisplayRefreshRateFeature kept OFF because we use native default refresh rate and avoid any SessionCreate NRE risk.)
            var enableTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "PICOFeature",
                "OpenXRExtensions",
                "PICO4ControllerProfile",
                "PICO4UltraControllerProfile",
                "PICONeo3ControllerProfile",
                "PICOG3ControllerProfile",
                "HandTracking",
                "HandInteractionProfile",
                "XrPerformanceSettingsFeature",
            };

            foreach (var f in features)
            {
                if (f == null) continue;
                string tn = f.GetType().Name;
                string full = f.GetType().FullName ?? tn;

                if (enableTypes.Contains(tn))
                {
                    f.enabled = true;
                    enabledNames.Add(tn);
                    EditorUtility.SetDirty(f);
                }
                else
                {
                    // Disable Meta/Oculus, Foveation, Passthrough/MR/Body/Facial/SceneCapture permissions we don't use!
                    if (f.enabled)
                    {
                        f.enabled = false;
                        disabledNames.Add(tn);
                        EditorUtility.SetDirty(f);
                    }
                }
            }

            EditorUtility.SetDirty(openXr);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[PicoVibeLabConfigurator] === Step 2 DONE === Enabled({enabledNames.Count}): [{string.Join(", ", enabledNames)}] | NewlyDisabled({disabledNames.Count}): [{string.Join(", ", disabledNames)}]");
            if (!enabledNames.Contains("PICOFeature") || !enabledNames.Contains("PICO4UltraControllerProfile"))
            {
                throw new Exception("[PicoVibeLabConfigurator] CRITICAL: PICO OpenXR features were NOT enabled! Check ENABLE_PICO_OPENXR_SDK compilation.");
            }
        }
    }
}
