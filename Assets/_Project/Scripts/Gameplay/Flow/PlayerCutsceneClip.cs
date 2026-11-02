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

        public ClipCaps clipCaps => ClipCaps.None;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            var playable = ScriptPlayable<PlayerCutsceneBehaviour>.Create(graph);
            playable.GetBehaviour().Move = Move;
            return playable;
        }
    }

    [Serializable]
    public sealed class PlayerCutsceneBehaviour : PlayableBehaviour
    {
        public float Move;
    }
}
