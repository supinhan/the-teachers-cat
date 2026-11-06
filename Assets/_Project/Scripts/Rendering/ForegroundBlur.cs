using System;
using UnityEngine.Rendering;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 前景房子的模糊（OccluderLayerFeature 在遮挡物图层叠回前做）。URP 的景深看不到这些房子：它们不进深度图，高斯模式也只模糊远处。
    /// 默认 0 不模糊，要的章节在 Volume Profile 里打开。
    /// </summary>
    [Serializable, VolumeComponentMenu("HD2D/Foreground Blur")]
    public sealed class ForegroundBlur : VolumeComponent
    {
        /// <summary>1080p 下的模糊半径（像素），随分辨率缩放。</summary>
        public ClampedFloatParameter radius = new(0, 0, 6);
    }
}
