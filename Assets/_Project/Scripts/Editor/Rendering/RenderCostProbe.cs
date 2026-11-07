using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Debug = UnityEngine.Debug;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 粗测渲染开销：用主相机在当前场景按游玩镜头（第 1 章街上）渲染 1920×1080，逐项关掉渲染特性、后处理或局部光源，各渲染若干次取平均（每次回读 1 像素等 GPU 做完），结果写进 Console。
    /// 编辑器里的数字只看相对大小。
    /// </summary>
    public static class RenderCostProbe
    {
        private const int Frames = 20;
        private static readonly float[] Xs = { 60, 100, 140 };

        [MenuItem("Tools/TeachersCat/Debug/Measure Render Cost")]
        public static void Measure()
        {
            var source = Camera.main;
            if (!source) { Debug.LogWarning("[RenderCostProbe] 没有主相机"); return; }
            var asset = UniversalRenderPipeline.asset;
            var data = asset && asset.rendererDataList.Length > 0 ? asset.rendererDataList[0] as UniversalRendererData : null;
            var features = data ? data.rendererFeatures.Where(f => f && f.isActive).ToList() : new List<ScriptableRendererFeature>();
            var lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None)
                .Where(l => l.enabled && l.type is LightType.Point or LightType.Spot).ToList();

            var go = new GameObject("RenderCostProbe") { hideFlags = HideFlags.HideAndDontSave };
            var rt = new RenderTexture(1920, 1080, 24) { antiAliasing = Mathf.Max(1, source.allowMSAA ? asset.msaaSampleCount : 1) };
            var readback = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            var report = new StringBuilder($"[RenderCostProbe] 1920×1080，每项 {Frames} 帧 × {Xs.Length} 个位置，局部光源 {lights.Count} 盏：\n");
            try
            {
                var camera = go.AddComponent<Camera>();
                camera.CopyFrom(source);
                var extra = camera.GetUniversalAdditionalCameraData();
                bool post = source.GetUniversalAdditionalCameraData().renderPostProcessing;
                camera.targetTexture = rt;

                double Time()
                {
                    double total = 0;
                    foreach (float x in Xs)
                    {
                        var rotation = Quaternion.Euler(10, 5, 0);
                        camera.transform.SetPositionAndRotation(new Vector3(x, 2.45f, -7.15f) - rotation * Vector3.forward * 38, rotation);
                        Render();   // 预热
                        var watch = Stopwatch.StartNew();
                        for (int i = 0; i < Frames; i++) Render();
                        total += watch.Elapsed.TotalMilliseconds / Frames;
                    }
                    return total / Xs.Length;
                }

                void Render()
                {
                    camera.Render();
                    var previous = RenderTexture.active;
                    RenderTexture.active = rt;
                    readback.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false);
                    RenderTexture.active = previous;
                }

                extra.renderPostProcessing = post;
                double baseline = Time();
                report.AppendLine($"全部打开：{baseline:0.0} 毫秒");

                foreach (var feature in features)
                {
                    feature.SetActive(false);
                    report.AppendLine($"关掉 {feature.name}：{Time():0.0} 毫秒");
                    feature.SetActive(true);
                }

                extra.renderPostProcessing = false;
                report.AppendLine($"关掉后处理：{Time():0.0} 毫秒");
                extra.renderPostProcessing = post;

                foreach (var l in lights) l.enabled = false;
                report.AppendLine($"关掉全部局部光源：{Time():0.0} 毫秒");
                foreach (var l in lights) l.enabled = true;

                bool shadows = camera.GetUniversalAdditionalCameraData().renderShadows;
                extra.renderShadows = false;
                report.AppendLine($"关掉阴影：{Time():0.0} 毫秒");
                extra.renderShadows = shadows;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            finally
            {
                foreach (var feature in features) feature.SetActive(true);
                foreach (var l in lights) l.enabled = true;
                UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(readback);
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
            Debug.Log(report.ToString());
        }
    }
}
