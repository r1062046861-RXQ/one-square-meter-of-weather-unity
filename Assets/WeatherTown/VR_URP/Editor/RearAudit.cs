using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace WeatherTown
{
    // Batch-only geometry snapshot. All exported vertices are in StageRoot coordinates.
    public static partial class RearAudit
    {
        const string ScenePath = "Assets/WeatherTown/Scenes/WeatherTown_V42_VR_URP.unity";
        static string Output => Environment.GetCommandLineArgs().SkipWhile(x => x != "-rearOut").Skip(1).First();
        static Transform Stage()
        {
            EditorSceneManager.OpenScene(ScenePath);
            return UnityEngine.Object.FindFirstObjectByType<WeatherTownVRStageController>().stageRoot;
        }
        public static void Before() => Export(Stage(), "before");

        static void Export(Transform stage, string phase)
        {
            string dir = Path.Combine(Output, phase);
            Directory.CreateDirectory(dir);
            using var table = new StreamWriter(Path.Combine(dir, "meshes.tsv"));
            using var data = new BinaryWriter(File.Create(Path.Combine(dir, "mesh.bin")));
            table.WriteLine("id\tkind\tname\tpath\tactive\tmesh\tvertices\tfaces\toffset\tmaterials");
            int id = 0;
            foreach (var t in stage.GetComponentsInChildren<Transform>(true))
            {
                Matrix4x4 toStage = stage.worldToLocalMatrix * t.localToWorldMatrix;
                var mr = t.GetComponent<MeshRenderer>();
                var mf = t.GetComponent<MeshFilter>();
                if (mf && mf.sharedMesh)
                    Write(mf.sharedMesh, "render", mr && mr.enabled, mr ? string.Join("|", mr.sharedMaterials.Select(m => m ? m.name : "-")) : "");
                foreach (var col in t.GetComponents<Collider>())
                {
                    string type = col.isTrigger ? "trigger" : "collider";
                    if (col is MeshCollider mc && mc.sharedMesh) Write(mc.sharedMesh, type, mc.enabled, "");
                    else
                    {
                        var b = col.bounds;
                        string bounds = stage.InverseTransformPoint(b.center).ToString("F5") + ":" + stage.InverseTransformVector(b.size).ToString("F5");
                        Write(null, type, col.enabled, col.GetType().Name + bounds);
                    }
                }
                void Write(Mesh mesh, string kind, bool on, string materials)
                {
                    long offset = data.BaseStream.Position;
                    int count = 0;
                    if (mesh)
                    {
                        foreach (Vector3 v in mesh.vertices)
                        {
                            Vector3 q = toStage.MultiplyPoint3x4(v);
                            data.Write(q.x); data.Write(q.y); data.Write(q.z);
                        }
                        for (int i = 0; i < mesh.subMeshCount; i++)
                        {
                            int[] tri = mesh.GetTriangles(i);
                            for (int j = 0; j < tri.Length; j += 3)
                            {
                                data.Write(tri[j]); data.Write(tri[j+1]); data.Write(tri[j+2]); data.Write(i);
                                count++;
                            }
                        }
                    }
                    table.WriteLine(string.Join("\t", id++, kind, t.name, AnimationUtility.CalculateTransformPath(t, stage),
                        on && t.gameObject.activeInHierarchy ? 1 : 0, mesh ? mesh.name : "-", mesh ? mesh.vertexCount : 0, count, offset, materials));
                }
            }
            Debug.Log($"REAR_EXPORT {phase} {id} records");
        }
    }
}
