using System.Collections.Generic;
using TeachersCat.Core;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TeachersCat.Narrative
{
    /// <summary>
    /// 加速对白：演出播放中按空格或鼠标左键，跳到当前这句对白的结尾，接着播下一句。
    /// 整条 Timeline 一起跳转，镜头、人物等与对白同步的轨道保持一致。不在对白中时按键无效。
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(PlayableDirector))]
    public sealed class DialogueLineSkipper : MonoBehaviour
    {
        private PlayableDirector _director;
        private readonly List<(double start, double end)> _lines = new();

        private void Awake()
        {
            _director = GetComponent<PlayableDirector>();
            if (_director.playableAsset is not TimelineAsset timeline) return;
            foreach (var track in timeline.GetOutputTracks())
                if (track is DialogueTrack)
                    foreach (var clip in track.GetClips())
                        _lines.Add((clip.start, clip.end));
        }

        private void Update()
        {
            if (_lines.Count == 0 || _director.state != PlayState.Playing || !GameServices.Input.AdvancePressed) return;
            double time = _director.time, end = double.PositiveInfinity;
            foreach (var (start, lineEnd) in _lines)
                if (start <= time && time < lineEnd && lineEnd < end) end = lineEnd;
            if (!double.IsPositiveInfinity(end)) _director.time = end;
        }
    }
}
