using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 让开着的编辑器执行外部写入的请求，免去手动点菜单：写 Temp/BuildRequests/request.txt，一行一条，结果写到 response.txt。
    /// 只接受固定的几种请求：ping、refresh、menu Tools/TeachersCat/...、test EditMode|PlayMode、save（保存打开的场景）、capture x y z pitch yaw distance [nooccluders]（从当前场景拍一张图到 capture.png；nooccluders 关掉前景房屋图层）。
    /// 有未保存的场景时拒绝执行 menu 和 test，避免生成器或测试覆盖手动改动。Temp 不进版本控制，运行中的编辑器才会响应。
    /// </summary>
    [InitializeOnLoad]
    public static class BuildRequestRunner
    {
        private const string MenuPrefix = "Tools/TeachersCat/";
        private const string Directory_ = "Temp/BuildRequests";
        private const string RequestPath = Directory_ + "/request.txt";
        private const string ResponsePath = Directory_ + "/response.txt";
        private const double PollSeconds = .5;

        private static double _nextPoll;
        private static TestRunnerApi _testApi;
        private static readonly Callbacks TestCallbacks = new();

        static BuildRequestRunner()
        {
            EditorApplication.update += Poll;
            _testApi = ScriptableObject.CreateInstance<TestRunnerApi>();
            _testApi.RegisterCallbacks(TestCallbacks);
        }

        private static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _nextPoll) return;
            _nextPoll = EditorApplication.timeSinceStartup + PollSeconds;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!File.Exists(RequestPath)) return;
            string request;
            try
            {
                request = File.ReadAllText(RequestPath, Encoding.UTF8).Trim();
                File.Delete(RequestPath);
            }
            catch (IOException)
            {
                return;   // 外部还在写入，下一次再读
            }
            Handle(request);
        }

        private static void Handle(string request)
        {
            int space = request.IndexOf(' ');
            string verb = space < 0 ? request : request.Substring(0, space);
            string argument = space < 0 ? "" : request.Substring(space + 1).Trim();
            switch (verb)
            {
                case "ping":
                    Respond("ok", request, "pong");
                    break;
                case "refresh":
                    AssetDatabase.Refresh();
                    Respond("ok", request, EditorApplication.isCompiling ? "compiling" : "idle");
                    break;
                case "menu":
                    RunMenu(request, argument);
                    break;
                case "test":
                    RunTests(request, argument);
                    break;
                case "resolve":
                    UnityEditor.PackageManager.Client.Resolve();
                    Respond("ok", request, "已请求解析包");
                    break;
                case "save":
                    Respond(UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes() ? "ok" : "failed", request, "已保存打开的场景");
                    break;
                case "capture":
                    Capture(request, argument);
                    break;
                default:
                    Respond("refused", request, "未知请求");
                    break;
            }
        }

        private static bool HasDirtyScene(out string name)
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isDirty) continue;
                name = scene.name;
                return true;
            }
            name = null;
            return false;
        }

        private static void RunMenu(string request, string path)
        {
            if (!path.StartsWith(MenuPrefix, StringComparison.Ordinal))
            {
                Respond("refused", request, "只允许 " + MenuPrefix + " 下的菜单");
                return;
            }
            if (HasDirtyScene(out string dirty))
            {
                Respond("refused", request, "场景 " + dirty + " 有未保存的修改");
                return;
            }
            var errors = new List<string>();
            void Collect(string message, string stack, LogType type)
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message);
            }
            Application.logMessageReceived += Collect;
            bool found;
            try
            {
                found = EditorApplication.ExecuteMenuItem(path);
            }
            finally
            {
                Application.logMessageReceived -= Collect;
            }
            if (!found) Respond("failed", request, "菜单不存在");
            else if (errors.Count > 0) Respond("failed", request, string.Join("\n", errors));
            else Respond("ok", request, "完成");
        }

        private static void RunTests(string request, string mode)
        {
            TestMode testMode;
            if (mode == "EditMode") testMode = TestMode.EditMode;
            else if (mode == "PlayMode") testMode = TestMode.PlayMode;
            else
            {
                Respond("refused", request, "test 只接受 EditMode 或 PlayMode");
                return;
            }
            if (HasDirtyScene(out string dirty))
            {
                Respond("refused", request, "场景 " + dirty + " 有未保存的修改");
                return;
            }
            SessionState.SetString("BuildRequestRunner.Test", request);
            _testApi.Execute(new ExecutionSettings(new Filter { testMode = testMode }));
        }

        private static void Capture(string request, string argument)
        {
            var parts = argument.Split(' ');
            var v = new float[6];
            // 第 7 个参数 nooccluders：拍摄时关掉前景房屋图层（编辑模式没有透视，前景房子会挡住镜头）
            bool hideOccluders = parts.Length == 7 && parts[6] == "nooccluders";
            if (parts.Length != 6 && !hideOccluders)
            {
                Respond("refused", request, "capture 需要 x y z pitch yaw distance [nooccluders]");
                return;
            }
            for (int i = 0; i < 6; i++)
                if (!float.TryParse(parts[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v[i]))
                {
                    Respond("refused", request, "capture 的参数必须是数字");
                    return;
                }
            var source = Camera.main;
            if (!source)
            {
                Respond("failed", request, "当前场景没有 Main Camera");
                return;
            }
            var go = new GameObject("BuildRequestCapture") { hideFlags = HideFlags.HideAndDontSave };
            var rt = new RenderTexture(1280, 720, 24);
            var renderer = UniversalRenderPipeline.asset && UniversalRenderPipeline.asset.rendererDataList.Length > 0 ? UniversalRenderPipeline.asset.rendererDataList[0] : null;
            var occluders = hideOccluders && renderer ? renderer.rendererFeatures.Where(f => f && f.isActive && f.GetType().Name == "OccluderLayerFeature").ToList() : new List<ScriptableRendererFeature>();
            foreach (var feature in occluders) feature.SetActive(false);
            try
            {
                var camera = go.AddComponent<Camera>();
                camera.CopyFrom(source);
                // 带上后处理（光晕、景深），截图和游戏里看到的一致
                camera.GetUniversalAdditionalCameraData().renderPostProcessing = source.GetUniversalAdditionalCameraData().renderPostProcessing;
                var rotation = Quaternion.Euler(v[3], v[4], 0);
                camera.transform.SetPositionAndRotation(new Vector3(v[0], v[1], v[2]) - rotation * Vector3.forward * v[5], rotation);
                camera.targetTexture = rt;
                camera.Render();
                var previous = RenderTexture.active;
                RenderTexture.active = rt;
                var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                image.Apply(false);
                RenderTexture.active = previous;
                Directory.CreateDirectory(Directory_);
                File.WriteAllBytes(Directory_ + "/capture.png", image.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(image);
                Respond("ok", request, "capture.png");
            }
            catch (Exception exception)
            {
                Respond("failed", request, exception.Message);
            }
            finally
            {
                foreach (var feature in occluders) feature.SetActive(true);
                UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        private static void Respond(string status, string request, string detail)
        {
            Directory.CreateDirectory(Directory_);
            string temp = ResponsePath + ".tmp";
            File.WriteAllText(temp, $"{status}\n{request}\n{detail}\n", Encoding.UTF8);
            if (File.Exists(ResponsePath)) File.Delete(ResponsePath);
            File.Move(temp, ResponsePath);
        }

        private sealed class Callbacks : ICallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }

            public void RunFinished(ITestResultAdaptor result)
            {
                string request = SessionState.GetString("BuildRequestRunner.Test", "");
                if (request.Length == 0) return;   // 手动打开 Test Runner 跑的，不写结果
                SessionState.EraseString("BuildRequestRunner.Test");
                var detail = new StringBuilder();
                detail.Append($"passed {result.PassCount}, failed {result.FailCount}, skipped {result.SkipCount}, inconclusive {result.InconclusiveCount}");
                Collect(result, detail, 0);
                Respond(result.FailCount == 0 ? "ok" : "failed", request, detail.ToString());
            }

            private static int Collect(ITestResultAdaptor node, StringBuilder detail, int count)
            {
                if (count >= 40) return count;
                if (!node.HasChildren)
                {
                    if (node.TestStatus != TestStatus.Failed) return count;
                    string message = node.Message ?? "";
                    detail.Append('\n').Append(node.Test.FullName).Append(": ").Append(message.Length > 300 ? message.Substring(0, 300) : message);
                    return count + 1;
                }
                foreach (var child in node.Children) count = Collect(child, detail, count);
                return count;
            }
        }
    }
}
