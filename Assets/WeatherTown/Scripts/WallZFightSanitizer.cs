using System;
using System.Collections.Generic;
using UnityEngine;

namespace WeatherTown
{
    /// <summary>
    /// Non-destructive runtime coplanar wall Z-fighting sanitizer.
    /// Eliminates exact 0.000000-separation two-material wall overlaps on hero open-cutaway buildings
    /// (B01 red art studio, A01 umbrella workshop, C01 paper workshop) and theatre proscenium/stagebox
    /// brass trims WITHOUT modifying any scene file, MeshCollider, v16/v17/v24 baseline, or V43_RearFix asset.
    /// </summary>
    public static class WallZFightSanitizer
    {
        private const float TargetWallInsetStage = 0.022f;
        private const float MaxDetectSepStage = 0.012f;
        private const float MaxSignedOutwardStage = 0.0025f;
        private const float MinNormalDot = 0.94f;

        private static readonly HashSet<int> SanitizedTransformIds = new HashSet<int>();

        private struct TriInfo
        {
            public int i0, i1, i2;
            public Vector3 normal;
            public Vector3 centroid;
            public float planeD;
            public Vector3 bmin;
            public Vector3 bmax;
        }

        private struct PushDir
        {
            public Vector3 dir;
            public float amount;
        }

        public static int ApplyAll(Transform stageRoot)
        {
            if (stageRoot == null) return 0;

            int fixedMeshes = 0;
            int totalMovedVerts = 0;

            var filters = stageRoot.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf == null) continue;
                string goName = mf.gameObject.name;
                if (!IsBuildingCandidate(goName)) continue;

                Mesh srcMesh = mf.sharedMesh;
                if (srcMesh == null || !srcMesh.isReadable) continue;
                if (srcMesh.name.StartsWith("ZClean_", StringComparison.Ordinal)) continue;
                if (srcMesh.subMeshCount < 2) continue;

                MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                if (mr == null) continue;
                Material[] mats = mr.sharedMaterials;
                if (mats == null || mats.Length < 2) continue;

                int moved = TrySanitizeBuildingMesh(stageRoot, mf, srcMesh, mats);
                if (moved > 0)
                {
                    fixedMeshes++;
                    totalMovedVerts += moved;
                }
            }

            int fixedTrims = FixCoplanarTheatreBrassTrims(stageRoot);
            if (fixedMeshes > 0 || fixedTrims > 0)
            {
                Debug.Log($"[WallZFightSanitizer] Sanitized {fixedMeshes} building meshes ({totalMovedVerts} recessed coplanar verts) + {fixedTrims} theatre brass trims.");
            }
            return fixedMeshes + fixedTrims;
        }

        private static bool IsBuildingCandidate(string goName)
        {
            if (string.IsNullOrEmpty(goName)) return false;
            return goName.StartsWith("RevealBld_", StringComparison.Ordinal) ||
                   goName.StartsWith("06a_Building_", StringComparison.Ordinal) ||
                   goName.StartsWith("06b_Building_", StringComparison.Ordinal) ||
                   goName.StartsWith("06c_Building_", StringComparison.Ordinal);
        }

        private static bool IsWallMaterial(string matName)
        {
            return !string.IsNullOrEmpty(matName) &&
                   matName.StartsWith("Wall_", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsRecessableInteriorOrSlabMaterial(string matName)
        {
            if (string.IsNullOrEmpty(matName)) return false;
            return matName.StartsWith("Timber_Worn_Walnut", StringComparison.OrdinalIgnoreCase) ||
                   matName.StartsWith("Timber_Dark_Blue_Oak_Trim", StringComparison.OrdinalIgnoreCase) ||
                   matName.StartsWith("Masonry_Warm_Slate", StringComparison.OrdinalIgnoreCase);
        }

        private static int TrySanitizeBuildingMesh(Transform stageRoot, MeshFilter mf, Mesh srcMesh, Material[] mats)
        {
            var wallSubs = new List<int>(2);
            var otherSubs = new List<int>(4);
            int subCount = Mathf.Min(srcMesh.subMeshCount, mats.Length);
            for (int s = 0; s < subCount; s++)
            {
                Material m = mats[s];
                if (m == null) continue;
                string mn = m.name;
                if (IsWallMaterial(mn)) wallSubs.Add(s);
                else if (IsRecessableInteriorOrSlabMaterial(mn)) otherSubs.Add(s);
            }
            if (wallSubs.Count == 0 || otherSubs.Count == 0) return 0;

            Vector3[] localVerts = srcMesh.vertices;
            if (localVerts == null || localVerts.Length == 0) return 0;

            // Compute transforms into StageRoot space (invariant to stageRoot's diorama world scale)
            Matrix4x4 toStage = stageRoot.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            if (toStage.lossyScale.sqrMagnitude < 1e-4f)
            {
                // Fallback if called while hidden/zero-scaled: use identity local coordinates
                toStage = Matrix4x4.identity;
            }
            Matrix4x4 stageToLocal = toStage.inverse;

            Vector3[] stageVerts = new Vector3[localVerts.Length];
            for (int vi = 0; vi < localVerts.Length; vi++)
            {
                stageVerts[vi] = toStage.MultiplyPoint3x4(localVerts[vi]);
            }

            var wallTris = CollectSubmeshTris(srcMesh, stageVerts, wallSubs, 0.005f);
            if (wallTris.Count == 0) return 0;
            var otherTris = CollectSubmeshTris(srcMesh, stageVerts, otherSubs, 0.0005f);
            if (otherTris.Count == 0) return 0;

            var vertPushes = new Dictionary<int, List<PushDir>>(128);

            for (int oi = 0; oi < otherTris.Count; oi++)
            {
                TriInfo o = otherTris[oi];
                for (int wi = 0; wi < wallTris.Count; wi++)
                {
                    TriInfo w = wallTris[wi];
                    if (Vector3.Dot(o.normal, w.normal) <= MinNormalDot) continue;

                    float signed = Vector3.Dot(o.centroid, w.normal) - w.planeD;
                    if (Mathf.Abs(signed) >= MaxDetectSepStage || signed > MaxSignedOutwardStage) continue;

                    // Quick 3D AABB overlap reject
                    if (o.bmax.x < w.bmin.x - MaxDetectSepStage || o.bmin.x > w.bmax.x + MaxDetectSepStage ||
                        o.bmax.y < w.bmin.y - MaxDetectSepStage || o.bmin.y > w.bmax.y + MaxDetectSepStage ||
                        o.bmax.z < w.bmin.z - MaxDetectSepStage || o.bmin.z > w.bmax.z + MaxDetectSepStage)
                    {
                        continue;
                    }

                    // Require genuine 2D surface overlap (not a 1D touching edge or corner)
                    float ex = Mathf.Min(o.bmax.x, w.bmax.x) - Mathf.Max(o.bmin.x, w.bmin.x);
                    float ey = Mathf.Min(o.bmax.y, w.bmax.y) - Mathf.Max(o.bmin.y, w.bmin.y);
                    float ez = Mathf.Min(o.bmax.z, w.bmax.z) - Mathf.Max(o.bmin.z, w.bmin.z);
                    int largeAxes = (ex > 0.008f ? 1 : 0) + (ey > 0.008f ? 1 : 0) + (ez > 0.008f ? 1 : 0);
                    if (largeAxes < 2) continue;

                    // Skip invisible downward-facing underside faces on every building (regardless of terrace elevation)
                    Vector3 nw = w.normal;
                    if (nw.y < -0.95f) continue;

                    float push;
                    float absNy = Mathf.Abs(nw.y);
                    if (absNy > 0.25f && absNy < 0.92f)
                    {
                        // Beveled floor/beam edge: recess strictly in XZ so floor Y elevation stays dead flat
                        Vector3 hn = new Vector3(nw.x, 0f, nw.z);
                        float hl = hn.magnitude;
                        if (hl > 0.1f)
                        {
                            nw = hn / hl;
                            push = Mathf.Max(0f, TargetWallInsetStage + signed / Mathf.Max(hl, 0.5f));
                        }
                        else
                        {
                            push = Mathf.Max(0f, TargetWallInsetStage + signed);
                        }
                    }
                    else
                    {
                        push = Mathf.Max(0f, TargetWallInsetStage + signed);
                    }

                    if (push <= 1e-5f) continue;

                    AccumulateVertexPush(vertPushes, o.i0, nw, push);
                    AccumulateVertexPush(vertPushes, o.i1, nw, push);
                    AccumulateVertexPush(vertPushes, o.i2, nw, push);
                }
            }

            if (vertPushes.Count == 0) return 0;

            Mesh cleanMesh = UnityEngine.Object.Instantiate(srcMesh);
            cleanMesh.name = "ZClean_" + srcMesh.name;
            if (!Application.isPlaying)
            {
                cleanMesh.hideFlags = HideFlags.DontSave;
            }

            foreach (var kv in vertPushes)
            {
                Vector3 dispStage = Vector3.zero;
                List<PushDir> dirs = kv.Value;
                for (int k = 0; k < dirs.Count; k++)
                {
                    dispStage -= dirs[k].dir * dirs[k].amount;
                }
                localVerts[kv.Key] += stageToLocal.MultiplyVector(dispStage);
            }

            cleanMesh.vertices = localVerts;
            cleanMesh.RecalculateBounds();
            mf.sharedMesh = cleanMesh;
            return vertPushes.Count;
        }

        private static List<TriInfo> CollectSubmeshTris(Mesh mesh, Vector3[] stageVerts, List<int> subIndices, float minArea)
        {
            var list = new List<TriInfo>(256);
            for (int si = 0; si < subIndices.Count; si++)
            {
                int[] tris = mesh.GetTriangles(subIndices[si]);
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    int i0 = tris[t];
                    int i1 = tris[t + 1];
                    int i2 = tris[t + 2];
                    Vector3 v0 = stageVerts[i0];
                    Vector3 v1 = stageVerts[i1];
                    Vector3 v2 = stageVerts[i2];
                    Vector3 cr = Vector3.Cross(v1 - v0, v2 - v0);
                    float mag = cr.magnitude;
                    float area = mag * 0.5f;
                    if (area <= minArea || mag <= 1e-7f) continue;

                    Vector3 n = cr / mag;
                    Vector3 bmin = Vector3.Min(Vector3.Min(v0, v1), v2);
                    Vector3 bmax = Vector3.Max(Vector3.Max(v0, v1), v2);
                    list.Add(new TriInfo
                    {
                        i0 = i0,
                        i1 = i1,
                        i2 = i2,
                        normal = n,
                        centroid = (v0 + v1 + v2) * (1f / 3f),
                        planeD = Vector3.Dot(n, v0),
                        bmin = bmin,
                        bmax = bmax,
                    });
                }
            }
            return list;
        }

        private static void AccumulateVertexPush(Dictionary<int, List<PushDir>> map, int vi, Vector3 dir, float amount)
        {
            if (!map.TryGetValue(vi, out var lst))
            {
                lst = new List<PushDir>(2);
                map[vi] = lst;
            }
            for (int i = 0; i < lst.Count; i++)
            {
                if (Vector3.Dot(lst[i].dir, dir) > 0.85f)
                {
                    if (amount > lst[i].amount)
                    {
                        var pd = lst[i];
                        pd.amount = amount;
                        lst[i] = pd;
                    }
                    return;
                }
            }
            lst.Add(new PushDir { dir = dir, amount = amount });
        }

        private static int FixCoplanarTheatreBrassTrims(Transform stageRoot)
        {
            Transform v40 = stageRoot.Find("V40_Theatre_Architecture");
            if (v40 == null) return 0;

            int count = 0;
            foreach (Transform tf in v40.GetComponentsInChildren<Transform>(true))
            {
                if (tf == null) continue;
                int id = tf.GetInstanceID();
                if (SanitizedTransformIds.Contains(id)) continue;

                string n = tf.name;
                if (n == "Proscenium_BrassWaistBand_West" || n == "Proscenium_BrassWaistBand_East" ||
                    n == "StageBox_FrontEarBrass_West" || n == "StageBox_FrontEarBrass_East")
                {
                    Vector3 s = tf.localScale;
                    s.z += 0.028f;
                    tf.localScale = s;
                    SanitizedTransformIds.Add(id);
                    count++;
                }
                else if (n == "StageBox_SideBrassBelt_West" || n == "StageBox_SideBrassBelt_East")
                {
                    Vector3 s = tf.localScale;
                    s.x += 0.028f;
                    tf.localScale = s;
                    SanitizedTransformIds.Add(id);
                    count++;
                }
            }
            return count;
        }
    }
}
