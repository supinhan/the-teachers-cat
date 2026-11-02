using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TeachersCat.Narrative
{
    /// <summary>人物渐显渐隐：片段内材质 _BaseColor 的不透明度从 From 线性变化到 To（材质须为透明混合）。</summary>
    [Serializable]
    public sealed class RendererFadeClip : PlayableAsset, ITimelineClipAsset
    {
        [Range(0, 1)] public float From;
        [Range(0, 1)] public float To = 1;

        public ClipCaps clipCaps => ClipCaps.None;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            var playable = ScriptPlayable<RendererFadeBehaviour>.Create(graph);
            var behaviour = playable.GetBehaviour();
            behaviour.From = From;
            behaviour.To = To;
            return playable;
        }
    }

    [Serializable]
    public sealed class RendererFadeBehaviour : PlayableBehaviour
    {
        public float From;
        public float To;

        public float Evaluate(double time, double duration) =>
            duration > 0 ? Mathf.Lerp(From, To, (float)(time / duration)) : To;
    }
}
