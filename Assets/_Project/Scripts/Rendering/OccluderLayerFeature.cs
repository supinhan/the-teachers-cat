using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RendererUtils;
using UnityEngine.Rendering.Universal;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 遮挡透视，在不透明物体与天空之后：
    /// 1. 猫（及老师、NPC）所在房屋的正面墙与屋顶（HD2D/Graybox 的 "HD2DSeeThrough" 通道）半透明画回，并写模板标记 1；
    /// 2. 游戏平面前方的房子（HD2D/GrayboxOccluder）不进主场景，单独画成一张图（只有每栋最前面的表面，没有内部与地板），
    ///    再像后处理一样叠回画面：场景更近处不叠，盖在模板标记 1（猫、上一步的半透明正面）上按不透明度半透明，其余不透明；
    ///    镜头进入的那栋在图层里已按淡出程度变透明。图层共两层（深度剥离）：第二层是第一层之后另一栋房子的最前面的表面，
    ///    先叠第二层、再叠第一层，前面那栋半透明时透出后面那栋。平面后方的房子是普通灰盒，透过前景房子能看到。
    /// </summary>
    public sealed class OccluderLayerFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader _compositeShader;
        [SerializeField] private RenderPassEvent _event = RenderPassEvent.AfterRenderingSkybox;
        [Tooltip("盖在透视标记（猫、猫所在房屋的半透明正面）上时的不透明度")]
        [SerializeField, Range(0, 1)] private float _overPlayPlane = .3f;
        [SerializeField, Range(0, 1), Tooltip("第二层（前面那栋之后的另一栋）叠回时的不透明度倍率：多栋前景房子叠在一起时不至于把画面盖死")] private float _backLayerScale = .5f;

        private Material _material;
        private LayerPass _pass;

        public override void Create()
        {
            _pass = new LayerPass { renderPassEvent = _event };
            _pass.ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (!_compositeShader) return;
            if (!_material) _material = CoreUtils.CreateEngineMaterial(_compositeShader);
            _pass.Material = _material;
            _pass.OverPlayPlane = _overPlayPlane;
            _pass.BackLayerScale = _backLayerScale;
            _pass.renderPassEvent = _event;
            renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing) => CoreUtils.Destroy(_material);

        private sealed class LayerPass : ScriptableRenderPass
        {
            private const int OverPlayPlanePass = 0;
            private const int ElsewherePass = 1;
            private static readonly ShaderTagId LayerTag = new("HD2DOccluder");
            private static readonly ShaderTagId PeelTag = new("HD2DOccluderPeel");
            private static readonly ShaderTagId FrontTag = new("HD2DSeeThrough");

            public Material Material;
            public float OverPlayPlane;
            public float BackLayerScale;

            private readonly MaterialPropertyBlock _block = new();

            private sealed class LayerData
            {
                public RendererListHandle List;
            }

            private sealed class CompositeData
            {
                public Material Material;
                public MaterialPropertyBlock Block;
                public TextureHandle Color, Depth, BackColor, BackDepth;
                public float OverPlayPlane, BackLayerScale;
            }

            private static void Composite(RasterCommandBuffer cmd, CompositeData d, TextureHandle color, TextureHandle depth)
            {
                d.Block.SetTexture(ShaderIds.OccluderColor, color);
                d.Block.SetTexture(ShaderIds.OccluderDepth, depth);
                cmd.DrawProcedural(Matrix4x4.identity, d.Material, OverPlayPlanePass, MeshTopology.Triangles, 3, 1, d.Block);
                cmd.DrawProcedural(Matrix4x4.identity, d.Material, ElsewherePass, MeshTopology.Triangles, 3, 1, d.Block);
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var cameraData = frameData.Get<UniversalCameraData>();
                var resourceData = frameData.Get<UniversalResourceData>();
                var renderingData = frameData.Get<UniversalRenderingData>();
                if (!Material) return;
                if (cameraData.cameraType != CameraType.Game && cameraData.cameraType != CameraType.SceneView) return;
                if (!resourceData.cameraDepthTexture.IsValid()) return;

                var target = cameraData.cameraTargetDescriptor;
                var colorDesc = new TextureDesc(target.width, target.height)
                {
                    colorFormat = GraphicsFormat.R16G16B16A16_SFloat,   // 预乘颜色 + 覆盖度
                    msaaSamples = (MSAASamples)Mathf.Max(1, target.msaaSamples),
                    clearBuffer = true,
                    clearColor = Color.clear,
                    name = "_HD2D_OccluderColor",
                };
                TextureHandle color = renderGraph.CreateTexture(colorDesc);
                var depthDesc = colorDesc;
                depthDesc.colorFormat = GraphicsFormat.R32G32B32A32_SFloat;   // 线性深度、覆盖（恒为 1）、所属房子的 x、z；多重采样解析后除以覆盖即得边缘的值
                depthDesc.name = "_HD2D_OccluderDepth";
                TextureHandle depth = renderGraph.CreateTexture(depthDesc);
                var zDesc = colorDesc;
                zDesc.colorFormat = GraphicsFormat.None;
                zDesc.depthBufferBits = DepthBits.Depth32;
                zDesc.name = "_HD2D_OccluderZ";
                TextureHandle z = renderGraph.CreateTexture(zDesc);
                colorDesc.name = "_HD2D_OccluderBackColor";
                depthDesc.name = "_HD2D_OccluderBackDepth";
                zDesc.name = "_HD2D_OccluderBackZ";
                TextureHandle backColor = renderGraph.CreateTexture(colorDesc);
                TextureHandle backDepth = renderGraph.CreateTexture(depthDesc);
                TextureHandle backZ = renderGraph.CreateTexture(zDesc);

                if (Shader.GetGlobalFloat(ShaderIds.SeeThroughActive) > .5f)
                {
                    var frontDesc = new RendererListDesc(FrontTag, renderingData.cullResults, cameraData.camera)
                    {
                        sortingCriteria = SortingCriteria.CommonTransparent,
                        renderQueueRange = RenderQueueRange.all,
                    };
                    using var builder = renderGraph.AddRasterRenderPass<LayerData>("HD2D See-Through Front", out var data);
                    data.List = renderGraph.CreateRendererList(frontDesc);
                    builder.UseRendererList(data.List);
                    builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.ReadWrite);
                    builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.ReadWrite);   // 深度测试与模板写入
                    builder.UseAllGlobalTextures(true);   // 主光源阴影图
                    builder.SetRenderFunc((LayerData d, RasterGraphContext context) => context.cmd.DrawRendererList(d.List));
                }

                var listDesc = new RendererListDesc(LayerTag, renderingData.cullResults, cameraData.camera)
                {
                    sortingCriteria = SortingCriteria.CommonOpaque,
                    renderQueueRange = RenderQueueRange.opaque,
                };

                using (var builder = renderGraph.AddRasterRenderPass<LayerData>("HD2D Occluder Layer", out var data))
                {
                    data.List = renderGraph.CreateRendererList(listDesc);
                    builder.UseRendererList(data.List);
                    builder.SetRenderAttachment(color, 0, AccessFlags.Write);
                    builder.SetRenderAttachment(depth, 1, AccessFlags.Write);
                    builder.SetRenderAttachmentDepth(z, AccessFlags.Write);
                    builder.UseAllGlobalTextures(true);   // 主光源阴影图
                    builder.SetGlobalTextureAfterPass(depth, ShaderIds.OccluderPeelDepth);
                    builder.SetRenderFunc((LayerData d, RasterGraphContext context) => context.cmd.DrawRendererList(d.List));
                }

                var peelDesc = new RendererListDesc(PeelTag, renderingData.cullResults, cameraData.camera)
                {
                    sortingCriteria = SortingCriteria.CommonOpaque,
                    renderQueueRange = RenderQueueRange.opaque,
                };
                using (var builder = renderGraph.AddRasterRenderPass<LayerData>("HD2D Occluder Back Layer", out var data))
                {
                    data.List = renderGraph.CreateRendererList(peelDesc);
                    builder.UseRendererList(data.List);
                    builder.UseTexture(depth);   // 第一层的深度与所属房子
                    builder.SetRenderAttachment(backColor, 0, AccessFlags.Write);
                    builder.SetRenderAttachment(backDepth, 1, AccessFlags.Write);
                    builder.SetRenderAttachmentDepth(backZ, AccessFlags.Write);
                    builder.UseAllGlobalTextures(true);
                    builder.SetRenderFunc((LayerData d, RasterGraphContext context) => context.cmd.DrawRendererList(d.List));
                }

                using (var builder = renderGraph.AddRasterRenderPass<CompositeData>("HD2D Occluder Composite", out var data))
                {
                    data.Material = Material;
                    data.Block = _block;
                    data.Color = color;
                    data.Depth = depth;
                    data.BackColor = backColor;
                    data.BackDepth = backDepth;
                    data.OverPlayPlane = OverPlayPlane;
                    data.BackLayerScale = BackLayerScale;
                    builder.UseTexture(color);
                    builder.UseTexture(depth);
                    builder.UseTexture(backColor);
                    builder.UseTexture(backDepth);
                    builder.UseTexture(resourceData.cameraDepthTexture);
                    builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.ReadWrite);
                    builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.Read);   // 模板
                    builder.SetRenderFunc((CompositeData d, RasterGraphContext context) =>
                    {
                        // 由远到近：先叠第二层，再叠第一层
                        d.Block.SetFloat(ShaderIds.OccluderOverPlayPlane, d.OverPlayPlane);
                        d.Block.SetFloat(ShaderIds.OccluderLayerScale, d.BackLayerScale);
                        Composite(context.cmd, d, d.BackColor, d.BackDepth);
                        d.Block.SetFloat(ShaderIds.OccluderLayerScale, 1);
                        Composite(context.cmd, d, d.Color, d.Depth);
                    });
                }
            }
        }
    }
}
