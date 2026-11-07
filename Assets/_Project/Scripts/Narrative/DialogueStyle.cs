namespace TeachersCat.Narrative
{
    /// <summary>对白的显示方式。</summary>
    public enum DialogueStyle
    {
        /// <summary>对话：屏幕底部黑色渐变上的文字，左边是说话者贴图（DialogueClip.Portrait）。</summary>
        Overhead,
        /// <summary>屏幕中间偏上的字幕（黑场独白、CG 字幕）。</summary>
        Subtitle,
        /// <summary>屏幕顶部的画外音。</summary>
        VoiceOver,
        /// <summary>屏幕中央的大号标题（章节名）。</summary>
        Title,
        /// <summary>浮现在说话者（DialogueClip.Speaker + Offset）上方的文字，没有渐变和贴图：窗内的声音。</summary>
        Floating,
        /// <summary>浮现在 CG 画布上某点上方的文字（DialogueClip.Offset 的 x、y 为 960×540 画布坐标，文字底边中点对齐），没有渐变和贴图：CG 里人物头顶的话。</summary>
        CanvasFloating,
    }
}
