using System;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TeachersCat.Narrative
{
    /// <summary>一句对白：文本取自字符串表；片段时长即显示时长，首尾按 Fade 淡入淡出。</summary>
    [Serializable]
    public sealed class DialogueClip : PlayableAsset, ITimelineClipAsset
    {
        public LocalizedString Line = new();
        public DialogueStyle Style = DialogueStyle.Overhead;
        [Tooltip("说话的人的贴图，显示在对话文字左边；字幕、画外音、标题不使用")]
        public Texture2D Portrait;
        [Tooltip("说话者：浮现的文字跟着它；其他方式只用来标明是谁说的")]
        public ExposedReference<Transform> Speaker;
        [Tooltip("浮现的文字相对说话者的位置")]
        public Vector3 Offset = new(0, 2f, 0);
        [Min(0)] public float Fade = .4f;

        public ClipCaps clipCaps => ClipCaps.None;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            var playable = ScriptPlayable<DialogueBehaviour>.Create(graph);
            var behaviour = playable.GetBehaviour();
            behaviour.Line = Line;
            behaviour.Style = Style;
            behaviour.Portrait = Portrait;
            behaviour.Speaker = Speaker.Resolve(graph.GetResolver());
            behaviour.Offset = Offset;
            behaviour.Fade = Fade;
            return playable;
        }
    }

    [Serializable]
    public sealed class DialogueBehaviour : PlayableBehaviour
    {
        public LocalizedString Line;
        public DialogueStyle Style;
        public Texture2D Portrait;
        public Transform Speaker;
        public Vector3 Offset;
        public float Fade;
        private string _text;

        // 首次显示时同步取当前语言的文本；字符串表缺失时不显示
        public string Text
        {
            get
            {
                if (_text != null) return _text;
                try
                {
                    _text = Line == null || Line.IsEmpty ? "" : Line.GetLocalizedString();
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"[DialogueClip] 读取对白失败：{Line}\n{exception.Message}");
                    _text = "";
                }
                return _text;
            }
        }
    }
}
