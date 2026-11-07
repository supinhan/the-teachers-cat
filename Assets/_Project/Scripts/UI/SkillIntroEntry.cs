using System;
using UnityEngine;
using UnityEngine.Video;

namespace TeachersCat.UI
{
    /// <summary>技能页的一页：循环播放的实机演示视频与下面的操作说明（UI 表的键，{0} 换成当前绑定的按键）。</summary>
    [Serializable]
    public sealed class SkillIntroEntry
    {
        public enum KeyKind { None, Move, Jump }

        public VideoClip Video;
        [Tooltip("还没有视频时显示的图")] public Texture2D Fallback;
        public string HintKey;
        public KeyKind Keys;
    }
}
