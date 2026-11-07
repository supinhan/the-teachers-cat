using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 应用画面设置。设置页面与 settings.json 接入前，启动时应用默认值。
    /// 默认值待 GameConfig 建立后迁入。
    /// 渲染分辨率以 1080p 为准：屏幕高度是 1080 的 k 倍（取整，4K 为 2）时按 1/k 渲染、再最近邻整数放大 k 倍，
    /// 美术像素在屏幕上的大小与原生渲染相同，开销与 1080p 相同；不到 2160 高时原生渲染。只在运行时改 URP Asset，退出时还原。
    /// </summary>
    public static class GraphicsSettingsApplier
    {
        /// <summary>设置页面接入前固定为 120 帧：关闭垂直同步，帧率不随显示器刷新率变化。</summary>
        public const bool DefaultVSync = false;

        /// <summary>关闭垂直同步时的帧率上限。</summary>
        public const int DefaultTargetFrameRate = 120;

        /// <summary>渲染分辨率的基准高度。</summary>
        public const int ReferenceHeight = 1080;

        private static float _savedScale = 1;
        private static UpscalingFilterSelection _savedFilter;
        private static UniversalRenderPipelineAsset _asset;

        /// <summary>整数放大倍数：屏幕高度为 1080 的几倍（至少 1）。</summary>
        public static int UpscaleFactor => Mathf.Max(1, Screen.height / ReferenceHeight);

        /// <summary>实际渲染的高度（像素），与着色器里的 _ScreenParams.y 一致。</summary>
        public static int RenderHeight => Screen.height / UpscaleFactor;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplyDefaults()
        {
            SetFrameRateLimit(DefaultTargetFrameRate, DefaultVSync);
            // 猫与镜头按物理步移动、没有插值：物理步与帧率相同，每帧正好走一步，镜头移动才不会一顿一顿（50 步对 120 帧时有的帧不动）
            Time.fixedDeltaTime = 1f / DefaultTargetFrameRate;

            _asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (!_asset) return;
            _savedScale = _asset.renderScale;
            _savedFilter = _asset.upscalingFilter;
            _asset.upscalingFilter = UpscalingFilterSelection.Point;   // 最近邻：整数倍放大后像素边缘仍是硬的
            RenderPipelineManager.beginContextRendering += UpdateRenderScale;
            Application.quitting += Restore;
        }

        // 每帧按当前屏幕高度更新（切换分辨率、窗口缩放后立即生效）
        private static void UpdateRenderScale(ScriptableRenderContext context, System.Collections.Generic.List<Camera> cameras)
        {
            float scale = 1f / UpscaleFactor;
            if (_asset && !Mathf.Approximately(_asset.renderScale, scale)) _asset.renderScale = scale;
        }

        // 编辑器里退出运行模式时还原，URP Asset 不留下运行时的改动
        private static void Restore()
        {
            RenderPipelineManager.beginContextRendering -= UpdateRenderScale;
            Application.quitting -= Restore;
            if (!_asset) return;
            _asset.renderScale = _savedScale;
            _asset.upscalingFilter = _savedFilter;
        }

        /// <summary>开启垂直同步时帧率跟随显示器，frameRate 不生效；关闭时 frameRate ≤ 0 表示不限。</summary>
        public static void SetFrameRateLimit(int frameRate, bool vSync)
        {
            QualitySettings.vSyncCount = vSync ? 1 : 0;
            Application.targetFrameRate = !vSync && frameRate > 0 ? frameRate : -1;
        }
    }
}
