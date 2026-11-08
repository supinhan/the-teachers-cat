using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TeachersCat.Gameplay
{
    /// <summary>演出控制：片段内锁住玩家按键，Move 为自动行走方向（0 原地站立，1 向右，-1 向左）。</summary>
    [Serializable]
    public sealed class PlayerCutsceneClip : PlayableAsset, ITimelineClipAsset, Core.ISkipBarrier
    {
        [Range(-1, 1)] public float Move;
        [Tooltip("片段开始时把猫放到路径上这个 x 处（屏幕黑着时用）")]
        public bool Place;
        public float PlaceX;
        [Tooltip("自动行走走到这个 x 就停下，每次停在同一个位置")]
        public bool Stop;
        public float StopX;
        [Tooltip("走到 StopX 时立刻站住，湿地也不往前滑")]
        public bool StopDead;
        [Tooltip("片段开始时原地转向（-1 朝左，1 朝右，0 不转），不走动")]
        [Range(-1, 1)] public int Face;

        public ClipCaps clipCaps => ClipCaps.None;

        /// <summary>自动走到固定位置的片段不能被加速对白跳过（11-07：第 2 章开场跳过对白时猫停在门口）。</summary>
        public bool BlocksSkip => Move != 0 && Stop;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            var playable = ScriptPlayable<PlayerCutsceneBehaviour>.Create(graph);
            var behaviour = playable.GetBehaviour();
            behaviour.Move = Move;
            behaviour.Place = Place;
            behaviour.PlaceX = PlaceX;
            behaviour.Stop = Stop;
            behaviour.StopX = StopX;
            behaviour.StopDead = StopDead;
            behaviour.Face = Face;
            return playable;
        }
    }

    [Serializable]
    public sealed class PlayerCutsceneBehaviour : PlayableBehaviour
    {
        public float Move, PlaceX, StopX;
        public bool Place, Stop, StopDead;
        public int Face;
        private bool _placed, _faced, _halted;

        /// <summary>本帧的行走方向；需要时先放置猫（每次播放只放一次）。</summary>
        public float Apply(PlayerController player)
        {
            if (Place && !_placed)
            {
                _placed = true;
                player.PlaceAtX(PlaceX);
            }
            if (Face != 0 && !_faced)
            {
                _faced = true;
                player.HaltInPlace(Face);
            }
            if (!Stop) return Move;
            float x = player.transform.position.x;
            bool arrived = (Move > 0 && x >= StopX) || (Move < 0 && x <= StopX);
            if (arrived && StopDead && !_halted)
            {
                _halted = true;
                player.HaltInPlace();
            }
            return arrived ? 0 : Move;
        }
    }
}
