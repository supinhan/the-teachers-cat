using System;
using System.Collections.Generic;
using TeachersCat.Gameplay;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace TeachersCat.Editor
{
    /// <summary>显式资产检查与构建校验，使用现有默认编辑器程序集。</summary>
    public sealed class PlayerDataValidation : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        [MenuItem("Tools/TeachersCat/Validate Player Data")]
        public static void ValidateMenu()
        {
            int failures = ValidateAssets();
            if (failures == 0) Debug.Log("[PlayerDataValidation] 玩家数据校验完成，未发现错误。");
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            int failures = ValidateAssets();
            if (failures != 0) throw new BuildFailedException("[PlayerDataValidation] 玩家数据校验失败，请查看控制台中的资产诊断。");
        }

        private static int ValidateAssets()
        {
            int failures = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:ChapterDatabase", new[] { "Assets/_Project" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.Contains("/Scenes/Sandbox/")) continue;   // 试验场景的数据不进正式包，不校验
                var database = AssetDatabase.LoadAssetAtPath<ChapterDatabase>(path);
                IReadOnlyList<string> errors = database.Validate();
                foreach (string error in errors) { Debug.LogError("[PlayerDataValidation] " + path + "：" + error, database); failures++; }
            }
            foreach (string guid in AssetDatabase.FindAssets("t:GameConfig", new[] { "Assets/_Project" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.Contains("/Scenes/Sandbox/")) continue;
                var config = AssetDatabase.LoadAssetAtPath<GameConfig>(path);
                try { config.CreateMotionConfig(); }
                catch (ArgumentException error) { Debug.LogError("[PlayerDataValidation] " + path + "：" + error.Message, config); failures++; }
            }
            // 增量实施S01阶段允许尚无配置资产；正式装配时再提供对应引用。
            return failures;
        }
    }
}
