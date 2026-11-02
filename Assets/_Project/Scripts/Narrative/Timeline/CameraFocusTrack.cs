using TeachersCat.Rendering;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TeachersCat.Narrative
{
    /// <summary>演出镜头轨道：绑定 PathOrbitCamera；没有片段时恢复跟随角色。</summary>
    [TrackColor(.4f, .75f, .95f), TrackClipType(typeof(CameraFocusClip)), TrackBindingType(typeof(PathOrbitCamera))]
    public sealed class CameraFocusTrack : TrackAsset
    {
        public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go, int inputCount) =>
            ScriptPlayable<CameraFocusMixerBehaviour>.Create(graph, inputCount);
    }

    public sealed class CameraFocusMixerBehaviour : PlayableBehaviour
    {
        private PathOrbitCamera _camera;

        public override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            if (playerData is not PathOrbitCamera camera || !Application.isPlaying) return;
            _camera = camera;
            float weight = 0, zoom = 1;
            Vector3 point = Vector3.zero;
            for (int i = 0; i < playable.GetInputCount(); i++)
            {
                if (playable.GetInputWeight(i) <= 0) continue;
                var input = (ScriptPlayable<CameraFocusBehaviour>)playable.GetInput(i);
                var focus = input.GetBehaviour();
                if (!focus.Target) continue;
                float w = DialogueEnvelope.Alpha(input.GetTime(), input.GetDuration(), focus.Blend);
                if (w <= weight) continue;
                weight = w;
                point = focus.Target.position;
                zoom = focus.Zoom;
            }
            camera.SetFocusOverride(point, weight, zoom);
        }

        public override void OnPlayableDestroy(Playable playable)
        {
            if (_camera) _camera.SetFocusOverride(Vector3.zero, 0);
        }
    }
}
