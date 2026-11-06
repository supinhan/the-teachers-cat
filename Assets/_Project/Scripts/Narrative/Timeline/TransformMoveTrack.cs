using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TeachersCat.Narrative
{
    /// <summary>位移轨道：绑定 Transform；片段之外保持当前位置。</summary>
    [TrackColor(.5f, .9f, .6f), TrackClipType(typeof(TransformMoveClip)), TrackBindingType(typeof(Transform))]
    public sealed class TransformMoveTrack : TrackAsset
    {
        public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go, int inputCount) =>
            ScriptPlayable<TransformMoveMixerBehaviour>.Create(graph, inputCount);
    }

    public sealed class TransformMoveMixerBehaviour : PlayableBehaviour
    {
        public override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            if (playerData is not Transform target || !Application.isPlaying) return;
            for (int i = 0; i < playable.GetInputCount(); i++)
            {
                if (playable.GetInputWeight(i) <= 0) continue;
                var input = (ScriptPlayable<TransformMoveBehaviour>)playable.GetInput(i);
                var move = input.GetBehaviour();
                target.position = move.Evaluate(move.StepTime(input.GetTime()), input.GetDuration());
                return;
            }
        }
    }
}
