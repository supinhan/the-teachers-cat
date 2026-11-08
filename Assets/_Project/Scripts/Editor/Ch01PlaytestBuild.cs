using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 第 1 章试玩包：只打 Ch01_Funeral 一个场景的 Windows 64 位包，输出到项目上级目录 builds/ch01_playtest_&lt;日期&gt;/。
    /// 在打开的编辑器里运行（菜单或 BuildRequestRunner 的 menu 请求），结果写进 Console。
    /// </summary>
    public static class Ch01PlaytestBuild
    {
        private const string Menu = "Assets/_Project/Scenes/MainMenu.unity";
        private const string Scene = "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity";

        [MenuItem("Tools/TeachersCat/Build Ch01 Playtest")]
        public static void Build()
        {
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "builds", $"ch01_playtest_{DateTime.Now:yyyyMMdd_HHmm}"));
            Directory.CreateDirectory(folder);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { Menu, Scene },
                locationPathName = Path.Combine(folder, "the-teachers-cat.exe"),
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None,
                // 包里关掉开发者模式（T 不绑定，M、F8 和开发者面板都用不了）；编辑器里照常
                extraScriptingDefines = new[] { "TEACHERS_CAT_RELEASE" },
            };
            var report = BuildPipeline.BuildPlayer(options);
            var summary = report.summary;
            if (summary.result == BuildResult.Succeeded)
                Debug.Log($"[Ch01PlaytestBuild] 打包成功：{options.locationPathName}，{summary.totalSize / (1024f * 1024f):0} MB，用时 {summary.totalTime.TotalMinutes:0.0} 分钟");
            else
                Debug.LogError($"[Ch01PlaytestBuild] 打包失败：{summary.result}，错误 {summary.totalErrors} 个");
        }
    }
}
