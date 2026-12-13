using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

namespace WeatherTown
{
    /// <summary>
    /// Architectural Storybook Miniature-Theatre Pedestal Base (Stage_StorybookPedestalBase):
    /// Anchors the floating miniature theatre stage solidly onto a hand-crafted walnut, dark-oak,
    /// and brushed antique-brass mechanical music-box table base that dynamically reaches world floor y=0
    /// at every VR tabletop height adjustment!
    /// Matches the exact front-round / back-square ("前圆后方") silhouette of the v24 stage apron.
    /// Zero per-frame allocations; shadows off on lower skirt for 72+ FPS Quest 3 performance.
    /// </summary>
    public class StagePedestalBuilder : MonoBehaviour
    {
        private Transform _stageRoot;
        private GameObject _pedestalRoot;
        private Transform _dynamicColumnRoot;
        private Transform _floorPlinthRoot;
        private readonly List<Mesh> _ownedMeshes = new List<Mesh>(12);
        private readonly List<Material> _ownedMats = new List<Material>(4);
        private bool _built;

        // Stage-local vertical reference heights (deck underside sits at y = -1.32)
        private const float DeckJoinY = -1.20f;
        private const float UpperPlinthBotY = -2.42f;
        private const float StepTrayBotY = -3.72f;

        public void EnsureBuiltAndSync(Transform stageRoot, StageScaleMode mode)
        {
            if (stageRoot == null) return;
            _stageRoot = stageRoot;
            if (!_built || _pedestalRoot == null)
            {
                BuildPedestal();
            }
            SyncToGround(mode);
        }

        private void OnDestroy()
        {
            if (_pedestalRoot != null) Destroy(_pedestalRoot);
            for (int i = 0; i < _ownedMeshes.Count; i++) if (_ownedMeshes[i] != null) Destroy(_ownedMeshes[i]);
            for (int i = 0; i < _ownedMats.Count; i++) if (_ownedMats[i] != null) Destroy(_ownedMats[i]);
            _ownedMeshes.Clear();
            _ownedMats.Clear();
        }

        private void BuildPedestal()
        {
            _built = true;
            Transform old = _stageRoot.Find("Stage_StorybookPedestalBase");
            if (old != null) Destroy(old.gameObject);

            // Harvest real walnut wood, dark oak, and brushed antique brass materials directly from the theatre architecture!
            Material walnutMat = null, darkOakMat = null, brassMat = null;
            foreach (var mr in _stageRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null || mr.sharedMaterials == null) continue;
                foreach (var m in mr.sharedMaterials)
                {
                    if (m == null) continue;
                    string mn = m.name;
                    if (walnutMat == null && mn.Contains("Wood_Walnut")) walnutMat = m;
                    if (darkOakMat == null && mn.Contains("Wood_DarkOak")) darkOakMat = m;
                    if (brassMat == null && mn.Contains("Brass_Trim")) brassMat = m;
                }
                if (walnutMat != null && darkOakMat != null && brassMat != null) break;
            }

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            // Clone harvested theatre materials with subtle warm ambient bounce so the walnut & brass pedestal reads richly below the apron at 0 light cost!
            walnutMat = walnutMat != null ? new Material(walnutMat) : new Material(lit);
            walnutMat.name = "Pedestal_WalnutStorybook";
            if (walnutMat.HasProperty("_BaseColor")) walnutMat.SetColor("_BaseColor", new Color(0.32f, 0.20f, 0.125f, 1f));
            if (walnutMat.HasProperty("_Smoothness")) walnutMat.SetFloat("_Smoothness", 0.30f);
            if (walnutMat.HasProperty("_EmissionColor")) { walnutMat.EnableKeyword("_EMISSION"); walnutMat.SetColor("_EmissionColor", new Color(0.055f, 0.036f, 0.022f, 1f)); }
            _ownedMats.Add(walnutMat);

            darkOakMat = darkOakMat != null ? new Material(darkOakMat) : new Material(lit);
            darkOakMat.name = "Pedestal_DarkOakStorybook";
            if (darkOakMat.HasProperty("_BaseColor")) darkOakMat.SetColor("_BaseColor", new Color(0.20f, 0.13f, 0.085f, 1f));
            if (darkOakMat.HasProperty("_Smoothness")) darkOakMat.SetFloat("_Smoothness", 0.26f);
            if (darkOakMat.HasProperty("_EmissionColor")) { darkOakMat.EnableKeyword("_EMISSION"); darkOakMat.SetColor("_EmissionColor", new Color(0.038f, 0.025f, 0.016f, 1f)); }
            _ownedMats.Add(darkOakMat);

            brassMat = brassMat != null ? new Material(brassMat) : new Material(lit);
            brassMat.name = "Pedestal_BrassStorybook";
            if (brassMat.HasProperty("_BaseColor")) brassMat.SetColor("_BaseColor", new Color(0.86f, 0.68f, 0.34f, 1f));
            if (brassMat.HasProperty("_Metallic")) brassMat.SetFloat("_Metallic", 0.72f);
            if (brassMat.HasProperty("_Smoothness")) brassMat.SetFloat("_Smoothness", 0.52f);
            if (brassMat.HasProperty("_EmissionColor")) { brassMat.EnableKeyword("_EMISSION"); brassMat.SetColor("_EmissionColor", new Color(0.14f, 0.10f, 0.042f, 1f)); }
            _ownedMats.Add(brassMat);

            _pedestalRoot = new GameObject("Stage_StorybookPedestalBase");
            _pedestalRoot.transform.SetParent(_stageRoot, false);
            _pedestalRoot.transform.localPosition = Vector3.zero;
            _pedestalRoot.transform.localRotation = Quaternion.identity;
            _pedestalRoot.transform.localScale = Vector3.one;

            // 1. Upper Front-Round / Back-Square Tiered Walnut Plinth Skirt hugging the stage deck underside cleanly
            Mesh upperSkirt = BuildFrontRoundBackSquarePrism("Pedestal_UpperSkirt", halfW: 15.1f, backZ: 11.4f, frontArcRadius: 14.35f, arcCenterZ: -1.35f, yTop: DeckJoinY, yBot: UpperPlinthBotY, topScale: 1.0f, botScale: 0.945f);
            _ownedMeshes.Add(upperSkirt);
            AddPart("Plinth_UpperWalnut", _pedestalRoot.transform, upperSkirt, walnutMat, Vector3.zero, Vector3.one, addCollider: true);

            // Brushed antique brass molding fillet wrapping the upper seam
            Mesh brassUpperTrim = BuildFrontRoundBackSquarePrism("Pedestal_BrassUpperBand", halfW: 15.25f, backZ: 11.55f, frontArcRadius: 14.52f, arcCenterZ: -1.35f, yTop: -1.32f, yBot: -1.56f, topScale: 1.0f, botScale: 0.995f);
            _ownedMeshes.Add(brassUpperTrim);
            AddPart("Plinth_BrassBandTop", _pedestalRoot.transform, brassUpperTrim, brassMat, Vector3.zero, Vector3.one, addCollider: false);

            // 2. Stepped-In Dark Oak Music-Box Under-Tray + Lower Brass Accent Trim
            Mesh stepTray = BuildFrontRoundBackSquarePrism("Pedestal_StepTray", halfW: 12.6f, backZ: 9.6f, frontArcRadius: 12.0f, arcCenterZ: -1.25f, yTop: UpperPlinthBotY + 0.08f, yBot: StepTrayBotY, topScale: 1.0f, botScale: 0.86f);
            _ownedMeshes.Add(stepTray);
            AddPart("Plinth_StepDarkOak", _pedestalRoot.transform, stepTray, darkOakMat, Vector3.zero, Vector3.one, addCollider: false);

            Mesh brassMidTrim = BuildFrontRoundBackSquarePrism("Pedestal_BrassMidBand", halfW: 12.75f, backZ: 9.75f, frontArcRadius: 12.18f, arcCenterZ: -1.25f, yTop: UpperPlinthBotY - 0.04f, yBot: UpperPlinthBotY - 0.24f, topScale: 1.0f, botScale: 0.99f);
            _ownedMeshes.Add(brassMidTrim);
            AddPart("Plinth_BrassBandMid", _pedestalRoot.transform, brassMidTrim, brassMat, Vector3.zero, Vector3.one, addCollider: false);

            // 4 Sculpted Diagonal Architectural Walnut Strut Brackets bracing the central drum seamlessly into the under-tray!
            Mesh corbelMesh = BuildOctagonColumnMesh("Pedestal_StrutBracket", rTop: 0.72f, rBot: 0.90f, height: 1.0f, sides: 6);
            _ownedMeshes.Add(corbelMesh);
            for (int i = 0; i < 4; i++)
            {
                float a = (i * 90f + 45f) * Mathf.Deg2Rad;
                Vector3 topAnchor = new Vector3(Mathf.Cos(a) * 8.2f, StepTrayBotY + 0.55f, -0.4f + Mathf.Sin(a) * 7.8f);
                Vector3 botAnchor = new Vector3(Mathf.Cos(a) * 5.2f, StepTrayBotY - 2.35f, -0.4f + Mathf.Sin(a) * 5.2f);
                Vector3 dir = botAnchor - topAnchor;
                var brace = AddPart($"StrutBracket_{i}", _pedestalRoot.transform, corbelMesh, walnutMat, topAnchor, new Vector3(1f, dir.magnitude, 1f), addCollider: false);
                brace.transform.localRotation = Quaternion.FromToRotation(Vector3.down, dir.normalized);
            }

            // 3. Dynamic Telescopic Central Fluted Pedestal Column (origin at StepTrayBotY, unit height = 1.0 downward -> scaled in SyncToGround!)
            _dynamicColumnRoot = new GameObject("Pedestal_DynamicColumn").transform;
            _dynamicColumnRoot.SetParent(_pedestalRoot.transform, false);
            _dynamicColumnRoot.localPosition = new Vector3(0f, StepTrayBotY + 0.12f, -0.4f);

            Mesh centralDrum = BuildOctagonColumnMesh("Pedestal_CentralDrum", rTop: 5.8f, rBot: 6.4f, height: 1.0f, sides: 12);
            _ownedMeshes.Add(centralDrum);
            AddPart("CentralDrumWalnut", _dynamicColumnRoot, centralDrum, walnutMat, Vector3.zero, Vector3.one, addCollider: false);

            // 8 Vertical Fluted Antique-Brass Trim Ribs around the central museum column
            Mesh fluteRib = BuildOctagonColumnMesh("Pedestal_BrassFlute", rTop: 0.24f, rBot: 0.26f, height: 1.0f, sides: 6);
            _ownedMeshes.Add(fluteRib);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 2f / 8f + Mathf.PI * 0.125f;
                Vector3 rp = new Vector3(Mathf.Cos(a) * 6.08f, 0f, Mathf.Sin(a) * 6.08f);
                AddPart($"BrassFlute_{i}", _dynamicColumnRoot, fluteRib, brassMat, rp, Vector3.one, addCollider: false);
            }

            // 4. Wide Grounded Circular/Octagonal Walnut + Brass Turntable Floor Plinth (positioned flush on floor y=0 in SyncToGround!)
            _floorPlinthRoot = new GameObject("Pedestal_GroundedFloorPlinth").transform;
            _floorPlinthRoot.SetParent(_pedestalRoot.transform, false);
            _floorPlinthRoot.localPosition = new Vector3(0f, -11.5f, -0.4f);

            // Upper collar cap connecting column cleanly to floor plinth
            Mesh footCollar = BuildOctagonColumnMesh("Pedestal_FootCollar", rTop: 7.4f, rBot: 9.2f, height: 1.25f, sides: 16);
            _ownedMeshes.Add(footCollar);
            AddPart("FootCollarWalnut", _floorPlinthRoot, footCollar, walnutMat, new Vector3(0f, 2.20f, 0f), Vector3.one, addCollider: false);

            // Wide heavy dark-oak grounded turntable base disc resting solidly on the floor
            Mesh baseDisc = BuildOctagonColumnMesh("Pedestal_FloorBaseDisc", rTop: 11.4f, rBot: 12.2f, height: 1.05f, sides: 24);
            _ownedMeshes.Add(baseDisc);
            AddPart("FloorBaseDarkOak", _floorPlinthRoot, baseDisc, darkOakMat, new Vector3(0f, 1.05f, 0f), Vector3.one, addCollider: false);

            // Gleaming brushed antique-brass rim ring around the floor base
            Mesh baseBrassRim = BuildOctagonColumnMesh("Pedestal_FloorBrassRim", rTop: 11.65f, rBot: 11.80f, height: 0.28f, sides: 24);
            _ownedMeshes.Add(baseBrassRim);
            AddPart("FloorBrassTrim", _floorPlinthRoot, baseBrassRim, brassMat, new Vector3(0f, 1.12f, 0f), Vector3.one, addCollider: false);

            // 4 Carved Splayed Buttress Feet at 45° corners anchoring the drum onto the circular floor disc
            Mesh footMesh = BuildOctagonColumnMesh("Pedestal_ButtressFoot", rTop: 1.1f, rBot: 1.5f, height: 2.3f, sides: 6);
            _ownedMeshes.Add(footMesh);
            for (int i = 0; i < 4; i++)
            {
                float a = (i * 90f + 45f) * Mathf.Deg2Rad;
                Vector3 fp = new Vector3(Mathf.Cos(a) * 8.2f, 2.55f, Mathf.Sin(a) * 8.2f);
                var ft = AddPart($"ButtressFoot_{i}", _floorPlinthRoot, footMesh, darkOakMat, fp, Vector3.one, addCollider: false);
                ft.transform.localRotation = Quaternion.Euler(Mathf.Sin(a) * 18f, 0f, -Mathf.Cos(a) * 18f);
            }
        }

        public void SyncToGround(StageScaleMode mode)
        {
            if (_pedestalRoot == null || _stageRoot == null) return;
            _pedestalRoot.SetActive(true);

            float s = Mathf.Max(0.01f, _stageRoot.lossyScale.x);
            float stageWorldY = _stageRoot.position.y;
            float trayWorldY = stageWorldY + (StepTrayBotY + 0.12f) * s;

            // In VR Diorama tabletop mode (stageWorldY ~ 0.78m), seat the floor plinth 100% flush on real floor worldY = 0!
            // In PC gallery mode (where stage apron sits near y=0), extend a dignified architectural pedestal 0.62m downward so the theatre never looks chopped off!
            float targetFloorWorldY = XRSettings.isDeviceActive
                ? 0f
                : Mathf.Min(0f, stageWorldY - 0.66f * (mode == StageScaleMode.DioramaTable ? 1f : 4.2f));

            float floorLocalY = (targetFloorWorldY - stageWorldY) / s;
            float columnHeightStage = Mathf.Max(1.6f, (StepTrayBotY + 0.12f) - (floorLocalY + 1.15f));

            if (_dynamicColumnRoot != null)
            {
                _dynamicColumnRoot.localPosition = new Vector3(0f, StepTrayBotY + 0.12f, -0.4f);
                _dynamicColumnRoot.localScale = new Vector3(1f, columnHeightStage, 1f);
            }
            if (_floorPlinthRoot != null)
            {
                _floorPlinthRoot.localPosition = new Vector3(0f, floorLocalY, -0.4f);
            }
        }

        private static GameObject AddPart(string n, Transform parent, Mesh mesh, Material mat, Vector3 lPos, Vector3 lScale, bool addCollider)
        {
            var go = new GameObject(n);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = lPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = lScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
            mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            if (addCollider)
            {
                var bc = go.AddComponent<BoxCollider>();
                bc.center = mesh.bounds.center;
                bc.size = mesh.bounds.size;
            }
            return go;
        }

        /// <summary>
        /// Builds a clean tapered "前圆后方" (curved front apron + rectangular rear stage) prism matching the v24 miniature theatre footprint!
        /// </summary>
        private static Mesh BuildFrontRoundBackSquarePrism(
            string name, float halfW, float backZ, float frontArcRadius, float arcCenterZ,
            float yTop, float yBot, float topScale, float botScale)
        {
            // Outline perimeter CCW in XZ plane (looking from +Y):
            // Back-right -> Back-left -> Front-left shoulder -> Curved semicircular front arc -> Front-right shoulder
            var ringXZ = new List<Vector2>(32);
            ringXZ.Add(new Vector2( halfW, backZ));
            ringXZ.Add(new Vector2(-halfW, backZ));
            ringXZ.Add(new Vector2(-halfW, arcCenterZ));

            const int arcSegs = 20;
            for (int i = 0; i <= arcSegs; i++)
            {
                // Angle from PI (-X) through 1.5*PI (-Z front!) to 2*PI (+X)
                float a = Mathf.Lerp(Mathf.PI, Mathf.PI * 2f, (float)i / arcSegs);
                float px = Mathf.Cos(a) * frontArcRadius;
                float pz = arcCenterZ + Mathf.Sin(a) * (frontArcRadius * 0.88f);
                ringXZ.Add(new Vector2(px, pz));
            }
            ringXZ.Add(new Vector2(halfW, arcCenterZ));

            int n = ringXZ.Count;
            var verts = new List<Vector3>(n * 8);
            var norms = new List<Vector3>(n * 8);
            var uvs = new List<Vector2>(n * 8);
            var tris = new List<int>(n * 12);

            Vector2 centerXZ = new Vector2(0f, (backZ + (arcCenterZ - frontArcRadius * 0.88f)) * 0.5f);

            // Side wall quads
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Vector2 p0 = centerXZ + (ringXZ[i] - centerXZ) * topScale;
                Vector2 p1 = centerXZ + (ringXZ[j] - centerXZ) * topScale;
                Vector2 q0 = centerXZ + (ringXZ[i] - centerXZ) * botScale;
                Vector2 q1 = centerXZ + (ringXZ[j] - centerXZ) * botScale;

                Vector3 v0 = new Vector3(p0.x, yTop, p0.y);
                Vector3 v1 = new Vector3(p1.x, yTop, p1.y);
                Vector3 v2 = new Vector3(q1.x, yBot, q1.y);
                Vector3 v3 = new Vector3(q0.x, yBot, q0.y);

                Vector3 norm = Vector3.Cross(v3 - v0, v1 - v0).normalized;
                int bIdx = verts.Count;
                verts.Add(v0); verts.Add(v1); verts.Add(v2); verts.Add(v3);
                norms.Add(norm); norms.Add(norm); norms.Add(norm); norms.Add(norm);
                float u0 = (float)i / n * 4f, u1 = (float)(i + 1) / n * 4f;
                uvs.Add(new Vector2(u0, 1f)); uvs.Add(new Vector2(u1, 1f));
                uvs.Add(new Vector2(u1, 0f)); uvs.Add(new Vector2(u0, 0f));

                tris.Add(bIdx); tris.Add(bIdx + 3); tris.Add(bIdx + 2);
                tris.Add(bIdx); tris.Add(bIdx + 2); tris.Add(bIdx + 1);
            }

            // Bottom & Top caps
            int topCenter = verts.Count;
            verts.Add(new Vector3(centerXZ.x, yTop, centerXZ.y));
            norms.Add(Vector3.up);
            uvs.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i < n; i++)
            {
                Vector2 p = centerXZ + (ringXZ[i] - centerXZ) * topScale;
                verts.Add(new Vector3(p.x, yTop, p.y));
                norms.Add(Vector3.up);
                uvs.Add(new Vector2(p.x / 30f + 0.5f, p.y / 30f + 0.5f));
            }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                tris.Add(topCenter); tris.Add(topCenter + 1 + j); tris.Add(topCenter + 1 + i);
            }

            int botCenter = verts.Count;
            verts.Add(new Vector3(centerXZ.x, yBot, centerXZ.y));
            norms.Add(Vector3.down);
            uvs.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i < n; i++)
            {
                Vector2 q = centerXZ + (ringXZ[i] - centerXZ) * botScale;
                verts.Add(new Vector3(q.x, yBot, q.y));
                norms.Add(Vector3.down);
                uvs.Add(new Vector2(q.x / 30f + 0.5f, q.y / 30f + 0.5f));
            }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                tris.Add(botCenter); tris.Add(botCenter + 1 + i); tris.Add(botCenter + 1 + j);
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Builds a tapered faceted cylinder/column descending from y=0 down to y=-height.
        /// </summary>
        private static Mesh BuildOctagonColumnMesh(string name, float rTop, float rBot, float height, int sides)
        {
            var verts = new List<Vector3>(sides * 6 + 4);
            var norms = new List<Vector3>(sides * 6 + 4);
            var uvs = new List<Vector2>(sides * 6 + 4);
            var tris = new List<int>(sides * 12);

            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides;
                float a1 = (i + 1) * Mathf.PI * 2f / sides;
                float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0);
                float c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);

                Vector3 v0 = new Vector3(c0 * rTop, 0f, s0 * rTop);
                Vector3 v1 = new Vector3(c1 * rTop, 0f, s1 * rTop);
                Vector3 v2 = new Vector3(c1 * rBot, -height, s1 * rBot);
                Vector3 v3 = new Vector3(c0 * rBot, -height, s0 * rBot);
                Vector3 n = Vector3.Cross(v1 - v0, v3 - v0).normalized;

                int bIdx = verts.Count;
                verts.Add(v0); verts.Add(v1); verts.Add(v2); verts.Add(v3);
                norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
                uvs.Add(new Vector2((float)i / sides * 2f, 1f));
                uvs.Add(new Vector2((float)(i + 1) / sides * 2f, 1f));
                uvs.Add(new Vector2((float)(i + 1) / sides * 2f, 0f));
                uvs.Add(new Vector2((float)i / sides * 2f, 0f));

                tris.Add(bIdx); tris.Add(bIdx + 1); tris.Add(bIdx + 2);
                tris.Add(bIdx); tris.Add(bIdx + 2); tris.Add(bIdx + 3);
            }

            // Top & bottom caps
            int tc = verts.Count;
            verts.Add(Vector3.zero); norms.Add(Vector3.up); uvs.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                verts.Add(new Vector3(Mathf.Cos(a) * rTop, 0f, Mathf.Sin(a) * rTop));
                norms.Add(Vector3.up); uvs.Add(new Vector2(Mathf.Cos(a) * 0.5f + 0.5f, Mathf.Sin(a) * 0.5f + 0.5f));
            }
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                tris.Add(tc); tris.Add(tc + 1 + j); tris.Add(tc + 1 + i);
            }

            int bc = verts.Count;
            verts.Add(new Vector3(0f, -height, 0f)); norms.Add(Vector3.down); uvs.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                verts.Add(new Vector3(Mathf.Cos(a) * rBot, -height, Mathf.Sin(a) * rBot));
                norms.Add(Vector3.down); uvs.Add(new Vector2(Mathf.Cos(a) * 0.5f + 0.5f, Mathf.Sin(a) * 0.5f + 0.5f));
            }
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                tris.Add(bc); tris.Add(bc + 1 + i); tris.Add(bc + 1 + j);
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
