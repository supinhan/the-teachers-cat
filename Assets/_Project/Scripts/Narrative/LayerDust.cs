using System;
using UnityEngine;

namespace TeachersCat.Narrative
{
    /// <summary>CG 图层上的浮尘：沿一道光（原图像素，From 到 To、宽 Width）飘着的小亮点，跟着图层一起移动缩放。</summary>
    [Serializable]
    public struct LayerDust
    {
        [Min(0)] public int Count;
        public Vector2 From, To;
        [Min(0)] public float Width;
    }
}
