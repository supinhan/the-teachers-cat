using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 应用画面设置。设置页面与 settings.json 接入前，启动时应用默认值。
    /// 默认值待 GameConfig 建立后迁入。
    /// </summary>
    public static class GraphicsSettingsApplier
    {
        /// <summary>设置页面接入前固定为 120 帧：关闭垂直同步，帧率不随显示器刷新率变化。</summary>
        public const bool DefaultVSync = false;

        /// <summary>关闭垂直同步时的帧率上限。</summary>
        public const int DefaultTargetFrameRate = 120;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplyDefaults()
        {
            SetFrameRateLimit(DefaultTargetFrameRate, DefaultVSync);
            // 猫与镜头按物理步移动、没有插值：物理步与帧率相同，每帧正好走一步，镜头移动才不会一顿一顿（50 步对 120 帧时有的帧不动）
            Time.fixedDeltaTime = 1f / DefaultTargetFrameRate;
        }

        /// <summary>开启垂直同步时帧率跟随显示器，frameRate 不生效；关闭时 frameRate ≤ 0 表示不限。</summary>
        public static void SetFrameRateLimit(int frameRate, bool vSync)
        {
            QualitySettings.vSyncCount = vSync ? 1 : 0;
            Application.targetFrameRate = !vSync && frameRate > 0 ? frameRate : -1;
        }
    }
}
