using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TeachersCat.Narrative
{
    /// <summary>全屏图片（CG）：盖在黑场之上、字幕之下；片段开头按 FadeIn 秒渐显，结束时直接消失。</summary>
    [Serializable]
    public sealed class ScreenImageClip : PlayableAsset, ITimelineClipAsset
    {
        public Texture2D Image;
        [Min(0)] public float FadeIn = 1.5f;

        public ClipCaps clipCaps => ClipCaps.None;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            var playable = ScriptPlayable<ScreenImageBehaviour>.Create(graph);
            var behaviour = playable.GetBehaviour();
            behaviour.Image = Image;
            behaviour.FadeIn = FadeIn;
            return playable;
        }
    }

    [Serializable]
    public sealed class ScreenImageBehaviour : PlayableBehaviour
    {
        public Texture2D Image;
        public float FadeIn;

        public float Alpha(double time) => FadeIn > 0 ? Mathf.Clamp01((float)(time / FadeIn)) : 1;
    }

    /// <summary>全屏图片轨道：绑定 DialogueOverlay；片段之外不显示。</summary>
    [TrackColor(.75f, .55f, .8f), TrackClipType(typeof(ScreenImageClip)), TrackBindingType(typeof(DialogueOverlay))]
    public sealed class ScreenImageTrack : TrackAsset
    {
        public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go, int inputCount) =>
            ScriptPlayable<ScreenImageMixerBehaviour>.Create(graph, inputCount);
    }

    public sealed class ScreenImageMixerBehaviour : PlayableBehaviour
    {
        public override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            if (playerData is not DialogueOverlay overlay || !Application.isPlaying) return;
            for (int i = 0; i < playable.GetInputCount(); i++)
            {
                if (playable.GetInputWeight(i) <= 0) continue;
                var input = (ScriptPlayable<ScreenImageBehaviour>)playable.GetInput(i);
                var image = input.GetBehaviour();
                overlay.SubmitImage(image.Image, image.Alpha(input.GetTime()));
            }
        }
    }
}
