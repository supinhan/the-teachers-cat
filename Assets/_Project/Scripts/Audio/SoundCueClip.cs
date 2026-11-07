using System;
using TeachersCat.Core;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TeachersCat.Audio
{
    /// <summary>演出音效片段：开始时放一次 Clip。</summary>
    [Serializable]
    public sealed class SoundCueClip : PlayableAsset, ITimelineClipAsset
    {
        public AudioClip Clip;
        [Range(0, 1)] public float Volume = 1;

        public ClipCaps clipCaps => ClipCaps.None;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            var playable = ScriptPlayable<SoundCueBehaviour>.Create(graph);
            var behaviour = playable.GetBehaviour();
            behaviour.Clip = Clip;
            behaviour.Volume = Volume;
            return playable;
        }
    }

    // 一个片段只放一次；跳过对白时 Timeline 直接跳过去，不补放
    internal sealed class SoundCueBehaviour : PlayableBehaviour
    {
        public AudioClip Clip;
        public float Volume;
        private bool _played;

        public override void OnGraphStart(Playable playable) => _played = false;

        public override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            if (_played || !Application.isPlaying || playerData is not AudioSource source || !Clip) return;
            _played = true;
            source.PlayOneShot(Clip, Volume * GameServices.Settings.Data.Sfx);
        }
    }
}
