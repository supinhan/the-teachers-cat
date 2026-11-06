using System;
using System.Linq;
using TeachersCat.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 把 CatAnim 沙盒里调好的猫动作帧（静止、跑动、跳跃、冲刺、变球、炸毛、被电）写进第 1、2 章猫的 PlayerSpriteFlipbook。
    /// 帧取自 Art/Characters/Cat 下各动作文件夹，按文件名排序；播放参数沿用场景里已有的值。可重复运行。
    /// </summary>
    public static class ChapterCatAnimationSetup
    {
        private const string CatArt = "Assets/_Project/Art/Characters/Cat";

        private static readonly string[] Scenes =
        {
            "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity",
            "Assets/_Project/Scenes/Chapters/Ch02_Rain.unity",
        };

        private static readonly (string Field, string Folder)[] Actions =
        {
            ("_idle", "Idle"), ("_run", "Run"), ("_jump", "Jump"), ("_dash", "Dash"), ("_ball", "Ball"), ("_bristle", "Bristle"), ("_shock", "Shock"),
        };

        [MenuItem("Tools/TeachersCat/Apply Cat Animations To Ch01 And Ch02")]
        public static void Apply()
        {
            foreach (string path in Scenes)
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                var flipbooks = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<PlayerSpriteFlipbook>(true)).ToList();
                if (flipbooks.Count == 0) { Debug.LogWarning($"[ChapterCatAnimationSetup] {path} 里没有 PlayerSpriteFlipbook"); continue; }
                foreach (var flipbook in flipbooks)
                {
                    var data = new SerializedObject(flipbook);
                    foreach (var (field, folder) in Actions) SetFrames(data.FindProperty(field), folder);
                    data.ApplyModifiedPropertiesWithoutUndo();
                }
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("[ChapterCatAnimationSetup] 无法保存 " + path);
                Debug.Log($"[ChapterCatAnimationSetup] 已写入 {path}：{string.Join("，", Actions.Select(a => $"{a.Folder} {Frames(a.Folder).Length}"))}");
            }
        }

        private static Texture2D[] Frames(string folder) =>
            AssetDatabase.FindAssets("t:Texture2D", new[] { $"{CatArt}/{folder}" })
                .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p, StringComparer.Ordinal)
                .Select(AssetDatabase.LoadAssetAtPath<Texture2D>).ToArray();

        private static void SetFrames(SerializedProperty list, string folder)
        {
            var textures = Frames(folder);
            list.arraySize = textures.Length;
            for (int i = 0; i < textures.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = textures[i];
        }
    }
}
