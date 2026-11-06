using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TeachersCat.Narrative
{
    /// <summary>对白轨道：绑定 DialogueOverlay，同一时刻可显示多句（例如人群里几个人同时说话）。</summary>
    [TrackColor(.95f, .8f, .35f), TrackClipType(typeof(DialogueClip)), TrackBindingType(typeof(DialogueOverlay))]
    public sealed class DialogueTrack : TrackAsset
    {
        public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go, int inputCount) =>
            ScriptPlayable<DialogueMixerBehaviour>.Create(graph, inputCount);
    }

    public sealed class DialogueMixerBehaviour : PlayableBehaviour
    {
        public override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            if (playerData is not DialogueOverlay overlay || !Application.isPlaying) return;
            for (int i = 0; i < playable.GetInputCount(); i++)
            {
                if (playable.GetInputWeight(i) <= 0) continue;
                var input = (ScriptPlayable<DialogueBehaviour>)playable.GetInput(i);
                var line = input.GetBehaviour();
                float alpha = DialogueEnvelope.Alpha(input.GetTime(), input.GetDuration(), line.Fade);
                overlay.SubmitLine(line.Style, line.Text, alpha, line.Portrait, line.Speaker, line.Offset);
            }
        }
    }
}
