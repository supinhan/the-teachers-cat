using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TeachersCat.Narrative
{
    /// <summary>
    /// CG 的一层图片：摆在 960×540 的画布上（坐标为图片左上角，单位是原图像素），可渐显、渐隐、缓慢漂移。
    /// 一条轨道同一时刻显示一张；要叠加就用多条轨道，前后由 Order 决定。
    /// </summary>
    [Serializable]
    public sealed class ScreenLayerClip : PlayableAsset, ITimelineClipAsset
    {
        public Texture2D Image;
        [Tooltip("图片左上角在 960×540 画布上的位置")]
        public Vector2 Position;
        [Tooltip("整个片段内漂移的距离（原图像素）；按整像素移动，不会发虚")]
        public Vector2 Drift;
        [Tooltip("漂移时走几步：每一步上下颠一次，片段结束时回到地面；0 为不颠")]
        [Min(0)] public int Steps;
        [Tooltip("每一步颠起的高度（原图像素）")]
        [Min(0)] public float StepHeight;
        [Min(0)] public float FadeIn;
        [Min(0)] public float FadeOut;
        [Tooltip("大的盖在小的上面")]
        public int Order;
        [Tooltip("1 张图片像素占多少画布像素；高清图用小于 1 的值")]
        [Min(.01f)] public float Scale = 1;
        [Tooltip("完全显示时的不透明度")]
        [Range(0, 1)] public float Opacity = 1;

        public ClipCaps clipCaps => ClipCaps.None;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            var playable = ScriptPlayable<ScreenLayerBehaviour>.Create(graph);
            var behaviour = playable.GetBehaviour();
            behaviour.Image = Image;
            behaviour.Position = Position;
            behaviour.Drift = Drift;
            behaviour.Steps = Steps;
            behaviour.StepHeight = StepHeight;
            behaviour.FadeIn = FadeIn;
            behaviour.FadeOut = FadeOut;
            behaviour.Order = Order;
            behaviour.Scale = Scale;
            behaviour.Opacity = Opacity;
            return playable;
        }
    }

    [Serializable]
    public sealed class ScreenLayerBehaviour : PlayableBehaviour
    {
        public Texture2D Image;
        public Vector2 Position, Drift;
        public float FadeIn, FadeOut, Scale, Opacity, StepHeight;
        public int Order, Steps;

        /// <summary>片段内 time 秒时的不透明度：开头 fadeIn 秒渐显，结尾 fadeOut 秒渐隐，重叠时取较小值。</summary>
        public static float Alpha(double time, double duration, float fadeIn, float fadeOut)
        {
            float a = fadeIn > 0 ? Mathf.Clamp01((float)(time / fadeIn)) : 1;
            float b = fadeOut > 0 ? Mathf.Clamp01((float)((duration - time) / fadeOut)) : 1;
            return Mathf.Min(a, b);
        }

        /// <summary>片段内 time 秒时的位置，取整到原图像素；steps 大于 0 时每一步往上颠一次。</summary>
        public static Vector2 PositionAt(Vector2 position, Vector2 drift, double time, double duration, int steps = 0, float stepHeight = 0)
        {
            float t = duration > 0 ? Mathf.Clamp01((float)(time / duration)) : 0;
            var p = position + drift * t;
            p.y -= stepHeight * Mathf.Abs(Mathf.Sin(Mathf.PI * steps * t));
            return new Vector2(Mathf.Round(p.x), Mathf.Round(p.y));
        }
    }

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
                overlay.SubmitLayer(layer.Image, ScreenLayerBehaviour.PositionAt(layer.Position, layer.Drift, time, duration, layer.Steps, layer.StepHeight),
                    ScreenLayerBehaviour.Alpha(time, duration, layer.FadeIn, layer.FadeOut) * layer.Opacity, layer.Order, layer.Scale);
            }
        }
    }
}
