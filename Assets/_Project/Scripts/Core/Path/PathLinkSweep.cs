using UnityEngine;

namespace TeachersCat.Core
{
    /// <summary>有限数值的运动段与局部定向盒求交，不产生托管分配。</summary>
    public static class PathLinkSweep
    {
        public static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        public static bool IsFinite(Vector3 value) => IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        public static bool IsFinite(Matrix4x4 value)
        {
            for (int i = 0; i < 16; i++) if (!IsFinite(value[i])) return false;
            return true;
        }

        public static bool TryBox(Matrix4x4 worldToLocal, Vector3 size, Vector3 start, Vector3 end,
            out float entry, out float exit)
        {
            entry = 0; exit = 1;
            if (!IsFinite(worldToLocal) || !IsFinite(size) || size.x <= 0 || size.y <= 0 || size.z <= 0 ||
                !IsFinite(start) || !IsFinite(end)) return false;
            var a = worldToLocal.MultiplyPoint3x4(start);
            var b = worldToLocal.MultiplyPoint3x4(end);
            if (!IsFinite(a) || !IsFinite(b)) return false;
            for (int axis = 0; axis < 3; axis++)
            {
                double delta = (double)b[axis] - a[axis];
                double half = size[axis] * .5;
                if (System.Math.Abs(delta) < 1e-12)
                {
                    if (a[axis] < -half || a[axis] > half) return false;
                    continue;
                }
                double t0 = (-half - a[axis]) / delta;
                double t1 = (half - a[axis]) / delta;
                if (t0 > t1) { double swap = t0; t0 = t1; t1 = swap; }
                entry = Mathf.Max(entry, (float)t0);
                exit = Mathf.Min(exit, (float)t1);
                if (entry > exit) return false;
            }
            return true;
        }

        public static float GapXZ(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
    }
}
