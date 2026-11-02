namespace TeachersCat.Narrative
{
    /// <summary>对白的显示方式。</summary>
    public enum DialogueStyle
    {
        /// <summary>说话者（NPC、窗户等场景触发点，或小猫的心理想法）上方浮现的文字，无边框，跟随说话者移动。</summary>
        Overhead,
        /// <summary>屏幕中间偏上的字幕（黑场独白、CG 字幕）。</summary>
        Subtitle,
        /// <summary>屏幕顶部的画外音。</summary>
        VoiceOver,
        /// <summary>屏幕中央的大号标题（章节名）。</summary>
        Title,
    }
}
