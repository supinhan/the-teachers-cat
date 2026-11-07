using UnityEngine;

namespace TeachersCat.Progress
{
    /// <summary>每章的音符总数：章节选择和开发者面板不加载关卡场景也要显示。由 Setup Menus（MenuSetup）数场景写入，不手填。</summary>
    public sealed class ChapterNoteTotals : ScriptableObject
    {
        [SerializeField] private int[] _totals = new int[0];

        public int Count => _totals.Length;

        /// <summary>第几章（从 1 开始）的总数。</summary>
        public int For(int chapter) => chapter >= 1 && chapter <= _totals.Length ? _totals[chapter - 1] : 0;
    }
}
