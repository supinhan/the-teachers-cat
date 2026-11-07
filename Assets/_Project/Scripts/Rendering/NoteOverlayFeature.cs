using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 后处理之后再画音符（HD2D/NoteSprite）和落雷预警柱（HD2D/WarningColumn），不受景深和泛光影响。
    /// URP 的高斯景深按模糊过的远近范围合成，音符笔画很细，就算在焦平面上也会被背后的模糊吃掉，所以只能放到景深之后。
    /// 没有深度附件：着色器自己比场景深度，再按前景房子的不透明度盖住。
    /// </summary>
    public sealed class NoteOverlayFeature : ScriptableRendererFeature
    {
        private OverlayPass _pass;

        public override void Create()
        {
            _pass = new OverlayPass { renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing, requiresIntermediateTexture = true };
            _pass.ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData) => renderer.EnqueuePass(_pass);

        private sealed class OverlayPass : ScriptableRenderPass
        {
            private sealed class PassData
            {
                public RendererListHandle List;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var cameraData = frameData.Get<UniversalCameraData>();
                var resourceData = frameData.Get<UniversalResourceData>();
                if (resourceData.isActiveTargetBackBuffer || !resourceData.cameraDepthTexture.IsValid()) return;
                if (cameraData.cameraType != CameraType.Game && cameraData.cameraType != CameraType.SceneView) return;

                var renderingData = frameData.Get<UniversalRenderingData>();
                var lightData = frameData.Get<UniversalLightData>();
                var drawing = RenderingUtils.CreateDrawingSettings(new ShaderTagId("HD2DAfterPost"), renderingData, cameraData, lightData, SortingCriteria.CommonTransparent);
                var list = renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, drawing, new FilteringSettings(RenderQueueRange.all)));

                using var builder = renderGraph.AddRasterRenderPass<PassData>("HD2D Note Overlay", out var data);
                data.List = list;
                builder.UseRendererList(list);
                builder.UseTexture(resourceData.cameraDepthTexture);
                builder.UseAllGlobalTextures(true);   // 前景房子的图层
                builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.ReadWrite);
                builder.SetRenderFunc((PassData d, RasterGraphContext context) => context.cmd.DrawRendererList(d.List));
            }
        }
    }
}
