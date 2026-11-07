using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>暴雨时大时小的节奏：纯规则。几段周期互不成倍的起伏叠加，平方后多数时候中雨、不时冲到暴雨。</summary>
    public static class StormCurve
    {
        public const float MinRain = .3f;

        /// <summary>t 秒时的雨量，MinRain 到 1。</summary>
        public static float Rain(float t)
        {
            float wave = .5f * Unit(t / 23f) + .3f * Unit(t / 7.3f + .37f) + .2f * Unit(t / 2.9f + .71f);
            return Mathf.Lerp(MinRain, 1, wave * wave);
        }

        private static float Unit(float phase) => .5f + .5f * Mathf.Sin(phase * Mathf.PI * 2);
    }
}
