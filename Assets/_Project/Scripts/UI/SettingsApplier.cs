using System.Linq;
using TeachersCat.Core;
using TeachersCat.Rendering;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization.Settings;

namespace TeachersCat.UI
{
    /// <summary>把 settings.json 的内容应用到引擎。启动时全部应用一次，设置页改动时应用对应一项。</summary>
    public static class SettingsApplier
    {
        public static readonly int[] FrameRates = { 30, 60, 120, 144, 0 };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ApplyAtStartup()
        {
            var data = GameServices.Settings.Data;
            Sound();
            Display();
            FrameRate();
            if (!string.IsNullOrEmpty(data.Bindings))
            {
                GameServices.Input.Actions.LoadBindingOverridesFromJson(data.Bindings);
                GameServices.Input.SyncDirectionBindings();
            }
            GameServices.Input.DashUsesKey = data.DashWithKey;
            LocalizationSettings.InitializationOperation.Completed += _ => Language();
        }

        // 主音量走 AudioListener；音乐、音效由 Audio 模块的播放组件每次读设置，环境音还没有声音
        public static void Sound() => AudioListener.volume = GameServices.Settings.Data.Master;

        public static void Display()
        {
            var data = GameServices.Settings.Data;
            var mode = data.DisplayMode switch
            {
                1 => FullScreenMode.FullScreenWindow,
                2 => FullScreenMode.Windowed,
                _ => FullScreenMode.ExclusiveFullScreen,
            };
            int width = data.ResolutionWidth > 0 ? data.ResolutionWidth : Screen.width;
            int height = data.ResolutionHeight > 0 ? data.ResolutionHeight : Screen.height;
            Screen.SetResolution(width, height, mode);
        }

        public static void FrameRate()
        {
            var data = GameServices.Settings.Data;
            GraphicsSettingsApplier.SetFrameRateLimit(data.FrameRateLimit, data.VSync);
        }

        public static void Language()
        {
            string code = GameServices.Settings.Data.Language;
            if (string.IsNullOrEmpty(code)) return;
            var locale = LocalizationSettings.AvailableLocales.Locales.FirstOrDefault(l => l.Identifier.Code == code);
            if (locale) LocalizationSettings.SelectedLocale = locale;
        }
    }
}
