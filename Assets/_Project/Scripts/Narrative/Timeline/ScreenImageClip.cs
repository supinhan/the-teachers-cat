using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TeachersCat.Narrative
{
    /// <summary>全屏图片（CG）：盖在黑场之上、字幕之下；片段开头按 FadeIn 秒渐显，结尾按 FadeOut 秒渐隐（0 为直接消失）。</summary>
    [Serializable]
    public sealed class ScreenImageClip : PlayableAsset, ITimelineClipAsset
    {
        public Texture2D Image;
        [Min(0)] public float FadeIn = 1.5f;
        [Min(0)] public float FadeOut;

        public ClipCaps clipCaps => ClipCaps.None;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            var playable = ScriptPlayable<ScreenImageBehaviour>.Create(graph);
            var behaviour = playable.GetBehaviour();
            behaviour.Image = Image;
            behaviour.FadeIn = FadeIn;
            behaviour.FadeOut = FadeOut;
            return playable;
        }
    }

    [Serializable]
    public sealed class ScreenImageBehaviour : PlayableBehaviour
    {
        public Texture2D Image;
        public float FadeIn, FadeOut;

        public float Alpha(double time, double duration)
        {
            float a = FadeIn > 0 ? Mathf.Clamp01((float)(time / FadeIn)) : 1;
            float b = FadeOut > 0 ? Mathf.Clamp01((float)((duration - time) / FadeOut)) : 1;
            return Mathf.Min(a, b);
        }
    }
}
