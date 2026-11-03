using System;
using System.Collections.Generic;
using TeachersCat.Core;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>通过三维 CharacterController 执行碰撞子步，在真实到达连接缝后提交路径切换。</summary>
    public sealed class CharacterControllerMotor : IPlayerMotor, IDisposable
    {
        private readonly CharacterController _controller;
        private readonly PathFollower _follower;
        private readonly PlayerMotionConfig _config;
        private readonly RaycastHit[] _groundHits = new RaycastHit[16];
        private readonly Collider[] _edgeCandidates = new Collider[32];
        private bool _hadWall;
        private int _wallEpoch;
        private bool _sideHit;
        private readonly RaycastHit[] _wallHits = new RaycastHit[128];
        private bool _warnedWallProbeOverflow;
        private readonly Dictionary<Collider, bool> _oneWayPairs = new Dictionary<Collider, bool>(16);
        // 每个 support pair 独立持有当前 fixedTime 的穿越租约；原始所有权只存于 _oneWayPairs。
        private readonly Dictionary<Collider, float> _platformPassages = new Dictionary<Collider, float>(4);
        private readonly HashSet<Collider> _passageRecovery = new HashSet<Collider>();
        /// <summary>自身碰撞子步的实际脚点轨迹；仅用于运动完成后的机关扫掠，不在回调中修改运动。</summary>
        public event Action<Vector3, Vector3> MotionSegmentCompleted;
        private bool _disposed;
        private bool _carrying;
        private bool _motionStepOpen;
        private int _motionStepLinks;
        private bool _motionStepStopped;
        private bool _warnedLinkStop;
        private bool _snapContact;
        private Collider _snapSupport;
        private Vector3 _snapPosition;
        private readonly RaycastHit[] _snapHits = new RaycastHit[32];

        /// <summary>一次自身固定步只调用一次，跨平台承载与规则的 split Move 共享冷却和连接预算。</summary>
        public void BeginMotionStep(float deltaTime)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(CharacterControllerMotor));
            if (float.IsNaN(deltaTime) || float.IsInfinity(deltaTime) || deltaTime <= 0)
                throw new ArgumentOutOfRangeException(nameof(deltaTime));
            if (_motionStepOpen) return;
            _motionStepOpen = true;
            _motionStepLinks = 0;
            _motionStepStopped = false;
            _follower.BeginMotionStep(deltaTime);
        }

        public void EndMotionStep() => _motionStepOpen = false;

        private void StopLinks(bool limit = false)
        {
            _motionStepStopped = true;
            if (!limit || _warnedLinkStop) return;
            _warnedLinkStop = true;
            Debug.LogWarning("[CharacterControllerMotor] 本步路径切换次数达到上限，剩余运动已停止。", _controller);
        }
        private Collider _carryingSupport;
        public Collider GroundSupportCollider { get; private set; }
        internal CharacterController Controller => _controller;
        internal PathFollower Follower => _follower;
        internal void ClearGroundSupport() { GroundSupportCollider = null; ClearSnapContact(); }
        public GroundSurfaceMotion GroundSurface { get; private set; } = GroundSurfaceMotion.Normal;

        private float _lastDeltaY;

        private Vector3 FootPoint()
        {
            var t = _controller.transform;
            float radius = _controller.radius * Mathf.Max(Mathf.Abs(t.lossyScale.x), Mathf.Abs(t.lossyScale.z));
            float half = Mathf.Max(_controller.height * Mathf.Abs(t.lossyScale.y) * .5f, radius);
            return t.TransformPoint(_controller.center) - Vector3.up * half;
        }

        private float FootY() => FootPoint().y;

        private float TopTolerance => Mathf.Min(.05f, Mathf.Max(.002f,
            _controller.skinWidth * Mathf.Max(Mathf.Abs(_controller.transform.lossyScale.x),
                Mathf.Abs(_controller.transform.lossyScale.z)) + .002f));

        private bool CanStandOn(float top, float foot, float deltaY)
        {
            return deltaY <= .000001f && foot >= top - TopTolerance;
        }

        // 显式注册列表不受查询饱和与高速扫掠漏检影响；已忽略且仍重叠的胶囊不会因
        // 候选消失而意外恢复碰撞。判定使用每子步 Move 前的物理脚底（上一位置），
        // 而非目标脚底；从下方跨过顶面这一整步仍忽略，之后下降才允许恢复。
        // 首次登记碰撞对后，稳定步不分配；只在标记禁用或 owner 清理时移除。
        /// <summary>平台预检使用原始所有权，不能把规则临时穿台忽略当成外部永久忽略。</summary>
        internal bool IsOriginallyIgnored(Collider collider)
        {
            if (!collider || !_controller) return true;
            return _oneWayPairs.TryGetValue(collider, out bool original)
                ? original : Physics.GetIgnoreCollision(_controller, collider);
        }

        /// <summary>只读查询：只有成功提交曾从下批准且尚未安全脱离的 pair 才能继续动态穿越。</summary>
        internal bool HasOngoingPlatformPassage(Collider support)
        {
            if (_disposed || !_controller || !support || !_passageRecovery.Contains(support) ||
                !_oneWayPairs.TryGetValue(support, out bool original) || original) return false;
            float foot = FootY();
            float head = foot + Mathf.Max(_controller.height * Mathf.Abs(_controller.transform.lossyScale.y),
                2 * _controller.radius * Mathf.Max(Mathf.Abs(_controller.transform.lossyScale.x),
                    Mathf.Abs(_controller.transform.lossyScale.z)));
            return foot <= support.bounds.max.y + TopTolerance &&
                head >= support.bounds.min.y - TopTolerance;
        }

        /// <summary>仅成功的平台提交可授予；预检查不得调用。原始 ignore owner 不会被覆盖。</summary>
        internal void GrantPlatformPassage(Collider support, float fixedTime)
        {
            if (_disposed || !_controller || !support || fixedTime != Time.fixedTime) return;
            if (!_oneWayPairs.TryGetValue(support, out bool original))
            {
                original = Physics.GetIgnoreCollision(_controller, support);
                if (_oneWayPairs.Count == 0) OneWayPlatform.Unavailable += RestorePair;
                _oneWayPairs.Add(support, original);
            }
            _platformPassages[support] = fixedTime;
            if (!original) _passageRecovery.Add(support);
            if (!original) Physics.IgnoreCollision(_controller, support, true);
        }

        /// <summary>Controller 完整 own step（包括两段 Move）结束后显式调用；不强制恢复仍穿插的pair。</summary>
        internal void EndPlatformStep()
        {
            // 结束只释放租约，规则所有权保留至下次 PrepareOneWay；它依据真实脚底及下一步方向恢复。
            // 即使实际运动被其他实体阻挡而未越顶，也不会在此刻挤出胶囊。
            _platformPassages.Clear();
        }

        private void PrepareOneWay(float deltaY)
        {
            float foot = FootY();
            for (int i = 0; i < OneWayPlatform.Count; i++)
            {
                var platform = OneWayPlatform.At(i);
                var box = platform.Collider;
                // 承载事务持有支撑pair，单向管理不能中途撤销临时忽略。
                if (!box || box == _carryingSupport || box.transform.IsChildOf(_controller.transform)) continue;
                if (!platform.TryGetTop(out float top))
                {
                    RestorePair(platform);
                    continue;
                }
                // 租约跨全部子步和 split 两段，过期后由当前真实姿态按普通规则接管。
                if (_platformPassages.TryGetValue(box, out float leaseTime) && leaseTime == Time.fixedTime) continue;
                _platformPassages.Remove(box);
                if (!_oneWayPairs.TryGetValue(box, out bool original))
                {
                    original = Physics.GetIgnoreCollision(_controller, box);
                    if (_oneWayPairs.Count == 0) OneWayPlatform.Unavailable += RestorePair;
                    _oneWayPairs.Add(box, original);
                }
                // 原本已忽略的碰撞对归原owner所有，绝不切换其状态。
                if (original) continue;
                // Passage 后可能停在台内或向下退出；只有完整胶囊安全离开才释放跨步所有权。
                bool recovering = _passageRecovery.Contains(box);
                bool safelyAbove = foot > top + TopTolerance;
                bool safelyBelow = _controller.bounds.max.y < box.bounds.min.y - TopTolerance;
                if (recovering && (safelyAbove || safelyBelow))
                {
                    _passageRecovery.Remove(box);
                    recovering = false;
                }
                bool ignore = !CanStandOn(top, foot, deltaY) || recovering;
                if (Physics.GetIgnoreCollision(_controller, box) != ignore)
                    Physics.IgnoreCollision(_controller, box, ignore);
            }
            _lastDeltaY = deltaY;
        }

        private void RestorePair(OneWayPlatform platform)
        {
            var box = platform.Collider;
            if (!box || !_oneWayPairs.TryGetValue(box, out bool original)) return;
            if (_controller && !original) Physics.IgnoreCollision(_controller, box, false);
            _oneWayPairs.Remove(box);
            _platformPassages.Remove(box);
            _passageRecovery.Remove(box);
            if (_oneWayPairs.Count == 0) OneWayPlatform.Unavailable -= RestorePair;
        }

        /// <summary>Owner禁用时调用，仅恢复本motor管理的碰撞对，之后可继续使用。</summary>
        public void RestoreCollisions()
        {
            foreach (var pair in _oneWayPairs)
                if (_controller && pair.Key && !pair.Value)
                    Physics.IgnoreCollision(_controller, pair.Key, false);
            _oneWayPairs.Clear();
            _platformPassages.Clear();
            _passageRecovery.Clear();
            OneWayPlatform.Unavailable -= RestorePair;
            _lastDeltaY = 0;
            GroundSupportCollider = null;
            GroundSurface = GroundSurfaceMotion.Normal;
            ClearSnapContact();
        }

        public void Dispose()
        {
            RestoreCollisions();
            _disposed = true;
        }

        public CharacterControllerMotor(CharacterController controller, PathFollower follower, PlayerMotionConfig config)
        {
            _controller = controller ? controller : throw new ArgumentNullException(nameof(controller), "[CharacterControllerMotor] 角色碰撞控制器不能为空。");
            _follower = follower ? follower : throw new ArgumentNullException(nameof(follower), "[CharacterControllerMotor] 路径跟随组件不能为空。");
            _config = config ?? throw new ArgumentNullException(nameof(config), "[CharacterControllerMotor] 运动配置不能为空。");
        }

        /// <summary>由挂载角色的 MonoBehaviour 转发 Move 的碰撞回调。</summary>
        public void RecordHit(ControllerColliderHit hit)
        {
            // 仅保留本步碰撞事实，不让中途撞到、最终已离开的面冒充持续贴墙。
            if (_carrying || !_follower.HasPath || !IsBlockingCollider(hit.collider)) return;
            if (IsWallNormal(hit.normal, HorizontalTangent(), out _)) _sideHit = true;
        }

        private Vector3 HorizontalTangent()
        {
            Vector3 tangent = _follower.Path.Tangent(_follower.S);
            tangent.y = 0;
            return tangent.normalized;
        }

        private bool IsBlockingCollider(Collider collider)
        {
            if (!collider || collider == _controller || collider.isTrigger ||
                collider.transform.IsChildOf(_controller.transform)) return false;
            return !Physics.GetIgnoreLayerCollision(_controller.gameObject.layer, collider.gameObject.layer) &&
                   !Physics.GetIgnoreCollision(_controller, collider);
        }

        private bool IsWallNormal(Vector3 normal, Vector3 tangent, out float score)
        {
            score = Mathf.Abs(Vector3.Dot(normal, tangent));
            // 对称排除地面与顶头；至少 45 度的墙判据，并随 slopeLimit 排除全部可走坡。
            // slopeLimit 为 90 度时仍接受严格竖直面，但不把任何有向上分量的可走坡当墙。
            float maxY = Mathf.Min(.7071068f, Mathf.Max(0f, WalkableMinY(_controller.slopeLimit)));
            return (Mathf.Abs(normal.y) < maxY || Mathf.Abs(normal.y) <= .00001f) && tangent.sqrMagnitude > .5f &&
                   score >= _config.WallNormalThreshold;
        }

        private bool ProbeWall(out Vector3 normal, out int awayDirection)
        {
            normal = default;
            awayDirection = 0;
            Vector3 tangent = HorizontalTangent();
            if (tangent.sqrMagnitude < .5f) return false;
            var t = _controller.transform;
            float scale = Mathf.Max(Mathf.Abs(t.lossyScale.x), Mathf.Abs(t.lossyScale.z));
            float radius = _controller.radius * scale;
            float half = Mathf.Max(_controller.height * Mathf.Abs(t.lossyScale.y) * .5f, radius);
            Vector3 center = t.TransformPoint(_controller.center);
            Vector3 upper = center + Vector3.up * (half - radius);
            Vector3 lower = center - Vector3.up * (half - radius);
            // 从略收缩的胶囊出发，避免 skin 内接触被 Cast 的起始重叠忽略。
            // 收缩量只补偿起点，实际表面间隙最多 skinWidth + .02 世界单位；不跨大空隙。
            float skin = _controller.skinWidth * scale;
            float inset = Mathf.Min(radius * .5f, skin + .002f);
            float distance = inset + skin + .02f;
            float bestScore = -1f;
            int bestId = int.MaxValue;
            for (int direction = -1; direction <= 1; direction += 2)
            {
                int count = Physics.CapsuleCastNonAlloc(upper, lower, radius - inset,
                    tangent * direction, _wallHits, distance, ~0, QueryTriggerInteraction.Ignore);
                // 饱和意味着候选集合可能被截断，不能从随机子集选择所谓的稳定主面。
                if (count >= _wallHits.Length)
                {
                    normal = default;
                    if (!_warnedWallProbeOverflow)
                    {
                        _warnedWallProbeOverflow = true;
                        Debug.LogWarning("[CharacterControllerMotor] 墙探测命中缓冲已满，本次拒绝墙接触；请减少角色附近重叠碰撞体。", _controller);
                    }
                    return false;
                }
                for (int i = 0; i < count; i++)
                {
                    var hit = _wallHits[i];
                    if (!IsBlockingCollider(hit.collider) ||
                        !IsWallNormal(hit.normal, tangent, out float score)) continue;
                    int id = hit.collider.GetInstanceID();
                    // 不依赖物理查询返回顺序；不同面同分时以 collider ID 作稳定次序。
                    if (score < bestScore || (score == bestScore && id >= bestId)) continue;
                    bestScore = score;
                    bestId = id;
                    normal = hit.normal;
                }
            }
            if (bestScore < 0f) return false;
            awayDirection = Vector3.Dot(normal, tangent) > 0f ? 1 : -1;
            return true;
        }

        // 仅吸收物理查询的角度舍入，不扩大正式可走坡度范围。
        private static float WalkableMinY(float degrees) =>
            Mathf.Cos(Mathf.Min(90f, degrees + .05f) * Mathf.Deg2Rad);

        public bool ProbeGround()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(CharacterControllerMotor));
            GroundSurface = GroundSurfaceMotion.Normal;
            GroundSupportCollider = null;
            // 上升时不把邻近的平台当作地面，查询也必须尊重层和单独碰撞对。
            if (_lastDeltaY > .000001f) return false;
            var t = _controller.transform;
            float scale = Mathf.Max(Mathf.Abs(t.lossyScale.x), Mathf.Abs(t.lossyScale.z));
            float fullRadius = _controller.radius * scale;
            float radius = fullRadius * .9f;
            Vector3 center = t.TransformPoint(_controller.center);
            float half = Mathf.Max(_controller.height * Mathf.Abs(t.lossyScale.y) * .5f, fullRadius);
            Vector3 lower = center - Vector3.up * (half - fullRadius);
            int count = Physics.SphereCastNonAlloc(lower + Vector3.up * .02f, radius,
                Vector3.down, _groundHits, _config.GroundProbeDistance + .02f + fullRadius - radius,
                ~0, QueryTriggerInteraction.Ignore);
            // 饱和意味着集合被截断，拒绝从随机子集产生错误接地或表面分类。
            if (count >= _groundHits.Length) return false;
            float minY = WalkableMinY(_controller.slopeLimit);
            float bestDistance = float.PositiveInfinity;
            int bestId = int.MaxValue;
            Collider ground = null;
            for (int i = 0; i < count; i++)
            {
                var hit = _groundHits[i];
                if (!IsBlockingCollider(hit.collider) || hit.normal.y < minY) continue;
                var platform = hit.collider.GetComponent<OneWayPlatform>();
                if (platform && platform.TryGetTop(out float top) &&
                    !CanStandOn(top, FootY(), _lastDeltaY)) continue;
                int id = hit.collider.GetInstanceID();
                if (hit.distance > bestDistance || (hit.distance == bestDistance && id >= bestId)) continue;
                bestDistance = hit.distance;
                bestId = id;
                ground = hit.collider;
            }
            if (!ground)
            {
                if (!_config.EdgeLandingTolerance) return false;
                Vector3 foot = FootPoint();
                if (!TryFootprintSupport(foot, foot.y - TopTolerance, foot.y,
                    out Collider edge, out _)) return false;
                SetGroundSupport(edge);
                return true;
            }
            // 保留原邻近接地探测距离，但承载只接受皮肤接触距离内的支撑。
            if (bestDistance <= TopTolerance + .021f + fullRadius - radius)
                GroundSupportCollider = ground;
            else if (_controller.isGrounded && TrySnapSurface(LowerSphere(),
                (_controller.skinWidth * scale + .002f) / Mathf.Max(.001f, minY),
                Mathf.Max(.001f, minY), out RaycastHit contact, out float contactGap) &&
                contact.collider == ground && contactGap >= -2 * (_controller.skinWidth * scale + .002f) &&
                contactGap * contact.normal.y <= _controller.skinWidth * scale + .002f)
                GroundSupportCollider = ground;
            var surface = ground.GetComponentInParent<WorldSurface>();
            GroundSurface = surface ? surface.Motion : GroundSurfaceMotion.Normal;
            return true;
        }

        // footprint 是真实脚平面的圆盘，不是胶囊圆底的收缩球。查询仅证明支撑，
        // 绝不抬升、吸附或写入位置。宽相有界、逐碰撞体射线有界，饱和整体拒绝。
        private bool TryFootprintSupport(Vector3 foot, float lowerY, float upperY,
            out Collider support, out float top)
        {
            support = null;
            top = float.NegativeInfinity;
            float scale = Mathf.Max(Mathf.Abs(_controller.transform.lossyScale.x),
                Mathf.Abs(_controller.transform.lossyScale.z));
            float radius = _controller.radius * scale;
            if (radius <= 0 || upperY < lowerY) return false;
            const float rayPad = .002f;
            Vector3 center = new Vector3(foot.x, (lowerY + upperY) * .5f, foot.z);
            int count = Physics.OverlapBoxNonAlloc(center,
                new Vector3(radius, (upperY - lowerY) * .5f + rayPad, radius),
                _edgeCandidates, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            if (count >= _edgeCandidates.Length) return false;
            float minY = Mathf.Max(.00001f, WalkableMinY(_controller.slopeLimit));
            int bestId = int.MaxValue;
            for (int i = 0; i < count; i++)
            {
                Collider candidate = _edgeCandidates[i];
                if (!IsBlockingCollider(candidate)) continue;
                var marker = candidate.GetComponent<OneWayPlatform>();
                if (marker && marker.TryGetTop(out float platformTop) &&
                    !CanStandOn(platformTop, foot.y, _lastDeltaY)) continue;
                Bounds bounds = candidate.bounds;
                // bounds 最近点覆盖极小盒边/角重叠；ClosestPoint 补充其他形状。
                // 它们仅是采样点，必须有向下射线实际命中才可成为支撑。
                Vector3 closest = candidate.ClosestPoint(new Vector3(foot.x, bounds.max.y + rayPad, foot.z));
                for (int sample = 0; sample < 3; sample++)
                {
                    Vector3 point = sample == 0 ? foot : sample == 1
                        ? new Vector3(Mathf.Clamp(foot.x, bounds.min.x, bounds.max.x), 0,
                            Mathf.Clamp(foot.z, bounds.min.z, bounds.max.z)) : closest;
                    if (sample != 0)
                    {
                        // 避免射线恰好在碰撞体边界；随后严格检查，绝不超出真实半径。
                        Vector2 inward = new Vector2(bounds.center.x - point.x, bounds.center.z - point.z);
                        if (inward.sqrMagnitude > 0)
                        {
                            inward = inward.normalized * .0001f;
                            point.x += inward.x; point.z += inward.y;
                        }
                    }
                    float dx = point.x - foot.x, dz = point.z - foot.z;
                    if (dx * dx + dz * dz >= radius * radius) continue;
                    point.y = upperY + rayPad;
                    if (!candidate.Raycast(new Ray(point, Vector3.down), out RaycastHit hit,
                        upperY - lowerY + 2 * rayPad) || hit.normal.y < minY ||
                        hit.point.y < lowerY || hit.point.y > upperY) continue;
                    int id = candidate.GetInstanceID();
                    if (hit.point.y < top || (hit.point.y == top && id >= bestId)) continue;
                    support = candidate; top = hit.point.y; bestId = id;
                }
            }
            return support;
        }

        private void ClearSnapContact()
        {
            _snapContact = false;
            _snapSupport = null;
        }

        // 使用真实胶囊下球测量皮肤接触，而非 ProbeGround 的邻近脚点；
        // 球半径收缩沿命中法线补偿，不能直接当作脚点高度差。
        // 查询饱和、初始重叠、忽略碰撞对及不明确表面均拒绝。
        private bool TrySnapSurface(Vector3 lower, float reach, float minY,
            out RaycastHit support, out float gap)
        {
            support = default;
            gap = 0;
            var t = _controller.transform;
            float scale = Mathf.Max(Mathf.Abs(t.lossyScale.x), Mathf.Abs(t.lossyScale.z));
            float radius = _controller.radius * scale;
            float inset = Mathf.Min(radius * .5f, _controller.skinWidth * scale + .003f);
            const float lift = .005f;
            int count = Physics.SphereCastNonAlloc(lower + Vector3.up * lift, radius - inset,
                Vector3.down, _snapHits, lift + inset / minY + reach, ~0,
                QueryTriggerInteraction.Ignore);
            if (count >= _snapHits.Length) return false;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _snapHits[i];
                if (!IsBlockingCollider(hit.collider)) continue;
                // 不透过不可行走的遮挡面选择下层地面。
                if (hit.distance >= nearest) continue;
                nearest = hit.distance;
                support = hit;
            }
            if (!support.collider || support.distance <= 0 || support.normal.y <= .00001f) return false;
            // SphereCast 在凸边返回圆角插值法线，不能把它当作真实顶面平面。
            // 间隙仍按原球接触法线补偿；接缝几何使用同一碰撞体上的短射线真实面。
            float rawGap = support.distance - lift - inset / support.normal.y;
            Vector3 point = support.point;
            Vector3 inward = support.collider.bounds.center - point;
            inward.y = 0;
            if (inward.sqrMagnitude > 0) point += inward.normalized * .00075f;
            if (!support.collider.Raycast(new Ray(point + Vector3.up * .03f, Vector3.down),
                out RaycastHit face, .06f) || face.normal.y < minY) return false;
            support = face;
            if (_platformPassages.ContainsKey(support.collider) || _passageRecovery.Contains(support.collider)) return false;
            var platform = support.collider.GetComponent<OneWayPlatform>();
            if (platform && (!platform.TryGetTop(out float top) || !CanStandOn(top, FootY(), _lastDeltaY))) return false;
            gap = rawGap;
            return gap <= reach;
        }

        private Vector3 LowerSphere()
        {
            var t = _controller.transform;
            float radius = _controller.radius * Mathf.Max(Mathf.Abs(t.lossyScale.x), Mathf.Abs(t.lossyScale.z));
            float half = Mathf.Max(_controller.height * Mathf.Abs(t.lossyScale.y) * .5f, radius);
            return t.TransformPoint(_controller.center) - Vector3.up * (half - radius);
        }

        private static float PlaneHeight(RaycastHit hit, Vector3 point) => hit.point.y -
            ((point.x - hit.point.x) * hit.normal.x + (point.z - hit.point.z) * hit.normal.z) / hit.normal.y;

        // 接缝必须由两侧真实向下射线共同证明；仅相邻包围盒或近似法线不能证明无缝。
        private bool JoinedSupport(RaycastHit a, RaycastHit b, float minY)
        {
            Vector3 from = a.point, to = b.point;
            Vector3 span = to - from; span.y = 0;
            if (span.sqrMagnitude < .00000001f) return false;
            float d0 = PlaneHeight(a, from) - PlaneHeight(b, from);
            float d1 = PlaneHeight(a, to) - PlaneHeight(b, to);
            float t;
            if (Mathf.Abs(d0 - d1) > .00001f)
            {
                t = d0 / (d0 - d1);
                if (t < -.01f || t > 1.01f) return false;
                t = Mathf.Clamp01(t);
            }
            else
            {
                if (Mathf.Abs(d0) > .002f) return false;
                // 共面接缝用有限二分定位源面的实际边缘，避免跨过细小空隙。
                float lo = 0, hi = 1;
                for (int i = 0; i < 12; i++)
                {
                    float mid = (lo + hi) * .5f;
                    Vector3 p = from + span * mid;
                    p.y = PlaneHeight(a, p) + .02f;
                    if (a.collider.Raycast(new Ray(p, Vector3.down), out RaycastHit h, .04f) && h.normal.y >= minY)
                        lo = mid;
                    else hi = mid;
                }
                t = (lo + hi) * .5f;
            }
            Vector3 seam = from + span * t;
            Vector3 pad = span.normalized * .00075f;
            Vector3 left = seam - pad, right = seam + pad;
            left.y = Mathf.Max(PlaneHeight(a, left), PlaneHeight(b, left)) + .02f;
            right.y = Mathf.Max(PlaneHeight(a, right), PlaneHeight(b, right)) + .02f;
            if (!a.collider.Raycast(new Ray(left, Vector3.down), out RaycastHit ah, .04f) ||
                !b.collider.Raycast(new Ray(right, Vector3.down), out RaycastHit bh, .04f) ||
                ah.normal.y < minY || bh.normal.y < minY) return false;
            return Mathf.Abs(ah.point.y - PlaneHeight(a, left)) <= .002f &&
                Mathf.Abs(bh.point.y - PlaneHeight(b, right)) <= .002f &&
                Mathf.Abs(PlaneHeight(a, seam) - PlaneHeight(b, seam)) <= .002f;
        }

        private bool TrySnapDown(Vector3 startLower, RaycastHit startSupport, float startGap, Vector3 heading,
            float minY, float skin, ref float budget, out CollisionFlags flags)
        {
            flags = CollisionFlags.None;
            Vector3 endLower = LowerSphere();
            Vector3 horizontal = endLower - startLower;
            horizontal.y = 0;
            float distance = horizontal.magnitude;
            if (distance <= .00001f || Vector3.Dot(heading, startSupport.normal) < -.00001f) return false;
            // 平地入坡和不同碰撞体的接续必须通过真实面接缝验证；
            // 不能仅凭下降距离小于预算就从断崖吸向下层。
            int samples = Mathf.CeilToInt(distance / .025f);
            if (samples > 16) return false;
            RaycastHit previousHit = startSupport;
            Vector3 previousNormal = startSupport.normal;
            float previousGap = startGap;
            Vector3 step = horizontal / samples;
            float maxDrop = Mathf.Min(budget, distance * Mathf.Sqrt(1 - minY * minY) / minY + skin);
            for (int i = 1; i <= samples; i++)
            {
                Vector3 sample = startLower + horizontal * ((float)i / samples);
                if (!TrySnapSurface(sample, maxDrop + skin, minY, out RaycastHit hit, out float gap) ||
                    Vector3.Dot(heading, hit.normal) < -.00001f) return false;
                bool transition = hit.collider != previousHit.collider ||
                    Vector3.Dot(previousNormal, hit.normal) < .9999f;
                if (transition)
                {
                    if (!JoinedSupport(previousHit, hit, minY)) return false;
                }
                else
                {
                    // 同面直接核对真实面高度；凸边球接触间隙会连续变化，
                    // 不能要求它严格符合无限平面的球间隙导数。
                    if (Mathf.Abs(PlaneHeight(previousHit, hit.point) - hit.point.y) >
                        .003f + step.magnitude * .05f) return false;
                }
                // 球底在坡度突变时接触点横移，不能用球间隙差代替真实面高度连续性。
                previousHit = hit;
                previousNormal = hit.normal;
                previousGap = gap;
            }
            // 扣除调用方已执行的下降，绝不添加向上位移。
            float down = previousGap - (startLower.y - endLower.y);
            if (down <= .00001f || down > maxDrop || down > budget) return false;
            Vector3 before = _controller.transform.position;
            flags = _controller.Move(Vector3.down * down);
            budget = Mathf.Max(0, budget - Mathf.Max(0, before.y - _controller.transform.position.y));
            if (!TrySnapSurface(LowerSphere(), skin, minY, out RaycastHit final, out float finalGap) ||
                final.collider != previousHit.collider || finalGap < -skin * 2) return false;
            _snapContact = true;
            _snapSupport = final.collider;
            _snapPosition = _controller.transform.position;
            SetGroundSupport(final.collider);
            return true;
        }

        private void SetGroundSupport(Collider support)
        {
            GroundSupportCollider = support;
            var surface = support.GetComponentInParent<WorldSurface>();
            GroundSurface = surface ? surface.Motion : GroundSurfaceMotion.Normal;
        }

        /// <summary>承载只在当前弧长的严格闭区间投影；不允许跳到路径其他分支。</summary>
        internal float ProjectCarry(Vector3 delta)
        {
            float reach = new Vector2(delta.x, delta.z).magnitude;
            return _follower.Path.Table.ProjectIntervalXZ(_controller.transform.position + delta,
                _follower.S - reach, _follower.S + reach);
        }

        internal bool CanExecuteCarry(Vector3 delta)
        {
            if (_disposed || !_controller.enabled || !_follower.HasPath) return false;
            float start = _follower.S, span = ProjectCarry(delta) - start;
            int count = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(span), Mathf.Abs(delta.y)) / _config.MaxPathStep));
            while (count <= 512)
            {
                bool refine = false;
                for (int i = 0; i < count; i++)
                {
                    float a = start + span * i / count, b = start + span * (i + 1) / count;
                    Vector3 error = _follower.Path.Evaluate((a + b) * .5f) -
                        (_follower.Path.Evaluate(a) + _follower.Path.Evaluate(b)) * .5f;
                    error.y = 0;
                    if (error.sqrMagnitude <= _config.MaxPathChordError * _config.MaxPathChordError) continue;
                    refine = true; break;
                }
                if (!refine) return true;
                count *= 2;
            }
            return false;
        }

        /// <summary>平台预检完成后执行承载，隔离自身运动的墙接触代次与碰撞事实。</summary>
        public MotorResult MoveCarry(Vector3 platformDelta, float dt, Collider support)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(CharacterControllerMotor));
            if (!support || !_follower.HasPath) return default;
            if (float.IsNaN(platformDelta.x) || float.IsInfinity(platformDelta.x) ||
                float.IsNaN(platformDelta.y) || float.IsInfinity(platformDelta.y) ||
                float.IsNaN(platformDelta.z) || float.IsInfinity(platformDelta.z) ||
                float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0)
                throw new ArgumentException("[CharacterControllerMotor] 承载位移和时间必须有限且时间大于零。");
            float start = _follower.S;
            float target = ProjectCarry(platformDelta);
            bool original = Physics.GetIgnoreCollision(_controller, support);
            bool side = _sideHit, wall = _hadWall;
            int epoch = _wallEpoch;
            float dy = _lastDeltaY;
            GroundSurfaceMotion surface = GroundSurface;
            Collider ground = GroundSupportCollider;
            try
            {
                _carrying = true;
                _carryingSupport = support;
                if (!original) Physics.IgnoreCollision(_controller, support, true);
                var result = Move(new PathMotionRequest(target - start, platformDelta.y), dt);
                // Move 的旧局部搜索允许越过区间，承载提交必须再施加严格边界。
                _follower.CommitPosition(_follower.Path.Table.ProjectIntervalXZ(_controller.transform.position,
                    Mathf.Min(start, target), Mathf.Max(start, target)));
                return result;
            }
            finally
            {
                if (_controller && support && !original) Physics.IgnoreCollision(_controller, support, false);
                _carrying = false;
                _carryingSupport = null;
                _sideHit = side; _hadWall = wall; _wallEpoch = epoch; _lastDeltaY = dy;
                GroundSurface = surface; GroundSupportCollider = ground;
            }
        }

        public MotorResult Move(in PathMotionRequest request, float deltaTime)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(CharacterControllerMotor));
            if (float.IsNaN(deltaTime) || float.IsInfinity(deltaTime) || deltaTime <= 0 ||
                float.IsNaN(request.DeltaS) || float.IsInfinity(request.DeltaS) ||
                float.IsNaN(request.DeltaY) || float.IsInfinity(request.DeltaY))
                throw new ArgumentOutOfRangeException(nameof(request), "[CharacterControllerMotor] 位移和时间步长必须为有限数值，且时间步长必须大于零。");
            if (!_follower.HasPath) return default;
            // 承载不推进冷却、不消耗自身连接预算，也永不查询或提交连接。
            bool ownStep = !_carrying && !_motionStepOpen;
            if (ownStep) BeginMotionStep(deltaTime);
            try { return MoveSubsteps(request, deltaTime); }
            finally { if (ownStep) EndMotionStep(); }
        }

        private MotorResult MoveSubsteps(in PathMotionRequest request, float deltaTime)
        {
            GroundSurface = GroundSurfaceMotion.Normal;
            GroundSupportCollider = null;
            var transform = _controller.transform;
            float startY = transform.position.y;
            float actualDeltaS = 0;
            float remaining = 1f;
            bool snapAllowed = !_carrying && _config.GroundSnapEnabled && request.DeltaY <= 0 &&
                _config.GroundSnapDistance > 0 && _config.GroundSnapMaxAngle > 0;
            float snapBudget = snapAllowed ? _config.GroundSnapDistance : 0;
            float snapMinY = Mathf.Max(.001f, WalkableMinY(Mathf.Min(89f,
                Mathf.Min(_controller.slopeLimit, _config.GroundSnapMaxAngle))));
            float snapNormalSkin = Mathf.Max(.001f, _controller.skinWidth * Mathf.Max(
                Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.z))) + .002f;
            float snapSkin = snapNormalSkin / snapMinY;
            if (!snapAllowed) ClearSnapContact();
            int moves = 0;
            _sideHit = false;
            bool ceiling = false;
            bool ground = _controller.isGrounded;
            bool horizontalBlocked = false;
            // 无连接路径保留旧端点行为：水平先夹紧，但完整请求的垂直位移仍继续。
            float horizontalRequest = request.DeltaS;
            if (_carrying || _follower.Path.OutgoingLinks.Count == 0)
                horizontalRequest = _follower.Path.Table.Clamp(_follower.S + request.DeltaS) - _follower.S;
            float size = Mathf.Max(Mathf.Abs(horizontalRequest), Mathf.Abs(request.DeltaY));
            int count = Mathf.Max(1, Mathf.CeilToInt(size / _config.MaxPathStep));
            if (count > 512) throw StepLimit();
            float slice = 1f / count;
            while (remaining > .0000001f && (_carrying || !_motionStepStopped))
            {
                var path = _follower.Path;
                float from = _follower.S;
                float part = Mathf.Min(slice, remaining);
                // 若小段在源端点被夹紧，只消费真正到达端点所需的请求时间。
                // seam 后的剩余时间和距离继续留给目标路径。
                if (!horizontalBlocked && horizontalRequest != 0)
                {
                    float offeredEnd = from + horizontalRequest * part;
                    float endpoint = path.Table.Clamp(offeredEnd);
                    // 只有真实端点夹紧才重算时间；普通位置相减的舍入误差不能制造尾步。
                    if (endpoint != offeredEnd)
                    {
                        float endpointPart = (endpoint - from) / horizontalRequest;
                        if (endpointPart > .0000001f && endpointPart < part) part = endpointPart;
                    }
                }
                float next;
                // 每到一条新路径，都重新验证这一小段的弦误差；细分也共享 512 次上限。
                while (true)
                {
                    next = path.Table.Clamp(from + (horizontalBlocked ? 0 : horizontalRequest * part));
                    Vector3 error = path.Evaluate((from + next) * .5f) -
                        (path.Evaluate(from) + path.Evaluate(next)) * .5f;
                    error.y = 0;
                    if (error.sqrMagnitude <= _config.MaxPathChordError * _config.MaxPathChordError) break;
                    part *= .5f;
                    if (part <= 0 || remaining / part > 512 - moves) throw StepLimit();
                }
                float ds = next - from;
                float dy = request.DeltaY * part;
                Vector3 delta = PathDelta(path, next, ds, dy);
                Vector3 foot = FootPoint();
                // 只能使用这一段开始时的真实 CC 接地，不能把段末落地回填到先前扫掠。
                bool segmentGrounded = _controller.isGrounded && dy <= .000001f;
                PathLink link = null;
                float fraction = 0, targetS = 0;
                bool blocked = false;
                // 起点恰在路径端点时仍需查询 fraction=0 的连接；仅预测沿切线的虚拟段，不执行越界位移。
                bool atEndpoint = ds == 0 && horizontalRequest != 0 && !horizontalBlocked;
                float queryEnd = atEndpoint ? from + horizontalRequest * part : next;
                Vector3 queryEndFoot = atEndpoint ? foot + path.Tangent(from) * (horizontalRequest * part) + Vector3.up * dy : foot + delta;
                bool crossing = !_carrying && !horizontalBlocked && (ds != 0 || atEndpoint) &&
                    _follower.TryFindLink(from, queryEnd, foot, queryEndFoot, request.DeltaS / deltaTime,
                        segmentGrounded, out link, out fraction, out targetS, out blocked);
                if (blocked) { StopLinks(); break; }
                if (crossing && _motionStepLinks >= 4) { StopLinks(true); break; }
                if (crossing) { snapAllowed = false; ClearSnapContact(); }
                float consumed = part;
                if (crossing)
                {
                    consumed *= fraction;
                    next = link.FromS;
                    ds = next - from;
                    dy = request.DeltaY * consumed;
                    delta = PathDelta(path, next, ds, dy);
                }
                if (!crossing || fraction > 0)
                {
                    if (++moves > 512) throw StepLimit();
                    PrepareOneWay(delta.y);
                    if (crossing) { snapAllowed = false; ClearSnapContact(); }
                    Vector3 snapStart = LowerSphere();
                    Vector3 snapHeading = new Vector3(delta.x, 0, delta.z).normalized;
                    bool priorContact = _snapContact && _snapSupport &&
                        (transform.position - _snapPosition).sqrMagnitude <= .000001f;
                    RaycastHit snapStartHit = default;
                    float snapStartGap = 0;
                    bool snapEligible = snapAllowed && snapBudget > 0 &&
                        (_controller.isGrounded || priorContact) &&
                        TrySnapSurface(snapStart, snapSkin, snapMinY, out snapStartHit, out snapStartGap) &&
                        // 单向平台仅支持水平顶面，不允许沿其凸边额外下移或越层吸附。
                        !snapStartHit.collider.GetComponent<OneWayPlatform>() &&
                        snapStartGap >= -snapSkin * 2 &&
                        snapStartGap * snapStartHit.normal.y <= snapNormalSkin &&
                        (!priorContact || _controller.isGrounded || snapStartHit.collider == _snapSupport) &&
                        Vector3.Dot(snapHeading, snapStartHit.normal) >= -.00001f;
                    ClearSnapContact();
                    bool edgeCrossing = false;
                    float requestedDown = delta.y;
                    if (_config.EdgeLandingTolerance && !_carrying && delta.y < 0)
                    {
                        Vector3 endFoot = foot + new Vector3(delta.x, 0, delta.z);
                        // 只截断从上方穿过顶面的下降；初始低于顶面不补正，
                        // 不用旧近地查询距离提前刷新空中跳跃。
                        if (TryFootprintSupport(endFoot, foot.y + delta.y, foot.y,
                            out _, out float edgeTop))
                        {
                            delta.y = Mathf.Max(delta.y, edgeTop - foot.y);
                            edgeCrossing = true;
                        }
                    }
                    CollisionFlags flags = _controller.Move(delta);
                    bool snapped = false;
                    if (snapEligible)
                    {
                        snapped = TrySnapDown(snapStart, snapStartHit, snapStartGap, snapHeading,
                            snapMinY, snapSkin, ref snapBudget, out CollisionFlags snapFlags);
                        flags |= snapFlags;
                    }
                    // 侧碰撞可能改变 XZ，必须用实际终点重验；截断本身不是接地证据。
                    if (edgeCrossing && requestedDown < 0)
                    {
                        Vector3 finalFoot = FootPoint();
                        edgeCrossing = TryFootprintSupport(finalFoot, finalFoot.y - TopTolerance,
                            Mathf.Min(foot.y, finalFoot.y + .001f), out _, out _);
                    }
                    if (!_carrying) MotionSegmentCompleted?.Invoke(foot, FootPoint());
                    _sideHit |= (flags & CollisionFlags.Sides) != 0;
                    ceiling |= (flags & CollisionFlags.Above) != 0;
                    ground = (flags & CollisionFlags.Below) != 0 || edgeCrossing || snapped;
                    // 闭区间防止碰撞后的局部投影跳到回折分支，或把修正误算为额外动作距离。
                    float actual = path.OutgoingLinks.Count == 0 && !_carrying
                        ? path.Project(transform.position, from, Mathf.Abs(ds) + .1f)
                        : path.Table.ProjectIntervalXZ(transform.position, Mathf.Min(from, next), Mathf.Max(from, next));
                    // 远坐标的浮点舍入不应把无碰撞的正常短冲误判为阻挡；仅吸收亚毫米投影残差。
                    Vector3 endpointError = path.Evaluate(next) - transform.position;
                    endpointError.y = 0;
                    if ((flags & CollisionFlags.Sides) == 0 && Mathf.Abs(actual - next) <= .0002f &&
                        endpointError.sqrMagnitude <= .00000004f) actual = next;
                    _follower.CommitPosition(actual);
                    actualDeltaS += actual - from;
                }
                remaining = consumed >= remaining ? 0 : remaining - consumed;
                if (!crossing) continue;
                foot = FootPoint();
                Vector3 seam = path.Evaluate(link.FromS);
                Vector3 gap = foot - seam;
                gap.y = 0;
                // 墙挡在 seam 前，即使预测扫掠穿过 gate 也绝不切路径。
                // 未到缝时本请求余下水平停止，垂直仍按剩余时间继续碰撞。
                if (gap.sqrMagnitude > .0001f || Mathf.Abs(_follower.S - link.FromS) > .01f ||
                    !link.CanTraverse(foot, request.DeltaS / deltaTime, segmentGrounded && ground))
                {
                    horizontalBlocked = true;
                    if (consumed == 0) { StopLinks(); break; }
                    continue;
                }
                float actualTarget = link.To.Table.ProjectIntervalXZ(foot,
                    link.ToS - link.Range, link.ToS + link.Range);
                Vector3 targetGap = link.To.Evaluate(actualTarget) - foot;
                targetGap.y = 0;
                Vector3 offeredGap = link.To.Evaluate(targetS) - foot;
                offeredGap.y = 0;
                if (targetGap.sqrMagnitude > .0001f || offeredGap.sqrMagnitude > .0001f ||
                    !_follower.CommitLink(link, targetS))
                {
                    StopLinks(); break;
                }
                _motionStepLinks++;
                // 路径只提交弧长与事件；下一段的微小投影修正仍经 CC.Move。
                // 零 fraction 的连接也计数，最多四次即可截断环，且不重复消费时间。
            }
            if (ground) ProbeGround();
            if (_snapContact)
            {
                if (TrySnapSurface(LowerSphere(), snapSkin, snapMinY, out RaycastHit support, out float gap) &&
                    support.collider == _snapSupport && gap >= -snapSkin * 2)
                {
                    ground = true;
                    SetGroundSupport(support.collider);
                }
                else
                {
                    ClearSnapContact();
                    GroundSupportCollider = null;
                    GroundSurface = GroundSurfaceMotion.Normal;
                    ground = _controller.isGrounded;
                }
            }
            if (_config.EdgeLandingTolerance && !_carrying && request.DeltaY <= 0 && _lastDeltaY <= 0)
            {
                Vector3 finalFoot = FootPoint();
                // 只接纳接触皮肤距离，不使用旧近地距离；实际脚平面上方顶面
                // 不算支撑，避免角色已经低于顶面时的补高或假接地。
                if (TryFootprintSupport(finalFoot, finalFoot.y - TopTolerance, finalFoot.y,
                    out Collider edge, out _))
                {
                    ground = true;
                    SetGroundSupport(edge);
                }
            }
            if (!ground)
            {
                GroundSupportCollider = null;
                GroundSurface = GroundSurfaceMotion.Normal;
                ClearSnapContact();
            }
            bool wallContact = ProbeWall(out Vector3 wallNormal, out int wallAwayDirection);
            if (wallContact && !_hadWall) _wallEpoch++;
            _hadWall = wallContact;
            return new MotorResult(actualDeltaS, transform.position.y - startY,
                ground, ceiling, _sideHit, wallNormal.x, wallNormal.z, _wallEpoch,
                wallContact, wallAwayDirection, GroundSurface);
        }

        private Vector3 PathDelta(GameplayPath path, float next, float ds, float dy)
        {
            Vector3 delta = path.Evaluate(next) - _controller.transform.position;
            Vector3 flat = Vector3.ClampMagnitude(new Vector3(delta.x, 0, delta.z), Mathf.Abs(ds) + .02f);
            return new Vector3(flat.x, dy, flat.z);
        }

        private static InvalidOperationException StepLimit() =>
            new InvalidOperationException("[CharacterControllerMotor] 运动请求超出安全子步数量上限。");
    }
}
