using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TeachersCat.Narrative
{
    /// <summary>演出镜头：片段内相机注视点移向 Target（可配合位移轨道移动 Target 做横摇），首尾 Blend 秒内与跟随角色平滑过渡。</summary>
    [Serializable]
    public sealed class CameraFocusClip : PlayableAsset, ITimelineClipAsset
    {
        public ExposedReference<Transform> Target;
        [Min(0)] public float Blend = 1f;

        public ClipCaps clipCaps => ClipCaps.None;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            var playable = ScriptPlayable<CameraFocusBehaviour>.Create(graph);
            var behaviour = playable.GetBehaviour();
            behaviour.Target = Target.Resolve(graph.GetResolver());
            behaviour.Blend = Blend;
            return playable;
        }
    }

    [Serializable]
    public sealed class CameraFocusBehaviour : PlayableBehaviour
    {
        public Transform Target;
        public float Blend;
    }
}
