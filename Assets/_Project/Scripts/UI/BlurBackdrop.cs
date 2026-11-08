using UnityEngine;
using UnityEngine.UIElements;

namespace TeachersCat.UI
{
    /// <summary>
    /// 界面的毛玻璃背景（策划 11-07）：把主相机当前的画面单独渲染一张（不带界面和演出的黑场遮罩），缩小后做几遍高斯模糊，
    /// 贴到页面的背景上。页面关掉时 Release。主菜单的画是界面贴图，用预先模糊好的 T_Menu_Scene_Blur，不走这里。
    /// </summary>
    public sealed class BlurBackdrop
    {
        private const int Downsample = 4, Iterations = 3;
        private const float Spread = 1.4f;

        private static readonly int DirectionId = Shader.PropertyToID("_Direction");
        private static readonly int SpreadId = Shader.PropertyToID("_Spread");

        private readonly Material _material;
        private RenderTexture _result;

        public BlurBackdrop(Shader shader)
        {
            if (shader) _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        /// <summary>渲染并模糊当前画面，设成 element 的背景图；没有相机或 shader 时什么都不做（保留 USS 的暗色）。</summary>
        public void Apply(VisualElement element)
        {
            var camera = Camera.main;
            if (!_material || !camera || element == null) return;
            Release();
            int width = Mathf.Max(16, Screen.width / Downsample), height = Mathf.Max(16, Screen.height / Downsample);
            var full = RenderTexture.GetTemporary(Screen.width / 2, Screen.height / 2, 24);
            var previous = camera.targetTexture;
            camera.targetTexture = full;
            camera.Render();
            camera.targetTexture = previous;
            _result = new RenderTexture(width, height, 0) { name = "BlurBackdrop", filterMode = FilterMode.Bilinear };
            var temp = RenderTexture.GetTemporary(width, height, 0);
            temp.filterMode = FilterMode.Bilinear;
            Graphics.Blit(full, _result);
            RenderTexture.ReleaseTemporary(full);
            _material.SetFloat(SpreadId, Spread);
            for (int i = 0; i < Iterations; i++)
            {
                _material.SetVector(DirectionId, new Vector4(1, 0));
                Graphics.Blit(_result, temp, _material);
                _material.SetVector(DirectionId, new Vector4(0, 1));
                Graphics.Blit(temp, _result, _material);
            }
            RenderTexture.ReleaseTemporary(temp);
            element.style.backgroundImage = Background.FromRenderTexture(_result);
        }

        /// <summary>已经渲染过就直接用上次的（暂停时画面不动：ESC 菜单和从它进的设置页共用一张）。</summary>
        public void ApplyCached(VisualElement element)
        {
            if (_result && element != null) element.style.backgroundImage = Background.FromRenderTexture(_result);
            else Apply(element);
        }

        public void Release()
        {
            if (!_result) return;
            _result.Release();
            Object.Destroy(_result);
            _result = null;
        }

        public void Dispose()
        {
            Release();
            if (_material) Object.Destroy(_material);
        }
    }
}
