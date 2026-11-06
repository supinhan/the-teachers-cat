using System.Collections.Generic;
using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>一段路上的构图：相对基础构图的偏移。放大倍率只增不减，基础倍率就是下限。</summary>
    [System.Serializable]
    public struct CameraComposition
    {
        [Tooltip("注视点偏移（米）")]
        public Vector3 Offset;
        [Tooltip("放大倍率增量：0.2 是放大到 1.2 倍")]
        [Min(0)] public float ZoomIn;
        [Tooltip("俯角增量（度）")]
        public float Pitch;
        [Tooltip("水平角增量（度）")]
        public float Yaw;
        [Tooltip("镜头倾斜（度）")]
        public float Roll;
        [Tooltip("领先距离的增量比例：-0.5 是领先减半")]
        [Range(-1, 1)] public float Lead;

        public static CameraComposition Lerp(in CameraComposition a, in CameraComposition b, float t) => new()
        {
            Offset = Vector3.Lerp(a.Offset, b.Offset, t),
            ZoomIn = Mathf.Lerp(a.ZoomIn, b.ZoomIn, t),
            Pitch = Mathf.Lerp(a.Pitch, b.Pitch, t),
            Yaw = Mathf.Lerp(a.Yaw, b.Yaw, t),
            Roll = Mathf.Lerp(a.Roll, b.Roll, t),
            Lead = Mathf.Lerp(a.Lead, b.Lead, t),
        };

        /// <summary>按权重混合：权重总和不到 1 时其余是基础构图，超过 1 时按比例分配。</summary>
        public static CameraComposition Blend(IReadOnlyList<(CameraComposition Composition, float Weight)> parts)
        {
            float total = 0;
            foreach (var part in parts) total += part.Weight;
            float scale = total > 1 ? 1 / total : 1;
            CameraComposition result = default;
            foreach (var part in parts)
            {
                float w = part.Weight * scale;
                result.Offset += part.Composition.Offset * w;
                result.ZoomIn += part.Composition.ZoomIn * w;
                result.Pitch += part.Composition.Pitch * w;
                result.Yaw += part.Composition.Yaw * w;
                result.Roll += part.Composition.Roll * w;
                result.Lead += part.Composition.Lead * w;
            }
            return result;
        }

        /// <summary>矩形范围的权重：范围内为 1，向外在 blend 米内平滑降到 0。</summary>
        public static float Weight(Vector2 position, Vector2 xRange, Vector2 yRange, float blend)
        {
            static float Edge(float v, Vector2 range, float width)
            {
                if (width <= 0) return v >= range.x && v <= range.y ? 1 : 0;
                return Mathf.SmoothStep(0, 1, (v - range.x + width) / width) * (1 - Mathf.SmoothStep(0, 1, (v - range.y) / width));
            }
            return Edge(position.x, xRange, blend) * Edge(position.y, yRange, blend);
        }
    }

    /// <summary>手工摆放的镜头构图：猫在这个范围内时 PathOrbitCamera 平滑换到这里的构图。</summary>
    public sealed class CameraZone : MonoBehaviour
    {
        private static readonly List<CameraZone> Active = new();
        private static readonly List<(CameraComposition, float)> Parts = new();

        [SerializeField] private Vector2 _xRange;
        [SerializeField] private Vector2 _yRange = new(-1000, 1000);
        [Tooltip("范围外渐变的距离（米）")]
        [SerializeField, Min(0)] private float _blend = 4;
        [SerializeField] private CameraComposition _composition;

        private void OnEnable() => Active.Add(this);
        private void OnDisable() => Active.Remove(this);

        /// <summary>猫所在位置的构图。</summary>
        public static CameraComposition Evaluate(Vector3 position)
        {
            Parts.Clear();
            foreach (var zone in Active)
            {
                float weight = CameraComposition.Weight(position, zone._xRange, zone._yRange, zone._blend);
                if (weight > 0) Parts.Add((zone._composition, weight));
            }
            return CameraComposition.Blend(Parts);
        }

        private void OnDrawGizmosSelected()
        {
            float yMin = Mathf.Max(_yRange.x, -5), yMax = Mathf.Min(_yRange.y, 40);
            Gizmos.color = new Color(.4f, .75f, .95f);
            Gizmos.DrawWireCube(new Vector3((_xRange.x + _xRange.y) / 2, (yMin + yMax) / 2, transform.position.z),
                new Vector3(_xRange.y - _xRange.x, yMax - yMin, .1f));
        }
    }
}
