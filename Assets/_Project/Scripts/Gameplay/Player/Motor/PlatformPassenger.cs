using System;
using System.Collections.Generic;
using TeachersCat.Core;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>普通平台的显式乘员。只支持世界竖直、单位缩放胶囊，不推挤非乘员。</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(CharacterController), typeof(PathFollower))]
    public sealed class PlatformPassenger : MonoBehaviour
    {
        private static readonly List<PlatformPassenger> Passengers = new List<PlatformPassenger>(16);
        private readonly RaycastHit[] _hits = new RaycastHit[64];
        private readonly Collider[] _overlaps = new Collider[64];
        private CharacterControllerMotor _motor;
        private float _carryTime = float.NegativeInfinity;
        private Vector3 _carryDelta;
        public Vector3 ActualCarryDelta => _carryTime == Time.fixedTime ? _carryDelta : Vector3.zero;
        public bool MovedThisFixedStep => ActualCarryDelta.sqrMagnitude > 1e-10f;
        public bool CarryAllowed { get; set; }
        public MovingPlatform Support { get; private set; }
        internal CharacterController Controller => _motor?.Controller;
        internal static int Count => Passengers.Count;
        internal static PlatformPassenger At(int i) => Passengers[i];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry() => Passengers.Clear();
        private void OnEnable() { if (!Passengers.Contains(this)) Passengers.Add(this); }
        private void OnDisable() { ClearSupport(); CarryAllowed = false; Passengers.Remove(this); }

        public void Bind(CharacterControllerMotor motor)
        {
            ClearSupport();
            _motor = motor ?? throw new ArgumentNullException(nameof(motor), "[PlatformPassenger] 运动适配器不能为空。");
            if (_motor.Controller.gameObject != gameObject)
                throw new ArgumentException("[PlatformPassenger] 只能绑定同一物体的运动适配器。", nameof(motor));
        }

        public void ClearSupport() { Support = null; _motor?.ClearGroundSupport(); }

        public void RefreshSupport()
        {
            Support = null;
            if (!isActiveAndEnabled || _motor == null || !Controller || !Controller.enabled) return;
            var collider = _motor.GroundSupportCollider;
            if (!collider || Physics.GetIgnoreCollision(Controller, collider) ||
                Physics.GetIgnoreLayerCollision(gameObject.layer, collider.gameObject.layer)) return;
            var platform = collider.GetComponent<MovingPlatform>();
            if (!platform || !platform.IsConfigurationValid() || platform.Collider != collider) return;
            // 陈旧的接地记录不能在角色已离开后继续建立承载。
            Vector3 center = transform.TransformPoint(Controller.center);
            float foot = center.y - Controller.height * .5f;
            var bounds = collider.bounds;
            float tolerance = Mathf.Min(.05f, Controller.skinWidth + .002f);
            if (Mathf.Abs(foot - bounds.max.y) > tolerance ||
                center.x < bounds.min.x || center.x > bounds.max.x ||
                center.z < bounds.min.z || center.z > bounds.max.z) return;
            Support = platform;
        }

        internal bool IsRider(MovingPlatform platform) => CarryAllowed && Support == platform;

        private bool Blocks(Collider other, Collider support)
        {
            return other && other != Controller && other != support && other.enabled && !other.isTrigger &&
                !other.transform.IsChildOf(transform) &&
                !Physics.GetIgnoreLayerCollision(gameObject.layer, other.gameObject.layer) &&
                !Physics.GetIgnoreCollision(Controller, other);
        }

        private bool ClearCapsule(Vector3 position, Collider support)
        {
            Vector3 center = position + Controller.center;
            float stem = Mathf.Max(0, Controller.height * .5f - Controller.radius);
            int count = Physics.OverlapCapsuleNonAlloc(center + Vector3.up * stem,
                center - Vector3.up * stem, Controller.radius, _overlaps, ~0, QueryTriggerInteraction.Ignore);
            if (count >= _overlaps.Length) return false;
            for (int i = 0; i < count; i++) if (Blocks(_overlaps[i], support)) return false;
            return true;
        }

        internal bool Preflight(Vector3 delta, MovingPlatform platform)
        {
            var t = transform;
            if (!_motor.CanExecuteCarry(delta) || !_motor.Follower.HasPath || (t.TransformVector(Vector3.up) - Vector3.up).sqrMagnitude > 1e-8f ||
                (t.TransformVector(Vector3.right) - Vector3.right).sqrMagnitude > 1e-8f ||
                (t.TransformVector(Vector3.forward) - Vector3.forward).sqrMagnitude > 1e-8f ||
                Controller.radius <= 0 || Controller.height < Controller.radius * 2) return false;
            float from = _motor.Follower.S, to = _motor.ProjectCarry(delta);
            // 首版只承诺直线路径段承载；预检与执行的曲线弦采样尚未统一，不能冒充事务安全。
            var table = _motor.Follower.Path.Table;
            Vector3 pathStart = table.Evaluate(from), pathEnd = table.Evaluate(to);
            Vector3 chord = pathEnd - pathStart;
            chord.y = 0;
            if (Mathf.Abs(chord.magnitude - Mathf.Abs(to - from)) > .001f) return false;
            if (delta.magnitude > 4f) return false;
            int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(to - from), Mathf.Abs(delta.y)) / .05f));
            if (steps > 1280) return false;
            Vector3 previous = t.position;
            if (!ClearCapsule(previous, platform.Collider)) return false;
            for (int j = 1; j <= steps; j++)
            {
                Vector3 next = _motor.Follower.Path.Evaluate(Mathf.Lerp(from, to, (float)j / steps));
                next.y = t.position.y + delta.y * j / steps;
                Vector3 shift = next - previous;
                float length = shift.magnitude;
                if (length > 0)
                {
                    Vector3 center = previous + Controller.center;
                    float stem = Controller.height * .5f - Controller.radius;
                    int count = Physics.CapsuleCastNonAlloc(center + Vector3.up * stem, center - Vector3.up * stem,
                        Controller.radius, shift / length, _hits, length, ~0, QueryTriggerInteraction.Ignore);
                    if (count >= _hits.Length) return false;
                    for (int i = 0; i < count; i++) if (Blocks(_hits[i].collider, platform.Collider)) return false;
                }
                if (!ClearCapsule(next, platform.Collider)) return false;
                // 端点或路径曲折导致平台顶面侵入胶囊时拒绝，而非先移动后回退。
                var bounds = platform.Collider.bounds;
                bounds.center += delta * j / steps;
                Vector3 c = next + Controller.center;
                float lower = c.y - (Controller.height * .5f - Controller.radius);
                float upper = c.y + (Controller.height * .5f - Controller.radius);
                Vector3 nearest = new Vector3(Mathf.Clamp(c.x, bounds.min.x, bounds.max.x),
                    Mathf.Clamp(Mathf.Clamp(bounds.center.y, lower, upper), bounds.min.y, bounds.max.y),
                    Mathf.Clamp(c.z, bounds.min.z, bounds.max.z));
                Vector3 axis = new Vector3(c.x, Mathf.Clamp(nearest.y, lower, upper), c.z);
                if ((nearest - axis).sqrMagnitude < Mathf.Pow(Mathf.Max(0, Controller.radius - Controller.skinWidth - .002f), 2)) return false;
                previous = next;
            }
            return true;
        }

        internal void CommitCarry(Vector3 delta, float dt, MovingPlatform platform)
        {
            Vector3 before = transform.position;
            _motor.MoveCarry(delta, dt, platform.Collider);
            _carryTime = Time.fixedTime;
            _carryDelta = transform.position - before;
        }

        internal void AfterCommit(MovingPlatform platform)
        {
            // 平台移出路径法向支撑范围后，不随法向偏离路径，也不保留旧承载。
            _motor.ProbeGround();
            RefreshSupport();
        }
    }
}
