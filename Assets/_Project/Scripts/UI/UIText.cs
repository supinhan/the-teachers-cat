using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace TeachersCat.UI
{
    /// <summary>UXML 里的文本写字符串表 Key（ui. 开头），这里换成当前语言的文字；Key 记在 userData 上，切换语言时再换一次。</summary>
    public static class UIText
    {
        private const string Table = "UI", Prefix = "ui.";

        /// <summary>音符进度的显示：♪ 累计/本章总数。累计按总数封顶（音符挪过位置，旧标识还留在存档里）。</summary>
        public static string NoteCount(int collected, int total) => $"♪ {UnityEngine.Mathf.Min(collected, total)}/{total}";

        public static string Get(string key) => LocalizationSettings.StringDatabase.GetLocalizedString(Table, key);

        public static void Apply(VisualElement root) => root.Query<TextElement>().ForEach(element =>
        {
            if (element.userData is not string key)
            {
                if (element.text == null || !element.text.StartsWith(Prefix)) return;
                key = element.text;
                element.userData = key;
            }
            element.text = Get(key);
        });
    }
}
