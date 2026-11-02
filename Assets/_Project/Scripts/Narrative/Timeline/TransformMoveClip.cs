using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TeachersCat.Narrative
{
    /// <summary>位移：片段内把绑定物体从 From 移到 To（世界坐标），可选缓入缓出。用于人物行走与镜头横摇的注视点。</summary>
    [Serializable]
    public sealed class TransformMoveClip : PlayableAsset, ITimelineClipAsset
    {
        public Vector3 From;
        public Vector3 To;
        public bool Ease = true;

        public ClipCaps clipCaps => ClipCaps.None;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            var playable = ScriptPlayable<TransformMoveBehaviour>.Create(graph);
            var behaviour = playable.GetBehaviour();
            behaviour.From = From;
            behaviour.To = To;
            behaviour.Ease = Ease;
            return playable;
        }
    }

    [Serializable]
    public sealed class TransformMoveBehaviour : PlayableBehaviour
    {
        public Vector3 From;
        public Vector3 To;
        public bool Ease;

        public Vector3 Evaluate(double time, double duration)
        {
            float t = duration > 0 ? Mathf.Clamp01((float)(time / duration)) : 1;
            return Vector3.Lerp(From, To, Ease ? Mathf.SmoothStep(0, 1, t) : t);
        }
    }
}
