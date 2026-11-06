using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TeachersCat.Gameplay
{
    /// <summary>演出控制轨道：绑定 PlayerController；有片段时锁定玩家并按片段行走，没有片段或演出停止时交还控制。</summary>
    [TrackColor(.95f, .45f, .4f), TrackClipType(typeof(PlayerCutsceneClip)), TrackBindingType(typeof(PlayerController))]
    public sealed class PlayerCutsceneTrack : TrackAsset
    {
        public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go, int inputCount) =>
            ScriptPlayable<PlayerCutsceneMixerBehaviour>.Create(graph, inputCount);
    }

    public sealed class PlayerCutsceneMixerBehaviour : PlayableBehaviour
    {
        private PlayerController _player;
        private bool _active;

        public override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            if (playerData is not PlayerController player || !Application.isPlaying) return;
            _player = player;
            for (int i = 0; i < playable.GetInputCount(); i++)
            {
                if (playable.GetInputWeight(i) <= 0) continue;
                var input = (ScriptPlayable<PlayerCutsceneBehaviour>)playable.GetInput(i);
                player.SetCutsceneControl(true, input.GetBehaviour().Apply(player));
                _active = true;
                return;
            }
            Release();
        }

        // 只释放本轨道施加的锁定，不干扰同时运行的其他演出
        private void Release()
        {
            if (!_active) return;
            _active = false;
            if (_player) _player.SetCutsceneControl(false);
        }

        public override void OnPlayableDestroy(Playable playable) => Release();
    }
}
