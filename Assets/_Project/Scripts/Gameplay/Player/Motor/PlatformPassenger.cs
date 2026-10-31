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
        // 只读原始所有权；不能把 Motor 的单向临时忽略当作外部永久忽略。
        internal bool IsOriginallyIgnored(Collider collider) => _motor != null && _motor.IsOriginallyIgnored(collider);
        internal static int Count => Passengers.Count;
        internal static PlatformPassenger At(int i) => Passengers[i];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry() => Passengers.Clear();
        private void OnEnable() { if (!Passengers.Contains(this)) Passengers.Add(this); }
        private void OnDisable() { EndPlatformStep(); _motor?.RestoreCollisions(); ClearSupport(); CarryAllowed = false; Passengers.Remove(this); }

        public void Bind(CharacterControllerMotor motor)
        {
            EndPlatformStep();
            _motor?.RestoreCollisions();
            ClearSupport();
            _motor = motor ?? throw new ArgumentNullException(nameof(motor), "[PlatformPassenger] 运动适配器不能为空。");
            if (_motor.Controller.gameObject != gameObject)
                throw new ArgumentException("[PlatformPassenger] 只能绑定同一物体的运动适配器。", nameof(motor));
        }

        private PlatformCharacterStepContext _ownStep;
        private bool _hasOwnStep;

        internal bool HasPublishedOwnStep => _hasOwnStep;
        // 当前平台只证明单路径轨迹；潜在切换本步拒绝动态平台提交，避免遗漏目标路径的包络。
        internal bool HasPotentialPathTransition
        {
            get
            {
                if (!_hasOwnStep || !_ownStep.Path) return false;
                float start = _ownStep.CurrentS;
                float end = start + _ownStep.FirstMotion.DeltaS;
                float last = end + (_ownStep.HasSplit ? _ownStep.SecondMotion.DeltaS : 0);
                float low = Mathf.Min(start, Mathf.Min(end, last)), high = Mathf.Max(start, Mathf.Max(end, last));
                foreach (var link in _ownStep.Path.OutgoingLinks)
                    if (link && link.isActiveAndEnabled && link.FromS >= low && link.FromS <= high) return true;
                return false;
            }
        }
        internal Bounds CurrentExpandedBounds
        {
            get
            {
                var bounds = Controller.bounds;
                float skin = Controller.skinWidth;
                bounds.Expand(new Vector3(2 * (skin + .02f), 2 * skin, 2 * (skin + .02f)));
                return bounds;
            }
        }

        public void ClearOwnStep() { _motor?.EndPlatformStep(); _hasOwnStep = false; }

        /// <summary>在 Controller 的完整 own step finally 调用，不可在 split 第一段 Move 后调用。</summary>
        public void EndPlatformStep() => ClearOwnStep();

        internal void GrantPlatformPassage(Collider support, float fixedTime) =>
            _motor?.GrantPlatformPassage(support, fixedTime);

        /// <summary>首次从下方上穿，后续按角色—平台所有权维持至安全脱离；不要求单步越顶。</summary>
        internal bool CanPassFromBelow(Collider support, Bounds platform, Vector3 delta)
        {
            if (!Finite(delta) || !TryGetOwnMotionEnvelope(out _)) return false;
            var c = _ownStep;
            // 只认成功从下提交的 recovery，不能用普通单向临时 ignore 冒充上穿身份。
            // 已批准者允许在顶面阈值继续上升，也允许仍穿插时向下退出。
            if (_motor.HasOngoingPlatformPassage(support)) return true;
            if (c.FirstMotion.DeltaY < 0 || (c.HasSplit && c.SecondMotion.DeltaY < 0)) return false;
            float rise = c.FirstMotion.DeltaY + (c.HasSplit ? c.SecondMotion.DeltaY : 0);
            if (rise <= 0) return false;
            float tolerance = Mathf.Min(.05f, Mathf.Max(.002f, c.Skin + .002f));
            float foot = c.StartPosition.y + c.Center.y - c.Height * .5f;
            return foot < platform.max.y - tolerance;
        }

        /// <summary>
        /// 仅允许最终平台位置上的顺序落地，不计算动态 TOI 或剩余时间滑动。
        /// 只豁免 future envelope；不授予 passage，平台对当前胶囊的完整物理查询仍须通过。
        /// </summary>
        internal bool CanLandAtFinalTop(Bounds platform, Vector3 delta)
        {
            if (!Finite(delta) || delta.x != 0 || delta.z != 0 ||
                !TryGetOwnMotionEnvelope(out _)) return false;
            var c = _ownStep;
            if (c.FirstMotion.DeltaS != 0 || (c.HasSplit && c.SecondMotion.DeltaS != 0) ||
                c.FirstMotion.DeltaY > 0 || (c.HasSplit && c.SecondMotion.DeltaY > 0)) return false;
            float fall = c.FirstMotion.DeltaY + (c.HasSplit ? c.SecondMotion.DeltaY : 0);
            if (!Finite(fall) || fall >= 0) return false;
            // DeltaS=0 也必须排除路径投影导致的水平修正。
            Vector3 projected = c.Table.Evaluate(c.CurrentS);
            if (projected.x != c.StartPosition.x || projected.z != c.StartPosition.z) return false;
            float top0 = platform.max.y, top1 = top0 + delta.y;
            float foot = c.StartPosition.y + c.Center.y - c.Height * .5f;
            float margin = c.Skin + .03f;
            if (!Finite(top0) || !Finite(top1) || !Finite(foot) || !Finite(foot + fall) ||
                !Finite(margin) || !(foot > Mathf.Max(top0, top1) + margin) ||
                !(foot + fall <= top1 - margin)) return false;
            // 完整胶囊投影位于最终 Box 内；不批准侧边擦碰作为落地。
            Vector3 center = c.StartPosition + c.Center;
            float inset = c.Radius + c.Skin;
            return center.x >= platform.min.x + inset && center.x <= platform.max.x - inset &&
                center.z >= platform.min.z + inset && center.z <= platform.max.z - inset;
        }

        /// <summary>由角色准备阶段发布；无拆分时 firstMotion 必须为完整请求。</summary>
        public void PublishOwnStep(float stepTime, Vector3 startPosition, float currentS,
            PathMotionRequest firstMotion, PathMotionRequest secondMotion, bool hasSplit)
        {
            ClearOwnStep();
            if (!isActiveAndEnabled || _motor == null || !Controller || !Controller.enabled || !_motor.Follower.HasPath) return;
            _ownStep = new PlatformCharacterStepContext(stepTime, startPosition, currentS,
                firstMotion, secondMotion, hasSplit, _motor.Follower, Controller);
            _hasOwnStep = true;
        }

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        private static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);

        /// <summary>只接受当前步、原路径及原姿态的直线运动；包含每个拆分极点与完整胶囊。</summary>
        public bool TryGetOwnMotionEnvelope(out Bounds envelope)
        {
            envelope = default;
            if (!_hasOwnStep || !isActiveAndEnabled || _motor == null || !Controller || !Controller.enabled) return false;
            var c = _ownStep;
            var follower = _motor.Follower;
            var t = transform;
            if (c.StepTime != Time.fixedTime || !follower.HasPath || follower.Path != c.Path ||
                !ReferenceEquals(follower.Path.Table, c.Table) || follower.S != c.CurrentS ||
                !t.position.Equals(c.StartPosition) || !t.localToWorldMatrix.Equals(c.Pose) ||
                !c.Path.transform.localToWorldMatrix.Equals(c.PathPose) ||
                !Controller.center.Equals(c.Center) || Controller.radius != c.Radius ||
                Controller.height != c.Height || Controller.skinWidth != c.Skin ||
                (t.TransformVector(Vector3.up) - Vector3.up).sqrMagnitude > 1e-8f ||
                (t.TransformVector(Vector3.right) - Vector3.right).sqrMagnitude > 1e-8f ||
                (t.TransformVector(Vector3.forward) - Vector3.forward).sqrMagnitude > 1e-8f ||
                !Finite(c.StartPosition) || !Finite(c.CurrentS) || !Finite(c.Radius) || !Finite(c.Height) ||
                !Finite(c.Skin) || !Finite(c.Center) || c.Radius <= 0 || c.Height < c.Radius * 2 || c.Skin < 0 ||
                !Finite(c.FirstMotion.DeltaS) || !Finite(c.FirstMotion.DeltaY) ||
                (c.HasSplit && (!Finite(c.SecondMotion.DeltaS) || !Finite(c.SecondMotion.DeltaY)))) return false;
            float s1 = c.Table.Clamp(c.CurrentS + c.FirstMotion.DeltaS);
            float s2 = c.HasSplit ? c.Table.Clamp(s1 + c.SecondMotion.DeltaS) : s1;
            // 跨路径的自身轨迹不能冒充原路径直线包络。平台在此步保守拒绝相遇。
            foreach (var link in c.Path.OutgoingLinks)
            {
                if (!link || !link.isActiveAndEnabled) continue;
                float low = Mathf.Min(c.CurrentS, Mathf.Min(s1, s2));
                float high = Mathf.Max(c.CurrentS, Mathf.Max(s1, s2));
                if (link.FromS >= low && link.FromS <= high) return false;
            }
            if (!Straight(c.Table, c.CurrentS, s1) || !Straight(c.Table, s1, s2)) return false;
            Vector3 first = c.Table.Evaluate(s1); first.y = c.StartPosition.y + c.FirstMotion.DeltaY;
            Vector3 second = c.Table.Evaluate(s2); second.y = first.y + (c.HasSplit ? c.SecondMotion.DeltaY : 0);
            if (!Finite(first) || !Finite(second)) return false;
            // 同时覆盖原始偏离位置及理想路径位置；水平额外包含 Motor 的 .02 投影修正。
            envelope = new Bounds(c.StartPosition + c.Center, Vector3.zero);
            envelope.Encapsulate(first + c.Center);
            envelope.Encapsulate(second + c.Center);
            Vector3 projected = c.Table.Evaluate(c.CurrentS); projected.y = c.StartPosition.y;
            envelope.Encapsulate(projected + c.Center);
            envelope.Expand(new Vector3(2 * (c.Radius + c.Skin + .02f), c.Height + 2 * c.Skin,
                2 * (c.Radius + c.Skin + .02f)));
            return true;
        }

        private static bool Straight(ArcLengthTable table, float from, float to)
        {
            // 水平弧长等于端点弦长才是直线；拆分分别校验，反向折返不能相抵。
            // 远坐标查表会产生浮点舍入，采用与平台承载一致的毫米容差。
            return Mathf.Abs(Vector3.Distance(table.Evaluate(from), table.Evaluate(to)) - Mathf.Abs(to - from)) <= .001f;
        }

        internal bool SeparatesAbove(Bounds platform, Vector3 delta)
        {
            // 仅允许原本贴顶且全程向上/静止、平台严格下降的安全分离；不放行穿越顶面。
            if (delta.y >= 0 || !TryGetOwnMotionEnvelope(out _)) return false;
            var c = _ownStep;
            float foot = c.StartPosition.y + c.Center.y - c.Height * .5f;
            return foot >= platform.max.y - Mathf.Min(.05f, c.Skin + .002f) &&
                c.FirstMotion.DeltaY >= 0 && (!c.HasSplit || c.SecondMotion.DeltaY >= 0);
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
