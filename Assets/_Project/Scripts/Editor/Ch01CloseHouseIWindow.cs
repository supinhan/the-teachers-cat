using System.Linq;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 封上房屋 I 左墙中间的窗口（高 9–10 米）：Platform_169_37 占了它上面一段，猫本来也过不去。
    /// 外观的分段和碰撞都往上加高到 10 米，之后要重新生成房屋（窗口平台 Ledge_House_08_I_L9_Out 跟着没了）。只改 Ch01_Funeral，可重复运行。
    /// </summary>
    public static class Ch01CloseHouseIWindow
    {
        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity";
        private const float Top = 10;

        [MenuItem("Tools/TeachersCat/Close Ch01 House I Middle Window")]
        private static void FromMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<TexelBlock>(true)).ToList();
            var wall = all.First(b => b.name == "SideLMid_7" && b.transform.parent.name == "House_08_I");
            var terrain = all.First(b => b.name == "Terrain_173_38");
            int raised = Raise(wall) + Raise(terrain);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[Ch01CloseHouseIWindow] 加高 {raised} 块，I 左墙中间的窗口已封");
        }

        private static int Raise(TexelBlock block)
        {
            float bottom = block.transform.position.y - block.Size.y / 2, top = block.transform.position.y + block.Size.y / 2;
            float added = Top - top;
            if (added <= .001f) return 0;
            block.Size += new Vector3(0, added, 0);
            var p = block.transform.position;
            block.transform.position = new Vector3(p.x, (bottom + Top) / 2, p.z);
            if (block.TryGetComponent(out BoxCollider box)) box.size += new Vector3(0, added, 0);
            block.Rebuild();
            EditorUtility.SetDirty(block);
            EditorUtility.SetDirty(block.transform);
            if (box) EditorUtility.SetDirty(box);
            return 1;
        }
    }
}
