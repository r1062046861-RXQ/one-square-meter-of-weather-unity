using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

namespace WeatherTown.VR_URP.Editor
{
    public static class V42VrUrpMigrator
    {
        private const string SourceScenePath = "Assets/WeatherTown/Scenes/WeatherTown_V41_HDRP.unity";
        private const string TargetScenePath = "Assets/WeatherTown/Scenes/WeatherTown_V42_VR_URP.unity";
        private const string RearFixMeshDir = "Assets/WeatherTown/VR_URP/Meshes";
        private const string SettingsDir = "Assets/WeatherTown/VR_URP/Settings";
        private const string RendererAssetPath = SettingsDir + "/WeatherTown_VR_URP_Renderer.asset";
        private const string PipelineAssetPath = SettingsDir + "/WeatherTown_VR_URP_Asset.asset";
        private const string VolumeProfilePath = SettingsDir + "/WeatherTown_VR_URP_VolumeProfile.asset";

        // Explicit Android VR URP profiles:
        // - Crisp72Hz (default, post-playtest #49 & quest_runtime_10126 12FPS fix): 1.06x + MSAA 2x + 2048 Hard shadow (+52% px vs 0.86, avoids Adreno 740 GMem spill)
        // - UltraCrisp124 (opt-in via env WT_ANDROID_VR_PROFILE=ultra124): 1.24x + MSAA 4x + 2048 Soft PCF (for controlled A/B comparison only)
        private const float AndroidCrisp72HzRenderScale = 1.06f;
        private const int AndroidCrisp72HzMsaa = 2;
        private const float AndroidUltraCrispRenderScale = 1.24f;
        private const int AndroidUltraCrispMsaa = 4;

        private static bool HasProtectedV43RearFixBaseline()
        {
            if (!File.Exists(TargetScenePath) || !Directory.Exists(RearFixMeshDir)) return false;
            return Directory.GetFiles(RearFixMeshDir, "V43_RearFix_*.asset").Length >= 41;
        }

        private static void GuardAgainstOverwritingV43RearFix(string callerName)
        {
            if (Environment.GetEnvironmentVariable("WT_ALLOW_OVERWRITE_V43_REARFIX") == "1") return;
            if (HasProtectedV43RearFixBaseline())
            {
                throw new InvalidOperationException(
                    $"[V42VrUrpMigrator] BLOCKED {callerName}: Protected WT-V42-REARFIX spatial baseline (41 V43_RearFix_*.asset meshes) is installed in {TargetScenePath}. " +
                    "Use '1b. Fast Incremental PC Preview Build' / Android APK builders instead, or set WT_ALLOW_OVERWRITE_V43_REARFIX=1 only on a disposable copy.");
            }
        }

        [MenuItem("WeatherTown/V42 VR-URP/1. Migrate Scene + Build PC Preview")]
        public static void MigrateAndBuildVrUrpPcFromCLI()
        {
            Debug.Log("[V42VrUrpMigrator] === Starting VR-URP Migration & PC Preview Build ===");
            try
            {
                EnsureFolder(SettingsDir);
                UniversalRenderPipelineAsset urpAsset = CreateOrUpdateUrpAssets();
                ConfigureFlowMusicImporters();
                int convertedMats = ConvertAllMaterialsToVrUrp();
                MigrateSceneToVrUrp(urpAsset);
                ConfigureOpenXrAndAndroidSettings();

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                Debug.Log($"[V42VrUrpMigrator] Migration complete! convertedMats={convertedMats}. Starting StandaloneWindows64 build...");
                BuildWindowsPcPlayer();
                Debug.Log("[V42VrUrpMigrator] === PC Preview Build SUCCEEDED ===");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[V42VrUrpMigrator] FAILED: {ex}");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                throw;
            }
        }

        [MenuItem("WeatherTown/V42 VR-URP/1b. Fast Incremental PC Preview Build")]
        public static void BuildPcFastFromCLI()
        {
            Debug.Log("[V42VrUrpMigrator] === Starting Fast Incremental PC Preview Build ===");
            try
            {
                UniversalRenderPipelineAsset pcUrp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelineAssetPath);
                if (pcUrp != null) AssignPipelineToGraphicsAndQuality(pcUrp);
                CreateOrUpdateVolumeProfile();
                ConfigureVoiceOverImporters();
                OptimizeTexturesForCrispVr();
                EnsureTripoPropsWiredInScene();
                if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
                {
                    EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
                }
                SanitizeV43RearFixMeshes();
                BuildWindowsPcPlayer();
                Debug.Log("[V42VrUrpMigrator] === Fast PC Preview Build SUCCEEDED ===");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[V42VrUrpMigrator] Fast PC Build FAILED: {ex}");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                throw;
            }
        }

        public static void SanitizeV43RearFixMeshes()
        {
            string meshDir = "Assets/WeatherTown/VR_URP/Meshes";
            if (!AssetDatabase.IsValidFolder(meshDir)) return;
            string[] guids = AssetDatabase.FindAssets("V43_RearFix_ t:Mesh", new[] { meshDir });
            int fixedMeshes = 0, fixedNormals = 0, fixedTangents = 0;
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                Mesh m = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (m == null || m.vertexCount == 0) continue;
                bool dirty = false;

                Vector3[] norms = m.normals;
                if (norms == null || norms.Length != m.vertexCount)
                {
                    m.RecalculateNormals();
                    norms = m.normals;
                    dirty = true;
                }
                for (int n = 0; n < norms.Length; n++)
                {
                    Vector3 v = norms[n];
                    bool bad = float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) ||
                               float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z) ||
                               v.sqrMagnitude < 1e-6f;
                    if (bad)
                    {
                        norms[n] = Vector3.up;
                        fixedNormals++;
                        dirty = true;
                    }
                    else if (Mathf.Abs(v.sqrMagnitude - 1f) > 0.01f)
                    {
                        norms[n] = v.normalized;
                        dirty = true;
                    }
                }
                if (dirty) m.normals = norms;

                // Always recalculate & sanitize tangents on patched meshes (prevents normalize(0) NaN Bloom blobs on normal-mapped URP Lit shaders!)
                Vector4[] tans = m.tangents;
                bool needRecalcTan = (tans == null || tans.Length != m.vertexCount);
                if (!needRecalcTan)
                {
                    for (int t = 0; t < tans.Length; t++)
                    {
                        Vector4 tv = tans[t];
                        float lsq = tv.x * tv.x + tv.y * tv.y + tv.z * tv.z;
                        if (float.IsNaN(lsq) || float.IsInfinity(lsq) || lsq < 1e-6f) { needRecalcTan = true; break; }
                    }
                }
                if (needRecalcTan)
                {
                    if (m.uv != null && m.uv.Length == m.vertexCount)
                    {
                        m.RecalculateTangents();
                        tans = m.tangents;
                    }
                    if (tans == null || tans.Length != m.vertexCount) tans = new Vector4[m.vertexCount];
                    for (int t = 0; t < tans.Length; t++)
                    {
                        Vector4 tv = tans[t];
                        float lsq = tv.x * tv.x + tv.y * tv.y + tv.z * tv.z;
                        if (float.IsNaN(lsq) || float.IsInfinity(lsq) || lsq < 1e-6f)
                        {
                            Vector3 n = (norms != null && t < norms.Length) ? norms[t] : Vector3.up;
                            Vector3 ortho = Mathf.Abs(n.y) < 0.9f ? Vector3.Cross(n, Vector3.up).normalized : Vector3.Cross(n, Vector3.right).normalized;
                            tans[t] = new Vector4(ortho.x, ortho.y, ortho.z, 1f);
                            fixedTangents++;
                        }
                    }
                    m.tangents = tans;
                    dirty = true;
                }

                if (dirty)
                {
                    EditorUtility.SetDirty(m);
                    fixedMeshes++;
                }
            }
            if (fixedMeshes > 0) AssetDatabase.SaveAssets();
            Debug.Log($"[V43MeshSanitize] Checked {guids.Length} V43_RearFix meshes: sanitized={fixedMeshes} fixedNormals={fixedNormals} fixedTangents={fixedTangents}");
        }

        [MenuItem("WeatherTown/V42 VR-URP/2. Build Quest 3 OpenXR APK")]
        public static void BuildQuest3PicoOpenXrApkFromCLI()
        {
            BuildAndroidOpenXrApkInternal(targetPico: false);
        }

        [MenuItem("WeatherTown/V42 VR-URP/3. Build PICO OpenXR APK (Isolated)")]
        public static void BuildPicoOpenXrApkFromCLI()
        {
            BuildAndroidOpenXrApkInternal(targetPico: true);
        }

        private static void BuildAndroidOpenXrApkInternal(bool targetPico)
        {
            string label = targetPico ? "PICO OpenXR (Meta-Free Portable)" : "Quest 3 OpenXR";
            Debug.Log($"[V42VrUrpMigrator] === Starting {label} Android APK Build ===");
            try
            {
                if (!File.Exists(TargetScenePath))
                {
                    UniversalRenderPipelineAsset pcUrp = CreateOrUpdateUrpAssets();
                    ConfigureFlowMusicImporters();
                    ConvertAllMaterialsToVrUrp();
                    MigrateSceneToVrUrp(pcUrp);
                }
                // Build & assign dedicated Ultra-Crisp Quest 3 / PICO Standalone VR URP asset:
                // 1.24x static mobile render scale, 4x memoryless MSAA, 2048 soft PCF shadow, LUT=32, 6 per-obj lights
                UniversalRenderPipelineAsset androidUrp = CreateOrUpdateAndroidVrUrpAssets();
                AssignPipelineToGraphicsAndQuality(androidUrp);
                CreateOrUpdateVolumeProfile();
                ConfigureVoiceOverImporters();
                OptimizeTexturesForCrispVr();
                EnsureTripoPropsWiredInScene();

                ConfigureOpenXrAndAndroidSettings(targetPico);
                SanitizeV43RearFixMeshes();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                {
                    EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
                }
                // Always force direct APK build (prevents collision if another session left exportAsGoogleAndroidProject=true)
                EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
                EditorUserBuildSettings.buildAppBundle = false;

                string apkDir = Path.GetFullPath(targetPico
                    ? "Builds/WeatherTownVR_V42_PICO_OpenXR"
                    : "Builds/WeatherTownVR_V42_Android_OpenXR");
                Directory.CreateDirectory(apkDir);
                string apkPath = Path.Combine(apkDir, targetPico
                    ? "WeatherTownVR_V42_PICO_OpenXR.apk"
                    : "WeatherTownVR_V42_Quest3_OpenXR.apk");

                var opts = new BuildPlayerOptions
                {
                    scenes = new[] { TargetScenePath },
                    locationPathName = apkPath,
                    target = BuildTarget.Android,
                    options = BuildOptions.None
                };

                BuildReport report = BuildPipeline.BuildPlayer(opts);
                if (report.summary.result != BuildResult.Succeeded)
                {
                    throw new Exception($"Android APK build ({label}) failed: {report.summary.result}, errors={report.summary.totalErrors}");
                }

                long sizeBytes = File.Exists(apkPath) ? new FileInfo(apkPath).Length : 0;
                Debug.Log($"[V42VrUrpMigrator] {label} APK Build SUCCEEDED! path={apkPath} sizeMB={(sizeBytes / (1024.0 * 1024.0)):F2}");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[V42VrUrpMigrator] {label} APK Build FAILED: {ex}");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                throw;
            }
        }

        private static void EnsureFolder(string assetPath)
        {
            string[] parts = assetPath.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }

        private static UniversalRenderPipelineAsset CreateOrUpdateUrpAssets()
        {
            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererAssetPath);
            if (rendererData == null)
            {
                rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rendererData, RendererAssetPath);
            }

            // Configure Forward+ for 30+ town lights + Single-Pass Instanced VR performance
            rendererData.renderingMode = RenderingMode.ForwardPlus;
            rendererData.copyDepthMode = CopyDepthMode.AfterOpaques;
            rendererData.shadowTransparentReceive = false;
            if (rendererData.rendererFeatures != null)
            {
                rendererData.rendererFeatures.Clear();
            }

            // Ensure PostProcessData is assigned so ACES / Bloom / LGG / Vignette work cleanly
            var soRenderer = new SerializedObject(rendererData);
            var ppProp = soRenderer.FindProperty("postProcessData");
            if (ppProp != null && ppProp.objectReferenceValue == null)
            {
                var ppData = AssetDatabase.LoadAssetAtPath<PostProcessData>(
                    "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
                if (ppData != null) ppProp.objectReferenceValue = ppData;
            }
            soRenderer.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(rendererData);

            UniversalRenderPipelineAsset urpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelineAssetPath);
            if (urpAsset == null)
            {
                urpAsset = UniversalRenderPipelineAsset.Create(rendererData);
                AssetDatabase.CreateAsset(urpAsset, PipelineAssetPath);
            }

            // Configure Mobile-VR URP 17.3 settings via SerializedObject
            var so = new SerializedObject(urpAsset);
            SetBool(so, "m_SupportsHDR", true);
            SetInt(so, "m_MSAA", 4);
            SetBool(so, "m_RequireDepthTexture", true);
            SetBool(so, "m_RequireOpaqueTexture", false);
            SetInt(so, "m_MainLightRenderingMode", 1); // PerPixel
            SetBool(so, "m_MainLightShadowsSupported", true);
            SetInt(so, "m_MainLightShadowmapResolution", 2048);
            SetInt(so, "m_AdditionalLightsRenderingMode", 1); // PerPixel
            SetInt(so, "m_AdditionalLightsPerObjectLimit", 8);
            SetBool(so, "m_AdditionalLightShadowsSupported", true);
            SetInt(so, "m_AdditionalLightsShadowmapResolution", 1024);
            SetFloat(so, "m_ShadowDistance", 12.0f);
            SetInt(so, "m_ShadowCascadeCount", 2);
            SetBool(so, "m_SoftShadowsSupported", true);
            SetBool(so, "m_UseSRPBatcher", true);
            SetInt(so, "m_ColorGradingMode", 1); // HighDynamicRange
            SetInt(so, "m_ColorGradingLutSize", 32);
            SetBool(so, "m_SupportsLightCookies", false);
            SetBool(so, "m_ReflectionProbeBlending", true);
            SetBool(so, "m_ReflectionProbeBoxProjection", true);

            // Wire rendererData into m_RendererDataList[0]
            var listProp = so.FindProperty("m_RendererDataList");
            if (listProp != null)
            {
                if (listProp.arraySize == 0) listProp.arraySize = 1;
                listProp.GetArrayElementAtIndex(0).objectReferenceValue = rendererData;
            }
            SetInt(so, "m_DefaultRendererIndex", 0);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(urpAsset);

            // Ensure our 7 custom stereo URP shaders are Always Included in standalone/Android builds
            EnsureAlwaysIncludedShaders(new[]
            {
                "WeatherTown/URP_StageSpotBeam",
                "WeatherTown/URP_PaperCutEdge",
                "WeatherTown/URP_FireflyGlow",
                "WeatherTown/URP_WashiUmbrellaCanopy",
                "WeatherTown/URP_TheatreGradientSky",
                "WeatherTown/URP/VRComfortVignette",
                "WeatherTown/URP/DoubleSidedVelvet",
                "WeatherTown/URP/PaperTranslucentDoubleSided",
                "WeatherTown/URP/WorldUiOverlay",
                "WeatherTown/URP/WorldUiTextOverlay"
            });

            AssignPipelineToGraphicsAndQuality(urpAsset);
            AssetDatabase.SaveAssets();
            Debug.Log("[V42VrUrpMigrator] URP 17.3 Forward+ Mobile-VR assets created & assigned (MSAA=4, HDR=true, Depth=true).");
            return urpAsset;
        }

        private static UniversalRenderPipelineAsset CreateOrUpdateAndroidVrUrpAssets()
        {
            const string androidRendererPath = SettingsDir + "/URP_AndroidVR_Renderer.asset";
            const string androidPipelinePath = SettingsDir + "/URP_AndroidVR_Asset.asset";
            EnsureFolder(SettingsDir);

            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(androidRendererPath);
            if (rendererData == null)
            {
                rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rendererData, androidRendererPath);
            }
            rendererData.renderingMode = RenderingMode.ForwardPlus;
            rendererData.copyDepthMode = CopyDepthMode.AfterTransparents;
            rendererData.shadowTransparentReceive = false;
            if (rendererData.rendererFeatures != null) rendererData.rendererFeatures.Clear();

            var soRenderer = new SerializedObject(rendererData);
            var ppProp = soRenderer.FindProperty("postProcessData");
            if (ppProp != null && ppProp.objectReferenceValue == null)
            {
                var ppData = AssetDatabase.LoadAssetAtPath<PostProcessData>(
                    "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
                if (ppData != null) ppProp.objectReferenceValue = ppData;
            }
            soRenderer.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(rendererData);

            UniversalRenderPipelineAsset urpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(androidPipelinePath);
            if (urpAsset == null)
            {
                urpAsset = UniversalRenderPipelineAsset.Create(rendererData);
                AssetDatabase.CreateAsset(urpAsset, androidPipelinePath);
            }

            // Select Android VR URP profile explicitly (never silently mutate between Crisp72Hz and UltraCrisp124):
            bool useUltra124 = string.Equals(Environment.GetEnvironmentVariable("WT_ANDROID_VR_PROFILE"), "ultra124", StringComparison.OrdinalIgnoreCase);
            float targetScale = useUltra124 ? AndroidUltraCrispRenderScale : AndroidCrisp72HzRenderScale;
            int targetMsaa = useUltra124 ? AndroidUltraCrispMsaa : AndroidCrisp72HzMsaa;
            int targetPerObjLights = useUltra124 ? 6 : 4;
            bool targetSoftShadows = useUltra124;
            string profileLabel = useUltra124 ? "UltraCrisp124" : "Crisp-72Hz";

            var so = new SerializedObject(urpAsset);
            SetBool(so, "m_SupportsHDR", false);            // Unified LDR + baked W3 32³ Gouache 3D LUT across PICO & Quest 3
            SetFloat(so, "m_RenderScale", targetScale);     // Static build-time XR scale (ZERO runtime eyeTextureResolutionScale mutation!)
            SetInt(so, "m_MSAA", targetMsaa);               // 2x MSAA (Crisp-72Hz GMem-safe) or 4x MSAA (UltraCrisp124 A/B)
            SetInt(so, "m_UpscalingFilter", 0);             // Clean native supersampling downscale
            SetBool(so, "m_RequireDepthTexture", false);    // Eliminates full-screen stereo depth resolve pass!
            SetBool(so, "m_RequireOpaqueTexture", false);
            SetInt(so, "m_MainLightRenderingMode", 1);      // PerPixel
            SetBool(so, "m_MainLightShadowsSupported", true);
            SetInt(so, "m_MainLightShadowmapResolution", 2048);
            SetInt(so, "m_AdditionalLightsRenderingMode", 1);
            SetInt(so, "m_AdditionalLightsPerObjectLimit", targetPerObjLights);
            SetBool(so, "m_AdditionalLightShadowsSupported", false); // Keep 5 extra shadow passes off to protect 72Hz headroom
            SetInt(so, "m_AdditionalLightsShadowmapResolution", 512);
            SetFloat(so, "m_ShadowDistance", useUltra124 ? 7.5f : 7.0f);
            SetInt(so, "m_ShadowCascadeCount", 1);          // Single ultra-sharp 2048 cascade for 1m² miniature tabletop!
            SetBool(so, "m_SoftShadowsSupported", targetSoftShadows);
            SetInt(so, "m_SoftShadowQuality", targetSoftShadows ? 1 : 0);
            SetBool(so, "m_UseSRPBatcher", true);
            SetInt(so, "m_ColorGradingMode", 0);            // LDR sRGB 32³ Gouache 3D LUT (matches PICO OS 6 & avoids HDR tile bandwidth)
            SetInt(so, "m_ColorGradingLutSize", 32);        // Full 32³ cinema LUT (zero dark-tone banding)
            SetBool(so, "m_SupportsLightCookies", false);
            SetBool(so, "m_ReflectionProbeBlending", false);
            SetBool(so, "m_ReflectionProbeBoxProjection", false);

            var listProp = so.FindProperty("m_RendererDataList");
            if (listProp != null)
            {
                if (listProp.arraySize == 0) listProp.arraySize = 1;
                listProp.GetArrayElementAtIndex(0).objectReferenceValue = rendererData;
            }
            SetInt(so, "m_DefaultRendererIndex", 0);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(urpAsset);
            AssetDatabase.SaveAssets();
            Debug.Log($"[V42VrUrpMigrator] Android VR {profileLabel} URP asset ready (RenderScale={targetScale:F2}, MSAA={targetMsaa}, 2048 {(targetSoftShadows ? "Soft PCF" : "Hard")} shadow, LUT=32, PerObjLights={targetPerObjLights}, DepthTex=false).");
            return urpAsset;
        }

        private static void AssignPipelineToGraphicsAndQuality(UniversalRenderPipelineAsset urpAsset)
        {
            GraphicsSettings.defaultRenderPipeline = urpAsset;
            int origLevel = QualitySettings.GetQualityLevel();
            int qCount = QualitySettings.names.Length;
            for (int i = 0; i < qCount; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = urpAsset;
                QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
                QualitySettings.skinWeights = SkinWeights.FourBones;
                QualitySettings.antiAliasing = 4;
                QualitySettings.globalTextureMipmapLimit = 0;
            }
            QualitySettings.SetQualityLevel(origLevel, true);
            PlayerSettings.colorSpace = ColorSpace.Linear;
        }

        private static void ConfigureVoiceOverImporters()
        {
            string voDir = "Assets/WeatherTown/Resources/VoiceOver";
            if (!AssetDatabase.IsValidFolder(voDir)) return;
            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { voDir });
            int updated = 0;
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = AssetImporter.GetAtPath(path) as AudioImporter;
                if (imp == null) continue;
                bool dirty = false;
                if (!imp.forceToMono) { imp.forceToMono = true; dirty = true; }
                var s = imp.defaultSampleSettings;
                if (s.loadType != AudioClipLoadType.CompressedInMemory || s.compressionFormat != AudioCompressionFormat.Vorbis || Mathf.Abs(s.quality - 0.92f) > 0.02f)
                {
                    s.loadType = AudioClipLoadType.CompressedInMemory;
                    s.compressionFormat = AudioCompressionFormat.Vorbis;
                    s.quality = 0.92f;
                    imp.defaultSampleSettings = s;
                    dirty = true;
                }
                if (dirty) { imp.SaveAndReimport(); updated++; }
            }
            Debug.Log($"[V42VrUrpMigrator] Verified {guids.Length} VoiceOver AudioImporters (updated={updated}, Mono Vorbis q=0.92).");
        }

        private static void OptimizeTexturesForCrispVr()
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/WeatherTown" });
            int updated = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string guid in guids)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (string.IsNullOrEmpty(path)) continue;
                    if (path.IndexOf("Archive_", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (path.IndexOf("Lightmap-", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (path.IndexOf("ReflectionProbe", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                    var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (imp == null) continue;
                    if (imp.textureType == TextureImporterType.Lightmap || imp.textureType == TextureImporterType.Cookie) continue;

                    bool dirty = false;
                    bool isUi = imp.textureType == TextureImporterType.Sprite || imp.textureType == TextureImporterType.GUI;
                    if (!isUi)
                    {
                        if (imp.filterMode != FilterMode.Trilinear) { imp.filterMode = FilterMode.Trilinear; dirty = true; }
                        if (imp.anisoLevel < 8) { imp.anisoLevel = 8; dirty = true; }
                        if (imp.mipmapEnabled && Mathf.Abs(imp.mipMapBias - (-0.18f)) > 0.02f) { imp.mipMapBias = -0.18f; dirty = true; }
                    }
                    else
                    {
                        if (imp.mipmapEnabled) { imp.mipmapEnabled = false; dirty = true; }
                        if (imp.filterMode != FilterMode.Bilinear) { imp.filterMode = FilterMode.Bilinear; dirty = true; }
                    }

                    // Upgrade Android compression from blurry default ASTC 6x6 to razor-sharp ASTC 4x4 (preserves gouache grain & normals)
                    var androidSettings = imp.GetPlatformTextureSettings("Android");
                    TextureImporterFormat wantFmt = TextureImporterFormat.ASTC_4x4;
                    int wantMax = Mathf.Clamp(imp.maxTextureSize, 512, 2048);
                    if (!androidSettings.overridden || androidSettings.format != wantFmt || androidSettings.maxTextureSize != wantMax)
                    {
                        androidSettings.name = "Android";
                        androidSettings.overridden = true;
                        androidSettings.format = wantFmt;
                        androidSettings.maxTextureSize = wantMax;
                        androidSettings.compressionQuality = 100;
                        imp.SetPlatformTextureSettings(androidSettings);
                        dirty = true;
                    }

                    if (dirty)
                    {
                        imp.SaveAndReimport();
                        updated++;
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            Debug.Log($"[V42VrUrpMigrator] Crisp-VR Texture pass complete: scanned={guids.Length} upgraded={updated} (Trilinear, Aniso=8, MipBias=-0.35, Android ASTC_4x4).");
        }

        private static void ConfigureFlowMusicImporters()
        {
            string flowDir = "Assets/WeatherTown/Resources/FlowMusic";
            if (!AssetDatabase.IsValidFolder(flowDir)) return;
            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { flowDir });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = AssetImporter.GetAtPath(path) as AudioImporter;
                if (imp == null) continue;
                bool dirty = false;
                if (imp.forceToMono) { imp.forceToMono = false; dirty = true; }
                var s = imp.defaultSampleSettings;
                if (s.loadType != AudioClipLoadType.DecompressOnLoad || s.compressionFormat != AudioCompressionFormat.Vorbis || Mathf.Abs(s.quality - 0.88f) > 0.02f)
                {
                    s.loadType = AudioClipLoadType.DecompressOnLoad;
                    s.compressionFormat = AudioCompressionFormat.Vorbis;
                    s.quality = 0.88f;
                    imp.defaultSampleSettings = s;
                    dirty = true;
                }
                if (dirty) imp.SaveAndReimport();
            }
            Debug.Log($"[V42VrUrpMigrator] Verified {guids.Length} stereo FlowMusic AudioImporters.");
        }

        private struct SavedMatProps
        {
            public Dictionary<string, Texture> texs;
            public Dictionary<string, Vector2> texScales;
            public Dictionary<string, Vector2> texOffsets;
            public Dictionary<string, Color> colors;
            public Dictionary<string, float> floats;
        }

        private static SavedMatProps ReadSavedProperties(Material mat)
        {
            var res = new SavedMatProps
            {
                texs = new Dictionary<string, Texture>(),
                texScales = new Dictionary<string, Vector2>(),
                texOffsets = new Dictionary<string, Vector2>(),
                colors = new Dictionary<string, Color>(),
                floats = new Dictionary<string, float>()
            };

            var so = new SerializedObject(mat);
            var saved = so.FindProperty("m_SavedProperties");
            if (saved == null) return res;

            var texEnvs = saved.FindPropertyRelative("m_TexEnvs");
            if (texEnvs != null)
            {
                for (int i = 0; i < texEnvs.arraySize; i++)
                {
                    var elem = texEnvs.GetArrayElementAtIndex(i);
                    string k = elem.FindPropertyRelative("first")?.stringValue;
                    var sec = elem.FindPropertyRelative("second");
                    if (string.IsNullOrEmpty(k) || sec == null) continue;
                    var t = sec.FindPropertyRelative("m_Texture")?.objectReferenceValue as Texture;
                    var sc = sec.FindPropertyRelative("m_Scale")?.vector2Value ?? Vector2.one;
                    var off = sec.FindPropertyRelative("m_Offset")?.vector2Value ?? Vector2.zero;
                    res.texs[k] = t;
                    res.texScales[k] = sc;
                    res.texOffsets[k] = off;
                }
            }

            var cols = saved.FindPropertyRelative("m_Colors");
            if (cols != null)
            {
                for (int i = 0; i < cols.arraySize; i++)
                {
                    var elem = cols.GetArrayElementAtIndex(i);
                    string k = elem.FindPropertyRelative("first")?.stringValue;
                    var sec = elem.FindPropertyRelative("second");
                    if (string.IsNullOrEmpty(k) || sec == null) continue;
                    res.colors[k] = sec.colorValue;
                }
            }

            var flts = saved.FindPropertyRelative("m_Floats");
            if (flts != null)
            {
                for (int i = 0; i < flts.arraySize; i++)
                {
                    var elem = flts.GetArrayElementAtIndex(i);
                    string k = elem.FindPropertyRelative("first")?.stringValue;
                    var sec = elem.FindPropertyRelative("second");
                    if (string.IsNullOrEmpty(k) || sec == null) continue;
                    res.floats[k] = sec.floatValue;
                }
            }

            return res;
        }

        private static int ConvertAllMaterialsToVrUrp()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            Shader urpComplexLit = Shader.Find("Universal Render Pipeline/Complex Lit");
            Shader urpUnlit = Shader.Find("Universal Render Pipeline/Unlit");
            Shader urpSpotBeam = Shader.Find("WeatherTown/URP_StageSpotBeam");
            Shader urpCutEdge = Shader.Find("WeatherTown/URP_PaperCutEdge");
            Shader urpFirefly = Shader.Find("WeatherTown/URP_FireflyGlow");
            Shader urpUmbrella = Shader.Find("WeatherTown/URP_WashiUmbrellaCanopy");
            Shader urpVelvet = Shader.Find("WeatherTown/URP/DoubleSidedVelvet");
            Shader urpPaperTranslucent = Shader.Find("WeatherTown/URP/PaperTranslucentDoubleSided");

            if (urpLit == null || urpUnlit == null)
                throw new Exception("URP Lit/Unlit shaders not found! Make sure URP package is installed.");

            string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { "Assets/WeatherTown" });
            int count = 0;

            foreach (string guid in matGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) continue;

                string sName = mat.shader != null ? mat.shader.name : "";
                string mName = mat.name;
                string lower = (mName + " " + path).ToLowerInvariant();

                // Skip materials already converted to our custom URP shaders
                if (sName == "WeatherTown/URP_StageSpotBeam" ||
                    sName == "WeatherTown/URP_PaperCutEdge" ||
                    sName == "WeatherTown/URP_FireflyGlow" ||
                    sName == "WeatherTown/URP_WashiUmbrellaCanopy" ||
                    sName == "WeatherTown/URP/DoubleSidedVelvet" ||
                    sName == "WeatherTown/URP/PaperTranslucentDoubleSided")
                    continue;

                var p = ReadSavedProperties(mat);

                // 0. Hand-painted Washi Sun Umbrella (Object-Space Planar XZ UV projection + warm translucency)
                if ((mName == "Env_SharedUmbrellaWashi" || mName == "Env_FinaleUmbrellaCanopy") && urpUmbrella != null)
                {
                    mat.shader = urpUmbrella;
                    Texture uTex = GetTex(p, "_BaseColorMap", "_BaseMap", "_MainTex");
                    if (uTex != null)
                    {
                        mat.SetTexture("_BaseMap", uTex);
                        ApplyTexTransform(mat, "_BaseMap", p, "_BaseColorMap", "_BaseMap", "_MainTex");
                    }
                    mat.SetColor("_BaseColor", Color.white);
                    mat.SetColor("_EmissionColor", new Color(1.0f, 0.80f, 0.38f, 1.0f));
                    mat.SetFloat("_EmitIntensity", mName == "Env_FinaleUmbrellaCanopy" ? 1.35f : 0.88f);
                    mat.SetFloat("_WrapDiffuse", 0.55f);
                    EditorUtility.SetDirty(mat);
                    count++;
                    continue;
                }

                // 0b. Double-sided VFACE Theatre Velvet (eliminates back-facing black pleat sawtooth!)
                if ((mName == "Env_TheatreVelvet_Burgundy" || mName == "Env_TheatreVelvet_Charcoal") && urpVelvet != null)
                {
                    mat.shader = urpVelvet;
                    Texture vTex = GetTex(p, "_BaseColorMap", "_BaseMap", "_MainTex");
                    if (vTex != null)
                    {
                        mat.SetTexture("_BaseMap", vTex);
                        ApplyTexTransform(mat, "_BaseMap", p, "_BaseColorMap", "_BaseMap", "_MainTex");
                    }
                    Color vCol = mName == "Env_TheatreVelvet_Burgundy"
                        ? new Color(0.24f, 0.18f, 0.13f, 1.0f)
                        : new Color(0.14f, 0.13f, 0.13f, 1.0f);
                    mat.SetColor("_BaseColor", vCol);
                    Texture vNrm = GetTex(p, "_NormalMap", "_BumpMap");
                    if (vNrm != null)
                    {
                        mat.SetTexture("_BumpMap", vNrm);
                        ApplyTexTransform(mat, "_BumpMap", p, "_NormalMap", "_BumpMap");
                        mat.SetFloat("_BumpScale", 0.42f);
                        mat.EnableKeyword("_NORMALMAP");
                    }
                    else
                    {
                        mat.DisableKeyword("_NORMALMAP");
                    }
                    mat.SetFloat("_Smoothness", 0.09f);
                    mat.SetFloat("_VelvetSheen", 0.26f);
                    mat.SetFloat("_WrapDiffuse", 0.18f);
                    mat.SetColor("_EmissionColor", Color.black);
                    mat.renderQueue = (int)RenderQueue.Geometry;
                    EditorUtility.SetDirty(mat);
                    count++;
                    continue;
                }

                // 0c. Double-sided VFACE + Translucent Paper Forest / Foliage cutouts (matches HDRP _TransmissionEnable)
                bool isPaperForestFoliage =
                    mName == "Env_PaperForestFar" || mName == "Env_PaperForestMid" ||
                    mName.StartsWith("V35_Foliage_Paper_", StringComparison.Ordinal) ||
                    mName == "Paper_Autumn_Amber" || mName == "Paper_Gouache_Teal" ||
                    mName == "Paper_Gouache_Sage" || mName == "Paper_Ochre_Cut_Edge" ||
                    mName == "Paper_Deep_Spruce" || mName == "Paper_Far_Night_Blue" ||
                    mName == "Paper_Mint_Foliage" || mName == "Paper_Vermilion_Accent" ||
                    mName == "Paper_Warm_Gold_Foil" || mName == "Paper_Ivory_Cutout";
                if (isPaperForestFoliage && urpPaperTranslucent != null)
                {
                    mat.shader = urpPaperTranslucent;
                    Texture fTex = GetTex(p, "_BaseColorMap", "_BaseMap", "_MainTex");
                    if (fTex != null)
                    {
                        mat.SetTexture("_BaseMap", fTex);
                        ApplyTexTransform(mat, "_BaseMap", p, "_BaseColorMap", "_BaseMap", "_MainTex");
                    }
                    mat.SetColor("_BaseColor", GetCol(p, Color.white, "_BaseColor", "_Color"));
                    Texture fNrm = GetTex(p, "_NormalMap", "_BumpMap");
                    if (fNrm != null)
                    {
                        mat.SetTexture("_BumpMap", fNrm);
                        ApplyTexTransform(mat, "_BumpMap", p, "_NormalMap", "_BumpMap");
                        mat.SetFloat("_BumpScale", 0.65f);
                        mat.EnableKeyword("_NORMALMAP");
                    }
                    else
                    {
                        mat.DisableKeyword("_NORMALMAP");
                    }
                    mat.SetFloat("_TransmissionStrength", mName.StartsWith("Env_PaperForest", StringComparison.Ordinal) ? 0.18f : 0.22f);
                    mat.SetFloat("_WrapDiffuse", 0.16f);
                    Color fEm = Color.black;
                    if (p.colors.TryGetValue("_EmissiveColor", out Color hdrFEm) && hdrFEm.maxColorComponent > 0.001f)
                        fEm = hdrFEm;
                    mat.SetColor("_EmissionColor", fEm);
                    if (p.floats.TryGetValue("_AlphaCutoffEnable", out float fClip) && fClip > 0.5f)
                    {
                        mat.SetFloat("_Cutoff", GetFlt(p, 0.42f, "_AlphaCutoff", "_Cutoff"));
                        mat.EnableKeyword("_ALPHATEST_ON");
                        mat.renderQueue = (int)RenderQueue.AlphaTest;
                    }
                    else
                    {
                        mat.DisableKeyword("_ALPHATEST_ON");
                        mat.renderQueue = (int)RenderQueue.Geometry;
                    }
                    EditorUtility.SetDirty(mat);
                    count++;
                    continue;
                }

                // 1. Custom stereo shaders
                if (lower.Contains("spotbeam") || lower.Contains("volspot") || sName.Contains("StageSpotBeam"))
                {
                    if (urpSpotBeam != null)
                    {
                        mat.shader = urpSpotBeam;
                        ApplySavedToCustomShader(mat, p);
                        EditorUtility.SetDirty(mat);
                        count++;
                    }
                    continue;
                }
                if (lower.Contains("papercutedge") || lower.Contains("cutedge") || sName.Contains("PaperCutEdge"))
                {
                    if (urpCutEdge != null)
                    {
                        mat.shader = urpCutEdge;
                        ApplySavedToCustomShader(mat, p);
                        EditorUtility.SetDirty(mat);
                        count++;
                    }
                    continue;
                }
                if (lower.Contains("firefly") || sName.Contains("FireflyGlow"))
                {
                    if (urpFirefly != null)
                    {
                        mat.shader = urpFirefly;
                        ApplySavedToCustomShader(mat, p);
                        EditorUtility.SetDirty(mat);
                        count++;
                    }
                    continue;
                }

                // 2. Check if Unlit (strictly true particle/unlit materials — NEVER match Smoked_Oak or Rain_Cloud!)
                bool isUnlit = sName.Contains("Unlit") || mName.Contains("Unlit") || mName.Contains("DustMotes") || mName.Contains("ChimneyWisp");
                bool isDecal = lower.Contains("decal");
                bool isTransparent = (p.floats.TryGetValue("_SurfaceType", out float st) && st > 0.5f) ||
                                     (p.floats.TryGetValue("_Surface", out float sf) && sf > 0.5f) ||
                                     isDecal || lower.Contains("glass") || lower.Contains("wetamber") ||
                                     mName.Contains("ChimneyWisp") || mName.Contains("DustMotes") ||
                                     mName.Contains("ContactBlob") || mName.Contains("DryCircle");

                if (isUnlit)
                {
                    mat.shader = urpUnlit;
                    Texture baseTex = GetTex(p, "_UnlitColorMap", "_BaseColorMap", "_BaseMap", "_MainTex");
                    Color baseCol = GetCol(p, Color.white, "_UnlitColor", "_BaseColor", "_Color");
                    if (baseTex != null)
                    {
                        mat.SetTexture("_BaseMap", baseTex);
                        ApplyTexTransform(mat, "_BaseMap", p, "_UnlitColorMap", "_BaseColorMap", "_BaseMap", "_MainTex");
                    }
                    mat.SetColor("_BaseColor", baseCol);
                    if (isTransparent) ConfigureTransparentUrp(mat, isAdditive: lower.Contains("glow") || lower.Contains("dust") || lower.Contains("amber"));
                    EditorUtility.SetDirty(mat);
                    count++;
                    continue;
                }

                // 3. Standard HDRP/Lit -> URP Lit / Complex Lit (Clear Coat for wet cobbles & varnished theatre wood)
                bool isWetCobbleMat = mName.StartsWith("Wet_Cobble_Tone_", StringComparison.Ordinal) || mName == "Env_ContinuousWetSlate";
                bool isVarnishedWoodMat = mName == "Stage_Matte_Smoked_Oak_Deck" || mName == "Env_TheatreWood_DarkOak" ||
                                          mName == "Env_TheatreWood_Walnut" || mName == "Env_PedestalDarkOak" || mName == "Env_ExhibitionFloor";
                bool useComplexLit = (isWetCobbleMat || isVarnishedWoodMat) && urpComplexLit != null;
                mat.shader = useComplexLit ? urpComplexLit : urpLit;

                Texture albedo = GetTex(p, "_BaseColorMap", "_BaseMap", "_MainTex");
                Color col = GetCol(p, Color.white, "_BaseColor", "_Color");
                if (albedo != null)
                {
                    mat.SetTexture("_BaseMap", albedo);
                    ApplyTexTransform(mat, "_BaseMap", p, "_BaseColorMap", "_BaseMap", "_MainTex");
                }
                mat.SetColor("_BaseColor", col);

                Texture normalMap = GetTex(p, "_NormalMap", "_BumpMap");
                if (normalMap != null)
                {
                    mat.SetTexture("_BumpMap", normalMap);
                    ApplyTexTransform(mat, "_BumpMap", p, "_NormalMap", "_BumpMap");
                    float bumpScale = GetFlt(p, 1.0f, "_NormalScale", "_BumpScale");
                    mat.SetFloat("_BumpScale", Mathf.Clamp(bumpScale, 0.1f, 2.2f));
                    mat.EnableKeyword("_NORMALMAP");
                }

                // HDRP _MaskMap (R=Metallic, G=AO, A=Smoothness) -> URP _MetallicGlossMap + _OcclusionMap
                Texture maskMap = GetTex(p, "_MaskMap", "_MetallicGlossMap");
                float metallic = GetFlt(p, 0.0f, "_Metallic");
                float smoothness = GetFlt(p, 0.28f, "_Smoothness");
                if (maskMap != null)
                {
                    mat.SetTexture("_MetallicGlossMap", maskMap);
                    ApplyTexTransform(mat, "_MetallicGlossMap", p, "_MaskMap", "_MetallicGlossMap");
                    mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                    mat.SetTexture("_OcclusionMap", maskMap);
                    mat.SetFloat("_OcclusionStrength", 0.78f);
                    // Preserve HDRP _SmoothnessRemapMax (e.g. 0.58 on Wet_Cobble_Tone_0..5) when explicitly remapped < 0.99
                    if (p.floats.TryGetValue("_SmoothnessRemapMax", out float smMax) && smMax > 0.01f && smMax < 0.99f)
                        smoothness = smMax;
                }
                else
                {
                    mat.DisableKeyword("_METALLICSPECGLOSSMAP");
                }

                // Preserve exact HDRP smoothness (matte Masonry_Warm_Slate stays 0.02; wet cobbles & varnished stage wood get Clear Coat!)
                if (mName == "Water_Golden_Reflecting_Pool")
                {
                    smoothness = 0.94f;
                }
                else if (isWetCobbleMat)
                {
                    // MaskMap.a is ~0.69; smoothness 0.80 yields satin stone + crisp Clear Coat water-puddle ribbon matching HDRP
                    smoothness = 0.80f;
                    mat.SetFloat("_BumpScale", 1.05f);
                    if (useComplexLit)
                    {
                        mat.SetFloat("_ClearCoat", 1.0f);
                        mat.SetFloat("_ClearCoatMask", 0.58f);
                        mat.SetFloat("_ClearCoatSmoothness", 0.94f);
                        mat.EnableKeyword("_CLEARCOAT");
                    }
                }
                else if (isVarnishedWoodMat)
                {
                    smoothness = Mathf.Clamp(smoothness, 0.34f, 0.44f);
                    if (useComplexLit)
                    {
                        mat.SetFloat("_ClearCoat", 1.0f);
                        mat.SetFloat("_ClearCoatMask", 0.24f);
                        mat.SetFloat("_ClearCoatSmoothness", 0.72f);
                        mat.EnableKeyword("_CLEARCOAT");
                    }
                }
                else if (mName == "Env_TheatreVelvet_Burgundy")
                {
                    // Warm bronze-burgundy velvet matching HDRP sculpted side curtains after ACES
                    mat.SetColor("_BaseColor", new Color(0.36f, 0.14f, 0.09f, 1.0f));
                    smoothness = 0.16f;
                }

                mat.SetFloat("_Metallic", Mathf.Clamp01(metallic));
                mat.SetFloat("_Smoothness", Mathf.Clamp01(smoothness));
                mat.SetFloat("_EnvironmentReflections", 1.0f);
                mat.SetFloat("_SpecularHighlights", 1.0f);

                // Emission mapping: HDRP _EmissiveColor -> URP _EmissionColor
                // CRITICAL: If _EmissiveColor exists in HDRP material, NEVER fall back to stale legacy _EmissionColor!
                bool wasAlreadyUrp = sName.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal);
                Color emCol = Color.black;
                bool hasEm = false;
                if (p.colors.TryGetValue("_EmissiveColor", out Color hdrEm))
                {
                    if (hdrEm.maxColorComponent > 0.001f)
                    {
                        emCol = hdrEm;
                        hasEm = true;
                    }
                    else if (p.colors.TryGetValue("_EmissiveColorLDR", out Color ldrEm) && ldrEm.maxColorComponent > 0.001f)
                    {
                        float emInt = GetFlt(p, 0.0f, "_EmissiveIntensity");
                        if (emInt > 0.001f)
                        {
                            emCol = ldrEm * emInt;
                            hasEm = true;
                        }
                    }
                }
                else if (wasAlreadyUrp && mat.IsKeywordEnabled("_EMISSION") &&
                         p.colors.TryGetValue("_EmissionColor", out Color urpEm) && urpEm.maxColorComponent > 0.001f)
                {
                    emCol = urpEm;
                    hasEm = true;
                }

                // Boost signature hero emissives once (idempotent) so URP ACES Bloom matches HDRP glow
                if (lower.Contains("moon") && !lower.Contains("key"))
                {
                    emCol = new Color(2.85f, 2.68f, 2.25f, 1.0f);
                    hasEm = true;
                }
                else if (!wasAlreadyUrp && hasEm && (lower.Contains("window") || lower.Contains("lamp") || lower.Contains("lantern") || lower.Contains("star") || lower.Contains("bulb") || lower.Contains("festoon") || lower.Contains("candle")))
                {
                    emCol *= 0.88f;
                }

                if (hasEm)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    mat.SetColor("_EmissionColor", emCol);
                    Texture emMap = GetTex(p, "_EmissiveColorMap", "_EmissionMap");
                    if (emMap != null) mat.SetTexture("_EmissionMap", emMap);
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", Color.black);
                }

                // Alpha clip / Transparent / Double-sided
                if (isTransparent)
                {
                    ConfigureTransparentUrp(mat, isAdditive: false);
                }
                else
                {
                    mat.SetFloat("_Surface", 0f);
                    mat.SetFloat("_ZWrite", 1f);
                    mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    if (p.floats.TryGetValue("_AlphaCutoffEnable", out float clip) && clip > 0.5f)
                    {
                        mat.SetFloat("_AlphaClip", 1f);
                        mat.SetFloat("_Cutoff", GetFlt(p, 0.5f, "_AlphaCutoff", "_Cutoff"));
                        mat.EnableKeyword("_ALPHATEST_ON");
                        mat.renderQueue = (int)RenderQueue.AlphaTest;
                    }
                    else
                    {
                        mat.SetFloat("_AlphaClip", 0f);
                        mat.DisableKeyword("_ALPHATEST_ON");
                        mat.renderQueue = (int)RenderQueue.Geometry;
                    }
                }

                bool doubleSided = (p.floats.TryGetValue("_DoubleSidedEnable", out float ds) && ds > 0.5f) ||
                                   (p.floats.TryGetValue("_CullMode", out float cm) && cm < 0.5f) ||
                                   lower.Contains("paper") || lower.Contains("curtain") || lower.Contains("leaf") || lower.Contains("umbrella") || lower.Contains("crane") || lower.Contains("plane");
                mat.SetFloat("_Cull", doubleSided ? 0f : 2f);

                EditorUtility.SetDirty(mat);
                count++;
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[V42VrUrpMigrator] Converted {count} materials 1-to-1 from HDRP to VR-URP.");
            return count;
        }

        private static void ConfigureTransparentUrp(Material mat, bool isAdditive)
        {
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", isAdditive ? 2f : 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)(isAdditive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
        }

        private static void ApplySavedToCustomShader(Material mat, SavedMatProps p)
        {
            foreach (var kv in p.colors)
                if (mat.HasProperty(kv.Key)) mat.SetColor(kv.Key, kv.Value);
            foreach (var kv in p.floats)
                if (mat.HasProperty(kv.Key)) mat.SetFloat(kv.Key, kv.Value);
        }

        private static Texture GetTex(SavedMatProps p, params string[] keys)
        {
            foreach (var k in keys)
                if (p.texs.TryGetValue(k, out var t) && t != null) return t;
            return null;
        }

        private static void ApplyTexTransform(Material mat, string targetProp, SavedMatProps p, params string[] keys)
        {
            foreach (var k in keys)
            {
                if (p.texs.ContainsKey(k) && p.texs[k] != null)
                {
                    if (p.texScales.TryGetValue(k, out var sc)) mat.SetTextureScale(targetProp, sc);
                    if (p.texOffsets.TryGetValue(k, out var off)) mat.SetTextureOffset(targetProp, off);
                    return;
                }
            }
        }

        private static Color GetCol(SavedMatProps p, Color fallback, params string[] keys)
        {
            foreach (var k in keys)
                if (p.colors.TryGetValue(k, out var c)) return c;
            return fallback;
        }

        private static float GetFlt(SavedMatProps p, float fallback, params string[] keys)
        {
            foreach (var k in keys)
                if (p.floats.TryGetValue(k, out var f)) return f;
            return fallback;
        }

        private static void MigrateSceneToVrUrp(UniversalRenderPipelineAsset urpAsset)
        {
            GuardAgainstOverwritingV43RearFix(nameof(MigrateSceneToVrUrp));
            Scene scene = EditorSceneManager.OpenScene(SourceScenePath, OpenSceneMode.Single);

            // 1. Strip missing HDRP components (HDAdditionalLightData, HDAdditionalCameraData, DecalProjector, etc.)
            int strippedCount = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var tr in root.GetComponentsInChildren<Transform>(true))
                {
                    strippedCount += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(tr.gameObject);
                }
            }
            Debug.Log($"[V42VrUrpMigrator] Stripped {strippedCount} missing HDRP components from scene.");

            // 2. Fix any inline/scene-only broken materials on Renderers
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            Shader urpSpotBeam = Shader.Find("WeatherTown/URP_StageSpotBeam");
            Shader urpCutEdge = Shader.Find("WeatherTown/URP_PaperCutEdge");
            Shader urpFirefly = Shader.Find("WeatherTown/URP_FireflyGlow");
            int inlineFixed = 0;
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null) continue;
                    string sn = m.shader != null ? m.shader.name : "";
                    if (string.IsNullOrEmpty(sn) || sn == "Hidden/InternalErrorShader" || sn.Contains("HDRP"))
                    {
                        var p = ReadSavedProperties(m);
                        string mn = (m.name + " " + r.name).ToLowerInvariant();
                        if ((mn.Contains("spotbeam") || mn.Contains("volspot") || mn.Contains("outerveil") || mn.Contains("innercore")) && urpSpotBeam != null) { m.shader = urpSpotBeam; ApplySavedToCustomShader(m, p); }
                        else if (mn.Contains("cutedge") && urpCutEdge != null) { m.shader = urpCutEdge; ApplySavedToCustomShader(m, p); }
                        else if (mn.Contains("firefly") && urpFirefly != null) { m.shader = urpFirefly; ApplySavedToCustomShader(m, p); }
                        else
                        {
                            m.shader = urpLit;
                            Texture al = GetTex(p, "_BaseColorMap", "_BaseMap", "_MainTex");
                            if (al != null) m.SetTexture("_BaseMap", al);
                            m.SetColor("_BaseColor", GetCol(p, Color.white, "_BaseColor", "_Color"));
                        }
                        changed = true;
                        inlineFixed++;
                    }
                }
                if (changed) r.sharedMaterials = mats;
                // Restore proscenium header shadow on velvet drapes (VFACE shader handles pleats cleanly);
                // keep backstage paper forest flats shadow-free so foreground roofs don't black them out
                string rn = r.name;
                if (rn.StartsWith("V40_MainDrape", StringComparison.Ordinal) ||
                    rn.StartsWith("V40_GrandValance", StringComparison.Ordinal) ||
                    rn.StartsWith("BalconyValance_", StringComparison.Ordinal))
                {
                    r.receiveShadows = true;
                }
                else if (rn == "RevealScenery_BackForest" ||
                         rn == "V25_08_Scenery_Back" ||
                         rn.StartsWith("PaperForestFar_", StringComparison.Ordinal))
                {
                    r.receiveShadows = false;
                }
            }
            Debug.Log($"[V42VrUrpMigrator] Fixed {inlineFixed} inline scene materials.");

            // 3. Configure Main Camera for 360° Gradient Void Skybox + URP PostProcessing + MSAA
            Camera mainCam = Camera.main;
            if (mainCam == null) mainCam = UnityEngine.Object.FindFirstObjectByType<Camera>();
            if (mainCam != null)
            {
                mainCam.clearFlags = CameraClearFlags.Skybox;
                mainCam.backgroundColor = new Color(0.052f, 0.068f, 0.140f, 1.0f);
                mainCam.allowHDR = true;
                mainCam.allowMSAA = true;
                var uac = mainCam.GetComponent<UniversalAdditionalCameraData>();
                if (uac == null) uac = mainCam.gameObject.AddComponent<UniversalAdditionalCameraData>();
                uac.renderPostProcessing = true;
                uac.requiresDepthOption = CameraOverrideOption.On;
                uac.requiresColorOption = CameraOverrideOption.Off;
                uac.antialiasing = AntialiasingMode.None; // 4x MSAA on URP asset
                uac.volumeLayerMask = ~0;
            }

            // 4. Calibrate HDRP physical lights -> URP units & sync StageController.scaledLights
            var stageCtrl = UnityEngine.Object.FindFirstObjectByType<WeatherTownVRStageController>();
            Transform stageRoot = stageCtrl != null ? stageCtrl.stageRoot : GameObject.Find("StageRoot")?.transform;

            int lightCount = 0;
            foreach (var lt in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (lt == null) continue;
                float oldInt = lt.intensity;
                string ln = lt.name;

                if (oldInt <= 0.0001f)
                {
                    lt.intensity = 0f;
                }
                else if (lt.type == LightType.Directional)
                {
                    if (ln.Contains("Rim") || ln.Contains("Back"))
                        lt.intensity = Mathf.Clamp(oldInt * 0.42f, 0.06f, 1.00f);
                    else
                        lt.intensity = Mathf.Clamp(oldInt * 0.34f, 0.14f, 1.50f);
                    lt.shadowBias = 0.02f;
                    lt.shadowNormalBias = 0.25f;
                }
                else if (lt.type == LightType.Spot)
                {
                    if (ln.StartsWith("Spot_Pool_"))
                        lt.intensity = Mathf.Clamp(oldInt * 0.28f, 0.10f, 6.0f);
                    else if (ln.Contains("Proscenium") || ln.Contains("Curtain") || ln.Contains("Hall"))
                        lt.intensity = Mathf.Clamp(oldInt * 0.36f, 0.10f, 6.5f);
                    else
                        lt.intensity = Mathf.Clamp(oldInt * 0.32f, 0.03f, 5.5f);
                }
                else if (lt.type == LightType.Point)
                {
                    if (ln.Contains("ExRoom_Chandelier"))
                    {
                        lt.intensity = 9.0f;
                        lt.shadows = LightShadows.Soft;
                    }
                    else if (ln.Contains("ExRoom") || ln.Contains("HallSoft") || ln.Contains("HallGallery") || ln.Contains("CeilingWash") || ln.Contains("BoothWarm"))
                        lt.intensity = Mathf.Clamp(oldInt * 1.15f, 0.35f, 14.0f);
                    else if (ln.Contains("ApronFoot"))
                    {
                        lt.intensity = 0.78f;
                        lt.range = Mathf.Max(lt.range, 3.2f);
                    }
                    else if (ln.Contains("CurtainGraze"))
                    {
                        lt.intensity = 0.65f;
                        lt.range = Mathf.Max(lt.range, 2.4f);
                    }
                    else if (ln == "Point_BackstageForestFill")
                    {
                        lt.intensity = 0.52f;
                        lt.range = Mathf.Max(lt.range, 4.6f);
                        lt.color = new Color(0.86f, 0.64f, 0.44f, 1.0f);
                    }
                    else
                        lt.intensity = Mathf.Clamp(oldInt * 0.30f, 0.02f, 5.5f);
                }

                // Disable excessive shadow casters on tiny decorative lights for mobile VR 72/90fps
                if (lt.type == LightType.Point && lt.shadows != LightShadows.None && !ln.Contains("Key") && !ln.Contains("Hero") && !ln.Contains("Plaza") && !ln.Contains("ExRoom_Chandelier"))
                {
                    lt.shadows = LightShadows.None;
                }

                lightCount++;
            }

            if (stageCtrl != null && stageCtrl.scaledLights != null)
            {
                foreach (var entry in stageCtrl.scaledLights)
                {
                    if (entry != null && entry.light != null)
                    {
                        entry.intensityAtDiorama = entry.light.intensity;
                        entry.rangeAtDiorama = entry.light.range;
                    }
                }
                EditorUtility.SetDirty(stageCtrl);
            }
            Debug.Log($"[V42VrUrpMigrator] Calibrated {lightCount} scene lights to URP intensities & synced scaledLights.");

            // 5. Ambient, Warm Theatre Gradient Skybox (for indirect reflections) & Fog
            Shader skyShader = Shader.Find("WeatherTown/URP_TheatreGradientSky");
            if (skyShader != null)
            {
                string skyMatPath = SettingsDir + "/WeatherTown_TheatreAmbientSky.mat";
                Material skyMat = AssetDatabase.LoadAssetAtPath<Material>(skyMatPath);
                if (skyMat == null)
                {
                    skyMat = new Material(skyShader) { name = "WeatherTown_TheatreAmbientSky" };
                    AssetDatabase.CreateAsset(skyMat, skyMatPath);
                }
                else
                {
                    skyMat.shader = skyShader;
                }
                skyMat.SetColor("_TopColor", new Color(0.034f, 0.068f, 0.138f, 1f));
                skyMat.SetColor("_MiddleColor", new Color(0.072f, 0.132f, 0.215f, 1f));
                skyMat.SetColor("_HorizonGlowColor", new Color(0.195f, 0.205f, 0.235f, 1f));
                skyMat.SetColor("_BottomColor", new Color(0.024f, 0.044f, 0.078f, 1f));
                skyMat.SetFloat("_Exposure", 1.15f);
                EditorUtility.SetDirty(skyMat);
                RenderSettings.skybox = skyMat;
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
                RenderSettings.reflectionIntensity = 0.85f;
            }
            // Item 8: Permanently disable enclosed room objects & enclosed room lights in baked scene -> open 360° gradient void
            foreach (string encName in new[] { "Exhibition_DarkRoom", "AuditoriumEnclosure", "Diorama_Exhibition_Pedestal" })
            {
                var enc = GameObject.Find(encName);
                if (enc != null)
                {
                    enc.SetActive(false);
                    EditorUtility.SetDirty(enc);
                }
            }
            if (stageCtrl != null)
            {
                if (stageCtrl.exhibitionRoom != null) stageCtrl.exhibitionRoom.SetActive(false);
                if (stageCtrl.auditoriumEnclosure != null) stageCtrl.auditoriumEnclosure.SetActive(false);
                if (stageCtrl.legacyAuditoriumObj != null) stageCtrl.legacyAuditoriumObj.SetActive(false);
                if (stageCtrl.dioramaPedestal != null) stageCtrl.dioramaPedestal.SetActive(false);
                if (stageCtrl.dioramaOnlyLights != null) foreach (var dl in stageCtrl.dioramaOnlyLights) if (dl != null) dl.enabled = false;
                if (stageCtrl.auditoriumOnlyLights != null) foreach (var al in stageCtrl.auditoriumOnlyLights) if (al != null) al.enabled = false;
                EditorUtility.SetDirty(stageCtrl);
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.155f, 0.150f, 0.165f);
            RenderSettings.ambientEquatorColor = new Color(0.185f, 0.155f, 0.120f);
            RenderSettings.ambientGroundColor = new Color(0.140f, 0.115f, 0.088f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.036f, 0.030f, 0.026f);
            RenderSettings.fogDensity = 0.0090f;

            // 6. Dual Box-Projected OnAwake Reflection Probes:
            //    (a) Stage_WetGroundReflectionProbe (high-priority inside town diorama)
            //    (b) TheatreHall_AmbientReflectionProbe (outer walnut pillars, velvet curtains & curved wooden apron deck)
            if (stageRoot != null)
            {
                Transform probeT = stageRoot.Find("Stage_WetGroundReflectionProbe");
                GameObject probeGo = probeT != null ? probeT.gameObject : new GameObject("Stage_WetGroundReflectionProbe");
                probeGo.transform.SetParent(stageRoot, false);
                probeGo.transform.localPosition = new Vector3(0f, 3.2f, -3.5f);
                var rp = probeGo.GetComponent<ReflectionProbe>();
                if (rp == null) rp = probeGo.AddComponent<ReflectionProbe>();
                rp.mode = ReflectionProbeMode.Realtime;
                rp.refreshMode = ReflectionProbeRefreshMode.OnAwake;
                rp.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
                rp.resolution = 256;
                rp.boxProjection = true;
                rp.size = new Vector3(34f, 18f, 30f);
                rp.importance = 2;
                rp.intensity = 1.35f;
                rp.hdr = true;
                rp.cullingMask = ~0;
                rp.nearClipPlane = 0.05f;
                rp.farClipPlane = 40f;

                Transform hallProbeT = stageRoot.Find("TheatreHall_AmbientReflectionProbe");
                GameObject hallProbeGo = hallProbeT != null ? hallProbeT.gameObject : new GameObject("TheatreHall_AmbientReflectionProbe");
                hallProbeGo.transform.SetParent(stageRoot, false);
                hallProbeGo.transform.localPosition = new Vector3(0f, 11.5f, -15.5f);
                var hrp = hallProbeGo.GetComponent<ReflectionProbe>();
                if (hrp == null) hrp = hallProbeGo.AddComponent<ReflectionProbe>();
                hrp.mode = ReflectionProbeMode.Realtime;
                hrp.refreshMode = ReflectionProbeRefreshMode.OnAwake;
                hrp.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
                hrp.resolution = 128;
                hrp.boxProjection = true;
                hrp.size = new Vector3(140f, 85f, 140f);
                hrp.importance = 1;
                hrp.intensity = 1.55f;
                hrp.hdr = true;
                hrp.cullingMask = ~0;
                hrp.nearClipPlane = 0.1f;
                hrp.farClipPlane = 60f;
            }

            // 6b. Clean mesh re-splits (Item 1: zero shark-tooth rim spikes; Item 9: zero floating cut-edge lines;
            //     Item 7: split hanging cloud raindrops into individual pendulum children; Item 5: remove arch airwall colliders)
            if (stageRoot != null)
            {
                const string v24FbxPath = "Assets/WeatherTown/Models/WeatherTown_v24_VR.fbx";
                var v24Imp = AssetImporter.GetAtPath(v24FbxPath) as ModelImporter;
                bool prevReadable = v24Imp != null && v24Imp.isReadable;
                try
                {
                    if (v24Imp != null && !prevReadable)
                    {
                        v24Imp.isReadable = true;
                        v24Imp.SaveAndReimport();
                    }
                    RebuildCleanRevealSplits(stageRoot);
                    SplitCloudHangingRaindrops(stageRoot);
                    FixIntersectingBenchPots(stageRoot);
                    RemoveProtrudingFrontSteps(stageRoot);
                    ConfigureVrHandFbxImports();
                    AssetDatabase.SaveAssets();
                }
                finally
                {
                    if (v24Imp != null && !prevReadable)
                    {
                        v24Imp.isReadable = false;
                        v24Imp.SaveAndReimport();
                    }
                }
                DisableAirwallColliders(stageRoot);
                FixPhantomWallLights(stageRoot, stageCtrl);
                ConfigureAndWireTripoAnimations(stageRoot);

                var ecoCtrl = stageRoot.GetComponent<LivingTownEcosystemController>();
                if (ecoCtrl == null) ecoCtrl = stageRoot.gameObject.AddComponent<LivingTownEcosystemController>();
                ConfigureAndWireTripoProps(ecoCtrl);
                if (stageRoot.GetComponent<TownMiniGamesController>() == null)
                    stageRoot.gameObject.AddComponent<TownMiniGamesController>();
                if (stageRoot.GetComponent<VRStandaloneController>() == null)
                    stageRoot.gameObject.AddComponent<VRStandaloneController>();
                if (stageRoot.GetComponent<StageFrontConsoleController>() == null)
                    stageRoot.gameObject.AddComponent<StageFrontConsoleController>();
                if (stageRoot.GetComponent<VoiceOverController>() == null)
                    stageRoot.gameObject.AddComponent<VoiceOverController>();
                ConfigureVoiceOverAudioClips();
            }

            // 7. Create & wire VR-URP ACES Volume Profile
            VolumeProfile profile = CreateOrUpdateVolumeProfile();
            Volume globalVol = UnityEngine.Object.FindFirstObjectByType<Volume>();
            if (globalVol == null)
            {
                var vGo = new GameObject("VR_URP_Global_Volume");
                globalVol = vGo.AddComponent<Volume>();
            }
            globalVol.isGlobal = true;
            globalVol.priority = 10f;
            globalVol.weight = 1f;
            globalVol.sharedProfile = profile;
            EditorUtility.SetDirty(globalVol);

            var lightDir = UnityEngine.Object.FindFirstObjectByType<TheatreLightingDirector>();
            if (lightDir != null) { lightDir.globalVolume = globalVol; EditorUtility.SetDirty(lightDir); }
            var tilt = UnityEngine.Object.FindFirstObjectByType<TiltShiftLensController>();
            if (tilt != null) { tilt.globalVolume = globalVol; EditorUtility.SetDirty(tilt); }

            // 8. Save new scene & update EditorBuildSettings
            EditorSceneManager.SaveScene(scene, TargetScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(TargetScenePath, true) };
            Debug.Log($"[V42VrUrpMigrator] Saved VR-URP scene: {TargetScenePath}");
        }

        private static T GetOrAddVolumeComponent<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet<T>(out var existing) && existing != null) return existing;
            var added = profile.Add<T>(true);
            AssetDatabase.AddObjectToAsset(added, profile);
            return added;
        }

        private static VolumeProfile CreateOrUpdateVolumeProfile()
        {
            // Update existing VolumeProfile in-place so the asset GUID & scene Volume reference NEVER break!
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, VolumeProfilePath);
            }

            var tone = GetOrAddVolumeComponent<Tonemapping>(profile);
            tone.active = true;
            tone.mode.Override(TonemappingMode.ACES);

            // Crisp jewel-like warm lamp bloom (reduced milky haze/scatter so paper grain stays razor sharp!)
            var bloom = GetOrAddVolumeComponent<Bloom>(profile);
            bloom.active = true;
            bloom.threshold.Override(1.22f);
            bloom.intensity.Override(0.16f);
            bloom.scatter.Override(0.44f);
            bloom.tint.Override(new Color(1.0f, 0.94f, 0.84f));
            bloom.highQualityFiltering.Override(true);
            bloom.maxIterations.Override(4);

            var ca = GetOrAddVolumeComponent<ColorAdjustments>(profile);
            ca.active = true;
            ca.postExposure.Override(-0.22f);
            ca.contrast.Override(5.0f);
            ca.saturation.Override(3.0f);

            var lgg = GetOrAddVolumeComponent<LiftGammaGain>(profile);
            lgg.active = true;
            lgg.lift.Override(new Vector4(1.016f, 1.002f, 0.988f, 0.010f));
            lgg.gamma.Override(new Vector4(1.004f, 1.000f, 0.992f, 0.012f));
            lgg.gain.Override(new Vector4(1.006f, 0.992f, 0.968f, -0.06f));

            var smh = GetOrAddVolumeComponent<ShadowsMidtonesHighlights>(profile);
            smh.active = true;
            smh.shadows.Override(new Vector4(1.005f, 1.000f, 0.990f, 0.008f));
            smh.midtones.Override(new Vector4(1.00f, 1.00f, 0.99f, -0.02f));
            smh.highlights.Override(new Vector4(1.01f, 0.99f, 0.95f, -0.04f));

            var wb = GetOrAddVolumeComponent<WhiteBalance>(profile);
            wb.active = false;

            var split = GetOrAddVolumeComponent<SplitToning>(profile);
            split.active = false;

            var vig = GetOrAddVolumeComponent<Vignette>(profile);
            vig.active = true;
            vig.intensity.Override(0.030f);
            vig.smoothness.Override(0.38f);
            vig.color.Override(new Color(0.05f, 0.03f, 0.02f));

            var dof = GetOrAddVolumeComponent<DepthOfField>(profile);
            dof.mode.Override(DepthOfFieldMode.Off);
            dof.active = false;

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        private static void ConfigureOpenXrAndAndroidSettings(bool targetPico = false)
        {
            PlayerSettings.companyName = "WeatherTownStudio";
            PlayerSettings.productName = "一平方米的天气 v1.0.3";
            PlayerSettings.bundleVersion = "1.0.3";
            PlayerSettings.Android.bundleVersionCode = 103;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.weathertown.vr.urp");
            ApplyAppIcons();

            // Android ARM64 IL2CPP + Vulkan + API 29..34 (Quest 3 native Android 14) + ASTC
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)34;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.Android.disableDepthAndStencilBuffers = false;
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            PlayerSettings.Android.useCustomKeystore = false;

            // Configure XR Plug-in Management for Android: PERSISTENT XRGeneralSettings + OpenXRLoader ONLY!
            // CRITICAL: Any newly created XRGeneralSettings MUST be persisted as an asset on disk,
            // otherwise XRGeneralSettingsPerBuildTarget serializes settings: {fileID: 0} (null) and OpenXR never starts!
            EnsureFolder("Assets/XR");
            EnsureFolder(SettingsDir);
            const string holderPath = "Assets/XR/XRGeneralSettingsPerBuildTarget.asset";
            const string androidGenPath = SettingsDir + "/Android_XRGeneralSettings.asset";
            const string androidMgrPath = SettingsDir + "/Android_XRManagerSettings.asset";

            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget holder) || holder == null)
            {
                holder = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(holderPath);
                if (holder == null)
                {
                    holder = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                    AssetDatabase.CreateAsset(holder, holderPath);
                }
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, holder, true);
            }

            XRGeneralSettings perBuild = holder.SettingsForBuildTarget(BuildTargetGroup.Android);
            if (perBuild == null || !EditorUtility.IsPersistent(perBuild))
            {
                perBuild = AssetDatabase.LoadAssetAtPath<XRGeneralSettings>(androidGenPath);
                if (perBuild == null)
                {
                    perBuild = ScriptableObject.CreateInstance<XRGeneralSettings>();
                    AssetDatabase.CreateAsset(perBuild, androidGenPath);
                }
                holder.SetSettingsForBuildTarget(BuildTargetGroup.Android, perBuild);
            }

            XRManagerSettings mgr = perBuild.AssignedSettings;
            if (mgr == null || !EditorUtility.IsPersistent(mgr))
            {
                mgr = AssetDatabase.LoadAssetAtPath<XRManagerSettings>(androidMgrPath);
                if (mgr == null)
                {
                    mgr = ScriptableObject.CreateInstance<XRManagerSettings>();
                    AssetDatabase.CreateAsset(mgr, androidMgrPath);
                }
                perBuild.AssignedSettings = mgr;
            }

            // CRITICAL: Enable automatic loading & running so Android boots straight into OpenXR VR!
            mgr.automaticLoading = true;
            mgr.automaticRunning = true;
            perBuild.InitManagerOnStart = true;

            var loaders = mgr.activeLoaders;
            var toRemove = loaders.Where(l => l != null && l.GetType().FullName != typeof(OpenXRLoader).FullName).ToList();
            foreach (var oldL in toRemove)
            {
                XRPackageMetadataStore.RemoveLoader(mgr, oldL.GetType().FullName, BuildTargetGroup.Android);
            }
            if (!mgr.activeLoaders.Any(l => l is OpenXRLoader))
            {
                XRPackageMetadataStore.AssignLoader(mgr, typeof(OpenXRLoader).FullName, BuildTargetGroup.Android);
            }

            EditorUtility.SetDirty(mgr);
            EditorUtility.SetDirty(perBuild);
            EditorUtility.SetDirty(holder);
            AssetDatabase.SaveAssets();

            // Belt-and-suspenders verification: abort build early if Android XRGeneralSettings is not persisted cleanly!
            var verifyGen = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
            if (verifyGen == null || verifyGen.AssignedSettings == null || !verifyGen.InitManagerOnStart ||
                !verifyGen.AssignedSettings.automaticLoading || !verifyGen.AssignedSettings.automaticRunning ||
                !verifyGen.AssignedSettings.activeLoaders.Any(l => l is OpenXRLoader))
            {
                throw new Exception("CRITICAL: Android XRGeneralSettings / OpenXRLoader failed persistence verification!");
            }
            Debug.Log($"[V42VrUrpMigrator] Verified persistent Android XRGeneralSettings: initOnStart={verifyGen.InitManagerOnStart}, autoLoad={verifyGen.AssignedSettings.automaticLoading}, autoRun={verifyGen.AssignedSettings.automaticRunning}, loaders={verifyGen.AssignedSettings.activeLoaders.Count}");

            // Clean stale Assets/XR/Temp leftovers so ARFoundation/OpenXR build processors succeed cleanly
            if (AssetDatabase.IsValidFolder("Assets/XR/Temp"))
            {
                AssetDatabase.DeleteAsset("Assets/XR/Temp");
            }

            // Isolate PICO OpenXR FeatureSet strictly to PICO builds (prevents PICO Touch-only validation rule blocking Quest 3 builds)
            var picoFeatureSet = UnityEditor.XR.OpenXR.Features.OpenXRFeatureSetManager.GetFeatureSetWithId(BuildTargetGroup.Android, "com.picoxr.openxr.features");
            if (picoFeatureSet != null && picoFeatureSet.isEnabled != targetPico)
            {
                picoFeatureSet.isEnabled = targetPico;
                UnityEditor.XR.OpenXR.Features.OpenXRFeatureSetManager.SetFeaturesFromEnabledFeatureSets(BuildTargetGroup.Android);
            }

            // Configure OpenXR Settings for Android: Single-Pass Instanced, Depth24Bit (safe for Adreno 740 CCU),
            // Vulkan FDM foveation OFF (avoids Unity 6 + Adreno 740 HDR/MSAA CCU write-permission GPU PAGE FAULT on resume!)
            var openXr = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if (openXr != null)
            {
                openXr.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
                openXr.depthSubmissionMode = OpenXRSettings.DepthSubmissionMode.Depth24Bit;
                var oxrSo = new SerializedObject(openXr);
                SetInt(oxrSo, "m_foveatedRenderingApi", 0);
                oxrSo.ApplyModifiedPropertiesWithoutUndo();

                string[] questOnlyFeatureNames =
                {
                    "MetaQuestFeature",
                    "MetaHandTrackingAim",
                    "DisplayUtilitiesFeature",
                    "OculusTouchControllerProfile",
                    "MetaQuestTouchPlusControllerProfile",
                    "MetaQuestTouchProControllerProfile",
                    "KHRSimpleControllerProfile"
                };

                string[] picoOnlyFeatureNames =
                {
                    "PICOFeature",
                    "OpenXRExtensions",
                    "PICO4ControllerProfile",
                    "PICO4UltraControllerProfile",
                    "PICONeo3ControllerProfile",
                    "PICOG3ControllerProfile",
                    "DisplayRefreshRateFeature",
                    "PicoOpenXRFeature"
                };

                string[] forceDisableFeatureNames =
                {
                    "FoveatedRenderingFeature",
                    "SubsampledLayoutFeature",
                    "MetaXRFoveationFeature"
                };

                string[] portableFeatureNames =
                {
                    "HandTracking",
                    "HandInteractionProfile",
                    "XrPerformanceSettingsFeature"
                };

                var features = openXr.GetFeatures<OpenXRFeature>();
                int enabledCount = 0;
                int disabledMetaCount = 0;
                foreach (var f in features)
                {
                    if (f == null) continue;
                    string tn = f.GetType().Name;
                    string full = f.GetType().FullName ?? tn;
                    bool isForceDisable = forceDisableFeatureNames.Any(n => tn.Equals(n, StringComparison.OrdinalIgnoreCase));
                    bool isQuestOnly = questOnlyFeatureNames.Any(n => tn.Equals(n, StringComparison.OrdinalIgnoreCase));
                    bool isPicoOnly = picoOnlyFeatureNames.Any(n => tn.Equals(n, StringComparison.OrdinalIgnoreCase)) ||
                                      full.IndexOf("ByteDance", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                      full.IndexOf("PICO", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool isPortable = portableFeatureNames.Any(n => tn.Equals(n, StringComparison.OrdinalIgnoreCase));

                    if (isForceDisable)
                    {
                        f.enabled = false;
                        EditorUtility.SetDirty(f);
                    }
                    else if (isQuestOnly)
                    {
                        f.enabled = !targetPico;
                        if (targetPico)
                        {
                            disabledMetaCount++;
                        }
                        else
                        {
                            enabledCount++;
                            if (tn.Equals("MetaQuestFeature", StringComparison.OrdinalIgnoreCase))
                            {
                                var so = new SerializedObject(f);
                                // Memoryless 4x MSAA on Vulkan Adreno 740 GMem + Symmetric Projection for crisp Quest 3 stereo!
                                SetBool(so, "m_optimizeBufferDiscards", true);
                                SetBool(so, "m_symmetricProjection", true);
                                var targetDevicesProp = so.FindProperty("targetDevices");
                                if (targetDevicesProp != null && targetDevicesProp.isArray)
                                {
                                    for (int di = 0; di < targetDevicesProp.arraySize; di++)
                                    {
                                        var elem = targetDevicesProp.GetArrayElementAtIndex(di);
                                        var enProp = elem?.FindPropertyRelative("enabled");
                                        var mfProp = elem?.FindPropertyRelative("manifestName");
                                        bool isLegacyQ1 = mfProp != null && string.Equals(mfProp.stringValue, "quest", StringComparison.OrdinalIgnoreCase);
                                        if (enProp != null) enProp.boolValue = !isLegacyQ1;
                                    }
                                }
                                so.ApplyModifiedPropertiesWithoutUndo();
                            }
                        }
                        EditorUtility.SetDirty(f);
                    }
                    else if (isPicoOnly)
                    {
                        bool allowOnPico = targetPico && picoOnlyFeatureNames.Any(n => tn.Equals(n, StringComparison.OrdinalIgnoreCase));
                        f.enabled = allowOnPico;
                        if (allowOnPico) enabledCount++;
                        EditorUtility.SetDirty(f);
                    }
                    else if (isPortable)
                    {
                        f.enabled = true;
                        enabledCount++;
                        EditorUtility.SetDirty(f);
                    }
                }
                EditorUtility.SetDirty(openXr);
                Debug.Log($"[V42VrUrpMigrator] OpenXR profile configured: target={(targetPico ? "PICO_Portable" : "Quest3")} enabled={enabledCount} disabledMeta={disabledMetaCount}");
            }

            Debug.Log($"[V42VrUrpMigrator] Configured Android OpenXR (Vulkan, Linear, ARM64 IL2CPP, API 29, ASTC, Single-Pass Instanced, target={(targetPico ? "PICO_Portable" : "MetaQuest3")}, product='{PlayerSettings.productName}', ver={PlayerSettings.bundleVersion}({PlayerSettings.Android.bundleVersionCode})).");
        }

        private static Texture2D LoadConfiguredIcon(string assetPath)
        {
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                bool dirty = false;
                if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
                if (!importer.sRGBTexture) { importer.sRGBTexture = true; dirty = true; }
                if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
                if (importer.npotScale != TextureImporterNPOTScale.None) { importer.npotScale = TextureImporterNPOTScale.None; dirty = true; }
                if (importer.maxTextureSize < 1024) { importer.maxTextureSize = 1024; dirty = true; }
                if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
                if (!importer.isReadable) { importer.isReadable = true; dirty = true; }
                if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; dirty = true; }
                if (dirty) importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static void ApplyAppIcons()
        {
            const string fullPath = "Assets/WeatherTown/VR_URP/Branding/AppIcon_WeatherTown_v101.png";
            const string adaptivePath = "Assets/WeatherTown/VR_URP/Branding/AppIcon_WeatherTown_v101_Adaptive.png";
            Texture2D fullIcon = LoadConfiguredIcon(fullPath);
            Texture2D adaptiveIcon = LoadConfiguredIcon(adaptivePath) ?? fullIcon;
            if (fullIcon == null)
            {
                Debug.LogWarning($"[V42VrUrpMigrator] App icon not found at {fullPath}");
                return;
            }

            // Default (Unknown) icon
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { fullIcon }, IconKind.Any);

            // Android Legacy, Round, and Adaptive platform icons (Quest 3 + PICO OpenXR)
            var legacyIcons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, UnityEditor.Android.AndroidPlatformIconKind.Legacy);
            for (int i = 0; i < legacyIcons.Length; i++) legacyIcons[i].SetTexture(fullIcon, 0);
            PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, UnityEditor.Android.AndroidPlatformIconKind.Legacy, legacyIcons);

            var roundIcons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, UnityEditor.Android.AndroidPlatformIconKind.Round);
            for (int i = 0; i < roundIcons.Length; i++) roundIcons[i].SetTexture(fullIcon, 0);
            PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, UnityEditor.Android.AndroidPlatformIconKind.Round, roundIcons);

            var adaptiveIcons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, UnityEditor.Android.AndroidPlatformIconKind.Adaptive);
            for (int i = 0; i < adaptiveIcons.Length; i++) adaptiveIcons[i].SetTextures(new[] { adaptiveIcon, adaptiveIcon });
            PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, UnityEditor.Android.AndroidPlatformIconKind.Adaptive, adaptiveIcons);

            Debug.Log($"[V42VrUrpMigrator] Applied v1.0.1 App Icons: legacy={legacyIcons.Length} round={roundIcons.Length} adaptive={adaptiveIcons.Length} full={fullIcon.width}x{fullIcon.height}");

            // Ensure Launch Entry Poster & Controller Guide UI textures stay razor-sharp 2048px without mipmap blur
            ConfigureCrispIntroTexture("Assets/WeatherTown/Resources/Branding/Intro_Poster_v101.png");
            ConfigureCrispIntroTexture("Assets/WeatherTown/Resources/Branding/Intro_Controls_v101.png");
        }

        private static void ConfigureCrispIntroTexture(string assetPath)
        {
            if (!File.Exists(assetPath)) return;
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;
            bool dirty = false;
            if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
            if (!importer.sRGBTexture) { importer.sRGBTexture = true; dirty = true; }
            if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
            if (importer.npotScale != TextureImporterNPOTScale.None) { importer.npotScale = TextureImporterNPOTScale.None; dirty = true; }
            if (importer.maxTextureSize < 2048) { importer.maxTextureSize = 2048; dirty = true; }
            if (importer.filterMode != FilterMode.Bilinear) { importer.filterMode = FilterMode.Bilinear; dirty = true; }
            if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; dirty = true; }
            var androidSet = importer.GetPlatformTextureSettings("Android");
            if (!androidSet.overridden || androidSet.maxTextureSize < 2048 || androidSet.format != TextureImporterFormat.ASTC_4x4)
            {
                androidSet.overridden = true;
                androidSet.maxTextureSize = 2048;
                androidSet.format = TextureImporterFormat.ASTC_4x4;
                importer.SetPlatformTextureSettings(androidSet);
                dirty = true;
            }
            if (dirty) importer.SaveAndReimport();
        }

        private static void BuildWindowsPcPlayer()
        {
            string buildDir = Path.GetFullPath("Builds/WeatherTownVR_V42_VR_URP_PC");
            Directory.CreateDirectory(buildDir);
            string exePath = Path.Combine(buildDir, "WeatherTownVR_V42_VR_URP_PC.exe");

            var opts = new BuildPlayerOptions
            {
                scenes = new[] { TargetScenePath },
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(opts);
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new Exception($"Windows PC build failed: {report.summary.result}, errors={report.summary.totalErrors}");
            }
        }

        private static void SetBool(SerializedObject so, string name, bool val)
        {
            var p = so.FindProperty(name);
            if (p != null) p.boolValue = val;
        }

        private static void SetInt(SerializedObject so, string name, int val)
        {
            var p = so.FindProperty(name);
            if (p != null) p.intValue = val;
        }

        private static void SetFloat(SerializedObject so, string name, float val)
        {
            var p = so.FindProperty(name);
            if (p != null) p.floatValue = val;
        }

        private static void EnsureAlwaysIncludedShaders(string[] shaderNames)
        {
            var gfx = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset").FirstOrDefault();
            if (gfx == null) return;
            var so = new SerializedObject(gfx);
            var arr = so.FindProperty("m_AlwaysIncludedShaders");
            if (arr == null) return;
            foreach (var sn in shaderNames)
            {
                Shader sh = Shader.Find(sn);
                if (sh == null) continue;
                bool exists = false;
                for (int i = 0; i < arr.arraySize; i++)
                {
                    if (arr.GetArrayElementAtIndex(i).objectReferenceValue == sh) { exists = true; break; }
                }
                if (!exists)
                {
                    int idx = arr.arraySize;
                    arr.InsertArrayElementAtIndex(idx);
                    arr.GetArrayElementAtIndex(idx).objectReferenceValue = sh;
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private struct CleanObbSpec
        {
            public string id;
            public float bx, by, bz, w, d, deg;
        }

        private static float CleanObbDistXZ(float px, float pz, CleanObbSpec o)
        {
            float rad = -o.deg * Mathf.Deg2Rad;
            float dx = px - o.bx;
            float dz = pz - o.bz;
            float lx = dx * Mathf.Cos(rad) - dz * Mathf.Sin(rad);
            float lz = dx * Mathf.Sin(rad) + dz * Mathf.Cos(rad);
            float ex = Mathf.Max(0f, Mathf.Abs(lx) - o.w * 0.5f);
            float ez = Mathf.Max(0f, Mathf.Abs(lz) - o.d * 0.5f);
            return Mathf.Sqrt(ex * ex + ez * ez);
        }

        private static Transform FindDescendantByName(Transform root, string targetName)
        {
            if (root == null) return null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t != null && t.name == targetName) return t;
            return null;
        }

        private static void RebuildCleanRevealSplits(Transform stageRoot)
        {
            GuardAgainstOverwritingV43RearFix(nameof(RebuildCleanRevealSplits));
            const string genDir = "Assets/WeatherTown/VR_URP/GeneratedMeshes";
            EnsureFolder(genDir);

            // 1. Re-split 05_Town_Ground_And_Terraces so RevealGround_FlatPlaza contains ONLY horizontal floor triangles (maxY <= 0.14, |ny| >= 0.65)
            Transform groundSrc = FindDescendantByName(stageRoot, "05_Town_Ground_And_Terraces");
            if (groundSrc != null && groundSrc.GetComponent<MeshFilter>()?.sharedMesh != null)
            {
                string[] bucketNames = { "RevealGround_FlatPlaza", "RevealTerrace_FrontCurb", "RevealTerrace_EastMid", "RevealTerrace_UpperClock", "RevealTerrace_HighFarewell" };
                Vector3[] pivots =
                {
                    new Vector3(0.0f, 0.0f,  0.0f),
                    new Vector3(0.0f, 0.0f, -9.5f),
                    new Vector3(8.5f, 0.0f, -1.5f),
                    new Vector3(0.0f, 0.0f,  7.5f),
                    new Vector3(0.0f, 2.8f,  7.0f)
                };
                CleanSplitMeshByTriangle(stageRoot, groundSrc, genDir, "CleanTerrace", bucketNames, pivots,
                    (v0, v1, v2, c, n) =>
                    {
                        float maxY = Mathf.Max(v0.y, Mathf.Max(v1.y, v2.y));
                        if (maxY <= 0.09f || (maxY <= 0.14f && Mathf.Abs(n.y) >= 0.65f)) return 0;
                        if ((c.z < -5.2f || (c.z < 1.5f && (c.x * c.x + c.z * c.z) > 84f)) && maxY <= 1.25f) return 1;
                        if (c.x > 4.0f && maxY <= 1.75f) return 2;
                        if (maxY <= 3.25f) return 3;
                        return 4;
                    }, createMeshColliders: true);
            }

            // 2. Re-split V26_PaperCutEdges with strict building OBB distance (<= 0.48) + FrontRim (Layer 8) & BackForest (Layer 11)
            Transform cutEdgesSrc = stageRoot.Find("V26_PaperCutEdges");
            if (cutEdgesSrc != null && cutEdgesSrc.GetComponent<MeshFilter>()?.sharedMesh != null)
            {
                CleanObbSpec[] blds =
                {
                    new CleanObbSpec { id = "A01", bx = -6.6f, by = 0.0f, bz = -6.2f, w = 3.1f, d = 3.2f, deg = 12f },
                    new CleanObbSpec { id = "A02", bx = -8.3f, by = 0.0f, bz = -1.2f, w = 2.6f, d = 2.8f, deg = 10f },
                    new CleanObbSpec { id = "A03", bx = -7.8f, by = 0.0f, bz =  2.6f, w = 2.5f, d = 2.6f, deg = 8f },
                    new CleanObbSpec { id = "B01", bx = -4.6f, by = 0.0f, bz =  3.2f, w = 2.8f, d = 2.8f, deg = 6f },
                    new CleanObbSpec { id = "B02", bx = -1.6f, by = 0.0f, bz =  1.2f, w = 2.6f, d = 2.7f, deg = 4f },
                    new CleanObbSpec { id = "B03", bx =  1.4f, by = 0.0f, bz =  1.5f, w = 2.6f, d = 2.6f, deg = -4f },
                    new CleanObbSpec { id = "B04", bx =  1.2f, by = 0.0f, bz = -3.6f, w = 2.9f, d = 2.8f, deg = -6f },
                    new CleanObbSpec { id = "C01", bx =  6.4f, by = 0.0f, bz = -6.2f, w = 3.2f, d = 3.1f, deg = -12f },
                    new CleanObbSpec { id = "C02", bx =  8.4f, by = 1.4f, bz = -1.4f, w = 2.6f, d = 2.7f, deg = -10f },
                    new CleanObbSpec { id = "A04", bx = -5.6f, by = 4.1f, bz =  7.4f, w = 2.6f, d = 2.6f, deg = 8f },
                    new CleanObbSpec { id = "D01", bx =  0.0f, by = 2.8f, bz =  9.2f, w = 2.5f, d = 2.7f, deg = 4f },
                    new CleanObbSpec { id = "D02", bx =  3.6f, by = 2.8f, bz =  8.2f, w = 2.5f, d = 2.6f, deg = -6f },
                    new CleanObbSpec { id = "C03", bx =  6.8f, by = 4.1f, bz =  7.0f, w = 2.6f, d = 2.6f, deg = -8f }
                };
                int nB = blds.Length;
                string[] edgeNames = new string[nB + 2];
                Vector3[] edgePivots = new Vector3[nB + 2];
                for (int i = 0; i < nB; i++)
                {
                    edgeNames[i] = $"RevealEdge_{blds[i].id}";
                    edgePivots[i] = new Vector3(blds[i].bx, blds[i].by, blds[i].bz);
                }
                edgeNames[nB] = "RevealEdge_FrontRim";
                edgePivots[nB] = new Vector3(0.0f, 0.0f, -9.5f);
                edgeNames[nB + 1] = "RevealEdge_BackForest";
                edgePivots[nB + 1] = new Vector3(0.0f, 0.0f, 6.0f);

                CleanSplitMeshByTriangle(stageRoot, cutEdgesSrc, genDir, "CleanEdge", edgeNames, edgePivots,
                    (v0, v1, v2, c, n) =>
                    {
                        int best = -1;
                        float bestD = float.MaxValue;
                        for (int i = 0; i < nB; i++)
                        {
                            float d = CleanObbDistXZ(c.x, c.z, blds[i]);
                            if (d < bestD) { bestD = d; best = i; }
                        }
                        if (best >= 0 && bestD <= 0.48f) return best;
                        if (c.z < -5.0f && c.y < 3.6f) return nB;
                        return nB + 1;
                    }, createMeshColliders: false);
            }

            // 3. Re-split street props strictly by elevation & host terrace so NO lamp/barrel/bench floats before its terrace appears!
            //    Prefer splitting 09_Town_Props if readable; otherwise split the already-readable RevealProps_Streets child mesh directly!
            Transform propsSrc = FindDescendantByName(stageRoot, "09_Town_Props");
            Mesh propsSrcMesh = propsSrc != null ? propsSrc.GetComponent<MeshFilter>()?.sharedMesh : null;
            if (propsSrc != null && propsSrcMesh != null && propsSrcMesh.isReadable)
            {
                CleanObbSpec a01Obb = new CleanObbSpec { id = "A01", bx = -6.6f, by = 0.0f, bz = -6.2f, w = 3.8f, d = 3.9f, deg = 12f };
                CleanObbSpec b01Obb = new CleanObbSpec { id = "B01", bx = -4.6f, by = 0.0f, bz =  3.2f, w = 3.5f, d = 3.5f, deg = 6f };
                CleanObbSpec c01Obb = new CleanObbSpec { id = "C01", bx =  6.4f, by = 0.0f, bz = -6.2f, w = 3.8f, d = 3.8f, deg = -12f };

                string[] propNames =
                {
                    "RevealProps_A01",
                    "RevealProps_B01_C01",
                    "RevealProps_Streets",
                    "RevealProps_EastMid",
                    "RevealProps_UpperClock",
                    "RevealProps_ClockAndHigh"
                };
                Vector3[] propPivots =
                {
                    new Vector3(-6.6f, 0.0f, -6.2f),
                    new Vector3( 1.0f, 0.0f, -1.5f),
                    new Vector3( 0.0f, 0.0f, -2.5f),
                    new Vector3( 8.2f, 1.4f, -1.4f),
                    new Vector3( 0.5f, 2.8f,  7.5f),
                    new Vector3( 0.5f, 4.15f, 7.2f)
                };
                CleanSplitMeshByTriangle(stageRoot, propsSrc, genDir, "CleanProps", propNames, propPivots,
                    (v0, v1, v2, c, n) =>
                    {
                        float minY = Mathf.Min(v0.y, Mathf.Min(v1.y, v2.y));
                        if (CleanObbDistXZ(c.x, c.z, a01Obb) <= 0.45f && minY < 3.6f) return 0;
                        if ((CleanObbDistXZ(c.x, c.z, b01Obb) <= 0.45f || CleanObbDistXZ(c.x, c.z, c01Obb) <= 0.45f) && minY < 4.5f) return 1;
                        if (minY >= 3.55f) return 5;
                        if (minY >= 2.15f) return 4;
                        if (minY >= 0.75f && c.x > 3.6f) return 3;
                        if (minY >= 0.75f && c.z > 3.0f) return 4;
                        return 2;
                    }, createMeshColliders: false);
            }
            else
            {
                // Fallback: RevealProps_Streets is a generated readable asset mesh -> split out any upper-terrace streetlamps/props cleanly!
                Transform streetPropsTf = FindDescendantByName(stageRoot, "RevealProps_Streets");
                if (streetPropsTf != null && streetPropsTf.GetComponent<MeshFilter>()?.sharedMesh != null)
                {
                    string[] streetSubNames =
                    {
                        "RevealProps_Streets_Low",
                        "RevealProps_EastMid",
                        "RevealProps_UpperClock",
                        "RevealProps_HighExtra"
                    };
                    Vector3[] streetSubPivots =
                    {
                        new Vector3( 0.0f, 0.0f, -2.5f),
                        new Vector3( 8.2f, 1.4f, -1.4f),
                        new Vector3( 0.5f, 2.8f,  7.5f),
                        new Vector3( 0.5f, 4.15f, 7.2f)
                    };
                    // Group connected streetlamp poles/lanterns by XZ zone so lamp heads never split from their posts!
                    CleanSplitMeshByTriangle(stageRoot, streetPropsTf, genDir, "CleanStreetProps", streetSubNames, streetSubPivots,
                        (v0, v1, v2, c, n) =>
                        {
                            float minY = Mathf.Min(v0.y, Mathf.Min(v1.y, v2.y));
                            if (c.z > 4.6f && (c.x < -3.2f || c.x > 4.8f) && minY > 2.4f) return 3; // High Farewell terrace lamps/props
                            if (c.z > 3.8f && minY > 1.2f) return 2;                                // Upper Clock terrace lamps/props
                            if (c.x > 4.6f && c.z > -3.5f && minY > 0.75f) return 1;                // East Mid terrace lamps/props
                            if (minY >= 3.6f) return 2;                                             // Any elevated upper lantern head
                            return 0;                                                               // Ground-level plaza props
                        }, createMeshColliders: false);
                }
            }

            // 4. Audit & seat all 13 building reveal meshes solidly onto their exact terrace floor (eliminates floating & reports any overlap!)
            var bldTerraceY = new Dictionary<string, float>
            {
                { "06a_Building_A01_UmbrellaWorkshop", 0.00f },
                { "RevealBld_A02",                     0.00f },
                { "RevealBld_A03",                     0.00f },
                { "RevealBld_B01",                     0.00f },
                { "RevealBld_B02",                     0.00f },
                { "RevealBld_B03",                     0.00f },
                { "RevealBld_B04",                     0.00f },
                { "06b_Building_C01_PaperWorkshop",    0.00f },
                { "RevealBld_C02",                     1.40f },
                { "06c_Building_D01_ClockTower",       2.80f },
                { "RevealBld_D02",                     2.80f },
                { "RevealBld_A04",                     4.15f },
                { "RevealBld_C03",                     4.15f }
            };
            foreach (var kv in bldTerraceY)
            {
                Transform bt = FindDescendantByName(stageRoot, kv.Key);
                if (bt == null) continue;
                var mf = bt.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds;
                Matrix4x4 toStage = stageRoot.worldToLocalMatrix * bt.localToWorldMatrix;
                float minStageY = float.MaxValue;
                Vector3 bc = mb.center, be = mb.extents;
                for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    float py = toStage.MultiplyPoint3x4(bc + new Vector3(be.x * sx, be.y * sy, be.z * sz)).y;
                    if (py < minStageY) minStageY = py;
                }
                float gap = minStageY - kv.Value;
                if (gap > 0.08f && gap < 1.25f)
                {
                    // Seat floating building cleanly onto its terrace surface (-0.02 sink for watertight contact shadow)
                    Vector3 worldDelta = stageRoot.TransformVector(new Vector3(0f, -(gap + 0.02f), 0f));
                    bt.position += worldDelta;
                    EditorUtility.SetDirty(bt);
                    Debug.Log($"[RevealAudit] Grounded floating building '{kv.Key}': oldMinY={minStageY:F3} -> terraceY={kv.Value:F2} (shifted {-(gap + 0.02f):F3})");
                }
                else
                {
                    Debug.Log($"[RevealAudit] Building '{kv.Key}': minStageY={minStageY:F3} terraceY={kv.Value:F2} gap={gap:F3} OK");
                }
            }
        }

        private static void CleanSplitMeshByTriangle(
            Transform stageRoot, Transform srcTf, string genDir, string prefix,
            string[] bucketNames, Vector3[] stagePivots,
            Func<Vector3, Vector3, Vector3, Vector3, Vector3, int> classifier, bool createMeshColliders)
        {
            var srcMf = srcTf.GetComponent<MeshFilter>();
            var srcMr = srcTf.GetComponent<MeshRenderer>();
            if (srcMf == null || srcMf.sharedMesh == null || srcMr == null) return;
            Mesh src = srcMf.sharedMesh;
            if (!src.isReadable) return;

            var toDel = new List<GameObject>();
            bool isGroundSrc = srcTf.name == "05_Town_Ground_And_Terraces";
            bool isEdgeSrc = srcTf.name == "V26_PaperCutEdges";
            for (int i = 0; i < srcTf.childCount; i++)
            {
                Transform ch = srcTf.GetChild(i);
                bool match = (isGroundSrc && (ch.name.StartsWith("RevealGround_", StringComparison.Ordinal) || ch.name.StartsWith("RevealTerrace_", StringComparison.Ordinal)))
                          || (isEdgeSrc && ch.name.StartsWith("RevealEdge_", StringComparison.Ordinal));
                if (!match)
                {
                    for (int b = 0; b < bucketNames.Length; b++)
                        if (ch.name == bucketNames[b]) { match = true; break; }
                }
                if (match) toDel.Add(ch.gameObject);
            }
            for (int i = 0; i < toDel.Count; i++) UnityEngine.Object.DestroyImmediate(toDel[i]);

            Vector3[] verts = src.vertices;
            Vector3[] norms = src.normals;
            Vector2[] uvs = src.uv;
            Vector4[] tangs = src.tangents;
            Color[] colors = src.colors;
            bool hasN = norms != null && norms.Length == verts.Length;
            bool hasUv = uvs != null && uvs.Length == verts.Length;
            bool hasT = tangs != null && tangs.Length == verts.Length;
            bool hasC = colors != null && colors.Length == verts.Length;

            Matrix4x4 toStage = stageRoot.worldToLocalMatrix * srcTf.localToWorldMatrix;
            Matrix4x4 fromStage = srcTf.worldToLocalMatrix * stageRoot.localToWorldMatrix;
            Vector3[] stageVerts = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++) stageVerts[i] = toStage.MultiplyPoint3x4(verts[i]);

            int bc = bucketNames.Length;
            int subCount = src.subMeshCount;
            var bTris = new List<int>[bc][];
            for (int b = 0; b < bc; b++)
            {
                bTris[b] = new List<int>[subCount];
                for (int s = 0; s < subCount; s++) bTris[b][s] = new List<int>();
            }

            for (int s = 0; s < subCount; s++)
            {
                int[] tris = src.GetTriangles(s);
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                    Vector3 v0 = stageVerts[i0], v1 = stageVerts[i1], v2 = stageVerts[i2];
                    Vector3 c = (v0 + v1 + v2) / 3f;
                    Vector3 n = Vector3.Cross(v1 - v0, v2 - v0).normalized;
                    int bi = Mathf.Clamp(classifier(v0, v1, v2, c, n), 0, bc - 1);
                    bTris[bi][s].Add(i0); bTris[bi][s].Add(i1); bTris[bi][s].Add(i2);
                }
            }

            Material[] srcMats = srcMr.sharedMaterials;
            int created = 0;
            for (int b = 0; b < bc; b++)
            {
                int totalIdx = 0;
                for (int s = 0; s < subCount; s++) totalIdx += bTris[b][s].Count;
                if (totalIdx == 0) continue;

                Vector3 pivotLocal = fromStage.MultiplyPoint3x4(stagePivots[b]);
                var vMap = new Dictionary<int, int>();
                var newV = new List<Vector3>();
                var newN = hasN ? new List<Vector3>() : null;
                var newUv = hasUv ? new List<Vector2>() : null;
                var newT = hasT ? new List<Vector4>() : null;
                var newC = hasC ? new List<Color>() : null;
                var usedSubs = new List<int[]>();
                var usedMats = new List<Material>();

                for (int s = 0; s < subCount; s++)
                {
                    var list = bTris[b][s];
                    if (list.Count == 0) continue;
                    var remapped = new int[list.Count];
                    for (int k = 0; k < list.Count; k++)
                    {
                        int orig = list[k];
                        if (!vMap.TryGetValue(orig, out int nv))
                        {
                            nv = newV.Count;
                            vMap[orig] = nv;
                            newV.Add(verts[orig] - pivotLocal);
                            if (hasN) newN.Add(norms[orig]);
                            if (hasUv) newUv.Add(uvs[orig]);
                            if (hasT) newT.Add(tangs[orig]);
                            if (hasC) newC.Add(colors[orig]);
                        }
                        remapped[k] = nv;
                    }
                    usedSubs.Add(remapped);
                    usedMats.Add(s < srcMats.Length ? srcMats[s] : null);
                }

                var mesh = new Mesh { name = $"{prefix}_{bucketNames[b]}" };
                if (newV.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(newV);
                if (hasN) mesh.SetNormals(newN);
                if (hasUv) mesh.SetUVs(0, newUv);
                if (hasT) mesh.SetTangents(newT);
                if (hasC) mesh.SetColors(newC);
                mesh.subMeshCount = usedSubs.Count;
                for (int s = 0; s < usedSubs.Count; s++) mesh.SetTriangles(usedSubs[s], s);
                mesh.RecalculateBounds();

                string assetPath = $"{genDir}/{mesh.name}.asset";
                if (File.Exists(assetPath)) AssetDatabase.DeleteAsset(assetPath);
                AssetDatabase.CreateAsset(mesh, assetPath);

                var go = new GameObject(bucketNames[b]);
                go.transform.SetParent(srcTf, false);
                go.transform.localPosition = pivotLocal;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = usedMats.ToArray();
                mr.shadowCastingMode = srcMr.shadowCastingMode;
                mr.receiveShadows = srcMr.receiveShadows;
                if (createMeshColliders)
                {
                    var mc = go.AddComponent<MeshCollider>();
                    mc.sharedMesh = mesh;
                }
                created++;
            }

            srcMr.enabled = false;
            var srcCol = srcTf.GetComponent<MeshCollider>();
            if (srcCol != null) srcCol.enabled = false;
            Debug.Log($"[V42VrUrpMigrator] CleanSplitMeshByTriangle({srcTf.name}): created={created} clean buckets.");
        }

        private static void SplitCloudHangingRaindrops(Transform stageRoot)
        {
            const string genDir = "Assets/WeatherTown/VR_URP/GeneratedMeshes";
            EnsureFolder(genDir);
            string[] cloudNames = { "12a_Sky_Cloud_West1", "12b_Sky_Cloud_West2", "12c_Sky_Cloud_West3" };
            int totalDrops = 0;

            foreach (string cn in cloudNames)
            {
                Transform cloudTf = FindDescendantByName(stageRoot, cn);
                if (cloudTf == null) continue;
                var mf = cloudTf.GetComponent<MeshFilter>();
                var mr = cloudTf.GetComponent<MeshRenderer>();
                if (mf == null || mf.sharedMesh == null || mr == null) continue;

                bool alreadySplit = mf.sharedMesh.name.StartsWith("CloudBody_", StringComparison.Ordinal);
                if (alreadySplit)
                {
                    int existingDrops = 0;
                    for (int ci = 0; ci < cloudTf.childCount; ci++)
                        if (cloudTf.GetChild(ci).name.StartsWith("HangingRaindrop_", StringComparison.Ordinal)) existingDrops++;
                    if (existingDrops > 0)
                    {
                        totalDrops += existingDrops;
                        continue;
                    }
                }

                // Clean any stray old drop children before splitting fresh
                var oldDrops = new List<GameObject>();
                for (int ci = 0; ci < cloudTf.childCount; ci++)
                    if (cloudTf.GetChild(ci).name.StartsWith("HangingRaindrop_", StringComparison.Ordinal))
                        oldDrops.Add(cloudTf.GetChild(ci).gameObject);
                for (int oi = 0; oi < oldDrops.Count; oi++) UnityEngine.Object.DestroyImmediate(oldDrops[oi]);

                Mesh src = mf.sharedMesh;
                if (!src.isReadable)
                {
                    Debug.LogWarning($"[V42VrUrpMigrator] SplitCloudHangingRaindrops({cn}): mesh '{src.name}' isReadable=false, skipping.");
                    continue;
                }

                Vector3[] verts = src.vertices;
                Vector3[] norms = src.normals;
                Vector2[] uvs = src.uv;
                bool hasN = norms != null && norms.Length == verts.Length;
                bool hasUv = uvs != null && uvs.Length == verts.Length;
                int vCount = verts.Length;
                if (vCount < 12) continue;

                Matrix4x4 toStage = stageRoot.worldToLocalMatrix * cloudTf.localToWorldMatrix;
                Matrix4x4 fromStage = cloudTf.worldToLocalMatrix * stageRoot.localToWorldMatrix;
                Vector3[] stageVerts = new Vector3[vCount];
                for (int i = 0; i < vCount; i++) stageVerts[i] = toStage.MultiplyPoint3x4(verts[i]);

                Material[] mats = mr.sharedMaterials;
                int subCount = src.subMeshCount;
                bool[] isCrystalSub = new bool[subCount];
                bool[] isBrassSub = new bool[subCount];
                bool hasCrystalSub = false;
                for (int s = 0; s < subCount; s++)
                {
                    string mn = (s < mats.Length && mats[s] != null) ? mats[s].name : "";
                    if (mn.IndexOf("Crystal", StringComparison.OrdinalIgnoreCase) >= 0 || mn.IndexOf("Glass", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        isCrystalSub[s] = true;
                        hasCrystalSub = true;
                    }
                    else if (mn.IndexOf("Brass", StringComparison.OrdinalIgnoreCase) >= 0 || mn.IndexOf("Rigging", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        isBrassSub[s] = true;
                    }
                }

                // Compute cloud paper underside Y (excluding crystal drops and brass rigging)
                float cloudPaperMinY = float.MaxValue;
                int[][] subTris = new int[subCount][];
                for (int s = 0; s < subCount; s++)
                {
                    subTris[s] = src.GetTriangles(s);
                    if (isCrystalSub[s] || isBrassSub[s]) continue;
                    int[] tris = subTris[s];
                    for (int t = 0; t < tris.Length; t++)
                    {
                        float y = stageVerts[tris[t]].y;
                        if (y < cloudPaperMinY) cloudPaperMinY = y;
                    }
                }
                if (cloudPaperMinY > 1e5f) cloudPaperMinY = stageVerts[0].y;

                // Union-Find on crystal triangles (or all non-main islands below cloudPaperMinY if no crystal submesh)
                int[] parent = new int[vCount];
                for (int i = 0; i < vCount; i++) parent[i] = i;
                int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
                void Union(int a, int b) { int ra = Find(a), rb = Find(b); if (ra != rb) parent[ra] = rb; }

                // Mark vertices used by crystal submeshes
                bool[] crystalVert = new bool[vCount];
                for (int s = 0; s < subCount; s++)
                {
                    if (hasCrystalSub && !isCrystalSub[s]) continue;
                    int[] tris = subTris[s];
                    for (int t = 0; t + 2 < tris.Length; t += 3)
                    {
                        crystalVert[tris[t]] = true;
                        crystalVert[tris[t + 1]] = true;
                        crystalVert[tris[t + 2]] = true;
                    }
                }

                var posKeyMap = new Dictionary<long, int>(vCount);
                for (int i = 0; i < vCount; i++)
                {
                    if (!crystalVert[i]) continue;
                    long kx = Mathf.RoundToInt(verts[i].x * 200f);
                    long ky = Mathf.RoundToInt(verts[i].y * 200f);
                    long kz = Mathf.RoundToInt(verts[i].z * 200f);
                    long key = (kx * 73856093L) ^ (ky * 19349663L) ^ (kz * 83492791L);
                    if (posKeyMap.TryGetValue(key, out int prev)) Union(i, prev);
                    else posKeyMap[key] = i;
                }

                for (int s = 0; s < subCount; s++)
                {
                    if (hasCrystalSub && !isCrystalSub[s]) continue;
                    int[] tris = subTris[s];
                    for (int t = 0; t + 2 < tris.Length; t += 3)
                    {
                        Union(tris[t], tris[t + 1]);
                        Union(tris[t + 1], tris[t + 2]);
                    }
                }

                var dropRootToIdx = new Dictionary<int, int>();
                var dropBounds = new List<Bounds>();
                var dropVertCnt = new List<int>();
                for (int i = 0; i < vCount; i++)
                {
                    if (!crystalVert[i]) continue;
                    int r = Find(i);
                    if (!dropRootToIdx.TryGetValue(r, out int di))
                    {
                        di = dropBounds.Count;
                        dropRootToIdx[r] = di;
                        dropBounds.Add(new Bounds(stageVerts[i], Vector3.zero));
                        dropVertCnt.Add(1);
                    }
                    else
                    {
                        Bounds b = dropBounds[di];
                        b.Encapsulate(stageVerts[i]);
                        dropBounds[di] = b;
                        dropVertCnt[di]++;
                    }
                }

                // If fallback mode (no crystal submesh), exclude main cloud body and high islands
                var validDropIndices = new List<int>();
                int maxCnt = 0;
                for (int i = 0; i < dropVertCnt.Count; i++) if (dropVertCnt[i] > maxCnt) maxCnt = dropVertCnt[i];
                for (int i = 0; i < dropBounds.Count; i++)
                {
                    if (!hasCrystalSub && (dropVertCnt[i] >= maxCnt * 0.45f || dropBounds[i].center.y >= cloudPaperMinY + 0.12f)) continue;
                    if (dropVertCnt[i] >= 3) validDropIndices.Add(i);
                }

                if (validDropIndices.Count == 0)
                {
                    Debug.Log($"[V42VrUrpMigrator] Cloud {cn}: hasCrystal={hasCrystalSub} paperMinY={cloudPaperMinY:F2} islands={dropBounds.Count}, 0 drop islands extracted.");
                    continue;
                }

                // Remap validDropIndices -> compact 0..K-1
                var oldToCompact = new Dictionary<int, int>();
                var compactBounds = new List<Bounds>();
                for (int k = 0; k < validDropIndices.Count; k++)
                {
                    int origIdx = validDropIndices[k];
                    oldToCompact[origIdx] = k;
                    compactBounds.Add(dropBounds[origIdx]);
                }
                int dropCount = compactBounds.Count;

                // Assign every triangle across all submeshes to -1 (CloudBody) or 0..dropCount-1 (HangingRaindrop)
                var bodySubTris = new List<int>[subCount];
                var dropSubTris = new List<int>[dropCount][];
                for (int s = 0; s < subCount; s++) bodySubTris[s] = new List<int>();
                for (int d = 0; d < dropCount; d++)
                {
                    dropSubTris[d] = new List<int>[subCount];
                    for (int s = 0; s < subCount; s++) dropSubTris[d][s] = new List<int>();
                }

                for (int s = 0; s < subCount; s++)
                {
                    int[] tris = subTris[s];
                    for (int t = 0; t + 2 < tris.Length; t += 3)
                    {
                        int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                        int targetDrop = -1;

                        if (isCrystalSub[s] || !hasCrystalSub)
                        {
                            if (dropRootToIdx.TryGetValue(Find(i0), out int rawIdx) && oldToCompact.TryGetValue(rawIdx, out int ci))
                                targetDrop = ci;
                        }
                        else if (isBrassSub[s])
                        {
                            Vector3 c = (stageVerts[i0] + stageVerts[i1] + stageVerts[i2]) / 3f;
                            if (c.y < cloudPaperMinY + 0.15f)
                            {
                                int bestD = -1;
                                float bestDistSq = 0.12f * 0.12f;
                                for (int d = 0; d < dropCount; d++)
                                {
                                    float dx = c.x - compactBounds[d].center.x;
                                    float dz = c.z - compactBounds[d].center.z;
                                    float dSq = dx * dx + dz * dz;
                                    if (dSq < bestDistSq)
                                    {
                                        bestDistSq = dSq;
                                        bestD = d;
                                    }
                                }
                                if (bestD >= 0)
                                {
                                    targetDrop = bestD;
                                    Bounds b = compactBounds[bestD];
                                    b.Encapsulate(stageVerts[i0]);
                                    b.Encapsulate(stageVerts[i1]);
                                    b.Encapsulate(stageVerts[i2]);
                                    compactBounds[bestD] = b;
                                }
                            }
                        }

                        if (targetDrop >= 0)
                        {
                            dropSubTris[targetDrop][s].Add(i0);
                            dropSubTris[targetDrop][s].Add(i1);
                            dropSubTris[targetDrop][s].Add(i2);
                        }
                        else
                        {
                            bodySubTris[s].Add(i0);
                            bodySubTris[s].Add(i1);
                            bodySubTris[s].Add(i2);
                        }
                    }
                }

                Mesh BuildMeshFromTriLists(List<int>[] triLists, Vector3 pivotLocal, string meshName, out Material[] outMats)
                {
                    var vMap = new Dictionary<int, int>();
                    var nV = new List<Vector3>();
                    var nN = hasN ? new List<Vector3>() : null;
                    var nUv = hasUv ? new List<Vector2>() : null;
                    var subs = new List<int[]>();
                    var mList = new List<Material>();
                    for (int s = 0; s < subCount; s++)
                    {
                        var list = triLists[s];
                        if (list.Count == 0) continue;
                        var remapped = new int[list.Count];
                        for (int k = 0; k < list.Count; k++)
                        {
                            int orig = list[k];
                            if (!vMap.TryGetValue(orig, out int nv))
                            {
                                nv = nV.Count; vMap[orig] = nv;
                                nV.Add(verts[orig] - pivotLocal);
                                if (hasN) nN.Add(norms[orig]);
                                if (hasUv) nUv.Add(uvs[orig]);
                            }
                            remapped[k] = nv;
                        }
                        subs.Add(remapped);
                        mList.Add(s < mats.Length ? mats[s] : null);
                    }
                    outMats = mList.ToArray();
                    if (nV.Count == 0) return null;
                    var m = new Mesh { name = meshName };
                    m.SetVertices(nV);
                    if (hasN) m.SetNormals(nN);
                    if (hasUv) m.SetUVs(0, nUv);
                    m.subMeshCount = subs.Count;
                    for (int s = 0; s < subs.Count; s++) m.SetTriangles(subs[s], s);
                    m.RecalculateBounds();
                    string ap = $"{genDir}/{meshName}.asset";
                    if (File.Exists(ap)) AssetDatabase.DeleteAsset(ap);
                    AssetDatabase.CreateAsset(m, ap);
                    return m;
                }

                Mesh bodyMesh = BuildMeshFromTriLists(bodySubTris, Vector3.zero, $"CloudBody_{cn}", out Material[] bodyMats);
                if (bodyMesh != null)
                {
                    mf.sharedMesh = bodyMesh;
                    mr.sharedMaterials = bodyMats;
                }

                int dropIdx = 0;
                for (int d = 0; d < dropCount; d++)
                {
                    Bounds db = compactBounds[d];
                    Vector3 topStagePivot = new Vector3(db.center.x, db.max.y, db.center.z);
                    Vector3 topLocalPivot = fromStage.MultiplyPoint3x4(topStagePivot);
                    Mesh dm = BuildMeshFromTriLists(dropSubTris[d], topLocalPivot, $"Drop_{cn}_{dropIdx:D2}", out Material[] dMats);
                    if (dm == null) continue;

                    var dGo = new GameObject($"HangingRaindrop_{dropIdx:D2}");
                    dGo.transform.SetParent(cloudTf, false);
                    dGo.transform.localPosition = topLocalPivot;
                    dGo.transform.localRotation = Quaternion.identity;
                    dGo.transform.localScale = Vector3.one;
                    dGo.AddComponent<MeshFilter>().sharedMesh = dm;
                    var dMr = dGo.AddComponent<MeshRenderer>();
                    dMr.sharedMaterials = dMats;
                    dMr.shadowCastingMode = mr.shadowCastingMode;
                    dMr.receiveShadows = mr.receiveShadows;
                    var phys = dGo.AddComponent<HangingRaindropPhysics>();
                    phys.naturalFreqHz = 1.65f + ((dropIdx * 0.37f) % 1.05f);
                    phys.phaseOffset = dropIdx * 1.43f;
                    phys.dampingRatio = 0.22f + ((dropIdx * 0.05f) % 0.12f);
                    dropIdx++;
                    totalDrops++;
                }
                Debug.Log($"[V42VrUrpMigrator] SplitCloudHangingRaindrops({cn}): hasCrystal={hasCrystalSub} paperMinY={cloudPaperMinY:F2} extracted={dropIdx} independent pendulum raindrops.");
            }
            Debug.Log($"[V42VrUrpMigrator] Total independent hanging raindrops created: {totalDrops}");
        }

        private static void FixIntersectingBenchPots(Transform stageRoot)
        {
            // Item 7 (User Image 1): Material-separated cross-mesh detection of ANY potted plant island
            // across ALL active town meshes (RevealProps_*, RevealBld_*, 06a/b/c, standalone props)
            // whose AABB overlaps ANY wooden bench/crate/stall island!
            const string genDir = "Assets/WeatherTown/VR_URP/GeneratedMeshes";
            EnsureFolder(genDir);

            bool IsPotMat(string mn) =>
                mn.Contains("vermilion") || mn.Contains("terracotta") || mn.Contains("cucumber") ||
                mn.Contains("foliage") || mn.Contains("mint") || mn.Contains("sage") || mn.Contains("spruce") ||
                mn.Contains("amber") || mn.Contains("plant") || mn.Contains("green") || mn.Contains("moss") ||
                mn.Contains("pot") || mn.Contains("red_tone");
            bool IsWoodMat(string mn) =>
                mn.Contains("timber") || mn.Contains("wood") || mn.Contains("walnut") || mn.Contains("honey") ||
                mn.Contains("oak") || mn.Contains("crate") || mn.Contains("bench") || mn.Contains("slat") ||
                mn.Contains("cedar") || mn.Contains("pine") || mn.Contains("plank") || mn.Contains("stool") ||
                mn.Contains("counter");

            bool ShouldScanTransform(Transform tf)
            {
                if (tf == null || !tf.gameObject.activeInHierarchy) return false;
                string n = tf.name;
                if (n.IndexOf("CutEdge", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("RevealEdge", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("RevealTerrace", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("RevealRoute", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("RevealScenery", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Curtain", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Sky", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Ground", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Stage_Deck", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("RoofDeck", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Xiaoman", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Xiaoxia", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Observer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Tripo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("LivingTown", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("MiniGame", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Lantern", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Umbrella", StringComparison.OrdinalIgnoreCase) >= 0)
                    return false;
                return n.StartsWith("RevealProps_", StringComparison.OrdinalIgnoreCase) ||
                       n.StartsWith("RevealBld_", StringComparison.OrdinalIgnoreCase) ||
                       n.StartsWith("06a_", StringComparison.OrdinalIgnoreCase) ||
                       n.StartsWith("06b_", StringComparison.OrdinalIgnoreCase) ||
                       n.StartsWith("06c_", StringComparison.OrdinalIgnoreCase) ||
                       n.StartsWith("09_", StringComparison.OrdinalIgnoreCase) ||
                       n.IndexOf("Prop", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       n.IndexOf("Bench", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       n.IndexOf("Crate", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       n.IndexOf("Pot", StringComparison.OrdinalIgnoreCase) >= 0;
            }

            // Collect all candidate active town meshes under stageRoot
            var candidateTransforms = new List<Transform>();
            foreach (var mf in stageRoot.GetComponentsInChildren<MeshFilter>(false))
            {
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled) continue;
                if (ShouldScanTransform(mf.transform)) candidateTransforms.Add(mf.transform);
            }

            // Material-class-isolated connected island extractor (Wood never merges with plaster wall or terracotta pot!)
            void ExtractClassIslands(Transform tf, Func<string, bool> matPred,
                out Mesh src, out Vector3[] verts, out Matrix4x4 fromStage,
                out Dictionary<int, Bounds> rBounds, out Dictionary<int, List<int>> rVerts,
                out HashSet<int> nonClassVerts)
            {
                src = null; verts = null; fromStage = Matrix4x4.identity;
                rBounds = new Dictionary<int, Bounds>(); rVerts = new Dictionary<int, List<int>>();
                nonClassVerts = new HashSet<int>();
                var mf = tf.GetComponent<MeshFilter>();
                var mr = tf.GetComponent<MeshRenderer>();
                if (mf == null || mf.sharedMesh == null || mr == null || !mf.sharedMesh.isReadable) return;
                src = mf.sharedMesh;
                verts = src.vertices;
                int vCount = verts.Length;
                if (vCount < 12) { src = null; return; }
                Matrix4x4 toStage = stageRoot.worldToLocalMatrix * tf.localToWorldMatrix;
                fromStage = tf.worldToLocalMatrix * stageRoot.localToWorldMatrix;
                Vector3[] sVerts = new Vector3[vCount];
                for (int i = 0; i < vCount; i++) sVerts[i] = toStage.MultiplyPoint3x4(verts[i]);

                Material[] mats = mr.sharedMaterials;
                int subCount = src.subMeshCount;
                bool[] inClass = new bool[vCount];
                var classTris = new List<int>(vCount);

                for (int s = 0; s < subCount; s++)
                {
                    int[] tris = src.GetTriangles(s);
                    string mn = (s < mats.Length && mats[s] != null) ? mats[s].name.ToLowerInvariant() : "";
                    bool match = matPred(mn);
                    if (match)
                    {
                        for (int t = 0; t + 2 < tris.Length; t += 3)
                        {
                            int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                            inClass[a] = inClass[b] = inClass[c] = true;
                            classTris.Add(a); classTris.Add(b); classTris.Add(c);
                        }
                    }
                    else
                    {
                        for (int t = 0; t < tris.Length; t++) nonClassVerts.Add(tris[t]);
                    }
                }
                if (classTris.Count == 0) return;

                int[] parent = new int[vCount];
                for (int i = 0; i < vCount; i++) parent[i] = i;
                int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
                void Union(int a, int b) { int ra = Find(a), rb = Find(b); if (ra != rb) parent[ra] = rb; }

                // Spatial weld strictly within matching-class vertices
                var posKey = new Dictionary<long, int>(classTris.Count / 2);
                for (int i = 0; i < vCount; i++)
                {
                    if (!inClass[i]) continue;
                    long kx = Mathf.RoundToInt(verts[i].x * 200f);
                    long ky = Mathf.RoundToInt(verts[i].y * 200f);
                    long kz = Mathf.RoundToInt(verts[i].z * 200f);
                    long key = (kx * 73856093L) ^ (ky * 19349663L) ^ (kz * 83492791L);
                    if (posKey.TryGetValue(key, out int prev)) Union(i, prev);
                    else posKey[key] = i;
                }
                for (int t = 0; t + 2 < classTris.Count; t += 3)
                {
                    Union(classTris[t], classTris[t + 1]);
                    Union(classTris[t + 1], classTris[t + 2]);
                }

                for (int i = 0; i < vCount; i++)
                {
                    if (!inClass[i]) continue;
                    int r = Find(i);
                    if (!rBounds.TryGetValue(r, out Bounds b)) b = new Bounds(sVerts[i], Vector3.zero);
                    else b.Encapsulate(sVerts[i]);
                    rBounds[r] = b;
                    if (!rVerts.TryGetValue(r, out var vl)) { vl = new List<int>(); rVerts[r] = vl; }
                    vl.Add(i);
                }
            }

            // Pass 1: Collect ALL wooden bench/crate/counter AABBs across ALL active town meshes
            var allBenches = new List<(string meshName, Bounds bounds)>();
            foreach (Transform tf in candidateTransforms)
            {
                ExtractClassIslands(tf, IsWoodMat, out Mesh src, out _, out _, out var rb, out _, out _);
                if (src == null) continue;
                foreach (var kv in rb)
                {
                    Bounds b = kv.Value;
                    float maxSpan = Mathf.Max(b.size.x, b.size.z);
                    float minSpan = Mathf.Min(b.size.x, b.size.z);
                    if (b.min.y < 0.45f && b.max.y > 0.22f && b.max.y < 1.38f && b.size.y >= 0.20f &&
                        maxSpan >= 0.45f && maxSpan <= 3.60f && minSpan >= 0.18f)
                    {
                        allBenches.Add((tf.name, b));
                    }
                }
            }
            Debug.Log($"[V42VrUrpMigrator] FixIntersectingBenchPots: indexed {allBenches.Count} town wooden benches/crates across {candidateTransforms.Count} active meshes.");

            // Pass 2: Check EVERY small low potted-plant island across ALL active town meshes against ALL benches
            int totalFixed = 0;
            foreach (Transform tf in candidateTransforms)
            {
                ExtractClassIslands(tf, IsPotMat, out Mesh src, out Vector3[] verts, out Matrix4x4 fromStage,
                    out var rootBounds, out var rootVerts, out var nonPotVerts);
                if (src == null || rootBounds.Count == 0) continue;

                var potGroups = new List<int>();
                foreach (var kv in rootBounds)
                {
                    Bounds b = kv.Value;
                    if (b.min.y < 0.65f && b.max.y < 1.15f && b.size.x < 0.85f && b.size.z < 0.85f)
                        potGroups.Add(kv.Key);
                }
                if (potGroups.Count == 0) continue;

                bool modified = false;
                Vector3[] newVerts = (Vector3[])verts.Clone();
                var shifted = new HashSet<int>();

                foreach (int pr in potGroups)
                {
                    if (shifted.Contains(pr)) continue;
                    Bounds pb = rootBounds[pr];
                    foreach (var benchEntry in allBenches)
                    {
                        Bounds bb = benchEntry.bounds;
                        bool overlapX = pb.max.x > bb.min.x - 0.01f && pb.min.x < bb.max.x + 0.01f;
                        bool overlapY = pb.max.y > bb.min.y - 0.01f && pb.min.y < bb.max.y + 0.01f;
                        bool overlapZ = pb.max.z > bb.min.z - 0.01f && pb.min.z < bb.max.z + 0.01f;
                        if (!(overlapX && overlapY && overlapZ)) continue;

                        // Push outward perpendicular to bench's long face, biased toward open plaza (0, 0, -7.2)
                        Vector2 plazaDir = new Vector2(-bb.center.x, -7.2f - bb.center.z);
                        Vector2 away;
                        float clearance;
                        if (bb.size.z >= bb.size.x)
                        {
                            float sx = (plazaDir.x >= 0f) ? 1f : -1f;
                            away = new Vector2(sx, 0f);
                            float targetEdgeX = sx > 0f ? (bb.max.x + pb.extents.x + 0.24f) : (bb.min.x - pb.extents.x - 0.24f);
                            clearance = Mathf.Abs(targetEdgeX - pb.center.x);
                        }
                        else
                        {
                            float sz = (plazaDir.y >= 0f) ? 1f : -1f;
                            away = new Vector2(0f, sz);
                            float targetEdgeZ = sz > 0f ? (bb.max.z + pb.extents.z + 0.24f) : (bb.min.z - pb.extents.z - 0.24f);
                            clearance = Mathf.Abs(targetEdgeZ - pb.center.z);
                        }
                        float pushDist = Mathf.Max(0.55f, clearance);
                        Vector3 pushStage = new Vector3(away.x * pushDist, 0f, away.y * pushDist);
                        Vector3 pushLocal = fromStage.MultiplyVector(pushStage);

                        foreach (int sib in potGroups)
                        {
                            if (shifted.Contains(sib)) continue;
                            Bounds sb = rootBounds[sib];
                            float dx = sb.center.x - pb.center.x;
                            float dz = sb.center.z - pb.center.z;
                            if (dx * dx + dz * dz <= 0.48f * 0.48f)
                            {
                                shifted.Add(sib);
                                foreach (int vi in rootVerts[sib])
                                {
                                    if (!nonPotVerts.Contains(vi)) newVerts[vi] += pushLocal;
                                }
                            }
                        }
                        modified = true;
                        totalFixed++;
                        Debug.Log($"[V42VrUrpMigrator] FixIntersectingBenchPots({tf.name}): nudged bench-clipping pot at {pb.center} away from bench({benchEntry.meshName}) {bb.center} size={bb.size} by {pushStage}.");
                        break;
                    }
                }

                if (modified)
                {
                    Mesh cleanMesh = UnityEngine.Object.Instantiate(src);
                    cleanMesh.name = $"CleanProps_{tf.name}";
                    cleanMesh.vertices = newVerts;
                    cleanMesh.RecalculateBounds();
                    string ap = $"{genDir}/{cleanMesh.name}.asset";
                    if (File.Exists(ap)) AssetDatabase.DeleteAsset(ap);
                    AssetDatabase.CreateAsset(cleanMesh, ap);
                    var mf = tf.GetComponent<MeshFilter>();
                    mf.sharedMesh = cleanMesh;
                    var mc = tf.GetComponent<MeshCollider>();
                    if (mc != null) mc.sharedMesh = cleanMesh;
                    EditorUtility.SetDirty(mf);
                }
            }

            // Pass 3: Resolve standalone V41 micro-prop potted plants (HDRP_BlueHourMicroProps / Pot_*)
            // whose world/stage bounds overlap ANY wooden bench, crate, stall or low building plinth!
            var allStandalonePots = new List<Transform>();
            foreach (Transform tf in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (tf == null) continue;
                if (tf.name.StartsWith("Pot_", StringComparison.OrdinalIgnoreCase))
                    allStandalonePots.Add(tf);
            }
            int standaloneFixed = 0;
            Matrix4x4 worldToStage = stageRoot.worldToLocalMatrix;
            Matrix4x4 stageToWorld = stageRoot.localToWorldMatrix;

            foreach (Transform potTf in allStandalonePots)
            {
                var rends = potTf.GetComponentsInChildren<MeshRenderer>(true);
                if (rends == null || rends.Length == 0) continue;

                Bounds CalcPotStageBounds()
                {
                    bool init = false;
                    Bounds sb = default;
                    foreach (var r in rends)
                    {
                        if (r == null) continue;
                        Bounds wb = r.bounds;
                        Vector3 mn = wb.min, mx = wb.max;
                        for (int ix = 0; ix < 2; ix++)
                        for (int iy = 0; iy < 2; iy++)
                        for (int iz = 0; iz < 2; iz++)
                        {
                            Vector3 cornerW = new Vector3(ix == 0 ? mn.x : mx.x, iy == 0 ? mn.y : mx.y, iz == 0 ? mn.z : mx.z);
                            Vector3 cornerS = worldToStage.MultiplyPoint3x4(cornerW);
                            if (!init) { sb = new Bounds(cornerS, Vector3.zero); init = true; }
                            else sb.Encapsulate(cornerS);
                        }
                    }
                    return sb;
                }

                Bounds pb0 = CalcPotStageBounds();
                Debug.Log($"[V42VrUrpMigrator] StandalonePotCheck({potTf.name}): stageCenter={pb0.center} size={pb0.size}");

                for (int iter = 0; iter < 3; iter++)
                {
                    Bounds pb = CalcPotStageBounds();
                    bool hitAny = false;
                    foreach (var benchEntry in allBenches)
                    {
                        Bounds bb = benchEntry.bounds;
                        bool overlapX = pb.max.x > bb.min.x - 0.04f && pb.min.x < bb.max.x + 0.04f;
                        bool overlapY = pb.max.y > bb.min.y - 0.04f && pb.min.y < bb.max.y + 0.04f;
                        bool overlapZ = pb.max.z > bb.min.z - 0.04f && pb.min.z < bb.max.z + 0.04f;
                        if (!(overlapX && overlapY && overlapZ)) continue;

                        Vector2 plazaDir = new Vector2(-bb.center.x, -6.8f - bb.center.z);
                        Vector2 away;
                        float clearance;
                        if (bb.size.z >= bb.size.x)
                        {
                            float sx = (plazaDir.x >= 0f) ? 1f : -1f;
                            away = new Vector2(sx, 0f);
                            float targetEdgeX = sx > 0f ? (bb.max.x + pb.extents.x + 0.28f) : (bb.min.x - pb.extents.x - 0.28f);
                            clearance = Mathf.Abs(targetEdgeX - pb.center.x);
                        }
                        else
                        {
                            float sz = (plazaDir.y >= 0f) ? 1f : -1f;
                            away = new Vector2(0f, sz);
                            float targetEdgeZ = sz > 0f ? (bb.max.z + pb.extents.z + 0.28f) : (bb.min.z - pb.extents.z - 0.28f);
                            clearance = Mathf.Abs(targetEdgeZ - pb.center.z);
                        }
                        float pushDist = Mathf.Max(0.45f, clearance);
                        Vector3 pushStage = new Vector3(away.x * pushDist, 0f, away.y * pushDist);
                        Vector3 pushWorld = stageToWorld.MultiplyVector(pushStage);
                        potTf.position += pushWorld;
                        EditorUtility.SetDirty(potTf);
                        hitAny = true;
                        standaloneFixed++;
                        Debug.Log($"[V42VrUrpMigrator] FixIntersectingBenchPots(Standalone {potTf.name}): moved from {pb.center} away from bench({benchEntry.meshName}) {bb.center} size={bb.size} by stage={pushStage}.");
                        break;
                    }
                    if (!hitAny) break;
                }
            }

            // Pairwise pot-vs-pot separation so relocated Pot_* neighbors never overlap each other
            for (int pass = 0; pass < 3; pass++)
            {
                for (int i = 0; i < allStandalonePots.Count; i++)
                {
                    for (int j = i + 1; j < allStandalonePots.Count; j++)
                    {
                        Transform a = allStandalonePots[i], b = allStandalonePots[j];
                        Vector3 sa = worldToStage.MultiplyPoint3x4(a.position);
                        Vector3 sb = worldToStage.MultiplyPoint3x4(b.position);
                        if (Mathf.Abs(sa.y - sb.y) > 0.45f) continue;
                        Vector2 d = new Vector2(sb.x - sa.x, sb.z - sa.z);
                        float dist = d.magnitude;
                        const float minSep = 0.52f;
                        if (dist < minSep)
                        {
                            Vector2 dir = dist > 0.001f ? (d / dist) : new Vector2(0f, 1f);
                            float halfPush = (minSep - dist) * 0.52f;
                            Vector3 deltaW = stageToWorld.MultiplyVector(new Vector3(dir.x * halfPush, 0f, dir.y * halfPush));
                            a.position -= deltaW;
                            b.position += deltaW;
                            EditorUtility.SetDirty(a);
                            EditorUtility.SetDirty(b);
                        }
                    }
                }
            }
            Debug.Log($"[V42VrUrpMigrator] FixIntersectingBenchPots: total mesh pot clusters resolved = {totalFixed}, standalone Pot_* resolved = {standaloneFixed} (checked {allStandalonePots.Count} Pot_* objects).");
        }

        /// <summary>
        /// Non-destructively removes ONLY the 6 protruding rectangular front staircase islands (4 treads + 2 side stringers,
        /// stage-local X in [-5.5, 5.5], minZ < -15.10, maxY < -0.18) from 01_Stage_Deck_And_Portal, leaving the smooth
        /// semicircular dark-walnut front stage apron & brass lip 100% intact! Saves to a new asset so v40 baseline stays untouched.
        /// </summary>
        private static void RemoveProtrudingFrontSteps(Transform stageRoot)
        {
            if (stageRoot == null) return;
            Transform deckTf = FindDescendantByName(stageRoot, "01_Stage_Deck_And_Portal");
            if (deckTf == null) return;
            var mf = deckTf.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return;

            // Always read from the clean v40 source mesh if present so reruns are 100% idempotent (NEVER modify v40 source!)
            const string v40SourcePath = "Assets/WeatherTown/Meshes/V40_Theatre/V40_Cleaned_StageDeckAndPortal.asset";
            const string outDir = "Assets/WeatherTown/VR_URP/GeneratedMeshes";
            EnsureFolder(outDir);
            string tmpReadablePath = null;
            Mesh src = AssetDatabase.LoadAssetAtPath<Mesh>(v40SourcePath);
            if (src == null) src = mf.sharedMesh;
            if (src == null) return;

            if (!src.isReadable && File.Exists(v40SourcePath))
            {
                tmpReadablePath = outDir + "/_tmp_readable_v40_stage.asset";
                if (File.Exists(tmpReadablePath)) AssetDatabase.DeleteAsset(tmpReadablePath);
                if (AssetDatabase.CopyAsset(v40SourcePath, tmpReadablePath))
                {
                    Mesh tmpM = AssetDatabase.LoadAssetAtPath<Mesh>(tmpReadablePath);
                    if (tmpM != null)
                    {
                        var so = new SerializedObject(tmpM);
                        var pRead = so.FindProperty("m_IsReadable");
                        if (pRead != null) { pRead.boolValue = true; so.ApplyModifiedPropertiesWithoutUndo(); }
                        EditorUtility.SetDirty(tmpM);
                        AssetDatabase.SaveAssets();
                        AssetDatabase.ImportAsset(tmpReadablePath, ImportAssetOptions.ForceUpdate);
                        src = AssetDatabase.LoadAssetAtPath<Mesh>(tmpReadablePath);
                    }
                }
            }
            if (src == null || !src.isReadable)
            {
                Debug.LogWarning("[V42VrUrpMigrator] RemoveProtrudingFrontSteps: source stage mesh is still not readable!");
                if (!string.IsNullOrEmpty(tmpReadablePath)) AssetDatabase.DeleteAsset(tmpReadablePath);
                return;
            }

            Vector3[] verts = src.vertices;
            int vCount = verts.Length;
            Matrix4x4 toStage = stageRoot.worldToLocalMatrix * deckTf.localToWorldMatrix;
            Vector3[] stageVerts = new Vector3[vCount];
            for (int i = 0; i < vCount; i++) stageVerts[i] = toStage.MultiplyPoint3x4(verts[i]);

            // Union-Find connected components welded by quantized position (1mm) so UV/normal splits stay in one island
            int[] parent = new int[vCount];
            for (int i = 0; i < vCount; i++) parent[i] = i;
            int Find(int a) { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
            void Union(int a, int b) { int ra = Find(a), rb = Find(b); if (ra != rb) parent[ra] = rb; }

            var posHash = new Dictionary<(int, int, int), int>(vCount);
            for (int i = 0; i < vCount; i++)
            {
                Vector3 sv = stageVerts[i];
                var key = (Mathf.RoundToInt(sv.x * 100f), Mathf.RoundToInt(sv.y * 100f), Mathf.RoundToInt(sv.z * 100f));
                if (posHash.TryGetValue(key, out int prev)) Union(i, prev);
                else posHash[key] = i;
            }

            int subCount = src.subMeshCount;
            var subTris = new int[subCount][];
            for (int s = 0; s < subCount; s++)
            {
                int[] t = src.GetTriangles(s);
                subTris[s] = t;
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    Union(t[i], t[i + 1]);
                    Union(t[i + 1], t[i + 2]);
                }
            }

            // Compute stage-space bounds per island
            var islBounds = new Dictionary<int, Bounds>(256);
            for (int i = 0; i < vCount; i++)
            {
                int root = Find(i);
                if (!islBounds.TryGetValue(root, out Bounds b)) islBounds[root] = new Bounds(stageVerts[i], Vector3.zero);
                else { b.Encapsulate(stageVerts[i]); islBounds[root] = b; }
            }

            // Identify protruding front steps islands strictly outside the curved semicircular apron (minZ < -15.10, X in [-5.5, 5.5], maxY < -0.18)
            var removeIslands = new HashSet<int>();
            foreach (var kv in islBounds)
            {
                Bounds b = kv.Value;
                if (b.min.z < -15.10f && b.min.x > -5.6f && b.max.x < 5.6f && b.max.y < -0.18f)
                {
                    removeIslands.Add(kv.Key);
                }
            }

            if (removeIslands.Count == 0)
            {
                Debug.Log("[V42VrUrpMigrator] RemoveProtrudingFrontSteps: no protruding front step islands matched.");
                return;
            }

            Mesh cleaned = UnityEngine.Object.Instantiate(src);
            cleaned.name = "V42_StageDeck_NoFrontSteps";
            int removedTris = 0;
            for (int s = 0; s < subCount; s++)
            {
                int[] origT = subTris[s];
                var kept = new List<int>(origT.Length);
                for (int i = 0; i + 2 < origT.Length; i += 3)
                {
                    int root = Find(origT[i]);
                    if (removeIslands.Contains(root))
                    {
                        removedTris++;
                        continue;
                    }
                    kept.Add(origT[i]); kept.Add(origT[i + 1]); kept.Add(origT[i + 2]);
                }
                cleaned.SetTriangles(kept, s);
            }
            cleaned.RecalculateBounds();

            string outAssetPath = outDir + "/V42_StageDeck_NoFrontSteps.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(outAssetPath);
            if (existing != null) AssetDatabase.DeleteAsset(outAssetPath);
            AssetDatabase.CreateAsset(cleaned, outAssetPath);
            mf.sharedMesh = cleaned;
            EditorUtility.SetDirty(mf);
            if (!string.IsNullOrEmpty(tmpReadablePath)) AssetDatabase.DeleteAsset(tmpReadablePath);
            Debug.Log($"[V42VrUrpMigrator] RemoveProtrudingFrontSteps: cleanly removed {removeIslands.Count} protruding front step islands ({removedTris} triangles) -> saved {outAssetPath}");
        }

        private static void ConfigureVrHandFbxImports()
        {
            string[] handFbxPaths =
            {
                "Assets/WeatherTown/Resources/VRHands/LeftHandAndroidXR.fbx",
                "Assets/WeatherTown/Resources/VRHands/RightHandAndroidXR.fbx"
            };
            foreach (string path in handFbxPaths)
            {
                if (!File.Exists(path)) continue;
                var imp = AssetImporter.GetAtPath(path) as ModelImporter;
                if (imp == null) continue;
                bool dirty = false;
                // CRITICAL: Must be Generic (NEVER None!) so Unity keeps SkinnedMeshRenderer + all 34 finger bones intact!
                if (imp.animationType != ModelImporterAnimationType.Generic) { imp.animationType = ModelImporterAnimationType.Generic; dirty = true; }
                if (imp.optimizeGameObjects) { imp.optimizeGameObjects = false; dirty = true; }
                if (imp.importAnimation) { imp.importAnimation = false; dirty = true; }
                if (!imp.isReadable) { imp.isReadable = true; dirty = true; }
                if (imp.meshCompression != ModelImporterMeshCompression.Off) { imp.meshCompression = ModelImporterMeshCompression.Off; dirty = true; }
                if (dirty) imp.SaveAndReimport();
            }
        }

        private static void DisableAirwallColliders(Transform stageRoot)
        {
            string[] airwallNames = { "02_Stage_Curtains_And_Cyc", "01_Stage_Deck_And_Portal", "01b_Stage_RoofDeck_NoShadow" };
            foreach (string nm in airwallNames)
            {
                Transform tf = FindDescendantByName(stageRoot, nm);
                if (tf == null) continue;
                var col = tf.GetComponent<Collider>();
                if (col != null) col.enabled = false;
            }
        }

        private static void ConfigureAndWireTripoAnimations(Transform stageRoot)
        {
            var heroSpecs = new[]
            {
                new { key = "Xiaoman", heroFbx = "Assets/WeatherTown/HDRP/Characters/XiaomanTripo/Xiaoman_Tripo.fbx", animDir = "Assets/WeatherTown/VR_URP/TripoAnimations/Xiaoman" },
                new { key = "Xiaoxia", heroFbx = "Assets/WeatherTown/HDRP/Characters/XiaoxiaTripo/Xiaoxia_Tripo.fbx", animDir = "Assets/WeatherTown/VR_URP/TripoAnimations/Xiaoxia" }
            };

            var actors = stageRoot.GetComponentsInChildren<PaperPuppetActor>(true);
            foreach (var spec in heroSpecs)
            {
                string batchA = $"{spec.animDir}/{spec.key}_Tripo_BatchA.fbx";
                string batchB = $"{spec.animDir}/{spec.key}_Tripo_BatchB.fbx";
                if (!File.Exists(batchA) && !File.Exists(batchB))
                {
                    Debug.Log($"[V42VrUrpMigrator] TripoAnimations not found for {spec.key} under {spec.animDir}, skipping.");
                    continue;
                }

                // 1. Ensure hero FBX has a valid Avatar (prefer Humanoid for clean bind-pose-agnostic retargeting; fallback Generic)
                var heroImp = AssetImporter.GetAtPath(spec.heroFbx) as ModelImporter;
                if (heroImp == null) continue;
                bool useHumanoid = false;
                Avatar heroAvatar = null;

                heroImp.importAnimation = false;
                heroImp.animationType = ModelImporterAnimationType.Human;
                heroImp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                heroImp.SaveAndReimport();
                heroAvatar = AssetDatabase.LoadAllAssetsAtPath(spec.heroFbx).OfType<Avatar>().FirstOrDefault();
                if (heroAvatar != null && heroAvatar.isValid && heroAvatar.isHuman)
                {
                    useHumanoid = true;
                }
                else
                {
                    heroImp.animationType = ModelImporterAnimationType.Generic;
                    heroImp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    heroImp.SaveAndReimport();
                    heroAvatar = AssetDatabase.LoadAllAssetsAtPath(spec.heroFbx).OfType<Avatar>().FirstOrDefault();
                    useHumanoid = false;
                }
                Debug.Log($"[V42VrUrpMigrator] TripoHero({spec.key}): avatar={(heroAvatar != null ? heroAvatar.name : "NULL")} isValid={(heroAvatar != null && heroAvatar.isValid)} isHuman={useHumanoid}");

                // 2. Import BatchA & BatchB clips with loopTime=true and matching Avatar mode
                var allClips = new List<AnimationClip>();
                foreach (string fbxPath in new[] { batchA, batchB })
                {
                    if (!File.Exists(fbxPath)) continue;
                    var imp = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
                    if (imp == null) continue;

                    imp.importAnimation = true;
                    imp.animationType = useHumanoid ? ModelImporterAnimationType.Human : ModelImporterAnimationType.Generic;
                    if (useHumanoid)
                    {
                        imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    }
                    else
                    {
                        imp.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                        imp.sourceAvatar = heroAvatar;
                    }
                    imp.SaveAndReimport();

                    var clipDefs = imp.defaultClipAnimations;
                    if (clipDefs != null && clipDefs.Length > 0)
                    {
                        for (int ci = 0; ci < clipDefs.Length; ci++)
                        {
                            clipDefs[ci].loopTime = true;
                            if (useHumanoid)
                            {
                                clipDefs[ci].lockRootRotation = true;
                                clipDefs[ci].lockRootHeightY = true;
                                clipDefs[ci].lockRootPositionXZ = true;
                                clipDefs[ci].keepOriginalOrientation = true;
                                clipDefs[ci].keepOriginalPositionY = true;
                                clipDefs[ci].keepOriginalPositionXZ = true;
                            }
                        }
                        imp.clipAnimations = clipDefs;
                        imp.SaveAndReimport();
                    }

                    foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
                    {
                        if (obj is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.OrdinalIgnoreCase))
                        {
                            allClips.Add(clip);
                            Debug.Log($"[V42VrUrpMigrator] TripoClip({spec.key}): '{clip.name}' len={clip.length:F2}s isHuman={clip.humanMotion}");
                        }
                    }
                }

                if (allClips.Count == 0)
                {
                    Debug.LogWarning($"[V42VrUrpMigrator] No AnimationClips found in Tripo FBXs for {spec.key}!");
                    continue;
                }

                // 3. Build AnimatorController mapping Tripo takes -> PuppetMotionState names
                string ctrlPath = $"{spec.animDir}/{spec.key}_TripoAnim.controller";
                if (File.Exists(ctrlPath)) AssetDatabase.DeleteAsset(ctrlPath);
                var controller = AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);
                var sm = controller.layers[0].stateMachine;

                string MapStateName(string clipName)
                {
                    string n = clipName.ToLowerInvariant();
                    if (n.Contains("upstairs") || n.Contains("climb")) return nameof(PuppetMotionState.WalkStair);
                    if (n.Contains("walk")) return nameof(PuppetMotionState.WalkFlat);
                    if (n.Contains("standing_relax") || n.Contains("relax") || n.Contains("idle")) return nameof(PuppetMotionState.StandWatch);
                    if (n.Contains("look_around") || n.Contains("look")) return nameof(PuppetMotionState.LookUp);
                    if (n.Contains("wait")) return nameof(PuppetMotionState.ShyFidget);
                    if (n.Contains("greet") || n.Contains("wave")) return nameof(PuppetMotionState.WaveGreet);
                    if (n.Contains("cheer")) return nameof(PuppetMotionState.CheerJump);
                    if (n.Contains("bow")) return nameof(PuppetMotionState.BowThanks);
                    if (n.Contains("clap")) return nameof(PuppetMotionState.ClapHappy);
                    if (n.Contains("depressed") || n.Contains("sad") || n.Contains("cry")) return nameof(PuppetMotionState.SadHuddle);
                    return null;
                }

                var addedStates = new HashSet<string>();
                AnimatorState defaultSt = null;
                foreach (var clip in allClips)
                {
                    string stName = MapStateName(clip.name);
                    if (string.IsNullOrEmpty(stName) || addedStates.Contains(stName)) continue;
                    var st = sm.AddState(stName);
                    st.motion = clip;
                    addedStates.Add(stName);
                    if (stName == nameof(PuppetMotionState.StandWatch)) defaultSt = st;
                }
                if (defaultSt != null) sm.defaultState = defaultSt;
                EditorUtility.SetDirty(controller);
                AssetDatabase.SaveAssets();
                Debug.Log($"[V42VrUrpMigrator] Built {ctrlPath} with {addedStates.Count} mapped states: {string.Join(", ", addedStates)}");

                // 4. Wire Animator onto hero's tripoModelRoot
                foreach (var actor in actors)
                {
                    if (actor == null || actor.tripoModelRoot == null) continue;
                    if (actor.name.IndexOf(spec.key, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var anim = actor.tripoModelRoot.GetComponent<Animator>();
                    if (anim == null) anim = actor.tripoModelRoot.gameObject.AddComponent<Animator>();
                    anim.avatar = heroAvatar;
                    anim.runtimeAnimatorController = controller;
                    anim.applyRootMotion = false;
                    anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    anim.enabled = true;
                    actor.tripoAnimator = anim;
                    EditorUtility.SetDirty(anim);
                    EditorUtility.SetDirty(actor);
                    Debug.Log($"[V42VrUrpMigrator] Wired Tripo Animator onto {actor.name}/{actor.tripoModelRoot.name} ({addedStates.Count} states).");
                }
            }
        }

        private static void FixPhantomWallLights(Transform stageRoot, WeatherTownVRStageController stageCtrl)
        {
            // Item 13: Audit and fix phantom lights shining cones/hotspots onto unlit blank walls with no fixture!
            // Specifically Spot_Lamp_MarketSq was at (-0.20, 3.20, -3.50) — 5cm inside B04's blank green wall (User Image 7)!
            var adjustedPos = new Dictionary<string, Vector3>
            {
                { "Spot_Lamp_MarketSq",    new Vector3(-1.18f, 3.30f, -3.85f) }, // Centered under real alley lamppost, 0.95m clear of B04 green wall
                { "Spot_Lamp_HeroAlley",   new Vector3(-2.35f, 3.35f, -5.95f) }, // Centered in open alley well clear of walls
                { "Spot_Lamp_PlazaEast",   new Vector3( 1.95f, 5.45f,  5.65f) }, // Clear of D02 wall
                { "Spot_Lamp_PlazaWest",   new Vector3(-1.95f, 5.45f,  5.65f) }, // Clear of D01 wall
                { "Point_MarketB04_Spill", new Vector3( 0.85f, 1.85f, -5.15f) }, // Centered outside B04 lit stall awning instead of buried in wall
                { "Point_C01_WarmSpill",   new Vector3( 4.65f, 2.25f, -7.55f) }, // Centered outside C01 lit lower window
                { "Point_C02_EastLaneWarm",new Vector3( 6.85f, 2.75f, -1.25f) }, // Centered in open east alley well clear of C02 plaster
                { "Point_ClockPlazaWarm",  new Vector3( 0.55f, 3.95f,  7.05f) }, // Centered in front of D01 clock plaza clear of masonry
                { "Point_A01_WarmSpill",   new Vector3(-5.10f, 1.75f, -7.85f) }, // Centered outside A01 open porch
                { "Point_B01_GalleryWarm", new Vector3(-4.60f, 3.45f,  1.55f) }  // Centered in front of B01 open balcony
            };

            int fixedCount = 0;
            foreach (var lt in stageRoot.GetComponentsInChildren<Light>(true))
            {
                if (lt == null) continue;
                string ln = lt.name;
                if (adjustedPos.TryGetValue(ln, out Vector3 cleanStagePos))
                {
                    lt.transform.localPosition = cleanStagePos;
                    if (lt.type == LightType.Spot)
                    {
                        // Soft wide downward wash so no artificial razor-edge cone grazes any wall
                        lt.spotAngle = Mathf.Max(lt.spotAngle, 96f);
                        lt.innerSpotAngle = Mathf.Min(lt.innerSpotAngle, 20f);
                        lt.intensity = Mathf.Min(lt.intensity, 0.048f);
                        lt.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    }
                    else if (lt.type == LightType.Point)
                    {
                        lt.range = Mathf.Max(lt.range, 0.72f);
                    }
                    EditorUtility.SetDirty(lt);
                    EditorUtility.SetDirty(lt.transform);
                    fixedCount++;
                }
            }

            if (stageCtrl != null && stageCtrl.scaledLights != null)
            {
                foreach (var entry in stageCtrl.scaledLights)
                {
                    if (entry != null && entry.light != null)
                    {
                        entry.intensityAtDiorama = entry.light.intensity;
                        entry.rangeAtDiorama = entry.light.range;
                    }
                }
                EditorUtility.SetDirty(stageCtrl);
            }
            Debug.Log($"[V42VrUrpMigrator] FixPhantomWallLights: realigned & softened {fixedCount} town lights clear of blank walls.");
        }

        private static void ConfigureVoiceOverAudioClips()
        {
            const string voDir = "Assets/WeatherTown/Resources/VoiceOver";
            if (!Directory.Exists(voDir))
            {
                Debug.Log("[V42VrUrpMigrator] Resources/VoiceOver archived/absent (silent-miming & tactile foley mode active; 0 legacy VO bundled).");
                return;
            }
            string[] files = Directory.GetFiles(voDir, "*.mp3");
            int configured = 0;
            for (int i = 0; i < files.Length; i++)
            {
                string assetPath = files[i].Replace('\\', '/');
                var imp = AssetImporter.GetAtPath(assetPath) as AudioImporter;
                if (imp == null) continue;
                imp.forceToMono = true;
                imp.loadInBackground = true;
                var settings = imp.defaultSampleSettings;
                settings.loadType = AudioClipLoadType.CompressedInMemory;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = 0.62f;
                settings.sampleRateSetting = AudioSampleRateSetting.OptimizeSampleRate;
                imp.defaultSampleSettings = settings;
                imp.SaveAndReimport();
                configured++;
            }
            Debug.Log($"[V42VrUrpMigrator] Configured {configured} Chinese neural VoiceOver clips (Mono Vorbis CompressedInMemory).");
        }

        private static void EnsureTripoPropsWiredInScene()
        {
            if (!File.Exists(TargetScenePath)) return;
            var activeScene = EditorSceneManager.GetActiveScene();
            bool needOpen = !activeScene.IsValid() || activeScene.path != TargetScenePath;
            var scene = needOpen ? EditorSceneManager.OpenScene(TargetScenePath, OpenSceneMode.Single) : activeScene;
            var eco = UnityEngine.Object.FindFirstObjectByType<LivingTownEcosystemController>();
            if (eco == null) return;
            bool missingPuppy = eco.tripoPuppyPrefab == null && File.Exists("Assets/WeatherTown/VR_URP/TripoProps/TripoPuppy/TripoPuppy.fbx");
            if (eco.tripoCatPrefab == null || eco.tripoBoatPrefab == null || eco.tripoBirdPrefab == null || missingPuppy)
            {
                ConfigureAndWireTripoProps(eco);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
        }

        private static void ConfigureAndWireTripoProps(LivingTownEcosystemController eco)
        {
            if (eco == null) return;
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            var propDefs = new[]
            {
                new { name = "TripoCat",   fbx = "Assets/WeatherTown/VR_URP/TripoProps/TripoCat/TripoCat.fbx" },
                new { name = "TripoBoat",  fbx = "Assets/WeatherTown/VR_URP/TripoProps/TripoBoat/TripoBoat.fbx" },
                new { name = "TripoBird",  fbx = "Assets/WeatherTown/VR_URP/TripoProps/TripoBird/TripoBird.fbx" },
                new { name = "TripoPuppy", fbx = "Assets/WeatherTown/VR_URP/TripoProps/TripoPuppy/TripoPuppy.fbx" }
            };

            GameObject catGo = null, boatGo = null, birdGo = null, puppyGo = null;
            foreach (var pd in propDefs)
            {
                if (!File.Exists(pd.fbx))
                {
                    Debug.LogWarning($"[V42VrUrpMigrator] TripoProp FBX missing: {pd.fbx}");
                    continue;
                }
                string dir = Path.GetDirectoryName(pd.fbx).Replace("\\", "/");
                string texDir = dir + "/Textures";
                string matDir = dir + "/Materials";
                EnsureFolder(texDir);
                EnsureFolder(matDir);

                var imp = AssetImporter.GetAtPath(pd.fbx) as ModelImporter;
                if (imp != null)
                {
                    imp.importAnimation = false;
                    imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                    imp.materialLocation = ModelImporterMaterialLocation.External;
                    imp.ExtractTextures(texDir);
                    imp.SaveAndReimport();
                }

                // Convert every extracted material on the FBX to matte hand-painted URP/Lit
                string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { dir });
                Texture2D mainTex = null;
                foreach (string tg in AssetDatabase.FindAssets("t:Texture2D", new[] { dir }))
                {
                    string tp = AssetDatabase.GUIDToAssetPath(tg);
                    string tl = Path.GetFileName(tp).ToLowerInvariant();
                    if (tl.Contains("albedo") || tl.Contains("base") || tl.Contains("diffuse") || tl.Contains("color") || mainTex == null)
                    {
                        var t = AssetDatabase.LoadAssetAtPath<Texture2D>(tp);
                        if (t != null && !tl.Contains("normal") && !tl.Contains("rough") && !tl.Contains("metal"))
                            mainTex = t;
                    }
                }

                var urpMatPath = $"{matDir}/URP_{pd.name}_Mat.mat";
                var urpMat = AssetDatabase.LoadAssetAtPath<Material>(urpMatPath);
                if (urpMat == null && urpLit != null)
                {
                    urpMat = new Material(urpLit) { name = $"URP_{pd.name}_Mat" };
                    AssetDatabase.CreateAsset(urpMat, urpMatPath);
                }
                if (urpMat != null && urpLit != null)
                {
                    urpMat.shader = urpLit;
                    urpMat.SetColor("_BaseColor", Color.white);
                    if (mainTex != null) urpMat.SetTexture("_BaseMap", mainTex);
                    urpMat.SetFloat("_Smoothness", 0.14f);
                    urpMat.SetFloat("_Metallic", 0.0f);
                    urpMat.SetFloat("_Cull", 0f);
                    EditorUtility.SetDirty(urpMat);

                    // Remap FBX external materials to our matte URP material
                    if (imp != null)
                    {
                        var extMap = imp.GetExternalObjectMap();
                        foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(pd.fbx))
                        {
                            if (obj is Material m)
                            {
                                imp.AddRemap(new AssetImporter.SourceAssetIdentifier(m), urpMat);
                            }
                        }
                        foreach (string mg in matGuids)
                        {
                            string mp = AssetDatabase.GUIDToAssetPath(mg);
                            if (mp == urpMatPath) continue;
                            var om = AssetDatabase.LoadAssetAtPath<Material>(mp);
                            if (om != null)
                            {
                                Texture prevBase = om.HasProperty("_BaseMap") ? om.GetTexture("_BaseMap") : (om.HasProperty("_MainTex") ? om.GetTexture("_MainTex") : null);
                                if (prevBase != null && mainTex == null) urpMat.SetTexture("_BaseMap", prevBase);
                                om.shader = urpLit;
                                if (mainTex != null && om.HasProperty("_BaseMap")) om.SetTexture("_BaseMap", mainTex);
                                om.SetFloat("_Smoothness", 0.14f);
                                om.SetFloat("_Metallic", 0.0f);
                                EditorUtility.SetDirty(om);
                            }
                        }
                        imp.SaveAndReimport();
                    }
                }

                var prefabGo = AssetDatabase.LoadAssetAtPath<GameObject>(pd.fbx);
                if (pd.name == "TripoCat") catGo = prefabGo;
                else if (pd.name == "TripoBoat") boatGo = prefabGo;
                else if (pd.name == "TripoBird") birdGo = prefabGo;
                else if (pd.name == "TripoPuppy") puppyGo = prefabGo;
                Debug.Log($"[V42VrUrpMigrator] Configured TripoProp {pd.name}: prefab={(prefabGo != null)} tex={(mainTex != null ? mainTex.name : "embedded")}");
            }

            eco.tripoCatPrefab = catGo;
            eco.tripoBoatPrefab = boatGo;
            eco.tripoBirdPrefab = birdGo;
            eco.tripoPuppyPrefab = puppyGo;
            EditorUtility.SetDirty(eco);
            AssetDatabase.SaveAssets();
        }
    }
}
