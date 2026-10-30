using System;
using TeachersCat.Core;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>通过三维 CharacterController 执行单路径子步运动，不执行自动路径切换。</summary>
    public sealed class CharacterControllerMotor : IPlayerMotor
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
            if (!_follower.HasPath || !IsBlockingCollider(hit.collider)) return;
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
            // 探测仅用于补充 Move 的碰撞标志；调用方不得将上升中的角色吸附到地面。
            var t = _controller.transform;
            float scale = Mathf.Max(Mathf.Abs(t.lossyScale.x), Mathf.Abs(t.lossyScale.z));
            float radius = _controller.radius * scale * .9f;
            Vector3 center = t.TransformPoint(_controller.center);
            float half = Mathf.Max(_controller.height * Mathf.Abs(t.lossyScale.y) * .5f, radius);
            Vector3 lower = center - Vector3.up * (half - radius);
            int count = Physics.SphereCastNonAlloc(lower + Vector3.up * .02f, radius,
                Vector3.down, _groundHits, _config.GroundProbeDistance + .02f, ~0, QueryTriggerInteraction.Ignore);
            float minY = Mathf.Cos(_controller.slopeLimit * Mathf.Deg2Rad);
            for (int i = 0; i < count; i++)
                if (_groundHits[i].collider != _controller &&
                    !_groundHits[i].collider.transform.IsChildOf(t) && _groundHits[i].normal.y >= minY)
                    return true;
            return false;
        }

        public MotorResult Move(in PathMotionRequest request, float deltaTime)
        {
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
                CollisionFlags flags = _controller.Move(delta);
                _sideHit |= (flags & CollisionFlags.Sides) != 0;
                ceiling |= (flags & CollisionFlags.Above) != 0;
                ground = (flags & CollisionFlags.Below) != 0;
                float actual = path.Project(transform.position, from, Mathf.Abs(ds) + .1f);
                _follower.CommitPosition(actual);
            }
            // 下落仅以 Move 的实际接触判定落地，不因邻近探测发现下方地面就落地。
            // 否则探测距离会缩短每次跳跃并造成悬浮。
            bool wallContact = ProbeWall(out Vector3 wallNormal, out int wallAwayDirection);
            if (wallContact && !_hadWall) _wallEpoch++;
            _hadWall = wallContact;
            return new MotorResult(_follower.S - startS, transform.position.y - startY,
                ground, ceiling, _sideHit, wallNormal.x, wallNormal.z, _wallEpoch,
                wallContact, wallAwayDirection);
        }
    }
}
