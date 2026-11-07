using UnityEngine;
using UnityEngine.Timeline;

namespace TeachersCat.Audio
{
    /// <summary>演出里的音效：片段开始时在绑定的 AudioSource 上放一次（关门、窗板、脚步），音量跟设置里的音效。</summary>
    [TrackColor(.75f, .55f, .2f)]
    [TrackClipType(typeof(SoundCueClip))]
    [TrackBindingType(typeof(AudioSource))]
    public sealed class SoundCueTrack : TrackAsset
    {
    }
}
