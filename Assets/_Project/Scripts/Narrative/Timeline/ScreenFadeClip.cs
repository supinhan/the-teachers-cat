using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TeachersCat.Narrative
{
    /// <summary>黑场：片段内不透明度从 From 线性变化到 To（1 为全黑）。全黑停留用 From = To = 1。</summary>
    [Serializable]
    public sealed class ScreenFadeClip : PlayableAsset, ITimelineClipAsset
    {
        [Range(0, 1)] public float From;
        [Range(0, 1)] public float To = 1;

        // 允许外推：结尾黑场可设为 Hold，演出结束后保持全黑
        public ClipCaps clipCaps => ClipCaps.Extrapolation;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            var playable = ScriptPlayable<ScreenFadeBehaviour>.Create(graph);
            var behaviour = playable.GetBehaviour();
            behaviour.From = From;
            behaviour.To = To;
            return playable;
        }
    }

    [Serializable]
    public sealed class ScreenFadeBehaviour : PlayableBehaviour
    {
        public float From;
        public float To;

        public float Evaluate(double time, double duration) =>
            duration > 0 ? Mathf.Lerp(From, To, (float)(time / duration)) : To;
    }
}
