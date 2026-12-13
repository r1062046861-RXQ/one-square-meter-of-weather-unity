using UnityEngine;

namespace WeatherTown
{
    public enum StagePivotKind
    {
        BottomCenter = 0,
        HandleBottom = 1,
        Center = 2
    }

    public static class StagePivotNormalizer
    {
        public static Transform EnsurePivot(Transform stageRoot, Transform target, StagePivotKind kind)
        {
            if (target == null) return null;

            string pivotName = $"Pivot_{target.name}";
            if (target.parent != null && target.parent.name == pivotName)
            {
                return target.parent;
            }

            var mf = target.GetComponent<MeshFilter>();
            var mr = target.GetComponent<MeshRenderer>();
            Vector3 pivotWorldPos;

            if (mf != null && mf.sharedMesh != null)
            {
                Bounds refBounds = mf.sharedMesh.bounds;
                Vector3 localAnchor = refBounds.center;
                if (kind == StagePivotKind.BottomCenter)
                {
                    localAnchor.y = refBounds.min.y;
                }
                else if (kind == StagePivotKind.HandleBottom)
                {
                    localAnchor.y = refBounds.min.y + 0.25f;
                }
                pivotWorldPos = target.TransformPoint(localAnchor);
            }
            else if (mr != null)
            {
                Bounds refBounds = mr.bounds;
                Vector3 worldAnchor = refBounds.center;
                if (kind == StagePivotKind.BottomCenter)
                {
                    worldAnchor.y = refBounds.min.y;
                }
                else if (kind == StagePivotKind.HandleBottom)
                {
                    worldAnchor.y = refBounds.min.y + 0.25f * (stageRoot != null ? stageRoot.lossyScale.y : 1f);
                }
                pivotWorldPos = worldAnchor;
            }
            else
            {
                pivotWorldPos = target.position;
            }

            Transform origParent = target.parent;
            var pivotGo = new GameObject(pivotName);
            pivotGo.transform.SetParent(origParent, false);
            pivotGo.transform.position = pivotWorldPos;
            pivotGo.transform.rotation = stageRoot != null ? stageRoot.rotation : Quaternion.identity;
            pivotGo.transform.localScale = Vector3.one;

            target.SetParent(pivotGo.transform, true);

            return pivotGo.transform;
        }

        public static Vector3 StageLocalPosition(Transform stageRoot, Transform node)
        {
            if (node == null) return Vector3.zero;
            if (stageRoot == null) return node.localPosition;
            return stageRoot.InverseTransformPoint(node.position);
        }

        public static void SetStageLocalPosition(Transform stageRoot, Transform node, Vector3 stageLocalPos)
        {
            if (node == null) return;
            if (stageRoot == null)
            {
                node.localPosition = stageLocalPos;
                return;
            }
            if (node.parent == stageRoot)
            {
                node.localPosition = stageLocalPos;
            }
            else
            {
                Vector3 worldPos = stageRoot.TransformPoint(stageLocalPos);
                node.position = worldPos;
            }
        }

        public static Vector3 GetBoundsFrontCenterLocal(Transform stageRoot, Transform target, float desiredLocalY, float frontZPad = 0.06f)
        {
            if (target == null || stageRoot == null) return new Vector3(0.099f, desiredLocalY, 7.788f);

            var mf = target.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                Bounds b = mf.sharedMesh.bounds;
                Vector3 minPt = b.min;
                Vector3 maxPt = b.max;
                float minZ = float.MaxValue;
                float sumX = 0f;
                int count = 0;

                for (int ix = 0; ix <= 1; ix++)
                for (int iy = 0; iy <= 1; iy++)
                for (int iz = 0; iz <= 1; iz++)
                {
                    Vector3 corner = new Vector3(
                        ix == 0 ? minPt.x : maxPt.x,
                        iy == 0 ? minPt.y : maxPt.y,
                        iz == 0 ? minPt.z : maxPt.z
                    );
                    Vector3 sLocal = stageRoot.InverseTransformPoint(target.TransformPoint(corner));
                    if (sLocal.z < minZ) minZ = sLocal.z;
                    sumX += sLocal.x;
                    count++;
                }

                float centerX = sumX / Mathf.Max(1, count);
                return new Vector3(centerX, desiredLocalY, minZ - frontZPad);
            }

            var mr = target.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                Bounds wb = mr.bounds;
                Vector3 sMin = stageRoot.InverseTransformPoint(wb.min);
                Vector3 sCenter = stageRoot.InverseTransformPoint(wb.center);
                return new Vector3(sCenter.x, desiredLocalY, sMin.z - frontZPad);
            }

            return new Vector3(0.099f, desiredLocalY, 7.788f);
        }
    }
}
