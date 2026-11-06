using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TeachersCat.Gameplay
{
    /// <summary>演出控制：片段内锁住玩家按键，Move 为自动行走方向（0 原地站立，1 向右，-1 向左）。</summary>
    [Serializable]
    public sealed class PlayerCutsceneClip : PlayableAsset, ITimelineClipAsset
    {
        [Range(-1, 1)] public float Move;
        [Tooltip("片段开始时把猫放到路径上这个 x 处（屏幕黑着时用）")]
        public bool Place;
        public float PlaceX;
        [Tooltip("自动行走走到这个 x 就停下，每次停在同一个位置")]
        public bool Stop;
        public float StopX;

        public ClipCaps clipCaps => ClipCaps.None;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            var playable = ScriptPlayable<PlayerCutsceneBehaviour>.Create(graph);
            var behaviour = playable.GetBehaviour();
            behaviour.Move = Move;
            behaviour.Place = Place;
            behaviour.PlaceX = PlaceX;
            behaviour.Stop = Stop;
            behaviour.StopX = StopX;
            return playable;
        }
    }

    [Serializable]
    public sealed class PlayerCutsceneBehaviour : PlayableBehaviour
    {
        public float Move, PlaceX, StopX;
        public bool Place, Stop;
        private bool _placed;

        /// <summary>本帧的行走方向；需要时先放置猫（每次播放只放一次）。</summary>
        public float Apply(PlayerController player)
        {
            if (Place && !_placed)
            {
                _placed = true;
                player.PlaceAtX(PlaceX);
            }
            if (!Stop) return Move;
            float x = player.transform.position.x;
            return (Move > 0 && x >= StopX) || (Move < 0 && x <= StopX) ? 0 : Move;
        }
    }
}
