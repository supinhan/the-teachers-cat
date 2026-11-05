using System.Collections.Generic;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>脚点线段与定向盒的扫掠触发；无需 Rigidbody 或物理 Trigger 回调。</summary>
    [RequireComponent(typeof(BoxCollider))]
    public abstract class SweptTriggerBox : MonoBehaviour
    {
        private static readonly List<SweptTriggerBox> Active = new List<SweptTriggerBox>();
        private readonly HashSet<PlayerController> _inside = new HashSet<PlayerController>();
        private BoxCollider _box;

        private struct Entry
        {
            public SweptTriggerBox Zone;
            public float Fraction;
            public int Id;
        }

        protected virtual void Awake()
        {
            _box = GetComponent<BoxCollider>();
            _box.isTrigger = true;
        }

        protected virtual void OnEnable()
        {
            if (!_box) _box = GetComponent<BoxCollider>();
            _box.isTrigger = true;
            _inside.Clear();
            if (!Active.Contains(this)) Active.Add(this);
        }

        protected virtual void OnDisable()
        {
            Active.Remove(this);
            _inside.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry() => Active.Clear();

        /// <summary>重生、传送或结束玩家生命周期时清除进入状态；不要扫掠传送轨迹。</summary>
        public static void ResetPlayer(PlayerController player)
        {
            foreach (var zone in Active)
                if (zone) zone._inside.Remove(player);
        }

        /// <summary>
        /// 每段实际运动完成后调用。按进入比例、实例编号依次派发，完整穿越窄区也只触发一次。
        /// 回调可能禁用区域，所以使用快照并在派发前重新检查有效性。
        /// </summary>
        public static void ProcessMovement(PlayerController player, Vector3 fromFoot, Vector3 toFoot)
        {
            if (!player || !player.isActiveAndEnabled || !Finite(fromFoot) || !Finite(toFoot)) return;
            var snapshot = Active.ToArray();
            var entries = new List<Entry>(snapshot.Length);
            foreach (var zone in snapshot)
            {
                if (!zone || !zone.isActiveAndEnabled || !zone._box) continue;
                if (!zone._box.enabled)
                {
                    zone._inside.Remove(player);
                    continue;
                }
                var box = zone._box;
                Vector3 from = box.transform.InverseTransformPoint(fromFoot) - box.center;
                Vector3 to = box.transform.InverseTransformPoint(toFoot) - box.center;
                Vector3 half = box.size * .5f;
                bool startsInside = Contains(from, half);
                bool endsInside = Contains(to, half);
                bool alreadyInside = startsInside && zone._inside.Contains(player);
                bool intersects = TryIntersectSegment(box, fromFoot, toFoot, out float fraction);
                if (endsInside) zone._inside.Add(player);
                else zone._inside.Remove(player);
                if (!alreadyInside && intersects)
                    entries.Add(new Entry { Zone = zone, Fraction = fraction, Id = zone.GetInstanceID() });
            }
            entries.Sort((a, b) =>
            {
                int order = a.Fraction.CompareTo(b.Fraction);
                return order != 0 ? order : a.Id.CompareTo(b.Id);
            });
            foreach (var entry in entries)
            {
                if (!player || !player.isActiveAndEnabled) break;
                var zone = entry.Zone;
                if (zone && zone.isActiveAndEnabled && zone._box && zone._box.enabled)
                    zone.OnPlayerEntered(player);
            }
        }

        protected abstract void OnPlayerEntered(PlayerController player);

        /// <summary>精确定向盒线段检测，支持旋转与非均匀缩放；进入比例在[0,1]内。</summary>
        public static bool TryIntersectSegment(BoxCollider box, Vector3 fromWorld, Vector3 toWorld,
            out float fraction)
        {
            fraction = 0;
            if (!box || !Finite(fromWorld) || !Finite(toWorld)) return false;
            Vector3 scale = box.transform.lossyScale;
            if (Mathf.Abs(scale.x) < .000001f || Mathf.Abs(scale.y) < .000001f ||
                Mathf.Abs(scale.z) < .000001f) return false;
            Vector3 half = box.size * .5f;
            if (!Finite(half) || half.x <= 0 || half.y <= 0 || half.z <= 0) return false;
            Vector3 from = box.transform.InverseTransformPoint(fromWorld) - box.center;
            Vector3 to = box.transform.InverseTransformPoint(toWorld) - box.center;
            if (!Finite(from) || !Finite(to)) return false;
            Vector3 delta = to - from;
            float enter = 0, exit = 1;
            for (int axis = 0; axis < 3; axis++)
            {
                if (Mathf.Abs(delta[axis]) < .0000001f)
                {
                    if (from[axis] < -half[axis] || from[axis] > half[axis]) return false;
                    continue;
                }
                float a = (-half[axis] - from[axis]) / delta[axis];
                float b = (half[axis] - from[axis]) / delta[axis];
                if (a > b) { float swap = a; a = b; b = swap; }
                enter = Mathf.Max(enter, a);
                exit = Mathf.Min(exit, b);
                if (enter > exit) return false;
            }
            fraction = enter;
            return true;
        }

        private static bool Contains(Vector3 point, Vector3 half) =>
            Mathf.Abs(point.x) <= half.x && Mathf.Abs(point.y) <= half.y && Mathf.Abs(point.z) <= half.z;
        private static bool Finite(Vector3 p) =>
            !float.IsNaN(p.x) && !float.IsInfinity(p.x) && !float.IsNaN(p.y) &&
            !float.IsInfinity(p.y) && !float.IsNaN(p.z) && !float.IsInfinity(p.z);

        protected virtual Color ZoneColor => new Color(.2f, .8f, 1f, .25f);
        protected virtual void OnDrawGizmos()
        {
            var box = GetComponent<BoxCollider>();
            if (!box) return;
            Matrix4x4 original = Gizmos.matrix;
            Color originalColor = Gizmos.color;
            Gizmos.matrix = box.transform.localToWorldMatrix;
            Gizmos.color = ZoneColor;
            Gizmos.DrawCube(box.center, box.size);
            Gizmos.color = new Color(ZoneColor.r, ZoneColor.g, ZoneColor.b, .9f);
            Gizmos.DrawWireCube(box.center, box.size);
            Gizmos.matrix = original;
            Gizmos.color = originalColor;
        }
    }
}
