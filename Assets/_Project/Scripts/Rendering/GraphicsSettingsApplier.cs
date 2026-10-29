using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 应用画面设置。设置页面与 settings.json 接入前，启动时应用默认值。
    /// 默认值待 GameConfig 建立后迁入。
    /// </summary>
    public static class GraphicsSettingsApplier
    {
        /// <summary>默认开启垂直同步，帧率跟随显示器刷新率，避免帧率与刷新率不成整数比造成的抖动。</summary>
        public const bool DefaultVSync = true;

        /// <summary>关闭垂直同步时的默认帧率上限。</summary>
        public const int DefaultTargetFrameRate = 120;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplyDefaults() => SetFrameRateLimit(DefaultTargetFrameRate, DefaultVSync);

        /// <summary>开启垂直同步时帧率跟随显示器，frameRate 不生效；关闭时 frameRate ≤ 0 表示不限。</summary>
        public static void SetFrameRateLimit(int frameRate, bool vSync)
        {
            QualitySettings.vSyncCount = vSync ? 1 : 0;
            Application.targetFrameRate = !vSync && frameRate > 0 ? frameRate : -1;
        }
    }
}
