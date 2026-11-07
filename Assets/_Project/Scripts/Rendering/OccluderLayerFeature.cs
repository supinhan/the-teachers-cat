using System.Collections.Generic;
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
    ///    镜头进入的那栋在图层里已按淡出程度变透明。图层分层（深度剥离）：后一层是前一层半透明处、再往后另一栋房子的最前面的表面，
    ///    由远到近叠回，前面那栋半透明时后面那栋照常显示：它自己没被视线穿过就不透明。有房子在透时多剥两层（前景房子最多排四排），否则只剥一层。平面后方的房子是普通灰盒，透过前景房子能看到。
    ///    叠回前每层各做一次高斯模糊（半径来自 Volume 的 ForegroundBlur，默认 0 不做）：图层是预乘的，边缘自然变软。
    /// </summary>
    public sealed class OccluderLayerFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader _compositeShader;
        [SerializeField] private RenderPassEvent _event = RenderPassEvent.AfterRenderingSkybox;
        [Tooltip("盖在透视标记（猫、猫所在房屋的半透明正面）上时的不透明度")]
        [SerializeField, Range(0, 1)] private float _overPlayPlane = .3f;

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
            _pass.renderPassEvent = _event;
            renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing) => CoreUtils.Destroy(_material);

        private sealed class LayerPass : ScriptableRenderPass
        {
            private const int OverPlayPlanePass = 0;
            private const int ElsewherePass = 1;
            private const int BlurPass = 2;
            private static readonly ShaderTagId LayerTag = new("HD2DOccluder");
            private static readonly ShaderTagId PeelTag = new("HD2DOccluderPeel");
            private static readonly ShaderTagId FrontTag = new("HD2DSeeThrough");
            private static readonly ShaderTagId FrontDepthTag = new("HD2DSeeThroughDepth");

            public Material Material;
            public float OverPlayPlane;

            private const int ExtraPeels = 2;   // 有房子在透时多剥的层数

            private readonly MaterialPropertyBlock _block = new();

            private sealed class LayerData
            {
                public RendererListHandle List;
            }

            private sealed class CompositeData
            {
                public Material Material;
                public MaterialPropertyBlock Block;
                public readonly List<(TextureHandle Color, TextureHandle Depth)> Layers = new();   // 由近到远
                public float OverPlayPlane;
            }

            private static void Composite(RasterCommandBuffer cmd, CompositeData d, TextureHandle color, TextureHandle depth)
            {
                d.Block.SetTexture(ShaderIds.OccluderColor, color);
                d.Block.SetTexture(ShaderIds.OccluderDepth, depth);
                cmd.DrawProcedural(Matrix4x4.identity, d.Material, OverPlayPlanePass, MeshTopology.Triangles, 3, 1, d.Block);
                cmd.DrawProcedural(Matrix4x4.identity, d.Material, ElsewherePass, MeshTopology.Triangles, 3, 1, d.Block);
            }

            private sealed class BlurData
            {
                public Material Material;
                public MaterialPropertyBlock Block;
                public TextureHandle Source;
                public Vector4 Step;
            }

            // 可分离高斯：横一遍、竖一遍
            private TextureHandle Blur(RenderGraph renderGraph, TextureHandle source, TextureDesc desc, float radius)
            {
                desc.msaaSamples = MSAASamples.None;
                desc.clearBuffer = false;
                desc.name = "_HD2D_OccluderBlurH";
                TextureHandle horizontal = renderGraph.CreateTexture(desc);
                desc.name = "_HD2D_OccluderBlurV";
                TextureHandle vertical = renderGraph.CreateTexture(desc);
                BlurStep(renderGraph, source, horizontal, new Vector4(1, 0, radius));
                BlurStep(renderGraph, horizontal, vertical, new Vector4(0, 1, radius));
                return vertical;
            }

            private void BlurStep(RenderGraph renderGraph, TextureHandle source, TextureHandle target, Vector4 step)
            {
                using var builder = renderGraph.AddRasterRenderPass<BlurData>("HD2D Occluder Blur", out var data);
                data.Material = Material;
                data.Block = _block;
                data.Source = source;
                data.Step = step;
                builder.UseTexture(source);
                builder.SetRenderAttachment(target, 0, AccessFlags.Write);
                builder.SetRenderFunc((BlurData d, RasterGraphContext context) =>
                {
                    d.Block.SetTexture(ShaderIds.OccluderBlurSource, d.Source);
                    d.Block.SetVector(ShaderIds.OccluderBlurStep, d.Step);
                    context.cmd.DrawProcedural(Matrix4x4.identity, d.Material, BlurPass, MeshTopology.Triangles, 3, 1, d.Block);
                });
            }

            // 透视立面最前面一层的线性深度：用单独的深度缓冲，场景深度不受影响，之后的透明物体照常画
            private static void RecordNearest(RenderGraph renderGraph, UniversalRenderingData renderingData, UniversalCameraData cameraData, RenderTextureDescriptor target)
            {
                var nearestDesc = new TextureDesc(target.width, target.height)
                {
                    colorFormat = GraphicsFormat.R32_SFloat,
                    clearBuffer = true,
                    clearColor = Color.white,   // 1 是 1000 米，比任何立面都远
                    name = "_HD2D_SeeThroughNearest",
                };
                TextureHandle nearest = renderGraph.CreateTexture(nearestDesc);
                var nearestZ = nearestDesc;
                nearestZ.colorFormat = GraphicsFormat.None;
                nearestZ.depthBufferBits = DepthBits.Depth32;
                nearestZ.name = "_HD2D_SeeThroughNearestZ";
                var list = new RendererListDesc(FrontDepthTag, renderingData.cullResults, cameraData.camera)
                {
                    sortingCriteria = SortingCriteria.CommonOpaque,
                    renderQueueRange = RenderQueueRange.all,
                };
                using var builder = renderGraph.AddRasterRenderPass<LayerData>("HD2D See-Through Nearest", out var data);
                data.List = renderGraph.CreateRendererList(list);
                builder.UseRendererList(data.List);
                builder.SetRenderAttachment(nearest, 0, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(renderGraph.CreateTexture(nearestZ), AccessFlags.Write);
                builder.SetGlobalTextureAfterPass(nearest, ShaderIds.SeeThroughNearest);
                builder.SetRenderFunc((LayerData d, RasterGraphContext context) => context.cmd.DrawRendererList(d.List));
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

                if (Shader.GetGlobalFloat(ShaderIds.SeeThroughActive) > .5f)
                {
                    RecordNearest(renderGraph, renderingData, cameraData, target);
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
                    builder.SetGlobalTextureAfterPass(color, ShaderIds.OccluderPeelColor);
                    builder.SetGlobalTextureAfterPass(color, ShaderIds.OccluderFront);   // 音符在后处理之后画，靠它被前景房子盖住
                    builder.SetRenderFunc((LayerData d, RasterGraphContext context) => context.cmd.DrawRendererList(d.List));
                }

                var peelDesc = new RendererListDesc(PeelTag, renderingData.cullResults, cameraData.camera)
                {
                    sortingCriteria = SortingCriteria.CommonOpaque,
                    renderQueueRange = RenderQueueRange.opaque,
                };
                var layers = new List<(TextureHandle Color, TextureHandle Depth)> { (color, depth) };
                int peels = 1 + (Shader.GetGlobalFloat(ShaderIds.SeeThroughVeilActive) > .5f ? ExtraPeels : 0);
                for (int i = 0; i < peels; i++)
                {
                    colorDesc.name = $"_HD2D_OccluderPeelColor{i}";
                    depthDesc.name = $"_HD2D_OccluderPeelDepth{i}";
                    zDesc.name = $"_HD2D_OccluderPeelZ{i}";
                    TextureHandle peelColor = renderGraph.CreateTexture(colorDesc);
                    TextureHandle peelDepth = renderGraph.CreateTexture(depthDesc);
                    using var builder = renderGraph.AddRasterRenderPass<LayerData>("HD2D Occluder Peel", out var data);
                    data.List = renderGraph.CreateRendererList(peelDesc);
                    builder.UseRendererList(data.List);
                    builder.UseTexture(layers[^1].Color);   // 前一层的不透明度
                    builder.UseTexture(layers[^1].Depth);   // 前一层的深度与所属房子
                    builder.SetRenderAttachment(peelColor, 0, AccessFlags.Write);
                    builder.SetRenderAttachment(peelDepth, 1, AccessFlags.Write);
                    builder.SetRenderAttachmentDepth(renderGraph.CreateTexture(zDesc), AccessFlags.Write);
                    builder.UseAllGlobalTextures(true);
                    builder.SetGlobalTextureAfterPass(peelDepth, ShaderIds.OccluderPeelDepth);
                    builder.SetGlobalTextureAfterPass(peelColor, ShaderIds.OccluderPeelColor);
                    builder.SetRenderFunc((LayerData d, RasterGraphContext context) => context.cmd.DrawRendererList(d.List));
                    layers.Add((peelColor, peelDepth));
                }

                float blur = VolumeManager.instance.stack.GetComponent<ForegroundBlur>().radius.value * target.height / 1080f;
                if (blur > 0 && cameraData.postProcessEnabled)
                    for (int i = 0; i < layers.Count; i++)
                        layers[i] = (Blur(renderGraph, layers[i].Color, colorDesc, blur), layers[i].Depth);

                using (var builder = renderGraph.AddRasterRenderPass<CompositeData>("HD2D Occluder Composite", out var data))
                {
                    data.Material = Material;
                    data.Block = _block;
                    data.OverPlayPlane = OverPlayPlane;
                    data.Layers.Clear();
                    foreach (var layer in layers)
                    {
                        data.Layers.Add(layer);
                        builder.UseTexture(layer.Color);
                        builder.UseTexture(layer.Depth);
                    }
                    builder.UseTexture(resourceData.cameraDepthTexture);
                    builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.ReadWrite);
                    builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.Read);   // 模板
                    builder.SetRenderFunc((CompositeData d, RasterGraphContext context) =>
                    {
                        d.Block.SetFloat(ShaderIds.OccluderOverPlayPlane, d.OverPlayPlane);
                        for (int i = d.Layers.Count - 1; i >= 0; i--)   // 由远到近
                            Composite(context.cmd, d, d.Layers[i].Color, d.Layers[i].Depth);
                    });
                }
            }
        }
    }
}
