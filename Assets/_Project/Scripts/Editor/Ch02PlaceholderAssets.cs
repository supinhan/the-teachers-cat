using System.IO;
using UnityEditor;
using UnityEngine;

namespace TeachersCat.Editor
{
    /// <summary>第二章的占位 CG：文件不存在时才生成，美术交付后同名替换，重新运行不会覆盖。</summary>
    public static class Ch02PlaceholderAssets
    {
        public const string CgPath = "Assets/_Project/Art/CG/T_CG_Ch02_Carried.png";

        public static void Ensure()
        {
            Cg();
            AssetDatabase.Refresh();
        }

        // 占位 CG：小猫蜷在老师臂弯里，老师一手抱猫、一手撑伞
        private static void Cg()
        {
            if (File.Exists(CgPath)) return;
            const int w = 480, h = 270;
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                Color32 sky = Color32.Lerp(new Color32(92, 108, 116, 255), new Color32(40, 52, 62, 255), y / (float)h);
                for (int x = 0; x < w; x++) pixels[y * w + x] = sky;
            }
            void Rect(int x, int y, int rw, int rh, Color32 c)
            {
                for (int j = Mathf.Max(0, y); j < Mathf.Min(h, y + rh); j++)
                    for (int i = Mathf.Max(0, x); i < Mathf.Min(w, x + rw); i++)
                        pixels[j * w + i] = c;
            }
            var random = new System.Random(6);
            var rain = new Color32(176, 196, 206, 255);
            for (int k = 0; k < 170; k++) Rect(random.Next(w), random.Next(h), 1, random.Next(6, 14), rain);
            Color32 coat = new(34, 40, 52, 255), skin = new(218, 186, 158, 255), hair = new(58, 42, 36, 255), cat = new(20, 22, 26, 255), canopy = new(38, 62, 80, 255), handle = new(70, 52, 40, 255);
            // 老师：身体、头、头发
            Rect(150, 0, 170, 150, coat);
            Rect(205, 150, 62, 56, skin);
            Rect(198, 196, 76, 18, hair);
            Rect(198, 160, 12, 40, hair);
            // 伞：杆、撑开的伞面
            Rect(345, 40, 5, 170, handle);
            Rect(330, 92, 26, 18, skin);
            Rect(300, 96, 40, 16, coat);
            for (int row = 0; row < 46; row++)
            {
                int half = 190 - row * row / 11;
                Rect(347 - half, 205 + row, 2 * half, 1, canopy);
            }
            // 小猫蜷在臂弯里
            Rect(180, 72, 90, 40, cat);
            Rect(250, 94, 34, 30, cat);
            Rect(252, 122, 8, 10, cat);
            Rect(274, 122, 8, 10, cat);
            Rect(166, 86, 18, 12, cat);
            Rect(258, 106, 4, 4, new Color32(240, 214, 120, 255));
            Rect(272, 106, 4, 4, new Color32(240, 214, 120, 255));
            // 托住小猫的手臂
            Rect(150, 54, 150, 22, coat);
            Rect(296, 58, 28, 18, skin);

            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply(false);
            Directory.CreateDirectory(Path.GetDirectoryName(CgPath));
            File.WriteAllBytes(CgPath, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(CgPath, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(CgPath);
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.SaveAndReimport();
        }
    }
}
