using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TeachersCat.Narrative
{
    /// <summary>黑场轨道：绑定 DialogueOverlay；片段之外不遮挡。</summary>
    [TrackColor(.2f, .2f, .2f), TrackClipType(typeof(ScreenFadeClip)), TrackBindingType(typeof(DialogueOverlay))]
    public sealed class ScreenFadeTrack : TrackAsset
    {
        public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go, int inputCount) =>
            ScriptPlayable<ScreenFadeMixerBehaviour>.Create(graph, inputCount);
    }

    public sealed class ScreenFadeMixerBehaviour : PlayableBehaviour
    {
        public override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            if (playerData is not DialogueOverlay overlay || !Application.isPlaying) return;
            for (int i = 0; i < playable.GetInputCount(); i++)
            {
                if (playable.GetInputWeight(i) <= 0) continue;
                var input = (ScriptPlayable<ScreenFadeBehaviour>)playable.GetInput(i);
                overlay.SubmitFade(input.GetBehaviour().Evaluate(input.GetTime(), input.GetDuration()));
            }
        }
    }
}
