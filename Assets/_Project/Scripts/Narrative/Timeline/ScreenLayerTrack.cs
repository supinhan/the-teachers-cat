using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TeachersCat.Narrative
{
    /// <summary>CG 图层轨道：绑定 DialogueOverlay；片段之外不显示。</summary>
    [TrackColor(.65f, .5f, .85f), TrackClipType(typeof(ScreenLayerClip)), TrackBindingType(typeof(DialogueOverlay))]
    public sealed class ScreenLayerTrack : TrackAsset
    {
        public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go, int inputCount) =>
            ScriptPlayable<ScreenLayerMixerBehaviour>.Create(graph, inputCount);
    }

    public sealed class ScreenLayerMixerBehaviour : PlayableBehaviour
    {
        public override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            if (playerData is not DialogueOverlay overlay || !Application.isPlaying) return;
            for (int i = 0; i < playable.GetInputCount(); i++)
            {
                if (playable.GetInputWeight(i) <= 0) continue;
                var input = (ScriptPlayable<ScreenLayerBehaviour>)playable.GetInput(i);
                var layer = input.GetBehaviour();
                double time = input.GetTime(), duration = input.GetDuration();
                float alpha = ScreenLayerBehaviour.Alpha(time, duration, layer.FadeIn, layer.FadeOut) * layer.Opacity;
                if (layer.Camera)
                {
                    var (position, scale) = ScreenLayerBehaviour.ViewAt(layer.ViewFrom, layer.ViewTo, time, duration);
                    overlay.SubmitLayer(layer.Image, position, alpha, layer.Order, scale, layer.Dust);
                }
                else
                    overlay.SubmitLayer(layer.Image, ScreenLayerBehaviour.PositionAt(layer.Position, layer.Drift, time, duration, layer.Steps, layer.StepHeight),
                        alpha, layer.Order, layer.Scale, layer.Dust);
            }
        }
    }
}
