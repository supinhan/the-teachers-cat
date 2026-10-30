using System;
using System.Collections.Generic;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>
    /// 显式的世界向上单向平顶标记：仅支持同物体启用的非trigger BoxCollider，
    /// 且世界变换不能旋转、倾斜、剪切或反向缩放。无效标记退回普通碰撞体，
    /// 本组件不修改碰撞体或层矩阵。可与同 Box 的有效平移平台组合并承载已接地角色；
    /// 非乘员与运动平台相遇由平台保守拒绝，不承诺动态交叉落地、旋转平台或主动下穿。
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(BoxCollider))]
    public sealed class OneWayPlatform : MonoBehaviour
    {
        private static readonly List<OneWayPlatform> Platforms = new List<OneWayPlatform>(32);
        internal static event Action<OneWayPlatform> Unavailable;
        internal static int Count => Platforms.Count;
        internal static OneWayPlatform At(int index) => Platforms[index];
        private BoxCollider _box;
        public BoxCollider Collider => _box ? _box : (_box = GetComponent<BoxCollider>());

        /// <summary>trigger、禁用碰撞体、旋转、剪切或退化缩放均返回false。</summary>
        public bool TryGetTop(out float top)
        {
            top = 0;
            var box = Collider;
            if (!isActiveAndEnabled || !box || !box.enabled || box.isTrigger) return false;
            var t = box.transform;
            Vector3 x = t.TransformVector(Vector3.right);
            Vector3 y = t.TransformVector(Vector3.up);
            Vector3 z = t.TransformVector(Vector3.forward);
            if (x.sqrMagnitude < .000001f || y.sqrMagnitude < .000001f || z.sqrMagnitude < .000001f ||
                Vector3.Dot(x.normalized, Vector3.right) < .99999f ||
                Vector3.Dot(y.normalized, Vector3.up) < .99999f ||
                Vector3.Dot(z.normalized, Vector3.forward) < .99999f) return false;
            top = box.bounds.max.y;
            return true;
        }

        private void OnEnable()
        {
            _box = GetComponent<BoxCollider>();
            if (!Platforms.Contains(this)) Platforms.Add(this);
        }

        private void OnDisable()
        {
            Platforms.Remove(this);
            Unavailable?.Invoke(this);
        }
    }
}
