using UnityEngine;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 在 CPU 上复现 HD2D/Sky 的云层噪声，求某一方向被云遮住的程度（0–1），用于让眩光随云飘过太阳而减弱。
    /// 公式须与 HD2D_Sky.shader 的云层部分保持一致。
    /// </summary>
    public static class Ch04SkyCloudSampler
    {
        public static float Coverage(Vector3 dir, float horizonElevationRad, float time,
            float coverage, float cirrusAmount, float scale)
        {
            float rel = Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) - horizonElevationRad;
            float horizonFade = SmoothStep(0f, 1.5f * Mathf.Deg2Rad, rel);
            if (horizonFade <= 0f) return 0f;

            float h = Mathf.Sin(Mathf.Max(rel, 0f));
            float az = Mathf.Atan2(dir.x, dir.z);
            float cosRel = Mathf.Cos(rel);
            var plane = new Vector2(az * cosRel, cosRel) / (h + .1f);

            float cumulus = Fbm(plane * scale, time);
            float cumulusAlpha = Mathf.Clamp01((cumulus - (1f - coverage) * .75f) * 3.2f);
            var cirrusUV = Vector2.Scale(plane * scale, new Vector2(.35f, 2.2f)) * .6f + new Vector2(31f, 31f);
            float cirrusAlpha = Mathf.Clamp01((Fbm(cirrusUV, time * .5f) - .55f) * 2.5f) * cirrusAmount * .6f;

            // 卷云较薄，只挡掉一半
            return 1f - (1f - cumulusAlpha * horizonFade) * (1f - cirrusAlpha * horizonFade * .5f);
        }

        private static float Fbm(Vector2 p, float time)
        {
            float sum = 0f, amp = .5f;
            for (int i = 0; i < 4; i++)
            {
                sum += ValueNoise(p + new Vector2(time * (1f + i * .6f), time * .15f * i)) * amp;
                p = p * 2.03f + new Vector2(17.1f, 9.7f);
                amp *= .5f;
            }
            return sum;
        }

        private static float ValueNoise(Vector2 p)
        {
            var i = new Vector2(Mathf.Floor(p.x), Mathf.Floor(p.y));
            var f = p - i;
            f = new Vector2(f.x * f.x * (3f - 2f * f.x), f.y * f.y * (3f - 2f * f.y));
            float a = Hash(i), b = Hash(i + Vector2.right), c = Hash(i + Vector2.up), d = Hash(i + Vector2.one);
            return Mathf.Lerp(Mathf.Lerp(a, b, f.x), Mathf.Lerp(c, d, f.x), f.y);
        }

        private static float Hash(Vector2 p)
        {
            p = new Vector2(Frac(p.x * 123.34f), Frac(p.y * 456.21f));
            float k = p.x * (p.x + 45.32f) + p.y * (p.y + 45.32f);
            p += new Vector2(k, k);
            return Frac(p.x * p.y);
        }

        private static float Frac(float x) => x - Mathf.Floor(x);

        private static float SmoothStep(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }
    }
}
