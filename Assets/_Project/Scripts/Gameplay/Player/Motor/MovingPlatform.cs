using System;
using System.Collections.Generic;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>
    /// 平移平台：只接受世界轴对齐、固定正缩放的单 BoxCollider 运动学刚体。
    /// 仅携带真实接地且获授权的路径乘员；只读预检全体后统一提交，不推挤非乘员。
    /// 外部先 prepare，再由 FixedUpdate 或固定步协调器 commit；没有请求时保持静止。
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent, RequireComponent(typeof(BoxCollider), typeof(Rigidbody))]
    public sealed class MovingPlatform : MonoBehaviour
    {
        private const float SegmentLength = .25f;
        private const int MaxSegments = 256;
        private static readonly List<MovingPlatform> Platforms = new List<MovingPlatform>(32);
        private readonly RaycastHit[] _hits = new RaycastHit[64];
        private readonly Collider[] _overlaps = new Collider[64];
        private BoxCollider _box;
        private Rigidbody _body;
        private readonly List<Collider> _colliders = new List<Collider>(4);
        private readonly List<PlatformPassenger> _riders = new List<PlatformPassenger>(16);
        // 与 _riders 分离：允许穿越者没有承载身份，统一用于包络/起点/扫掠查询scope。
        private readonly List<PlatformPassenger> _passages = new List<PlatformPassenger>(8);
        private bool _prepared;
        private Vector3 _plannedDelta;
        private Vector3 _preparedPosition;
        private Vector3 _preparedCenter, _preparedExtents;
        private Vector3 _fixedScale, _fixedBoxCenter, _fixedBoxSize;
        private bool _geometryCaptured;
        private float _plannedDt;
        private float _lastCommitTime = float.NegativeInfinity;

        public static int Count => Platforms.Count;
        public static MovingPlatform At(int index) => Platforms[index];
        public static event Action<MovingPlatform> Unavailable;
        public BoxCollider Collider => _box;
        public Vector3 PreviousWorldPosition { get; private set; }
        public Vector3 CurrentWorldPosition { get; private set; }
        public Vector3 ActualDelta { get; private set; }
        public Vector3 Velocity { get; private set; }
        /// <summary>每个消耗的请求加一，包括提交时被阻挡的请求；空闲步不增加。</summary>
        public ulong StepSequence { get; private set; }
        public bool HasPreparedMove => _prepared;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry()
        {
            // 关闭 Domain Reload 时也不把上次运行的实例和订阅带入下一次运行。
            Platforms.Clear();
            Unavailable = null;
        }

        private void OnEnable()
        {
            _box = GetComponent<BoxCollider>();
            _body = GetComponent<Rigidbody>();
            // 列表复用；首次挂载时可能扩容，稳定运动步不分配。
            GetComponentsInChildren(true, _colliders);
            _body.isKinematic = true;
            _body.useGravity = false;
            _body.interpolation = RigidbodyInterpolation.None;
            ResetMotion();
            _lastCommitTime = float.NegativeInfinity;
            // 本次启用首次有效配置建立固定几何；禁用后可重新配置。
            _geometryCaptured = false;
            if (!Platforms.Contains(this)) Platforms.Add(this);
        }

        private void OnDisable()
        {
            CancelPreparedMove();
            ResetMotion();
            Platforms.Remove(this);
            for (int i = 0; i < PlatformPassenger.Count; i++)
                if (PlatformPassenger.At(i).Support == this) PlatformPassenger.At(i).ClearSupport();
            _riders.Clear();
            Unavailable?.Invoke(this);
        }

        private void ResetMotion()
        {
            PreviousWorldPosition = CurrentWorldPosition = transform.position;
            ActualDelta = Velocity = Vector3.zero;
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);

        /// <summary>结构无效时拒绝运动；启用的单向标记必须有效且引用同一 Box。</summary>
        public bool IsConfigurationValid()
        {
            GetComponentsInChildren(true, _colliders);
            if (!isActiveAndEnabled || !_box || !_box.enabled || _box.isTrigger ||
                _colliders.Count != 1 || _colliders[0] != _box ||
                !_body || !_body.isKinematic || _box.attachedRigidbody != _body) return false;
            var marker = GetComponent<OneWayPlatform>();
            // 禁用标记没有单向语义，仍按普通实体移动；有效组合不等于支持动态交叉落地。
            if (marker && marker.isActiveAndEnabled &&
                (marker.Collider != _box || !marker.TryGetTop(out _))) return false;
            var t = transform;
            // 不能仅看lossyScale：带旋转的非均匀父缩放可能产生剪切，负缩放也不能互相抵消。
            for (var ancestor = t; ancestor; ancestor = ancestor.parent)
            {
                Vector3 s = ancestor.localScale;
                if (!Finite(s) || s.x <= 0 || s.y <= 0 || s.z <= 0) return false;
            }
            Vector3 x = t.TransformVector(Vector3.right), y = t.TransformVector(Vector3.up),
                z = t.TransformVector(Vector3.forward);
            if (!Finite(t.position) || !Finite(x) || !Finite(y) || !Finite(z) ||
                x.x <= 0 || y.y <= 0 || z.z <= 0 ||
                (x.normalized - Vector3.right).sqrMagnitude >= .00000001f ||
                (y.normalized - Vector3.up).sqrMagnitude >= .00000001f ||
                (z.normalized - Vector3.forward).sqrMagnitude >= .00000001f ||
                !Finite(_box.center) || !Finite(_box.size) ||
                _box.size.x <= 0 || _box.size.y <= 0 || _box.size.z <= 0) return false;
            Vector3 scale = new Vector3(x.x, y.y, z.z);
            Vector3 center = t.TransformPoint(_box.center);
            Vector3 extents = Vector3.Scale(_box.size * .5f, scale);
            if (!Finite(center) || !Finite(extents) || extents.x <= 0 || extents.y <= 0 || extents.z <= 0) return false;
            if (_geometryCaptured)
                return scale.Equals(_fixedScale) && _box.center.Equals(_fixedBoxCenter) && _box.size.Equals(_fixedBoxSize);
            _fixedScale = scale; _fixedBoxCenter = _box.center; _fixedBoxSize = _box.size;
            _geometryCaptured = true;
            return true;
        }

        /// <summary>
        /// 只预检查并排队，不移动平台。每次调用替换旧请求，失败也取消旧请求。
        /// dt 为本次协调步时长；位移超过 64 世界单位时拒绝，避免无界热路径。
        /// </summary>
        public bool TryPrepareMove(Vector3 plannedDelta, float dt)
        {
            CancelPreparedMove();
            if (!Finite(plannedDelta) || !Finite(dt) || dt <= 0f ||
                !Finite(plannedDelta / dt) || !Finite(transform.position + plannedDelta) ||
                !IsConfigurationValid()) return false;
            Physics.SyncTransforms();
            if (!CanTraverse(plannedDelta)) return false;
            _preparedPosition = transform.position;
            _preparedCenter = _box.bounds.center;
            _preparedExtents = _box.bounds.extents;
            _plannedDelta = plannedDelta;
            _plannedDt = dt;
            _prepared = true;
            return true;
        }

        /// <summary>与 TryPrepareMove 相同：返回 true 仅表示预检查通过，需等待固定步提交。</summary>
        public bool TryMove(Vector3 plannedDelta, float dt) => TryPrepareMove(plannedDelta, dt);
        public void CancelPreparedMove() { _prepared = false; }

        /// <summary>
        /// 仅固定步调用。重新检查当前物理世界；位置被外部改动、结构改变或阻挡时整步拒绝。
        /// 同一固定步最多消耗一个请求。返回 true 表示已提交，实际位移由公开快照读取。
        /// </summary>
        public bool CommitPreparedMove()
        {
            if (!Time.inFixedTimeStep || !_prepared || _lastCommitTime == Time.fixedTime) return false;
            _prepared = false;
            _lastCommitTime = Time.fixedTime;
            StepSequence++;
            ResetMotion();
            if (!IsConfigurationValid() || transform.position != _preparedPosition) return false;
            Physics.SyncTransforms();
            if (!_box.bounds.center.Equals(_preparedCenter) || !_box.bounds.extents.Equals(_preparedExtents)) return false;
            if (!CanTraverse(_plannedDelta)) return false;
            // 全部乘员和平台均已完成只读预检，再提交；不能先挪部分角色再发现阻挡。
            // 角色先移动且临时忽略支撑，下降时平台不会卡住胶囊。
            for (int i = 0; i < _riders.Count; i++) _riders[i].CommitCarry(_plannedDelta, _plannedDt, this);
            _body.position = PreviousWorldPosition + _plannedDelta;
            CurrentWorldPosition = _body.position;
            ActualDelta = CurrentWorldPosition - PreviousWorldPosition;
            Velocity = ActualDelta / _plannedDt;
            Physics.SyncTransforms();
            for (int i = 0; i < _riders.Count; i++) _riders[i].AfterCommit(this);
            // 所有可能拒绝或执行失败的阶段均已结束；只对实际成功提交授予 own-step 租约。
            for (int i = 0; i < _passages.Count; i++)
                _passages[i].GrantPlatformPassage(_box, Time.fixedTime);
            return true;
        }

        private void FixedUpdate()
        {
            if (_lastCommitTime == Time.fixedTime) return;
            if (_prepared) CommitPreparedMove();
            else ResetMotion();
        }

        private bool Blocks(Collider other)
        {
            if (!other || other == _box || !other.enabled || other.isTrigger) return false;
            for (int i = 0; i < _riders.Count; i++)
                if (_riders[i].Controller == other) return false;
            for (int i = 0; i < _passages.Count; i++)
                if (_passages[i].Controller == other) return false;
            if (Physics.GetIgnoreLayerCollision(gameObject.layer, other.gameObject.layer)) return false;
            if (other is CharacterController controller)
            {
                // 单向 Motor 当前写入的临时 pair-ignore 不能隐藏即将被平台扫到的角色。
                // 仅已绑定该 CC 的 passenger 能证明原始 ignore；未知角色一律保守阻挡。
                var passenger = controller.GetComponent<PlatformPassenger>();
                return !passenger || passenger.Controller != controller || !passenger.IsOriginallyIgnored(_box);
            }
            return !Physics.GetIgnoreCollision(_box, other);
        }

        private bool ClearAt(Vector3 center, Vector3 extents)
        {
            int count = Physics.OverlapBoxNonAlloc(center, extents, _overlaps,
                Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            // 缓冲饱和时无法证明安全，整步拒绝。
            if (count >= _overlaps.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var other = _overlaps[i];
                if (!Blocks(other)) continue;
                // 非乘员接触也保守拒绝；不承诺贴地滑动或主动推挤。
                return false;
            }
            return true;
        }

        private bool CanTraverse(Vector3 delta)
        {
            _riders.Clear();
            _passages.Clear();
            for (int i = 0; i < PlatformPassenger.Count; i++)
            {
                var passenger = PlatformPassenger.At(i);
                passenger.RefreshSupport();
                if (!passenger.IsRider(this)) continue;
                _riders.Add(passenger);
            }
            float distance = delta.magnitude;
            if (!Finite(distance) || distance > SegmentLength * MaxSegments) return false;
            Bounds platformBounds = _box.bounds;
            var marker = GetComponent<OneWayPlatform>();
            bool movingOneWay = marker && marker.isActiveAndEnabled && marker.TryGetTop(out _);
            Bounds swept = platformBounds;
            var endBounds = platformBounds; endBounds.center += delta;
            swept.Encapsulate(endBounds.min); swept.Encapsulate(endBounds.max);
            // 先检查所有非乘员未来包络，再做既有静态查询及乘员预检，提交前不移动任何角色。
            for (int i = 0; i < PlatformPassenger.Count; i++)
            {
                var passenger = PlatformPassenger.At(i);
                if (!Blocks(passenger.Controller)) continue;
                if (passenger.HasPotentialPathTransition) return false;
                if (passenger.IsRider(this)) continue;
                bool hasEnvelope = passenger.TryGetOwnMotionEnvelope(out Bounds envelope);
                if (hasEnvelope && swept.Intersects(envelope))
                {
                    if (passenger.CanLandAtFinalTop(platformBounds, delta))
                    {
                        // 仅豁免 future envelope：不加入 passages、不忽略碰撞。
                        // 以下 ClearAt / BoxCast 仍完整阻挡平台侵入当前胶囊。
                    }
                    else if (movingOneWay)
                    {
                        if (!passenger.CanPassFromBelow(_box, platformBounds, delta)) return false;
                        // 同一批准scope同时适用于起点重叠、未来包络与BoxCast；不赋予rider身份。
                        _passages.Add(passenger);
                    }
                    else if (!passenger.SeparatesAbove(platformBounds, delta)) return false;
                }
                // 固定步曾发布但失效的局部快照也不能按静止角色放行；帧外 prepare 仍由提交重检。
                if (!hasEnvelope && Time.inFixedTimeStep && passenger.HasPublishedOwnStep &&
                    swept.Intersects(passenger.CurrentExpandedBounds)) return false;
                // 缺失/过期快照不假定未来静止；只保留下面原有 BoxCast 的静态 fail-closed 保证。
                // 不能以远处未发布快照的测试对象为由，全局拒绝所有平台请求。
            }
            // 注册顺序不是事务提交顺序；身份排序使交换启用顺序不改变结果。
            _riders.Sort((a, b) => a.GetInstanceID().CompareTo(b.GetInstanceID()));
            for (int i = 0; i < _riders.Count; i++) if (!_riders[i].Preflight(delta, this)) return false;
            // 世界轴对齐已验证；所有起点/扫掠/端点查询使用同一世界包围盒。
            Vector3 center = platformBounds.center, extents = platformBounds.extents;
            if (!ClearAt(center, extents)) return false;
            if (distance <= 0f) return true;
            int segments = Mathf.Max(1, Mathf.CeilToInt(distance / SegmentLength));
            Vector3 direction = delta / distance;
            float length = distance / segments;
            Vector3 start = center;
            for (int segment = 0; segment < segments; segment++)
            {
                int count = Physics.BoxCastNonAlloc(start, extents, direction, _hits,
                    Quaternion.identity, length, ~0, QueryTriggerInteraction.Ignore);
                if (count >= _hits.Length) return false;
                for (int i = 0; i < count; i++)
                    if (Blocks(_hits[i].collider)) return false;
                start = center + delta * ((segment + 1f) / segments);
                if (!ClearAt(start, extents)) return false;
            }
            return true;
        }
    }
}
