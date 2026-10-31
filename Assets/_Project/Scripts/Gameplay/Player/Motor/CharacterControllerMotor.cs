using System;
using System.Collections.Generic;
using TeachersCat.Core;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>通过三维 CharacterController 执行单路径子步运动，不执行自动路径切换。</summary>
    public sealed class CharacterControllerMotor : IPlayerMotor, IDisposable
    {
        private readonly CharacterController _controller;
        private readonly PathFollower _follower;
        private readonly PlayerMotionConfig _config;
        private readonly RaycastHit[] _groundHits = new RaycastHit[16];
        private bool _hadWall;
        private int _wallEpoch;
        private bool _sideHit;
        private readonly RaycastHit[] _wallHits = new RaycastHit[128];
        private bool _warnedWallProbeOverflow;
        private readonly Dictionary<Collider, bool> _oneWayPairs = new Dictionary<Collider, bool>(16);
        // 每个 support pair 独立持有当前 fixedTime 的穿越租约；原始所有权只存于 _oneWayPairs。
        private readonly Dictionary<Collider, float> _platformPassages = new Dictionary<Collider, float>(4);
        private readonly HashSet<Collider> _passageRecovery = new HashSet<Collider>();
        private bool _disposed;
        private bool _carrying;
        private Collider _carryingSupport;
        public Collider GroundSupportCollider { get; private set; }
        internal CharacterController Controller => _controller;
        internal PathFollower Follower => _follower;
        internal void ClearGroundSupport() { GroundSupportCollider = null; }
        public GroundSurfaceMotion GroundSurface { get; private set; } = GroundSurfaceMotion.Normal;

        private float _lastDeltaY;

        private float FootY()
        {
            var t = _controller.transform;
            float radius = _controller.radius * Mathf.Max(Mathf.Abs(t.lossyScale.x), Mathf.Abs(t.lossyScale.z));
            float half = Mathf.Max(_controller.height * Mathf.Abs(t.lossyScale.y) * .5f, radius);
            return t.TransformPoint(_controller.center).y - half;
        }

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
            float maxY = Mathf.Min(.7071068f, Mathf.Max(0f, Mathf.Cos(_controller.slopeLimit * Mathf.Deg2Rad)));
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
            float minY = Mathf.Cos(_controller.slopeLimit * Mathf.Deg2Rad);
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
            if (!ground) return false;
            // 保留原邻近接地探测距离，但承载只接受皮肤接触距离内的支撑。
            if (bestDistance <= TopTolerance + .021f + fullRadius - radius)
                GroundSupportCollider = ground;
            var surface = ground.GetComponentInParent<WorldSurface>();
            GroundSurface = surface ? surface.Motion : GroundSurfaceMotion.Normal;
            return true;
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
            GroundSurface = GroundSurfaceMotion.Normal;
            GroundSupportCollider = null;
            if (float.IsNaN(deltaTime) || float.IsInfinity(deltaTime) || deltaTime <= 0 ||
                float.IsNaN(request.DeltaS) || float.IsInfinity(request.DeltaS) ||
                float.IsNaN(request.DeltaY) || float.IsInfinity(request.DeltaY))
                throw new ArgumentOutOfRangeException(nameof(request), "[CharacterControllerMotor] 位移和时间步长必须为有限数值，且时间步长必须大于零。");
            if (!_follower.HasPath) return default;
            var path = _follower.Path;
            var transform = _controller.transform;
            float startS = _follower.S;
            float startY = transform.position.y;
            float targetS = path.Table.Clamp(startS + request.DeltaS);
            float clampedDelta = targetS - startS;
            int count = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(clampedDelta), Mathf.Abs(request.DeltaY)) / _config.MaxPathStep));
            // 持续细分，直到中点相对弦线的偏差满足配置容差。
            bool refine;
            do
            {
                refine = false;
                if (count > 512) throw new InvalidOperationException("[CharacterControllerMotor] 运动请求超出安全子步数量上限。");
                for (int j = 0; j < count; j++)
                {
                    float a = startS + clampedDelta * j / count;
                    float b = startS + clampedDelta * (j + 1) / count;
                    Vector3 midpoint = path.Evaluate((a + b) * .5f);
                    Vector3 chord = (path.Evaluate(a) + path.Evaluate(b)) * .5f;
                    midpoint.y = chord.y = 0;
                    if ((midpoint - chord).sqrMagnitude <= _config.MaxPathChordError * _config.MaxPathChordError) continue;
                    refine = true; count *= 2; break;
                }
            } while (refine);
            float ds = clampedDelta / count;
            float dy = request.DeltaY / count;
            _sideHit = false;
            bool ceiling = false;
            bool ground = false;
            for (int i = 0; i < count; i++)
            {
                float from = _follower.S;
                float next = path.Table.Clamp(from + ds);
                Vector3 expected = path.Evaluate(next);
                Vector3 delta = expected - transform.position;
                delta.y = dy;
                // 当前路径的投影修正同样经过碰撞检测，不直接传送。
                float maxHorizontal = Mathf.Abs(ds) + .02f;
                Vector3 flat = new Vector3(delta.x, 0, delta.z);
                flat = Vector3.ClampMagnitude(flat, maxHorizontal);
                delta.x = flat.x; delta.z = flat.z;
                PrepareOneWay(delta.y);
                CollisionFlags flags = _controller.Move(delta);
                _sideHit |= (flags & CollisionFlags.Sides) != 0;
                ceiling |= (flags & CollisionFlags.Above) != 0;
                ground = (flags & CollisionFlags.Below) != 0;
                float actual = path.Project(transform.position, from, Mathf.Abs(ds) + .1f);
                _follower.CommitPosition(actual);
            }
            // 下落仅以 Move 的实际接触判定落地，不因邻近探测发现下方地面就落地。
            // 否则探测距离会缩短每次跳跃并造成悬浮。
            // 仅在 Move 已确认接地后采样表面，探针本身不能把提前发现的地面变成落地。
            if (ground) ProbeGround();
            bool wallContact = ProbeWall(out Vector3 wallNormal, out int wallAwayDirection);
            if (wallContact && !_hadWall) _wallEpoch++;
            _hadWall = wallContact;
            return new MotorResult(_follower.S - startS, transform.position.y - startY,
                ground, ceiling, _sideHit, wallNormal.x, wallNormal.z, _wallEpoch,
                wallContact, wallAwayDirection, GroundSurface);
        }
    }
}
