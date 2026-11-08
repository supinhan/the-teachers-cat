using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 第 2 章试玩包：只打 Ch02_Rain 一个场景的 Windows 64 位包，输出到项目上级目录 builds/ch02_playtest_&lt;日期&gt;/。
    /// 包里没有主菜单，开机直接进第 2 章，ESC 菜单的“回到标题”按了没反应（PauseMenu 查不到标题场景）。
    /// </summary>
    public static class Ch02PlaytestBuild
    {
        private const string Scene = "Assets/_Project/Scenes/Chapters/Ch02_Rain.unity";

        [MenuItem("Tools/TeachersCat/Build Ch02 Playtest")]
        public static void Build()
        {
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "builds", $"ch02_playtest_{DateTime.Now:yyyyMMdd_HHmm}"));
            Directory.CreateDirectory(folder);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { Scene },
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
                Debug.Log($"[Ch02PlaytestBuild] 打包成功：{options.locationPathName}，{summary.totalSize / (1024f * 1024f):0} MB，用时 {summary.totalTime.TotalMinutes:0.0} 分钟");
            else
                Debug.LogError($"[Ch02PlaytestBuild] 打包失败：{summary.result}，错误 {summary.totalErrors} 个");
        }
    }
}
