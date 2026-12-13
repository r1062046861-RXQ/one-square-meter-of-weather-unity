using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace WeatherTown
{
    public static partial class RearAudit
    {
        const string MeshFolder = "Assets/WeatherTown/VR_URP/Meshes";
        public static void ApplyAndShoot()
        {
            Apply();
            Shots();
        }

        public static void Apply()
        {
            var stage = Stage();
            var input = Path.Combine(Output,"model");
            if (!AssetDatabase.IsValidFolder(MeshFolder))
                AssetDatabase.CreateFolder("Assets/WeatherTown/VR_URP","Meshes");
            var pending = new List<(MeshFilter filter, Mesh mesh, string path)>();
            using var data = new BinaryReader(File.OpenRead(Path.Combine(input,"patch.bin")));
            foreach (string line in File.ReadLines(Path.Combine(input,"patch.tsv")))
            {
                var fields = line.Split('\t');
                var tf = stage.Find(fields[0]);
                if (!tf) throw new InvalidDataException(fields[0]);
                int oldCount = int.Parse(fields[1]);
                int count = int.Parse(fields[2]);
                int faces = int.Parse(fields[3]);
                data.BaseStream.Position = long.Parse(fields[4]);
                // The lamps use Unity's shared sphere. Move only their individual transforms.
                if (tf.name.StartsWith("BridgeLantern_"))
                {
                    Vector3 local = tf.name.EndsWith("_0") ? new Vector3(5.378f,3.626f,1.364f) : new Vector3(4.597f,3.626f,3.761f);
                    tf.position = stage.TransformPoint(local);
                    continue;
                }
                var filter = tf.GetComponent<MeshFilter>();
                string key = "V43_RearFix_" + tf.name;
                string path = MeshFolder + "/" + key + ".asset";
                var source = filter.sharedMesh;
                if (source.vertexCount != oldCount && AssetDatabase.GetAssetPath(source) != path)
                    throw new InvalidDataException("Baseline changed " + key);
                Mesh patch = UnityEngine.Object.Instantiate(source);
                patch.name = key;
                var toObject = tf.worldToLocalMatrix * stage.localToWorldMatrix;
                var vertices = new Vector3[count];
                var uv = source.uv;
                var colors = source.colors;
                var normals = source.normals;
                Array.Resize(ref uv,count);
                for (int i=0;i<count;i++)
                {
                    Vector3 point = new Vector3(data.ReadSingle(),data.ReadSingle(),data.ReadSingle());
                    vertices[i] = toObject.MultiplyPoint3x4(point);
                    if (i >= oldCount) uv[i] = new Vector2(point.x + point.z*.45f,point.y + point.z*.67f);
                }
                var triangles = Enumerable.Range(0, source.subMeshCount).Select(i => new List<int>()).ToArray();
                for (int j=0;j<faces;j++)
                {
                    int a=data.ReadInt32(), b=data.ReadInt32(), c=data.ReadInt32(), slot=data.ReadInt32();
                    triangles[slot].Add(a);
                    triangles[slot].Add(b);
                    triangles[slot].Add(c);
                }
                // Drop old indices before shortening a rebuilt slot batch. Otherwise Unity silently
                // keeps the previous vertex buffer when an obsolete triangle references its tail.
                if (count < patch.vertexCount)
                {
                    for (int j=0;j<triangles.Length;j++) patch.SetTriangles(Array.Empty<int>(),j,false);
                }
                patch.vertices = vertices;
                if (patch.vertexCount != count) throw new InvalidDataException("Vertex buffer " + key);
                if (source.uv.Length>0) patch.uv = uv;
                if (colors.Length>0)
                {
                    Array.Resize(ref colors,count);
                    for (int i=oldCount;i<count;i++) colors[i] = Color.white;
                    patch.colors=colors;
                }
                for (int j=0;j<triangles.Length;j++) patch.SetTriangles(triangles[j],j,false);
                if (count>oldCount || tf.name.StartsWith("RevealTerrace_"))
                {
                    patch.RecalculateNormals();
                    var generated = patch.normals;
                    if (normals.Length>=oldCount)
                    {
                        for (int i=0;i<oldCount;i++)
                        {
                            if (Vector3.Dot(normals[i],generated[i]) > -.1f) generated[i] = normals[i];
                        }
                    }
                    patch.normals = generated;
                }
                patch.RecalculateBounds();
                pending.Add((filter,patch,path));
            }
            foreach (var change in pending)
            {
                var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(change.path);
                if (mesh)
                {
                    EditorUtility.CopySerialized(change.mesh,mesh);
                    EditorUtility.SetDirty(mesh);
                    UnityEngine.Object.DestroyImmediate(change.mesh);
                }
                else
                {
                    mesh = change.mesh;
                    AssetDatabase.CreateAsset(mesh,change.path);
                }
                change.filter.sharedMesh = mesh;
                PrefabUtility.RecordPrefabInstancePropertyModifications(change.filter);
                foreach (var c in change.filter.GetComponents<MeshCollider>())
                {
                    c.sharedMesh = null;
                    c.sharedMesh = mesh;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(c);
                }
            }
            AssetDatabase.SaveAssets();
            VR_URP.Editor.V42VrUrpMigrator.SanitizeV43RearFixMeshes();
            EditorSceneManager.MarkSceneDirty(stage.gameObject.scene);
            if (!EditorSceneManager.SaveScene(stage.gameObject.scene)) throw new IOException("Scene save failed.");
            Debug.Log("REAR_APPLIED " + pending.Count);
            Verify();
        }

        const BindingFlags Private = BindingFlags.Instance|BindingFlags.NonPublic;
        static T Field<T>(object item,string key) =>
            (T)item.GetType().GetField(key,Private|BindingFlags.Public).GetValue(item);

        public static void CheckAndShoot()
        {
            VR_URP.Editor.V42VrUrpMigrator.SanitizeV43RearFixMeshes();
            Verify();
            Shots();
        }

        public static void Verify()
        {
            var stage = Stage();
            Export(stage,"after");
            var dir=Path.Combine(Output,"after");
            var reveal=stage.gameObject.AddComponent<StageProgressiveRevealController>();
            reveal.Initialize(stage);
            var items=Field<System.Collections.IList>(reveal,"_items");
            var states=items.Cast<object>().Where(q=>Field<int>(q,"layer")>=6).ToArray();
            var origin=states.Select(q=>stage.worldToLocalMatrix*Field<Transform>(q,"transform").localToWorldMatrix).ToArray();
            var apply=reveal.GetType().GetMethod("ApplyItemProgress",Private);
            using (var file=new StreamWriter(Path.Combine(dir,"reveal.csv")))
            {
                file.WriteLine("name,layer,phase,pivotStageY,pivotDrift,fullMatrixError,upAxisY");
                reveal.HideAllImmediate();
                foreach (float p in new[]{0f,.25f,.5f,.75f,1f})
                {
                    foreach (var item in states) apply.Invoke(reveal,new object[]{item,p});
                    for (int n=0;n<states.Length;n++)
                    {
                        var item=states[n];
                        var tf=Field<Transform>(item,"transform");
                        var matrix=stage.worldToLocalMatrix * tf.localToWorldMatrix;
                        var pivot=Field<Vector3>(item,"basePivotLocal");
                        var initial=origin[n].MultiplyPoint3x4(pivot);
                        var bearing=Field<Transform>(item,"bearing");
                        Vector3 anchor=bearing ? stage.InverseTransformPoint(bearing.TransformPoint(Field<Vector3>(item,"bearingPoint"))) : initial;
                        var drift=(matrix.MultiplyPoint3x4(pivot)-anchor).magnitude;
                        float error=0;
                        for(int k=0;k<16;k++) error=Mathf.Max(error,Mathf.Abs(matrix[k]-origin[n][k]));
                        file.WriteLine(FormattableString.Invariant($"{tf.name},{Field<int>(item,"layer")},{p},{initial.y:F6},{drift:F6},{error:F6},{origin[n].MultiplyVector(Vector3.up).normalized.y:F6}"));
                    }
                }
            }
            // Exercise real delays and durations with the same dispatch order as the wave.
            using (var wave = new StreamWriter(Path.Combine(dir,"wave.csv")))
            {
                wave.WriteLine("name,layer,t,progress,seatError");
                for (int tick=0;tick<=60;++tick)
                {
                    float time = tick*.05f;
                    foreach (var item in states)
                    {
                        float p=Mathf.Clamp01((time-Field<float>(item,"delaySec"))/Field<float>(item,"durationSec"));
                        apply.Invoke(reveal,new object[]{item,p});
                        var support=Field<Transform>(item,"bearing");
                        if (!support) continue;
                        var tf=Field<Transform>(item,"transform");
                        var seat=tf.TransformPoint(Field<Vector3>(item,"basePivotLocal"));
                        var expected=support.TransformPoint(Field<Vector3>(item,"bearingPoint"));
                        float error=stage.InverseTransformVector(seat-expected).magnitude;
                        wave.WriteLine(FormattableString.Invariant($"{tf.name},{Field<int>(item,"layer")},{time:F2},{p:F5},{error:F6}"));
                    }
                }
            }
            reveal.SetAllRevealedImmediate();
            Physics.SyncTransforms();
            using var report=new StreamWriter(Path.Combine(dir,"physics.csv"));
            report.WriteLine("route,x,y,z,hit,hitY,error,colliders");
            int samples=0,failed=0;
            foreach (var line in File.ReadLines(Path.Combine(Output,"model","routes.csv")).Skip(1))
            {
                var f=line.Split(',');
                Vector3 pos=new Vector3(float.Parse(f[1],CultureInfo.InvariantCulture),float.Parse(f[2],CultureInfo.InvariantCulture),float.Parse(f[3],CultureInfo.InvariantCulture));
                bool ok=PaperPuppetActor.TrySampleWalkableGroundY(stage,pos,out float y);
                var hits=Physics.OverlapCapsule(stage.TransformPoint(pos+Vector3.up*.42f),
                    stage.TransformPoint(pos+Vector3.up*1.23f),.42f*stage.lossyScale.x,~0,QueryTriggerInteraction.Ignore)
                    .Where(c=>c.transform.IsChildOf(stage) && !PaperPuppetActor.IsWalkableGroundCollider(c))
                    .Select(c=>c.name).Distinct();
                report.WriteLine(FormattableString.Invariant($"{f[0]},{pos.x:F6},{pos.y:F6},{pos.z:F6},{ok},{y:F6},{pos.y-y:F6},{string.Join("|",hits)}"));
                if (!ok || Mathf.Abs(pos.y-y)>.21f) failed++;
                samples++;
            }
            Debug.Log($"REAR_VERIFY samples={samples} bad={failed} stageScale={stage.lossyScale:F5}");
        }
    }
}
