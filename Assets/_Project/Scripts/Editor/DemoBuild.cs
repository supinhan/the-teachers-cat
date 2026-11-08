using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 试玩包（菜单 + 第 1、2 章）：MainMenu、Ch01_Funeral、Ch02_Rain 三个场景的 Windows 64 位包，开机进主菜单，
    /// 输出到项目上级目录 builds/demo_ch01_ch02_&lt;日期&gt;/。第 1 章通关进第 2 章，第 2 章通关回主菜单的章节选择。
    /// </summary>
    public static class DemoBuild
    {
        private static readonly string[] Scenes =
        {
            "Assets/_Project/Scenes/MainMenu.unity",
            "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity",
            "Assets/_Project/Scenes/Chapters/Ch02_Rain.unity",
        };

        [MenuItem("Tools/TeachersCat/Build Demo (Menu + Ch01 + Ch02)")]
        public static void Build()
        {
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "builds", $"demo_ch01_ch02_{DateTime.Now:yyyyMMdd_HHmm}"));
            Directory.CreateDirectory(folder);
            var options = new BuildPlayerOptions
            {
                scenes = Scenes,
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
                Debug.Log($"[DemoBuild] 打包成功：{options.locationPathName}，{summary.totalSize / (1024f * 1024f):0} MB，用时 {summary.totalTime.TotalMinutes:0.0} 分钟");
            else
                Debug.LogError($"[DemoBuild] 打包失败：{summary.result}，错误 {summary.totalErrors} 个");
        }
    }
}
