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
        private Vector3 _wallNormal;
        private float _wallScore;

        public CharacterControllerMotor(CharacterController controller, PathFollower follower, PlayerMotionConfig config)
        {
            _controller = controller ? controller : throw new ArgumentNullException(nameof(controller), "[CharacterControllerMotor] 角色碰撞控制器不能为空。");
            _follower = follower ? follower : throw new ArgumentNullException(nameof(follower), "[CharacterControllerMotor] 路径跟随组件不能为空。");
            _config = config ?? throw new ArgumentNullException(nameof(config), "[CharacterControllerMotor] 运动配置不能为空。");
        }

        /// <summary>由挂载角色的 MonoBehaviour 转发 Move 的碰撞回调。</summary>
        public void RecordHit(ControllerColliderHit hit)
        {
            if (Mathf.Abs(hit.normal.y) > .6f) return;
            var tangent = _follower.Path.Tangent(_follower.S);
            float score = Mathf.Abs(Vector3.Dot(hit.normal, tangent));
            if (score < .2f || score < _wallScore) return;
            _wallScore = score;
            _wallNormal = hit.normal;
            _sideHit = true;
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
            _sideHit = false; _wallScore = 0; _wallNormal = default;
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
                ceiling |= (flags & CollisionFlags.Above) != 0;
                ground = (flags & CollisionFlags.Below) != 0;
                float actual = path.Project(transform.position, from, Mathf.Abs(ds) + .1f);
                _follower.CommitPosition(actual);
            }
            // 下落仅以 Move 的实际接触判定落地，不因邻近探测发现下方地面就落地。
            // 否则探测距离会缩短每次跳跃并造成悬浮。
            if (_sideHit && !_hadWall) _wallEpoch++;
            _hadWall = _sideHit;
            return new MotorResult(_follower.S - startS, transform.position.y - startY,
                ground, ceiling, _sideHit, _wallNormal.x, _wallNormal.z, _wallEpoch);
        }
    }
}
