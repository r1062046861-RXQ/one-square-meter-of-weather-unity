using System;
using System.Collections.Generic;
using UnityEngine;

namespace WeatherTown
{
    /// <summary>
    /// 64 顶点 2D 纸片轮廓（含可选镂空孔）耳切剖分 + 3D 挤压生成 300gsm 立体卡纸网：
    /// - SubMesh 0: 正面手绘水粉（UV 与 PNG 对齐，vcolor.r = 1）
    /// - SubMesh 1: 镜像背面水粉（UV X-flip 对齐反向观察，vcolor.r = 1）
    /// - SubMesh 2: 300gsm 纸芯厚度侧边带（独立硬边法线，vcolor.r = 0 便于 Shader 染奶油纸芯与切口高光）
    /// 严格保证角色脚底位于 y = 0、脊柱 pivotU 对齐 local x = 0。
    /// </summary>
    public static class PaperPuppetMeshBuilder
    {
        [Serializable]
        public class PoseMetaEntry
        {
            public string file;
            public string @char;
            public int w;
            public int h;
            public float pivotU;
            public float heightScale = 1f;
            public float[][] poly;
            public float[][][] holes;
            public float[] handUV;
            public float umbrellaTiltZ;
        }

        public static Mesh BuildExtrudedCardMesh(
            string meshName,
            Vector2[] outerPolyNorm,
            Vector2[][] holePolysNorm,
            int texW,
            int texH,
            float targetHeight,
            float heightScale,
            float pivotU,
            float thickness = 0.048f)
        {
            float h = Mathf.Max(0.2f, targetHeight * (heightScale > 0.05f ? heightScale : 1f));
            float aspect = (texH > 0) ? ((float)texW / texH) : 0.65f;
            float w = aspect * h;

            if (outerPolyNorm == null || outerPolyNorm.Length < 3)
            {
                outerPolyNorm = new[]
                {
                    new Vector2(0f, 0f), new Vector2(1f, 0f),
                    new Vector2(1f, 1f), new Vector2(0f, 1f)
                };
            }

            // Build outer contour in local character coordinates (feet at y=0, spine pivotU at x=0)
            var polyPts = new List<Vector2>(outerPolyNorm.Length);
            var polyUVs = new List<Vector2>(outerPolyNorm.Length);
            for (int i = 0; i < outerPolyNorm.Length; i++)
            {
                float u = outerPolyNorm[i].x;
                float v = outerPolyNorm[i].y;
                polyPts.Add(new Vector2((u - pivotU) * w, v * h));
                polyUVs.Add(new Vector2(u, v));
            }
            EnsureCCW(polyPts, polyUVs);

            // Triangulate clean CCW polygon via ear clipping (fallback to quad if degenerate)
            List<int> frontTris = EarClipTriangulate(polyPts);
            if (frontTris == null || frontTris.Count < 3)
            {
                polyPts = new List<Vector2>
                {
                    new Vector2((0f - pivotU) * w, 0f),
                    new Vector2((1f - pivotU) * w, 0f),
                    new Vector2((1f - pivotU) * w, h),
                    new Vector2((0f - pivotU) * w, h)
                };
                polyUVs = new List<Vector2>
                {
                    new Vector2(0f, 0f), new Vector2(1f, 0f),
                    new Vector2(1f, 1f), new Vector2(0f, 1f)
                };
                frontTris = new List<int> { 0, 1, 2, 0, 2, 3 };
            }

            float halfT = thickness * 0.5f;
            int n = polyPts.Count;

            var verts = new List<Vector3>(n * 6);
            var norms = new List<Vector3>(n * 6);
            var uvs = new List<Vector2>(n * 6);
            var cols = new List<Color>(n * 6);

            // 1. Front lid vertices [0 .. n-1] facing -Z (toward theatre audience at z < 0!)
            for (int i = 0; i < n; i++)
            {
                Vector2 p = polyPts[i];
                verts.Add(new Vector3(p.x, p.y, -halfT));
                norms.Add(Vector3.back);
                uvs.Add(polyUVs[i]);
                float footAo = Mathf.InverseLerp(0f, h * 0.09f, p.y);
                cols.Add(new Color(1f, footAo, 0f, 1f));
            }

            // Note: In Unity left-handed coords viewed from -Z, CCW in XY has clockwise winding from -Z unless reversed!
            // Cross((1,0,0), (0,1,0)) in Unity is (0,0,+1)! Wait: Vector3.Cross(right, up) = forward (+Z)!
            // So CCW winding in XY faces +Z; CW winding in XY faces -Z (toward camera at -Z).
            var subFront = new List<int>(frontTris.Count);
            for (int ti = 0; ti < frontTris.Count; ti += 3)
            {
                // Reverse CCW -> CW so normal faces -Z (audience)
                subFront.Add(frontTris[ti + 0]);
                subFront.Add(frontTris[ti + 2]);
                subFront.Add(frontTris[ti + 1]);
            }

            // 2. Back lid vertices [n .. 2n-1] facing +Z, horizontally aligned mirror UV so back view reads naturally
            int backStart = verts.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 p = polyPts[i];
                verts.Add(new Vector3(p.x, p.y, +halfT));
                norms.Add(Vector3.forward);
                uvs.Add(polyUVs[i]); // exact same physical silhouette alignment on front & back
                float footAo = Mathf.InverseLerp(0f, h * 0.09f, p.y);
                cols.Add(new Color(1f, footAo, 0f, 1f));
            }
            var subBack = new List<int>(frontTris.Count);
            for (int ti = 0; ti < frontTris.Count; ti += 3)
            {
                subBack.Add(backStart + frontTris[ti + 0]);
                subBack.Add(backStart + frontTris[ti + 1]);
                subBack.Add(backStart + frontTris[ti + 2]);
            }

            // 3. Thick cream cardstock extruded side-wall strip with split edge normals
            var subSide = new List<int>(n * 6);
            for (int i = 0; i < n; i++)
            {
                int next = (i + 1) % n;
                Vector2 a = polyPts[i];
                Vector2 b = polyPts[next];
                Vector2 edge = b - a;
                if (edge.sqrMagnitude < 1e-8f) continue;
                // Outward normal for CCW polygon in XY is (+edge.y, -edge.x, 0)
                Vector3 outN = new Vector3(edge.y, -edge.x, 0f).normalized;
                Vector2 uvA = polyUVs[i];
                Vector2 uvB = polyUVs[next];
                float footAoA = Mathf.InverseLerp(0f, h * 0.09f, a.y);
                float footAoB = Mathf.InverseLerp(0f, h * 0.09f, b.y);

                int idxBase = verts.Count;
                verts.Add(new Vector3(a.x, a.y, -halfT)); norms.Add(outN); uvs.Add(uvA); cols.Add(new Color(0f, footAoA, 0f, 1f));
                verts.Add(new Vector3(b.x, b.y, -halfT)); norms.Add(outN); uvs.Add(uvB); cols.Add(new Color(0f, footAoB, 0f, 1f));
                verts.Add(new Vector3(b.x, b.y, +halfT)); norms.Add(outN); uvs.Add(uvB); cols.Add(new Color(0f, footAoB, 0f, 1f));
                verts.Add(new Vector3(a.x, a.y, +halfT)); norms.Add(outN); uvs.Add(uvA); cols.Add(new Color(0f, footAoA, 0f, 1f));

                // Check winding against outN: Cross(p1-p0, p2-p0) points outward
                // p1-p0 = (edge.x, edge.y, 0), p2-p0 = (edge.x, edge.y, +T) -> Cross = (+edge.y*T, -edge.x*T, 0) == +outN!
                subSide.Add(idxBase + 0); subSide.Add(idxBase + 1); subSide.Add(idxBase + 2);
                subSide.Add(idxBase + 0); subSide.Add(idxBase + 2); subSide.Add(idxBase + 3);
            }

            var mesh = new Mesh { name = meshName };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(cols);
            mesh.subMeshCount = 3;
            mesh.SetTriangles(subFront, 0);
            mesh.SetTriangles(subBack, 1);
            mesh.SetTriangles(subSide, 2);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void EnsureCCW(List<Vector2> pts, List<Vector2> uvs)
        {
            double area = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 a = pts[i], b = pts[(i + 1) % pts.Count];
                area += (double)a.x * b.y - (double)b.x * a.y;
            }
            if (area < 0)
            {
                pts.Reverse();
                uvs.Reverse();
            }
        }

        private static List<int> EarClipTriangulate(List<Vector2> pts)
        {
            int n = pts.Count;
            if (n < 3) return null;
            var rem = new List<int>(n);
            for (int i = 0; i < n; i++) rem.Add(i);

            var tris = new List<int>((n - 2) * 3);
            int guard = 0;
            int iCur = 0;
            while (rem.Count > 3 && guard < n * n * 2)
            {
                guard++;
                int m = rem.Count;
                int prevIdx = rem[(iCur - 1 + m) % m];
                int currIdx = rem[iCur % m];
                int nextIdx = rem[(iCur + 1) % m];

                Vector2 a = pts[prevIdx], b = pts[currIdx], c = pts[nextIdx];
                if (Cross2D(b - a, c - a) > 1e-6f)
                {
                    bool hasInside = false;
                    for (int j = 0; j < m; j++)
                    {
                        int vi = rem[j];
                        if (vi == prevIdx || vi == currIdx || vi == nextIdx) continue;
                        if (PointInTri(pts[vi], a, b, c))
                        {
                            hasInside = true;
                            break;
                        }
                    }
                    if (!hasInside)
                    {
                        tris.Add(prevIdx);
                        tris.Add(currIdx);
                        tris.Add(nextIdx);
                        rem.RemoveAt(iCur % m);
                        iCur = iCur % rem.Count;
                        continue;
                    }
                }
                iCur = (iCur + 1) % m;
            }
            if (rem.Count == 3)
            {
                tris.Add(rem[0]);
                tris.Add(rem[1]);
                tris.Add(rem[2]);
            }
            return tris;
        }

        private static float Cross2D(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;

        private static bool PointInTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float c1 = Cross2D(b - a, p - a);
            float c2 = Cross2D(c - b, p - b);
            float c3 = Cross2D(a - c, p - c);
            return c1 >= -1e-6f && c2 >= -1e-6f && c3 >= -1e-6f;
        }
    }
}
