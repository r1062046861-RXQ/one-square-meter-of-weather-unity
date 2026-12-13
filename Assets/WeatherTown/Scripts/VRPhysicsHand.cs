using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

namespace WeatherTown
{
    /// <summary>
    /// High-Craft 1:1 Adult-Scale Articulated 3D VR Hand (SkinnedMeshRenderer):
    /// - Instantiates the official 4,310-quad / 34-bone anatomically sculpted Android XR hand FBX
    ///   (LeftHandAndroidXR / RightHandAndroidXR from Resources/VRHands) at genuine 1:1 adult human scale (~21cm).
    /// - Automatically calibrates canonical forward (+Z), dorsal-up (+Y), thumb-side (-X right / +X left) and exact
    ///   per-bone parent-space curl axes from the imported skeleton so every finger bends smoothly into the palm!
    /// - Styled natively to 《一平方米的天气》 with matte warm ivory gouache paper-craft material (sharing the scene's
    ///   paper grain normal map), slim brushed antique-brass puppeteer wrist bracelet, narrow slate-teal ribbon trim,
    ///   and inlaid 4-point gold-foil lantern-keeper star on the dorsal hand.
    /// - Retains full kinematic Rigidbody + Palm & Index-Tip physical colliders for real scene interaction & haptics.
    /// </summary>
    public class VRPhysicsHand : MonoBehaviour
    {
        public bool IsLeftHand { get; private set; }
        public Transform PalmTransform => _palmBone != null ? _palmBone : (_wristAnchor != null ? _wristAnchor : transform);
        public Transform IndexTipTransform => _indexTipBone != null ? _indexTipBone : transform;
        public Vector3 PalmWorldPos => PalmTransform.position;
        public Vector3 IndexTipWorldPos => IndexTipTransform.position;
        public Vector3 HandVelocityWorld { get; private set; }
        public Vector3 HandVelocityStage { get; private set; }

        private Transform _stageRoot;
        private VRHandGestureRig _handRig;
        private Rigidbody _rb;

        // Skinned hand hierarchy & bone rig
        private Transform _wristAnchor;
        private Transform _palmBone;
        private Transform _wristBone;
        private Transform _indexTipBone;
        private SkinnedMeshRenderer _skinnedRenderer;

        private struct FingerBoneSlot
        {
            public Transform bone;
            public Quaternion restLocalRot;
            public Vector3 curlAxisInParent;
            public Vector3 spreadAxisInParent;
        }

        // 0=Thumb, 1=Index, 2=Middle, 3=Ring, 4=Little
        private readonly FingerBoneSlot[] _meta = new FingerBoneSlot[5];
        private readonly FingerBoneSlot[] _prox = new FingerBoneSlot[5];
        private readonly FingerBoneSlot[] _inter = new FingerBoneSlot[5];
        private readonly FingerBoneSlot[] _dist = new FingerBoneSlot[5];

        private readonly float[] _curProx = new float[5];
        private readonly float[] _curMid = new float[5];
        private readonly float[] _curDist = new float[5];
        private float _curThumbOpp;

        private Vector3 _prevPalmPos;
        private bool _hasPrevPos;
        private float _hapticCooldown;
        private float _ecoTouchCooldown;
        private float _curtainTouchCooldown;

        private LivingTownEcosystemController _ecosystem;
        private StageUniversalTouchReactor _touchReactor;
        private OpeningRedCurtainController _curtain;
        private readonly Collider[] _overlapScratch = new Collider[16];
        private readonly Dictionary<int, float> _perColliderCooldown = new Dictionary<int, float>(24);

        // Shared hand-crafted storybook gouache materials & refined jewelry accents
        private static Material _sharedGouacheSkinMat;
        private static Texture2D _sharedCottonPaperTex;
        private static Material _sharedBrassBraceletMat;
        private static Material _sharedTealRibbonMat;
        private static Material _sharedHollowIndigoMat;
        private static Material _sharedGoldStarMat;
        private static Mesh _sharedBraceletMesh;
        private static Mesh _sharedRibbonMesh;
        private static Mesh _sharedHollowInteriorMesh;
        private static Mesh _sharedStarEmblemMesh;
        private static Mesh _sharedClaspGemMesh;

        public void Initialize(bool isLeft, Transform stageRoot, VRHandGestureRig rig, bool enablePhysicsColliders = true)
        {
            IsLeftHand = isLeft;
            _stageRoot = stageRoot;
            _handRig = rig;
            EnsureSharedMaterials(stageRoot);
            BuildSkinnedStorybookHand(isLeft);
            if (enablePhysicsColliders)
            {
                SetupPhysicsColliders();
            }
            CacheSceneReactors();
        }

        private void CacheSceneReactors()
        {
            if (_ecosystem == null) _ecosystem = FindFirstObjectByType<LivingTownEcosystemController>();
            if (_touchReactor == null) _touchReactor = FindFirstObjectByType<StageUniversalTouchReactor>();
            if (_curtain == null) _curtain = FindFirstObjectByType<OpeningRedCurtainController>();
        }

        private static void EnsureSharedMaterials(Transform stageRoot)
        {
            if (_sharedGouacheSkinMat != null) return;

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            Texture paperBump = null;
            Material scenePaper = null;
            Material sceneBrass = null;
            Material sceneTeal = null;
            if (stageRoot != null)
            {
                foreach (var mr in stageRoot.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (mr == null || mr.sharedMaterials == null) continue;
                    foreach (var m in mr.sharedMaterials)
                    {
                        if (m == null) continue;
                        string mn = m.name;
                        if (scenePaper == null && (mn.Contains("HangingOrigami_Cream") || mn.Contains("ObserverPaperCream") || mn.Contains("PaperWhite") || mn.Contains("Ivory")))
                        {
                            scenePaper = m;
                        }
                        if (paperBump == null && (mn.Contains("Paper") || mn.Contains("Ivory") || mn.Contains("Washi")) && m.HasProperty("_BumpMap"))
                        {
                            Texture b = m.GetTexture("_BumpMap");
                            if (b != null) paperBump = b;
                        }
                        if (sceneBrass == null && mn.Contains("Brass")) sceneBrass = m;
                        if (sceneTeal == null && (mn.Contains("Gouache_Teal") || mn.Contains("Deep_Spruce"))) sceneTeal = m;
                    }
                    if (scenePaper != null && sceneBrass != null && sceneTeal != null) break;
                }
            }

            // 1. Artisan Hand-Painted Cotton-Paper Puppeteer Glove (512x512 cached procedural fiber + ochre blush + saffron pigment!)
            if (_sharedCottonPaperTex == null)
            {
                _sharedCottonPaperTex = BuildArtisanCottonPaperGloveTexture(512);
            }
            _sharedGouacheSkinMat = scenePaper != null ? new Material(scenePaper) : new Material(lit);
            _sharedGouacheSkinMat.name = "StorybookSkinnedHand_ArtisanCottonPaper";
            if (_sharedGouacheSkinMat.HasProperty("_BaseMap")) _sharedGouacheSkinMat.SetTexture("_BaseMap", _sharedCottonPaperTex);
            if (_sharedGouacheSkinMat.HasProperty("_MainTex")) _sharedGouacheSkinMat.SetTexture("_MainTex", _sharedCottonPaperTex);
            if (_sharedGouacheSkinMat.HasProperty("_MetallicGlossMap")) _sharedGouacheSkinMat.SetTexture("_MetallicGlossMap", null);
            if (_sharedGouacheSkinMat.HasProperty("_BaseColor")) _sharedGouacheSkinMat.SetColor("_BaseColor", new Color(0.93f, 0.87f, 0.78f, 1f));
            if (_sharedGouacheSkinMat.HasProperty("_Color")) _sharedGouacheSkinMat.SetColor("_Color", new Color(0.93f, 0.87f, 0.78f, 1f));
            if (_sharedGouacheSkinMat.HasProperty("_Smoothness")) _sharedGouacheSkinMat.SetFloat("_Smoothness", 0.14f);
            if (_sharedGouacheSkinMat.HasProperty("_Metallic")) _sharedGouacheSkinMat.SetFloat("_Metallic", 0.0f);
            if (_sharedGouacheSkinMat.HasProperty("_BumpMap")) _sharedGouacheSkinMat.SetTexture("_BumpMap", null);
            _sharedGouacheSkinMat.DisableKeyword("_NORMALMAP");
            _sharedGouacheSkinMat.DisableKeyword("_METALLICSPECGLOSSMAP");
            if (_sharedGouacheSkinMat.HasProperty("_EmissionColor"))
            {
                _sharedGouacheSkinMat.EnableKeyword("_EMISSION");
                _sharedGouacheSkinMat.SetColor("_EmissionColor", new Color(0.145f, 0.112f, 0.080f, 1f));
            }

            // 2. Slim Brushed Antique-Brass Puppeteer Wrist Bangle
            _sharedBrassBraceletMat = sceneBrass != null ? new Material(sceneBrass) : new Material(lit);
            _sharedBrassBraceletMat.name = "StorybookSkinnedHand_BrassBangle";
            if (_sharedBrassBraceletMat.HasProperty("_BaseColor")) _sharedBrassBraceletMat.SetColor("_BaseColor", new Color(0.88f, 0.70f, 0.36f, 1f));
            if (_sharedBrassBraceletMat.HasProperty("_Metallic")) _sharedBrassBraceletMat.SetFloat("_Metallic", 0.78f);
            if (_sharedBrassBraceletMat.HasProperty("_Smoothness")) _sharedBrassBraceletMat.SetFloat("_Smoothness", 0.56f);
            if (_sharedBrassBraceletMat.HasProperty("_EmissionColor"))
            {
                _sharedBrassBraceletMat.EnableKeyword("_EMISSION");
                _sharedBrassBraceletMat.SetColor("_EmissionColor", new Color(0.20f, 0.145f, 0.050f, 1f));
            }

            // 3. Two-Tier Pleated Slate-Teal Atelier Paper Cuff
            _sharedTealRibbonMat = sceneTeal != null ? new Material(sceneTeal) : new Material(lit);
            _sharedTealRibbonMat.name = "StorybookSkinnedHand_PleatedTealCuff";
            if (_sharedTealRibbonMat.HasProperty("_BaseColor")) _sharedTealRibbonMat.SetColor("_BaseColor", new Color(0.16f, 0.34f, 0.40f, 1f));
            if (_sharedTealRibbonMat.HasProperty("_Smoothness")) _sharedTealRibbonMat.SetFloat("_Smoothness", 0.18f);
            if (_sharedTealRibbonMat.HasProperty("_Metallic")) _sharedTealRibbonMat.SetFloat("_Metallic", 0f);
            if (_sharedTealRibbonMat.HasProperty("_EmissionColor"))
            {
                _sharedTealRibbonMat.EnableKeyword("_EMISSION");
                _sharedTealRibbonMat.SetColor("_EmissionColor", new Color(0.032f, 0.068f, 0.082f, 1f));
            }

            // 3b. Recessed Deep Midnight-Indigo Hollow Sleeve Interior (eliminates bright circular wrist end-cap from VR POV!)
            _sharedHollowIndigoMat = new Material(lit) { name = "StorybookSkinnedHand_HollowIndigoRecess" };
            if (_sharedHollowIndigoMat.HasProperty("_BaseColor")) _sharedHollowIndigoMat.SetColor("_BaseColor", new Color(0.038f, 0.056f, 0.095f, 1f));
            if (_sharedHollowIndigoMat.HasProperty("_Smoothness")) _sharedHollowIndigoMat.SetFloat("_Smoothness", 0.04f);
            if (_sharedHollowIndigoMat.HasProperty("_Metallic")) _sharedHollowIndigoMat.SetFloat("_Metallic", 0f);
            if (_sharedHollowIndigoMat.HasProperty("_EmissionColor"))
            {
                _sharedHollowIndigoMat.DisableKeyword("_EMISSION");
                _sharedHollowIndigoMat.SetColor("_EmissionColor", Color.black);
            }

            // 4. Warm Gold-Foil Lantern-Keeper 4-Point Star Emblem
            _sharedGoldStarMat = new Material(lit) { name = "StorybookSkinnedHand_LanternStar" };
            if (_sharedGoldStarMat.HasProperty("_BaseColor")) _sharedGoldStarMat.SetColor("_BaseColor", new Color(1.0f, 0.90f, 0.54f, 1f));
            if (_sharedGoldStarMat.HasProperty("_Metallic")) _sharedGoldStarMat.SetFloat("_Metallic", 0.50f);
            if (_sharedGoldStarMat.HasProperty("_Smoothness")) _sharedGoldStarMat.SetFloat("_Smoothness", 0.52f);
            if (_sharedGoldStarMat.HasProperty("_EmissionColor"))
            {
                _sharedGoldStarMat.EnableKeyword("_EMISSION");
                _sharedGoldStarMat.SetColor("_EmissionColor", new Color(0.95f, 0.70f, 0.24f, 1f));
            }

            // Two-tier pleated slate-teal paper cuff + slim tucked antique-brass rim + sealed deep dark-indigo hollow recess strictly BEHIND the FBX wrist rim!
            _sharedBraceletMesh = BuildBeveledRingMesh(0.0326f, 0.0242f, 0.0074f, 24);
            _sharedRibbonMesh = BuildPleatedPaperCuffMesh(0.0338f, 0.0252f, 0.0285f, 32);
            _sharedHollowInteriorMesh = BuildHollowRecessedCuffInteriorMesh(0.0332f, 0.0246f, 0.0180f, 24);
            _sharedStarEmblemMesh = BuildOrigamiStarEmblemMesh(0.0155f, 0.0046f, 0.0036f);
            _sharedClaspGemMesh = BuildOrigamiStarEmblemMesh(0.0058f, 0.0035f, 0.0035f);
        }

        private void BuildSkinnedStorybookHand(bool isLeft)
        {
            _wristAnchor = new GameObject("HandModelAnchor").transform;
            _wristAnchor.SetParent(transform, false);
            _wristAnchor.localPosition = Vector3.zero;
            _wristAnchor.localRotation = Quaternion.identity;
            _wristAnchor.localScale = Vector3.one * 1.06f; // True 1:1 adult human VR hand scale (~21.7cm long, ~12.6cm wide!)

            string resPath = isLeft ? "VRHands/LeftHandAndroidXR" : "VRHands/RightHandAndroidXR";
            GameObject prefab = Resources.Load<GameObject>(resPath);
            if (prefab == null)
            {
                Debug.LogError($"[VRPhysicsHand] Missing rigged hand FBX at Resources/{resPath}!");
                return;
            }

            GameObject inst = Instantiate(prefab, _wristAnchor);
            inst.name = isLeft ? "AndroidXR_SkinnedHand_L" : "AndroidXR_SkinnedHand_R";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;

            // Apply matte storybook gouache hand material & mobile-VR shadow settings to SkinnedMeshRenderer (and any fallback Renderer!)
            _skinnedRenderer = inst.GetComponentInChildren<SkinnedMeshRenderer>(true);
            int appliedRenderers = 0;
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                r.sharedMaterial = _sharedGouacheSkinMat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = true;
                r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                appliedRenderers++;
            }
            if (_skinnedRenderer != null)
            {
                _skinnedRenderer.updateWhenOffscreen = true; // Ensure skinning updates reliably at close HMD near-plane!
            }

            // Index all skeleton bones by name (case-insensitive)
            var boneMap = new Dictionary<string, Transform>(48, StringComparer.OrdinalIgnoreCase);
            foreach (Transform t in inst.GetComponentsInChildren<Transform>(true))
            {
                if (!boneMap.ContainsKey(t.name)) boneMap[t.name] = t;
            }

            string pfx = isLeft ? "L_" : "R_";
            Transform FindBone(string suffix) => boneMap.TryGetValue(pfx + suffix, out Transform b) ? b : null;

            _wristBone = FindBone("Wrist");
            _palmBone = FindBone("Palm");
            _indexTipBone = FindBone("IndexTip");
            Transform midProx = FindBone("MiddleProximal");
            Transform thumbProx = FindBone("ThumbProximal");
            Transform littleProx = FindBone("LittleProximal");

            // 1. Mathematically align the imported FBX into canonical Unity hand space:
            //    +Z = fingers straight forward, +Y = dorsal back of hand, -Y = palm,
            //    Right hand (-X = thumb, +X = pinky); Left hand (+X = thumb, -X = pinky)!
            if (_wristBone != null && midProx != null && thumbProx != null && littleProx != null)
            {
                // Measure bone vectors inside _wristAnchor's local frame (before alignment)
                Vector3 wPos = _wristAnchor.InverseTransformPoint(_wristBone.position);
                Vector3 mPos = _wristAnchor.InverseTransformPoint(midProx.position);
                Vector3 thPos = _wristAnchor.InverseTransformPoint(thumbProx.position);
                Vector3 liPos = _wristAnchor.InverseTransformPoint(littleProx.position);

                Vector3 fwd = (mPos - wPos).normalized;
                Vector3 pinkyToThumb = (thPos - liPos).normalized;
                // Unity left-handed cross product:
                // Right hand: Cross(pinkyToThumb=-X, fwd=+Z) = +Y (dorsal up!)
                // Left hand:  Cross(fwd=+Z, pinkyToThumb=+X) = +Y (dorsal up!)
                Vector3 dorsalUp = isLeft
                    ? Vector3.Cross(fwd, pinkyToThumb).normalized
                    : Vector3.Cross(pinkyToThumb, fwd).normalized;

                if (fwd.sqrMagnitude > 0.5f && dorsalUp.sqrMagnitude > 0.5f)
                {
                    Quaternion curFrame = Quaternion.LookRotation(fwd, dorsalUp);
                    Quaternion alignRot = Quaternion.Inverse(curFrame);
                    inst.transform.localRotation = alignRot;
                    // Center wrist cleanly at local (0, 0, 0) canceling FBX shoulder offset (±10.3cm)!
                    Vector3 alignedWristLocal = _wristAnchor.InverseTransformPoint(_wristBone.position);
                    inst.transform.localPosition = -alignedWristLocal;
                }
            }

            // 2. Capture exact canonical world-space finger curl & spread axes in each bone's parent frame!
            //    In _wristAnchor local space (now canonically aligned):
            //    +Z = forward along fingers, +Y = dorsal up, -Y = palm down.
            //    Curl inward toward palm (-Y): Cross(fingerDir=+Z, palmDown=-Y) = +X!
            Vector3 handFwdW = _wristAnchor.TransformDirection(Vector3.forward);
            Vector3 handPalmDownW = _wristAnchor.TransformDirection(Vector3.down);
            Vector3 handDorsalUpW = _wristAnchor.TransformDirection(Vector3.up);
            Vector3 canonicalCurlW = Vector3.Cross(handFwdW, handPalmDownW).normalized; // +X in _wristAnchor space

            FingerBoneSlot BindSlot(Transform b, Vector3 curlAxisW, Vector3 spreadAxisW)
            {
                if (b == null || b.parent == null) return default;
                return new FingerBoneSlot
                {
                    bone = b,
                    restLocalRot = b.localRotation,
                    curlAxisInParent = b.parent.InverseTransformDirection(curlAxisW).normalized,
                    spreadAxisInParent = b.parent.InverseTransformDirection(spreadAxisW).normalized
                };
            }

            // Thumb has its own natural anatomical diagonal plane (~50° angled out of palm plane)
            float mirror = isLeft ? -1f : 1f; // Right=+1, Left=-1
            Transform thMeta = FindBone("ThumbMetacarpal");
            Transform thDist = FindBone("ThumbDistal");
            Transform thTip = FindBone("ThumbTip");
            Vector3 thumbDirW = (thTip != null && thumbProx != null)
                ? (thTip.position - thumbProx.position).normalized
                : _wristAnchor.TransformDirection(new Vector3(-0.45f * mirror, -0.20f, 0.87f)).normalized;
            // Inward direction from thumb toward front of palm pad (+X for Right, -X for Left, tilted palmward & forward so thumb meets index pad cleanly without intersecting palm!)
            Vector3 thumbInwardW = _wristAnchor.TransformDirection(new Vector3(0.46f * mirror, -0.82f, 0.34f)).normalized;
            Vector3 thumbCurlW = Vector3.Cross(thumbDirW, thumbInwardW).normalized;
            // Opposition swings thumb forward & gently across the outer index side (never stabbing into palm flesh!)
            Vector3 thumbOppW = isLeft ? -handDorsalUpW : handDorsalUpW;

            _meta[0] = BindSlot(thMeta, thumbCurlW, thumbOppW);
            _prox[0] = BindSlot(thumbProx, thumbCurlW, thumbOppW);
            _dist[0] = BindSlot(thDist, thumbCurlW, thumbOppW);

            string[] fingerPrefixes = { "Thumb", "Index", "Middle", "Ring", "Little" };
            for (int f = 1; f < 5; f++)
            {
                string fn = fingerPrefixes[f];
                _meta[f] = BindSlot(FindBone(fn + "Metacarpal"), canonicalCurlW, handDorsalUpW);
                _prox[f] = BindSlot(FindBone(fn + "Proximal"), canonicalCurlW, handDorsalUpW);
                _inter[f] = BindSlot(FindBone(fn + "Intermediate"), canonicalCurlW, handDorsalUpW);
                _dist[f] = BindSlot(FindBone(fn + "Distal"), canonicalCurlW, handDorsalUpW);
            }

            // 3. Mount two-tier pleated slate-teal atelier paper cuff + tucked antique-brass bangle + sealed dark-indigo
            //    recessed hollow cuff interior placed cleanly BEHIND the FBX wrist plane (z = -0.0355 -> zero bright wrist poke-through!)
            AddOrnamentPart("BrassPuppeteerBangle", _wristAnchor, _sharedBraceletMesh, _sharedBrassBraceletMat,
                new Vector3(0f, -0.001f, -0.0185f), Quaternion.identity);
            AddOrnamentPart("PleatedAtelierCuff", _wristAnchor, _sharedRibbonMesh, _sharedTealRibbonMat,
                new Vector3(0f, -0.001f, -0.0315f), Quaternion.identity);
            AddOrnamentPart("HollowCuffInterior", _wristAnchor, _sharedHollowInteriorMesh, _sharedHollowIndigoMat,
                new Vector3(0f, -0.001f, -0.0355f), Quaternion.identity);
            AddOrnamentPart("WristLanternClasp", _wristAnchor, _sharedClaspGemMesh, _sharedGoldStarMat,
                new Vector3(0f, 0.0240f, -0.0185f), Quaternion.identity);

            // Compute exact dorsal surface height at palm center from the real mesh so the 4-point gold star sits 100% flush!
            float dorsalY = 0.022f;
            Mesh refMesh = _skinnedRenderer != null ? _skinnedRenderer.sharedMesh : inst.GetComponentInChildren<MeshFilter>(true)?.sharedMesh;
            Transform refTf = _skinnedRenderer != null ? _skinnedRenderer.transform : inst.transform;
            if (refMesh != null && refMesh.isReadable)
            {
                Vector3[] mVerts = refMesh.vertices;
                float bestY = -1f;
                for (int i = 0; i < mVerts.Length; i++)
                {
                    Vector3 lp = _wristAnchor.InverseTransformPoint(refTf.TransformPoint(mVerts[i]));
                    if (Mathf.Abs(lp.x) < 0.020f && lp.z > 0.022f && lp.z < 0.064f && lp.y > bestY)
                    {
                        bestY = lp.y;
                    }
                }
                if (bestY > 0.005f && bestY < 0.055f) dorsalY = bestY + 0.0018f;
            }
            AddOrnamentPart("DorsalLanternStar", _wristAnchor, _sharedStarEmblemMesh, _sharedGoldStarMat,
                new Vector3(0f, dorsalY, 0.044f), Quaternion.identity);

            int boundFingers = 0;
            for (int f = 0; f < 5; f++) if (_prox[f].bone != null) boundFingers++;
            Debug.Log($"[VRPhysicsHand] Built {(isLeft ? "LEFT" : "RIGHT")} AndroidXR hand: skinned={_skinnedRenderer != null} renderers={appliedRenderers} boundFingers={boundFingers}/5 wristBone={_wristBone != null} dorsalY={dorsalY:F4}");
        }

        private static void AddOrnamentPart(string n, Transform parent, Mesh mesh, Material mat, Vector3 pos, Quaternion rot)
        {
            var go = new GameObject(n);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = Vector3.one;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
            mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
        }

        private static Mesh BuildBeveledRingMesh(float rx, float ry, float len, int segs)
        {
            float h = len * 0.5f;
            float[] zs = { -h, -h * 0.58f, h * 0.58f, h };
            float[] sc = { 0.96f, 1.03f, 1.03f, 0.96f };
            int ringCount = zs.Length;
            var verts = new Vector3[ringCount * segs];
            var uvs = new Vector2[ringCount * segs];
            for (int r = 0; r < ringCount; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    float a = s * Mathf.PI * 2f / segs;
                    int idx = r * segs + s;
                    verts[idx] = new Vector3(Mathf.Cos(a) * rx * sc[r], Mathf.Sin(a) * ry * sc[r], zs[r]);
                    uvs[idx] = new Vector2((float)s / segs * 2f, (float)r / (ringCount - 1));
                }
            }
            var tris = new List<int>((ringCount - 1) * segs * 6);
            for (int r = 0; r < ringCount - 1; r++)
            {
                int rowA = r * segs, rowB = (r + 1) * segs;
                for (int s = 0; s < segs; s++)
                {
                    int next = (s + 1) % segs;
                    tris.Add(rowA + s); tris.Add(rowA + next); tris.Add(rowB + next);
                    tris.Add(rowA + s); tris.Add(rowB + next); tris.Add(rowB + s);
                }
            }
            var mesh = new Mesh { name = "StorybookBrassRing" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Texture2D BuildArtisanCottonPaperGloveTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: true)
            {
                name = "ArtisanCottonPaperGlove_512",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };
            var px = new Color[size * size];
            Color basePaper = new Color(0.955f, 0.892f, 0.790f, 1f);
            Color warmOchre = new Color(0.865f, 0.675f, 0.515f, 1f);
            Color saffronSmudge = new Color(0.960f, 0.805f, 0.445f, 1f);
            Color indigoStitch = new Color(0.24f, 0.34f, 0.46f, 1f);

            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    // Layered organic cotton-paper fiber weave & soft watercolor brush bloom
                    float f1 = Mathf.PerlinNoise(u * 18f + 1.3f, v * 18f + 4.7f);
                    float f2 = Mathf.PerlinNoise(u * 54f + 7.1f, v * 28f + 2.9f);
                    float f3 = Mathf.PerlinNoise(u * 26f + 3.2f, v * 62f + 9.4f);
                    float grain = (f1 * 0.45f + f2 * 0.28f + f3 * 0.27f) - 0.5f;

                    Color c = basePaper;
                    c.r += grain * 0.075f;
                    c.g += grain * 0.068f;
                    c.b += grain * 0.055f;

                    // Subtle deckled cotton paper specks
                    float speck = Mathf.PerlinNoise(u * 115f + 13.4f, v * 115f + 21.8f);
                    if (speck > 0.84f)
                    {
                        float k = (speck - 0.84f) * 1.4f;
                        c = Color.Lerp(c, new Color(0.76f, 0.66f, 0.52f, 1f), Mathf.Clamp01(k * 0.45f));
                    }

                    // Gentle painterly burnt-ochre warmth over upper fingertip/knuckle region
                    float blushMask = Mathf.SmoothStep(0.35f, 0.92f, v) * (0.55f + 0.45f * f1);
                    c = Color.Lerp(c, warmOchre, blushMask * 0.24f);

                    // Subtle artist's saffron-gold watercolor smudge near thumb/index craft zone
                    float smudgeDist = Vector2.Distance(new Vector2(u, v), new Vector2(0.38f, 0.68f));
                    float smudge = Mathf.SmoothStep(0.24f, 0.03f, smudgeDist) * (0.60f + 0.40f * f2);
                    c = Color.Lerp(c, saffronSmudge, smudge * 0.22f);

                    // Delicate slate-indigo hand-stitched hem whisper along lower wrist edge
                    float cuffBand = Mathf.SmoothStep(0.11f, 0.01f, v);
                    float dash = Mathf.Sin(u * 48f * Mathf.PI) > 0.25f ? 1f : 0.22f;
                    c = Color.Lerp(c, indigoStitch, cuffBand * dash * 0.22f);

                    c.a = 1f;
                    px[y * size + x] = c;
                }
            }
            tex.SetPixels(px);
            tex.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            return tex;
        }

        private static Mesh BuildPleatedPaperCuffMesh(float rx, float ry, float len, int segs)
        {
            // Two-tier softly pleated origami/atelier sleeve collar flaring gently back from the brass bangle
            float[] zs = { -len * 0.52f, -len * 0.26f, 0.0f, len * 0.24f, len * 0.46f };
            float[] sc = { 1.10f, 1.04f, 0.99f, 1.03f, 0.96f };
            float[] pleatAmp = { 0.055f, 0.035f, 0.018f, 0.025f, 0.008f };
            int ringCount = zs.Length;
            var verts = new Vector3[ringCount * segs];
            var uvs = new Vector2[ringCount * segs];
            for (int r = 0; r < ringCount; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    float a = s * Mathf.PI * 2f / segs;
                    float pleat = 1f + Mathf.Cos(a * 8f) * pleatAmp[r];
                    int idx = r * segs + s;
                    verts[idx] = new Vector3(Mathf.Cos(a) * rx * sc[r] * pleat, Mathf.Sin(a) * ry * sc[r] * pleat, zs[r]);
                    uvs[idx] = new Vector2((float)s / segs * 2f, (float)r / (ringCount - 1));
                }
            }
            var tris = new List<int>((ringCount - 1) * segs * 6);
            for (int r = 0; r < ringCount - 1; r++)
            {
                int rowA = r * segs, rowB = (r + 1) * segs;
                for (int s = 0; s < segs; s++)
                {
                    int next = (s + 1) % segs;
                    tris.Add(rowA + s); tris.Add(rowA + next); tris.Add(rowB + next);
                    tris.Add(rowA + s); tris.Add(rowB + next); tris.Add(rowB + s);
                }
            }
            var mesh = new Mesh { name = "StorybookPleatedCuff" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildHollowRecessedCuffInteriorMesh(float rx, float ry, float len, int segs)
        {
            // Sealed concave matte dark-indigo shadow cup sitting strictly behind the FBX wrist plane (z_local = -0.0355 + [-0.010..+0.008] = [-0.0455..-0.0275]),
            // so the bright ivory FBX hand mesh (z >= -0.0252) can NEVER poke through the dark hollow sleeve opening!
            float[] zs = { -len * 0.54f, -len * 0.12f, len * 0.28f };
            float[] sc = { 1.04f, 0.88f, 0.56f };
            int ringCount = zs.Length;
            var verts = new Vector3[ringCount * segs + 1];
            for (int r = 0; r < ringCount; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    float a = s * Mathf.PI * 2f / segs;
                    verts[r * segs + s] = new Vector3(Mathf.Cos(a) * rx * sc[r], Mathf.Sin(a) * ry * sc[r], zs[r]);
                }
            }
            int deepCenter = ringCount * segs;
            verts[deepCenter] = new Vector3(0f, 0f, len * 0.38f);

            var tris = new List<int>((ringCount - 1) * segs * 6 + segs * 3);
            // Reverse winding so inner hollow shadow cup faces -Z (toward the VR viewer's eyes looking down their wrist!)
            for (int r = 0; r < ringCount - 1; r++)
            {
                int rowA = r * segs, rowB = (r + 1) * segs;
                for (int s = 0; s < segs; s++)
                {
                    int next = (s + 1) % segs;
                    tris.Add(rowA + s); tris.Add(rowB + next); tris.Add(rowA + next);
                    tris.Add(rowA + s); tris.Add(rowB + s); tris.Add(rowB + next);
                }
            }
            int lastRow = (ringCount - 1) * segs;
            for (int s = 0; s < segs; s++)
            {
                int next = (s + 1) % segs;
                tris.Add(deepCenter); tris.Add(lastRow + next); tris.Add(lastRow + s);
            }
            var mesh = new Mesh { name = "StorybookHollowCuffInterior" };
            mesh.vertices = verts;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildOrigamiStarEmblemMesh(float outerR, float innerR, float peakH)
        {
            const int pts = 8;
            Vector3[] ring = new Vector3[pts];
            for (int i = 0; i < pts; i++)
            {
                float a = i * Mathf.PI * 2f / pts;
                float r = (i % 2 == 0) ? outerR : innerR;
                ring[i] = new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r);
            }
            Vector3 peak = new Vector3(0f, peakH, 0f);
            var verts = new Vector3[pts * 3];
            var norms = new Vector3[pts * 3];
            var tris = new int[pts * 3];
            for (int i = 0; i < pts; i++)
            {
                int j = (i + 1) % pts;
                int b = i * 3;
                verts[b] = peak; verts[b + 1] = ring[i]; verts[b + 2] = ring[j];
                Vector3 n = Vector3.Cross(ring[i] - peak, ring[j] - peak).normalized;
                norms[b] = n; norms[b + 1] = n; norms[b + 2] = n;
                tris[b] = b; tris[b + 1] = b + 1; tris[b + 2] = b + 2;
            }
            var mesh = new Mesh { name = "StorybookLanternStar" };
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        private void SetupPhysicsColliders()
        {
            _rb = gameObject.AddComponent<Rigidbody>();
            _rb.isKinematic = true;
            _rb.useGravity = false;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            var palmCol = (_wristAnchor != null ? _wristAnchor.gameObject : gameObject).AddComponent<SphereCollider>();
            palmCol.center = new Vector3(0f, 0f, 0.055f);
            palmCol.radius = 0.048f;
            palmCol.isTrigger = true;

            if (_indexTipBone != null)
            {
                var tipCol = _indexTipBone.gameObject.AddComponent<SphereCollider>();
                tipCol.center = Vector3.zero;
                tipCol.radius = 0.016f;
                tipCol.isTrigger = true;
            }
        }

        private Vector3 _targetPhysPos;
        private Quaternion _targetPhysRot = Quaternion.identity;
        private bool _hasPhysTarget;
        private bool _hasFixedInit;
        private readonly float[] _fingerTargets = new float[5];

        private void FixedUpdate()
        {
            if (!_hasPhysTarget || _rb == null) return;
            _rb.MovePosition(_targetPhysPos);
            _rb.MoveRotation(_targetPhysRot);
            _hasFixedInit = true;
        }

        public void UpdatePoseAndPhysics(Vector3 worldPos, Quaternion worldRot, float triggerVal, float gripVal, float thumbTouch, float dt, bool runPhysics = true)
        {
            _targetPhysPos = worldPos;
            _targetPhysRot = worldRot;
            _hasPhysTarget = runPhysics;

            // Only write Transform directly when physics stepping is disabled (PC screenshot harness) or on very first frame;
            // during live VR, FixedUpdate exclusively drives _rb.MovePosition/MoveRotation with Interpolation!
            if (!runPhysics || !_hasFixedInit || _rb == null)
            {
                transform.SetPositionAndRotation(worldPos, worldRot);
                if (_rb != null && !runPhysics)
                {
                    _rb.position = worldPos;
                    _rb.rotation = worldRot;
                }
            }

            Vector3 palmW = PalmWorldPos;
            if (_hasPrevPos && dt > 0.0005f)
            {
                Vector3 instVelW = (palmW - _prevPalmPos) / dt;
                HandVelocityWorld = Vector3.Lerp(HandVelocityWorld, instVelW, Mathf.Clamp01(dt * 18f));
            }
            else
            {
                HandVelocityWorld = Vector3.zero;
                _hasPrevPos = true;
            }
            _prevPalmPos = palmW;
            HandVelocityStage = _stageRoot != null ? _stageRoot.InverseTransformVector(HandVelocityWorld) : HandVelocityWorld;

            // #3 Smooth, anatomical Meta Touch Plus finger articulation (ZERO threshold snapping, ZERO palm/finger self-clipping!):
            // - Trigger (0..1) smoothly curls ONLY Index + gentle thumb pinch opposition
            // - Grip (0..1) smoothly curls ONLY Middle / Ring / Little + gentle outer thumb wrap
            // - Holding Grip with relaxed Trigger naturally yields a crisp pointing index pose!
            // - Holding both Grip + Trigger yields a clean closed grab fist resting snugly ON (never inside) the palm pad!
            float mirror = IsLeftHand ? -1f : 1f;
            float trigC = Mathf.Clamp01(triggerVal);
            float gripC = Mathf.Clamp01(gripVal);

            float idxTarget = Mathf.Lerp(0.03f, 0.86f, trigC);
            float midTarget = Mathf.Lerp(0.06f, 0.88f, gripC);
            float ringTarget = Mathf.Lerp(0.09f, 0.92f, gripC);
            float pinkyTarget = Mathf.Lerp(0.12f, 0.94f, gripC);
            float thumbTarget = Mathf.Lerp(0.04f, 0.72f, Mathf.Clamp01(Mathf.Max(thumbTouch * 0.45f, Mathf.Max(trigC * 0.74f, gripC * 0.64f))));
            float thumbOpp = Mathf.Lerp(0.05f, 0.72f, Mathf.Clamp01(Mathf.Max(trigC * 0.80f, gripC * 0.56f)));

            float blend = dt >= 0.5f ? 1f : Mathf.Clamp01(dt * 22f);
            _curThumbOpp = Mathf.Lerp(_curThumbOpp, thumbOpp, blend);

            _fingerTargets[0] = thumbTarget;
            _fingerTargets[1] = idxTarget;
            _fingerTargets[2] = midTarget;
            _fingerTargets[3] = ringTarget;
            _fingerTargets[4] = pinkyTarget;
            for (int i = 0; i < 5; i++)
            {
                _curProx[i] = Mathf.Lerp(_curProx[i], _fingerTargets[i], blend);
                _curMid[i] = Mathf.Lerp(_curMid[i], _fingerTargets[i], blend);
                _curDist[i] = Mathf.Lerp(_curDist[i], _fingerTargets[i], blend);

                if (i == 0)
                {
                    // Calibrated anatomical thumb arc (rests cleanly outside index finger; never clips into palm!)
                    if (_meta[0].bone != null)
                    {
                        Quaternion qOpp = Quaternion.AngleAxis(Mathf.Lerp(0f, 18f, _curThumbOpp), _meta[0].spreadAxisInParent);
                        Quaternion qCurl = Quaternion.AngleAxis(Mathf.Lerp(0f, 12f, _curProx[0]), _meta[0].curlAxisInParent);
                        _meta[0].bone.localRotation = qOpp * qCurl * _meta[0].restLocalRot;
                    }
                    if (_prox[0].bone != null)
                    {
                        _prox[0].bone.localRotation = Quaternion.AngleAxis(Mathf.Lerp(0f, 24f, _curProx[0]), _prox[0].curlAxisInParent) * _prox[0].restLocalRot;
                    }
                    if (_dist[0].bone != null)
                    {
                        _dist[0].bone.localRotation = Quaternion.AngleAxis(Mathf.Lerp(0f, 28f, _curDist[0]), _dist[0].curlAxisInParent) * _dist[0].restLocalRot;
                    }
                }
                else
                {
                    // Calibrated to AndroidXR rest pose (~20° natural curl): total added <= 178° -> zero fingertip-through-palm clipping!
                    float pDeg = _curProx[i] * 64f;
                    float mDeg = _curMid[i] * 72f;
                    float dDeg = _curDist[i] * 42f;
                    // Relaxed fan when open, parallel alignment when closed (never negative cross-over clipping adjacent fingers!)
                    float spreadDeg = mirror * (i - 2) * Mathf.Lerp(1.8f, 0.0f, _curProx[i]);

                    if (_prox[i].bone != null)
                    {
                        Quaternion qSpread = Quaternion.AngleAxis(spreadDeg, _prox[i].spreadAxisInParent);
                        Quaternion qCurl = Quaternion.AngleAxis(pDeg, _prox[i].curlAxisInParent);
                        _prox[i].bone.localRotation = qSpread * qCurl * _prox[i].restLocalRot;
                    }
                    if (_inter[i].bone != null)
                    {
                        _inter[i].bone.localRotation = Quaternion.AngleAxis(mDeg, _inter[i].curlAxisInParent) * _inter[i].restLocalRot;
                    }
                    if (_dist[i].bone != null)
                    {
                        _dist[i].bone.localRotation = Quaternion.AngleAxis(dDeg, _dist[i].curlAxisInParent) * _dist[i].restLocalRot;
                    }
                }
            }

            if (!runPhysics) return;

            if (_hapticCooldown > 0f) _hapticCooldown -= dt;
            if (_ecoTouchCooldown > 0f) _ecoTouchCooldown -= dt;
            if (_curtainTouchCooldown > 0f) _curtainTouchCooldown -= dt;

            ProcessScenePhysicalCollisions(palmW);
        }

        private void ProcessScenePhysicalCollisions(Vector3 palmW)
        {
            if (_stageRoot == null) return;
            CacheSceneReactors();

            Vector3 handStagePos = _stageRoot.InverseTransformPoint(IndexTipWorldPos);
            float speedW = HandVelocityWorld.magnitude;
            float tNow = Time.time;

            int hits = Physics.OverlapSphereNonAlloc(palmW, 0.065f, _overlapScratch, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < hits; i++)
            {
                Collider col = _overlapScratch[i];
                if (col == null || col.transform.IsChildOf(transform)) continue;
                if (col.gameObject.name == "VR_VoidTeleportFloor") continue;

                int cid = col.GetInstanceID();
                if (_perColliderCooldown.TryGetValue(cid, out float nextOk) && tNow < nextOk) continue;

                Rigidbody hitRb = col.attachedRigidbody;
                if (hitRb != null && !hitRb.isKinematic)
                {
                    Vector3 pushDir = speedW > 0.08f ? HandVelocityWorld : (col.transform.position - palmW).normalized * 0.6f;
                    hitRb.AddForce(Vector3.ClampMagnitude(pushDir * 1.8f, 6.5f), ForceMode.Impulse);
                    _perColliderCooldown[cid] = tNow + 0.14f;
                    TriggerHandHaptic(Mathf.Clamp(0.16f + speedW * 0.25f, 0.14f, 0.45f), 0.035f);
                    continue;
                }

                var hang = col.GetComponentInParent<PhysicsHangingProp>();
                if (hang != null)
                {
                    Vector3 pushStage = HandVelocityStage.sqrMagnitude > 0.04f
                        ? Vector3.ClampMagnitude(HandVelocityStage * 0.45f, 3.6f)
                        : (_stageRoot.InverseTransformPoint(col.transform.position) - handStagePos).normalized * 1.4f;
                    hang.AddTouchImpulse(pushStage);
                    _perColliderCooldown[cid] = tNow + 0.20f;
                    TriggerHandHaptic(0.24f, 0.045f);
                    continue;
                }

                var drop = col.GetComponentInParent<HangingRaindropPhysics>();
                if (drop != null)
                {
                    Vector3 dirStage = HandVelocityStage.sqrMagnitude > 0.04f
                        ? HandVelocityStage.normalized
                        : (_stageRoot.InverseTransformPoint(col.transform.position) - handStagePos).normalized;
                    drop.ApplyBrushImpulse(dirStage, Mathf.Clamp(95f + speedW * 80f, 95f, 175f));
                    _perColliderCooldown[cid] = tNow + 0.18f;
                    TriggerHandHaptic(0.12f, 0.025f);
                    continue;
                }

                var flap = col.GetComponentInParent<PaperFlapSpring>();
                if (flap != null)
                {
                    flap.TriggerShutterSnapImpulse(Mathf.Clamp(110f + speedW * 120f, 100f, 240f));
                    _perColliderCooldown[cid] = tNow + 0.24f;
                    TriggerHandHaptic(0.20f, 0.04f);
                    continue;
                }

                if (!col.isTrigger && speedW > 0.12f)
                {
                    _perColliderCooldown[cid] = tNow + 0.28f;
                    TriggerHandHaptic(Mathf.Clamp(0.10f + speedW * 0.16f, 0.10f, 0.28f), 0.025f);
                }
            }

            if (_ecosystem != null && _ecoTouchCooldown <= 0f && _ecosystem.ApplyPhysicalHandCollision(handStagePos, HandVelocityStage))
            {
                _ecoTouchCooldown = 0.22f;
                TriggerHandHaptic(0.22f, 0.04f);
            }

            if (_touchReactor != null && speedW > 0.10f && _touchReactor.TryPhysicalHandTouch(handStagePos, HandVelocityStage))
            {
                TriggerHandHaptic(0.20f, 0.038f);
            }

            if (_curtain != null && _curtainTouchCooldown <= 0f && _curtain.Open01 < 0.82f &&
                _curtain.ApplyPhysicalClothBrush(handStagePos, HandVelocityStage))
            {
                _curtainTouchCooldown = 0.18f;
                TriggerHandHaptic(0.16f, 0.035f);
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (collision == null || collision.gameObject == null) return;
            if (collision.gameObject.name == "VR_VoidTeleportFloor") return;
            TriggerHandHaptic(0.18f, 0.03f);
        }

        private void TriggerHandHaptic(float amp, float dur)
        {
            if (_hapticCooldown > 0f || _handRig == null) return;
            _hapticCooldown = 0.08f;
            _handRig.SendHapticPulseForNode(IsLeftHand ? XRNode.LeftHand : XRNode.RightHand, amp, dur);
        }
    }
}
