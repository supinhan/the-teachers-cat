using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TeachersCat.Narrative
{
    /// <summary>渐显渐隐轨道：绑定 Renderer，以 MaterialPropertyBlock 改写 _BaseColor 的不透明度；片段之间保持最后的值，演出停止后还原材质。</summary>
    [TrackColor(.75f, .55f, .95f), TrackClipType(typeof(RendererFadeClip)), TrackBindingType(typeof(Renderer))]
    public sealed class RendererFadeTrack : TrackAsset
    {
        public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go, int inputCount) =>
            ScriptPlayable<RendererFadeMixerBehaviour>.Create(graph, inputCount);
    }

    public sealed class RendererFadeMixerBehaviour : PlayableBehaviour
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private Renderer _renderer;
        private MaterialPropertyBlock _block;

        public override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            if (playerData is not Renderer renderer || !Application.isPlaying) return;
            _renderer = renderer;
            for (int i = 0; i < playable.GetInputCount(); i++)
            {
                if (playable.GetInputWeight(i) <= 0) continue;
                var input = (ScriptPlayable<RendererFadeBehaviour>)playable.GetInput(i);
                Apply(input.GetBehaviour().Evaluate(input.GetTime(), input.GetDuration()));
                return;
            }
        }

        private void Apply(float alpha)
        {
            var material = _renderer.sharedMaterial;
            Color color = material && material.HasProperty(BaseColor) ? material.GetColor(BaseColor) : Color.white;
            _block ??= new MaterialPropertyBlock();
            _renderer.GetPropertyBlock(_block);
            _block.SetColor(BaseColor, new Color(color.r, color.g, color.b, color.a * alpha));
            _renderer.SetPropertyBlock(_block);
        }

        public override void OnPlayableDestroy(Playable playable)
        {
            if (_renderer) _renderer.SetPropertyBlock(null);
        }
    }
}
