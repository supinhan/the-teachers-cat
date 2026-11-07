using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TeachersCat.Editor
{
    /// <summary>调试：把第 1、2 章 [Collision] 下的碰撞盒范围写到 Temp/CollisionDump_<场景>.txt（挑技能演示录制位置用）。</summary>
    public static class CollisionDump
    {
        private static readonly string[] Scenes =
        {
            "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity",
            "Assets/_Project/Scenes/Chapters/Ch02_Rain.unity",
        };

        [MenuItem("Tools/TeachersCat/Debug/Dump Collision (Ch01, Ch02)")]
        public static void Dump()
        {
            foreach (var path in Scenes)
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                var text = new StringBuilder();
                var root = scene.GetRootGameObjects().First(g => g.name == "[Collision]");
                foreach (var c in root.GetComponentsInChildren<Collider>(false).Where(c => c.enabled && !c.isTrigger))
                {
                    var b = c.bounds;
                    text.AppendLine($"{c.name}\t{b.min.x:F2}\t{b.min.y:F2}\t{b.max.x:F2}\t{b.max.y:F2}\t{b.min.z:F2}\t{b.max.z:F2}");
                }
                var spawn = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).FirstOrDefault(t => t.name == "PlayerSpawn");
                if (spawn) text.AppendLine($"#spawn\t{spawn.position.x:F2}\t{spawn.position.y:F2}\t{spawn.position.z:F2}");
                System.IO.File.WriteAllText($"Temp/CollisionDump_{scene.name}.txt", text.ToString());
            }
            Debug.Log("[CollisionDump] 完成");
        }
    }
}
