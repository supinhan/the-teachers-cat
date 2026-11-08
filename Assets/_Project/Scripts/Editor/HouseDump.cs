using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TeachersCat.Editor
{
    /// <summary>调试：把第 2 章 Ch02_11_Stone_J、Ch02_12_Victorian_K 下每个网格的世界范围、材质、网格资源写到 Temp/HouseDump.txt。</summary>
    public static class HouseDump
    {
        [MenuItem("Tools/TeachersCat/Debug/Dump Ch02 Houses J K")]
        public static void Dump()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/Chapters/Ch02_Rain.unity", OpenSceneMode.Single);
            var text = new StringBuilder();
            foreach (var root in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true))
                         .Where(t => t.name == "Ch02_11_Stone_J" || t.name == "Ch02_12_Victorian_K"))
            {
                text.AppendLine($"# {root.name} pos {root.position} rot {root.eulerAngles} scale {root.lossyScale} parent {root.parent?.name}");
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    var b = r.bounds;
                    var mesh = r.GetComponent<MeshFilter>()?.sharedMesh;
                    text.AppendLine($"{GetPath(r.transform, root)}\tactive {r.gameObject.activeInHierarchy}\tx {b.min.x:F2}..{b.max.x:F2}\ty {b.min.y:F2}..{b.max.y:F2}\tz {b.min.z:F2}..{b.max.z:F2}\tmat {string.Join(",", r.sharedMaterials.Select(m => m ? m.name : "null"))}\tmesh {(mesh ? mesh.name + " " + AssetDatabase.GetAssetPath(mesh) : "-")}\tv {(mesh ? mesh.vertexCount : 0)}");
                }
            }
            System.IO.File.WriteAllText("Temp/HouseDump.txt", text.ToString());
            Debug.Log("[HouseDump] 完成");
        }

        /// <summary>第 2 章所有树（材质名含 Leaves / Bark）的网格范围和材质，写到 Temp/TreeDump.txt。</summary>
        [MenuItem("Tools/TeachersCat/Debug/Dump Ch02 Trees")]
        public static void DumpTrees()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/Chapters/Ch02_Rain.unity", OpenSceneMode.Single);
            var text = new StringBuilder();
            foreach (var r in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(true))
                         .Where(r => r.sharedMaterials.Any(m => m && (m.name.Contains("Leaves") || m.name.Contains("Bark")))))
            {
                var b = r.bounds;
                text.AppendLine($"{GetPath(r.transform, null)}	x {b.min.x:F2}..{b.max.x:F2}	y {b.min.y:F2}..{b.max.y:F2}	z {b.min.z:F2}..{b.max.z:F2}	mat {string.Join(",", r.sharedMaterials.Select(m => m ? m.name : "null"))}");
            }
            var focus = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<TeachersCat.Rendering.SeeThroughFocus>(true)).FirstOrDefault();
            if (focus)
            {
                var houses = new SerializedObject(focus).FindProperty("_houses");
                for (int i = 0; i < houses.arraySize; i++)
                {
                    var item = houses.GetArrayElementAtIndex(i);
                    text.AppendLine($"#house {i} interior {item.FindPropertyRelative("Interior").boundsValue} enter {item.FindPropertyRelative("Enter").boundsValue}");
                }
            }
            System.IO.File.WriteAllText("Temp/TreeDump.txt", text.ToString());
        }

        private static string GetPath(Transform t, Transform root)
        {
            string path = t.name;
            while (t.parent && t != root) { t = t.parent; path = t.name + "/" + path; }
            return path;
        }
    }
}
