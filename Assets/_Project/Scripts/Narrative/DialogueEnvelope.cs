using System;

namespace TeachersCat.Narrative
{
    /// <summary>演出片段的淡入淡出包络：开头 fade 秒内从 0 升到 1，结尾 fade 秒内降回 0；片段过短时淡入淡出各占一半。</summary>
    public static class DialogueEnvelope
    {
        public static float Alpha(double time, double duration, double fade)
        {
            if (duration <= 0 || time < 0 || time > duration) return 0;
            double edge = Math.Min(Math.Max(fade, 0), duration / 2);
            if (edge <= 0) return 1;
            double alpha = Math.Min(Math.Min(time / edge, (duration - time) / edge), 1);
            return (float)Math.Max(alpha, 0);
        }
    }
}
