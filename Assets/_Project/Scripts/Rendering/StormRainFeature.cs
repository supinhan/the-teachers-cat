using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 暴雨的全屏绘制（HD2D/StormRain）：分层平面光、多层雨幕、闪光。
    /// 要读场景颜色（雨丝受场景的光染色、闪光按场景颜色提亮），所以画到新的颜色图再换成相机颜色。
    /// 没有启用的 StormController 的章节不加这个通道。
    /// </summary>
    public sealed class StormRainFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader _shader;

        private Material _material;
        private RainPass _pass;

        public override void Create()
        {
            _pass = new RainPass { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing, requiresIntermediateTexture = true };
            _pass.ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (!_shader || StormController.Active == null) return;
            if (!_material) _material = CoreUtils.CreateEngineMaterial(_shader);
            _pass.Material = _material;
            renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing) => CoreUtils.Destroy(_material);

        private sealed class RainPass : ScriptableRenderPass
        {
            public Material Material;

            private sealed class PassData
            {
                public Material Material;
                public TextureHandle Source;
                public int Pass;
                public RendererListHandle List;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var cameraData = frameData.Get<UniversalCameraData>();
                var resourceData = frameData.Get<UniversalResourceData>();
                if (!Material || resourceData.isActiveTargetBackBuffer) return;
                if (cameraData.cameraType != CameraType.Game && cameraData.cameraType != CameraType.SceneView) return;
                if (!resourceData.cameraDepthTexture.IsValid()) return;

                var source = resourceData.activeColorTexture;
                var desc = renderGraph.GetTextureDesc(source);
                desc.name = "_HD2D_StormColor";
                desc.clearBuffer = false;
                desc.msaaSamples = MSAASamples.None;
                desc.depthBufferBits = DepthBits.None;
                var target = renderGraph.CreateTexture(desc);

                using (var builder = renderGraph.AddRasterRenderPass<PassData>("HD2D Storm Rain", out var data))
                {
                    data.Material = Material;
                    data.Source = source;
                    builder.UseTexture(source);
                    builder.UseTexture(resourceData.cameraDepthTexture);
                    builder.UseAllGlobalTextures(true);   // 前景房子的图层：盖住的地方没有水反光
                    builder.SetRenderAttachment(target, 0, AccessFlags.WriteAll);
                    builder.SetRenderFunc((PassData d, RasterGraphContext context) =>
                        Blitter.BlitTexture(context.cmd, d.Source, new Vector4(1, 1, 0, 0), d.Material, 0));
                }
                resourceData.cameraColor = target;
                Scatter(renderGraph, frameData, resourceData, target, desc);
            }

            // 光源透过雨雾化开：1/2 分辨率取亮的暖色，1/2、1/4、1/8、1/16 逐级各模糊一次（采样间距不超过两个纹素，否则灯会叠出一排重影），都叠回去。Pass 序号见 HD2D/StormRain
            private void Scatter(RenderGraph renderGraph, ContextContainer frameData, UniversalResourceData resourceData, TextureHandle color, TextureDesc full)
            {
                TextureHandle New(int divide, string name)
                {
                    var desc = full;
                    desc.width = Mathf.Max(1, full.width / divide);
                    desc.height = Mathf.Max(1, full.height / divide);
                    desc.name = name;
                    return renderGraph.CreateTexture(desc);
                }

                var bright = New(2, "_HD2D_ScatterBright");
                Step(renderGraph, color, bright, 1, AccessFlags.WriteAll);
                Notes(renderGraph, frameData, resourceData, bright);
                var source = bright;
                for (int i = 0; i < 4; i++)
                {
                    int divide = 2 << i;
                    var horizontal = New(divide, "_HD2D_ScatterH");
                    var level = New(divide, "_HD2D_ScatterV");
                    Step(renderGraph, source, horizontal, 2 + i * 2, AccessFlags.WriteAll);
                    Step(renderGraph, horizontal, level, 3 + i * 2, AccessFlags.WriteAll);
                    Step(renderGraph, level, color, 10, AccessFlags.ReadWrite);
                    source = level;
                }
            }

            // 音符在后处理之后才画，这里单独画进亮部图，才会跟着散射
            private static void Notes(RenderGraph renderGraph, ContextContainer frameData, UniversalResourceData resourceData, TextureHandle bright)
            {
                var renderingData = frameData.Get<UniversalRenderingData>();
                var drawing = RenderingUtils.CreateDrawingSettings(new ShaderTagId("HD2DScatterSource"), renderingData, frameData.Get<UniversalCameraData>(), frameData.Get<UniversalLightData>(), SortingCriteria.CommonTransparent);
                var list = renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, drawing, new FilteringSettings(RenderQueueRange.all)));
                using var builder = renderGraph.AddRasterRenderPass<PassData>("HD2D Storm Scatter Notes", out var data);
                data.List = list;
                builder.UseRendererList(list);
                builder.UseTexture(resourceData.cameraDepthTexture);
                builder.UseAllGlobalTextures(true);
                builder.SetRenderAttachment(bright, 0, AccessFlags.ReadWrite);
                builder.SetRenderFunc((PassData d, RasterGraphContext context) => context.cmd.DrawRendererList(d.List));
            }

            private void Step(RenderGraph renderGraph, TextureHandle source, TextureHandle target, int pass, AccessFlags access)
            {
                using var builder = renderGraph.AddRasterRenderPass<PassData>("HD2D Storm Scatter", out var data);
                data.Material = Material;
                data.Source = source;
                data.Pass = pass;
                builder.UseTexture(source);
                builder.SetRenderAttachment(target, 0, access);
                builder.SetRenderFunc((PassData d, RasterGraphContext context) =>
                    Blitter.BlitTexture(context.cmd, d.Source, new Vector4(1, 1, 0, 0), d.Material, d.Pass));
            }
        }
    }
}
