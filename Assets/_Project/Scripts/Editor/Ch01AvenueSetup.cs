using System.IO;
using UnityEditor;
using UnityEngine;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 把第 1 章地面烘焙图上的泥土大道往左挪 6 米：最左边的房子（x 24 起）和大道之间留出 6 米草地种树，主街那一段用泥土路接上。
    /// 房子和路线都不动，只重画 T_Ch01_GroundBake.png 的这一段；颜色取自大道里和草坪上的现成像素，可重复运行。
    /// 注意：Ch01GroundRebuild 会重新烘焙地面，重跑后要再跑一次这里。
    /// </summary>
    public static class Ch01AvenueSetup
    {
        public const float AvenueMin = 8, AvenueMax = 18, TownEdge = 24;
        public const float StreetZMin = -13.4f, StreetZMax = -6.4f;   // 主街（宽 7 米，北沿是房屋南墙）

        private const string BakePath = "Assets/_Project/Art/Environment/Ch01_Funeral/Ground/T_Ch01_GroundBake.png";
        private const int PixelsPerMeter = 32;
        private const float OriginX = -66, OriginZ = -50.5f;
        private const float RepaintMin = 5, IntrusionMax = 26.5f;   // 旧大道的泥土最多侵入小镇到这里
        private const float DirtSourceMin = 15.2f, DirtSourceMax = 16.8f;   // 挪动前后都是纯泥土的一条
        private const float GrassSourceOffset = -40;                       // 草取自左边 40 米的草坪

        [MenuItem("Tools/TeachersCat/Setup Ch01 Avenue")]
        public static void Apply()
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
            texture.LoadImage(File.ReadAllBytes(BakePath));
            int width = texture.width, height = texture.height;
            var source = texture.GetPixels32();
            var pixels = (Color32[])source.Clone();

            int dirtMin = Column(DirtSourceMin), dirtWidth = Column(DirtSourceMax) - dirtMin;
            Color32 Dirt(int x, int y)
            {
                // 这一条窄带来回折返着铺开，每铺一遍沿 z 错开，看不出重复
                int tile = x / dirtWidth, offset = x % dirtWidth;
                int column = dirtMin + (tile % 2 == 0 ? offset : dirtWidth - 1 - offset);
                return source[(y + tile * 137) % height * width + column];
            }

            // 泥土的平均颜色，用来认出旧大道侵入小镇的部分
            long r = 0, g = 0, b = 0;
            int samples = 0;
            for (int y = 0; y < height; y += 7)
                for (int x = dirtMin; x < dirtMin + dirtWidth; x += 3)
                {
                    var c = source[y * width + x];
                    r += c.r;
                    g += c.g;
                    b += c.b;
                    samples++;
                }
            var dirtAverage = new Vector3(r / (float)samples, g / (float)samples, b / (float)samples);

            int from = Column(RepaintMin), to = Column(IntrusionMax), town = Column(TownEdge);
            int grassShift = Mathf.RoundToInt(GrassSourceOffset * PixelsPerMeter);
            for (int y = 0; y < height; y++)
            {
                float z = OriginZ + (y + .5f) / PixelsPerMeter;
                float west = AvenueMin + Wobble(z, 11), east = AvenueMax + Wobble(z, 47);
                for (int x = from; x < to; x++)
                {
                    int i = y * width + x;
                    float wx = OriginX + (x + .5f) / PixelsPerMeter;
                    if (x >= town)
                    {
                        // 小镇这边只改旧大道留下的泥土，路面和地块不动
                        var c = source[i];
                        if (Vector3.Distance(new Vector3(c.r, c.g, c.b), dirtAverage) > 26) continue;
                        if (z > StreetZMin && z < StreetZMax) continue;
                    }
                    float streetSouth = StreetZMin + Wobble(wx, 83) * .5f, streetNorth = StreetZMax + Wobble(wx, 131) * .5f;
                    bool dirt = (wx > west && wx < east) || (wx >= east && z > streetSouth && z < streetNorth);
                    pixels[i] = dirt ? Dirt(x, y) : source[i + grassShift];
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            File.WriteAllBytes(BakePath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(BakePath, ImportAssetOptions.ForceUpdate);
            Debug.Log($"[Ch01AvenueSetup] 大道挪到 x {AvenueMin:0}…{AvenueMax:0}，到房子留 {TownEdge - AvenueMax:0} 米");
        }

        private static int Column(float worldX) => Mathf.RoundToInt((worldX - OriginX) * PixelsPerMeter);

        // 边界摆动：2 米尺度约 ±1.2 米，再叠细碎的交错（和 GroundPainter 里大道的边界相同）
        private static float Wobble(float t, float seed) =>
            (Mathf.PerlinNoise(t * .5f, seed) - .5f) * 2.4f + (Mathf.PerlinNoise(t * 6, seed + 5) - .5f) * .6f;
    }
}
