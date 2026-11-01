using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 分层像素体积雾的渲染：先按当前相机生成各雾层的像素雾图（浓度、光束、颜色），
    /// 再逐个屏幕像素求视线与各雾层的交点，只叠加位于场景表面之前的层。参数与烘焙数据来自场景中启用的 VolumetricFog。
    /// 每相机数据经 MaterialPropertyBlock 传入，不修改全局状态。
    /// </summary>
    public sealed class VolumetricFogFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader _shader;
        [SerializeField] private RenderPassEvent _event = RenderPassEvent.BeforeRenderingTransparents;
        [Tooltip("雾像素交界处的混合宽度（屏幕像素）")]
        [SerializeField, Range(0, 2)] private float _pixelEdgeWidth = 1f;

        private Material _material;
        private FogPass _pass;

        public override void Create()
        {
            _pass = new FogPass { renderPassEvent = _event, requiresIntermediateTexture = true };
            _pass.ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (!_shader || VolumetricFog.Active == null) return;
            if (!_material) _material = CoreUtils.CreateEngineMaterial(_shader);
            _pass.Material = _material;
            _pass.EdgeWidth = _pixelEdgeWidth;
            _pass.renderPassEvent = _event;
            renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing) => CoreUtils.Destroy(_material);

        private sealed class FogPass : ScriptableRenderPass
        {
            private const int GeneratePass = 0;
            private const int CompositePass = 1;

            public Material Material;
            public float EdgeWidth;

            private readonly Vector4[] _slices = new Vector4[VolumetricFog.MaxSlices];
            private readonly Vector4[] _bands = new Vector4[VolumetricFog.MaxSlices];
            private readonly MaterialPropertyBlock _block = new();

            private sealed class PassData
            {
                public Material Material;
                public MaterialPropertyBlock Block;
                public int Pass;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var fog = VolumetricFog.Active;
                var cameraData = frameData.Get<UniversalCameraData>();
                var resourceData = frameData.Get<UniversalResourceData>();
                if (fog == null || !Material) return;
                if (cameraData.cameraType != CameraType.Game && cameraData.cameraType != CameraType.SceneView) return;
                if (!resourceData.cameraDepthTexture.IsValid()) return;
                if (!fog.Layout(cameraData.camera, _slices, _bands, out Vector2Int size, out Vector4 layout, out Vector4 toLight)) return;

                _block.SetVectorArray(ShaderIds.FogSlices, _slices);
                _block.SetVectorArray(ShaderIds.FogSliceBands, _bands);
                _block.SetVector(ShaderIds.FogAtlasSize, new Vector4(1f / size.x, 1f / size.y, size.x, size.y));
                _block.SetVector(ShaderIds.FogLayout, new Vector4(layout.x, layout.y, layout.z, EdgeWidth));
                _block.SetVector(ShaderIds.FogToLight, toLight);

                var desc = new TextureDesc(size.x, size.y)
                {
                    colorFormat = GraphicsFormat.R8G8B8A8_UNorm,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    clearBuffer = false,
                    name = "_HD2D_FogAtlas",
                };
                TextureHandle atlas = renderGraph.CreateTexture(desc);

                using (var builder = renderGraph.AddRasterRenderPass<PassData>("HD2D Fog Generate", out var data))
                {
                    data.Material = Material;
                    data.Block = _block;
                    data.Pass = GeneratePass;
                    builder.SetRenderAttachment(atlas, 0, AccessFlags.WriteAll);
                    builder.SetGlobalTextureAfterPass(atlas, ShaderIds.FogAtlas);
                    builder.SetRenderFunc((PassData d, RasterGraphContext context) => Draw(d, context));
                }

                using (var builder = renderGraph.AddRasterRenderPass<PassData>("HD2D Fog Composite", out var data))
                {
                    data.Material = Material;
                    data.Block = _block;
                    data.Pass = CompositePass;
                    builder.UseTexture(atlas);
                    builder.UseTexture(resourceData.cameraDepthTexture);
                    builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.ReadWrite);
                    builder.SetRenderFunc((PassData d, RasterGraphContext context) => Draw(d, context));
                }
            }

            private static void Draw(PassData data, RasterGraphContext context) =>
                context.cmd.DrawProcedural(Matrix4x4.identity, data.Material, data.Pass, MeshTopology.Triangles, 3, 1, data.Block);
        }
    }
}
