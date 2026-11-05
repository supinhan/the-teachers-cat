using System.Collections.Generic;
using System.IO;
using System.Linq;
using TeachersCat.Core;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 第 1 章全景图：镜头角度与游戏相同，沿 x 平移逐条拍窄条再拼起来（平移方向没有透视），整条路线没有接缝，
    /// 远处的房屋按它们到镜头的距离在 x 方向收窄。前景房屋只在拍摄期间隐藏，结束后恢复。结果写到工程根目录的 Captures/（不进 Assets）。
    /// </summary>
    public static class Ch01PanoramaCapture
    {
        private const int Height = 3840, StripWidth = 8, PreviewScale = 8;
        private const float Magnification = 2f, PivotY = 20f, PivotZ = -7.15f, Margin = 12f;
        private const string Folder = "Captures";

        [MenuItem("Tools/TeachersCat/Capture Ch01 Panorama")]
        private static void Capture()
        {
            var scene = SceneManager.GetActiveScene();
            var source = Camera.main;
            var orbit = Object.FindObjectsByType<PathOrbitCamera>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
            var path = Object.FindObjectsByType<GameplayPath>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(p => p.name == "P1");
            if (!source || !orbit || !path)
            {
                Debug.LogError("[Ch01PanoramaCapture] 当前场景缺少主镜头、PathOrbitCamera 或路径 P1");
                return;
            }

            var settings = new SerializedObject(orbit);
            float pitch = settings.FindProperty("_pitch").floatValue, yaw = settings.FindProperty("_yaw").floatValue;
            int ppu = settings.FindProperty("_referencePpu").intValue;
            float pixelsPerMeter = ppu * Magnification;
            float distance = Height / (2 * Mathf.Tan(source.fieldOfView * .5f * Mathf.Deg2Rad) * pixelsPerMeter);

            float xMin = float.MaxValue, xMax = float.MinValue;
            for (float t = 0; t <= path.Length; t += .5f)
            {
                float x = path.Evaluate(t).x;
                xMin = Mathf.Min(xMin, x);
                xMax = Mathf.Max(xMax, x);
            }
            xMin -= Margin;
            xMax += Margin;
            int strips = Mathf.CeilToInt((xMax - xMin) * pixelsPerMeter / StripWidth);
            int width = strips * StripWidth;

            var hidden = HideForeground(scene);
            var go = new GameObject("PanoramaCapture") { hideFlags = HideFlags.HideAndDontSave };
            var target = new RenderTexture(StripWidth, Height, 24);
            var strip = new Texture2D(StripWidth, Height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            var pixels = new byte[width * Height * 3];
            var timer = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var camera = go.AddComponent<Camera>();
                camera.CopyFrom(source);
                camera.targetTexture = target;
                var rotation = Quaternion.Euler(pitch, yaw, 0);
                for (int i = 0; i < strips; i++)
                {
                    float x = xMin + (i + .5f) * StripWidth / pixelsPerMeter;
                    camera.transform.SetPositionAndRotation(new Vector3(x, PivotY, PivotZ) - rotation * Vector3.forward * distance, rotation);
                    camera.Render();
                    RenderTexture.active = target;
                    strip.ReadPixels(new Rect(0, 0, StripWidth, Height), 0, 0);
                    strip.Apply(false);
                    var raw = strip.GetRawTextureData<byte>();
                    for (int y = 0; y < Height; y++)
                        Unity.Collections.NativeArray<byte>.Copy(raw, y * StripWidth * 3, pixels, (y * width + i * StripWidth) * 3, StripWidth * 3);
                    if (i % 50 == 0) EditorUtility.DisplayProgressBar("全景图", $"{i}/{strips}", i / (float)strips);
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                RenderTexture.active = previous;
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(strip);
                foreach (var (item, active) in hidden) item.SetActive(active);
            }

            Directory.CreateDirectory(Folder);
            string file = $"{Folder}/{scene.name}_Panorama_x2.png";
            File.WriteAllBytes(file, ImageConversion.EncodeArrayToPNG(pixels, GraphicsFormat.R8G8B8_UNorm, (uint)width, Height));
            WritePreview(pixels, width, $"{Folder}/{scene.name}_Panorama_x2_preview.png");
            if (scene.isDirty) EditorSceneManager.SaveScene(scene);   // 只是开关过前景房屋，内容没有变化，存回去场景才是干净的
            Debug.Log($"[Ch01PanoramaCapture] {file} {width}×{Height}，x {xMin:0.#}…{xMax:0.#}，镜头距离 {distance:0.#} 米，隐藏并恢复 {hidden.Count} 个前景物体，{strips} 条，{timer.Elapsed.TotalSeconds:0} 秒");
        }

        // 前景：[Environment]/Foreground 的子物体、透视组件登记的遮挡房屋、Town 里整栋在路线前方的房屋
        private static List<(GameObject Item, bool Active)> HideForeground(Scene scene)
        {
            var items = new HashSet<GameObject>();
            var env = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "[Environment]");
            if (env)
            {
                var foreground = env.transform.Find("Foreground");
                if (foreground) items.Add(foreground.gameObject);
                var town = env.transform.Find("Town");
                if (town)
                    foreach (Transform house in town)
                    {
                        var renderers = house.GetComponentsInChildren<Renderer>(true);
                        if (renderers.Length > 0 && renderers.Max(r => r.bounds.max.z) < PivotZ - 2f) items.Add(house.gameObject);
                    }
            }
            foreach (var focus in Object.FindObjectsByType<SeeThroughFocus>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var occluders = new SerializedObject(focus).FindProperty("_occluders");
                for (int i = 0; i < occluders.arraySize; i++)
                    if (occluders.GetArrayElementAtIndex(i).objectReferenceValue is Transform t) items.Add(t.gameObject);
            }
            var hidden = items.Select(g => (g, g.activeSelf)).ToList();
            foreach (var g in items) g.SetActive(false);
            return hidden;
        }

        private static void WritePreview(byte[] pixels, int width, string file)
        {
            int w = width / PreviewScale, h = Height / PreviewScale;
            var preview = new byte[w * h * 3];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            for (int c = 0; c < 3; c++)
                preview[(y * w + x) * 3 + c] = pixels[(y * PreviewScale * width + x * PreviewScale) * 3 + c];
            File.WriteAllBytes(file, ImageConversion.EncodeArrayToPNG(preview, GraphicsFormat.R8G8B8_UNorm, (uint)w, (uint)h));
        }
    }
}
