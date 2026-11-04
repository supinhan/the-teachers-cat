using System;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    public partial class PlayerController
    {
        [SerializeField, Tooltip("绕圈时旋转的显示根节点；原点应在脚底，不旋转角色物理根节点。")] private Transform _railVisualRoot;
        private IRailMotion _railMotion;
        public int RailRequiredInput => (_railMotion as InputRailMotion)?.CurrentRequiredInput ?? 0;
        public float RailNormalizedProgress => (_railMotion as InputRailMotion)?.NormalizedProgress ?? 0;
        public float RailSpeed => _railMotion?.Speed ?? 0;
        private bool _railControllerWasEnabled;
        private Quaternion _railVisualRotation;
        private float _railEntryS;
        private PlayerMotionConfig _railPlayerConfig;
        private readonly RaycastHit[] _railHits = new RaycastHit[32];
        private readonly Collider[] _railOverlaps = new Collider[32];
        public bool RailMotionActive => _railMotion != null;
        public void ConfigureRailVisual(Transform root) { _railVisualRoot = root; }

        public bool TryEnterLoopRail(CircularLoopRail rail)
        {
            if (!_ready || _suspended || !_controlEnabled || _cutscene || !isActiveAndEnabled ||
                RailMotionActive || !rail || !rail.isActiveAndEnabled || !rail.IsValid ||
                !_rules.AccelerationActive || !_follower.HasPath) return false;
            Vector3 tangent = _follower.Path.Tangent(_follower.S); tangent.y = 0;
            if (tangent.sqrMagnitude < .5f || Vector3.Dot(tangent.normalized * _rules.Facing, rail.Axis) < .99f ||
                Vector3.Distance(transform.position, rail.EntryPosition) > rail.EntryCaptureDistance) return false;
            Vector3 scale = transform.lossyScale;
            if (Mathf.Abs(scale.x - scale.y) > .001f || Mathf.Abs(scale.x - scale.z) > .001f ||
                scale.x <= 0 || Vector3.Dot(transform.up, Vector3.up) < .9999f ||
                Mathf.Abs(_controller.center.x) > .001f || Mathf.Abs(_controller.center.z) > .001f ||
                Mathf.Abs(_controller.center.y - _controller.height * .5f) > .001f) return false;
            Vector3 from = transform.position;
            if (!RailPoseClear(from, rail.EntryPosition, Vector3.up, rail.Up(0))) return false;
            var motion = new LoopRailMotion(rail, _rules.AccelerationSpeed, _railPlayerConfig.Gravity);
            if (!_rules.TryBeginRailMotion()) return false;
            _railMotion = new CircularRailAdapter(motion);
            _railEntryS = _follower.S;
            _railControllerWasEnabled = _controller.enabled;
            _railVisualRotation = _railVisualRoot ? _railVisualRoot.localRotation : Quaternion.identity;
            _controller.enabled = false;
            _motor.ClearGroundSupport();
            _passenger.ClearSupport(); _passenger.ClearOwnStep(); _passenger.CarryAllowed = false;
            transform.position = motion.Position;
            RenderRailPose();
            return true;
        }

        public bool TryEnterInputRail(SplineInputRail rail)
        {
            if (!_ready || _suspended || !_controlEnabled || _cutscene || !isActiveAndEnabled || RailMotionActive ||
                !rail || !rail.isActiveAndEnabled || !rail.IsValid || !_rules.AccelerationActive || !_follower.HasPath) return false;
            Vector3 tangent = _follower.Path.Tangent(_follower.S); tangent.y = 0;
            if (tangent.sqrMagnitude < .5f || Vector3.Dot(tangent.normalized * _rules.Facing, rail.Axis) < .99f ||
                !rail.TryCapture(transform.position, out float s, out Vector3 point)) return false;
            Vector3 scale = transform.lossyScale;
            if (Mathf.Abs(scale.x - scale.y) > .001f || Mathf.Abs(scale.x - scale.z) > .001f || scale.x <= 0 ||
                Vector3.Dot(transform.up, Vector3.up) < .9999f || Mathf.Abs(_controller.center.x) > .001f ||
                Mathf.Abs(_controller.center.z) > .001f || Mathf.Abs(_controller.center.y - _controller.height * .5f) > .001f) return false;
            var motion = new InputRailMotion(rail, _rules.AccelerationSpeed, _railPlayerConfig.Gravity, s);
            if (!RailPoseClear(transform.position, point, Vector3.up, motion.Up) || !_rules.TryBeginRailMotion()) return false;
            _railMotion = motion;
            _railEntryS = _follower.S;
            _railControllerWasEnabled = _controller.enabled;
            _railVisualRotation = _railVisualRoot ? _railVisualRoot.localRotation : Quaternion.identity;
            _controller.enabled = false;
            _motor.ClearGroundSupport();
            _passenger.ClearSupport(); _passenger.ClearOwnStep(); _passenger.CarryAllowed = false;
            transform.position = point;
            RenderRailPose();
            return true;
        }

        private bool RailBlocking(Collider other)
        {
            if (!other || other == _controller || other.isTrigger || other.transform.IsChildOf(transform)) return false;
            return !Physics.GetIgnoreLayerCollision(gameObject.layer, other.gameObject.layer) &&
                !Physics.GetIgnoreCollision(_controller, other);
        }
        private void RailCapsule(Vector3 foot, Vector3 up, out Vector3 a, out Vector3 b, out float radius)
        {
            Vector3 scale = transform.lossyScale;
            radius = _controller.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            float height = Mathf.Max(_controller.height * Mathf.Abs(scale.y), radius * 2);
            // 轨道第一版只接受以脚底为根、中心在胶囊轴上的角色。
            a = foot + up * radius; b = foot + up * (height - radius);
            radius = Mathf.Max(.001f, radius - Mathf.Max(.002f, _controller.skinWidth * .5f));
        }
        private bool RailCapsuleClear(Vector3 from, Vector3 to, Vector3 up)
        {
            RailCapsule(from, up, out Vector3 a, out Vector3 b, out float radius);
            Vector3 delta = to - from;
            if (delta.magnitude > .000001f)
            {
                int count = Physics.CapsuleCastNonAlloc(a, b, radius, delta.normalized, _railHits,
                    delta.magnitude, ~0, QueryTriggerInteraction.Ignore);
                if (count >= _railHits.Length) return false;
                for (int i = 0; i < count; i++) if (RailBlocking(_railHits[i].collider)) return false;
            }
            RailCapsule(to, up, out a, out b, out radius);
            int overlaps = Physics.OverlapCapsuleNonAlloc(a, b, radius, _railOverlaps, ~0, QueryTriggerInteraction.Ignore);
            if (overlaps >= _railOverlaps.Length) return false;
            for (int i = 0; i < overlaps; i++) if (RailBlocking(_railOverlaps[i])) return false;
            return true;
        }
        private bool RailPoseClear(Vector3 from, Vector3 to, Vector3 oldUp, Vector3 newUp)
        {
            // 同时验证倒悬显示胶囊与直立恢复胶囊，保证退出时不会在障碍内部重新启用CC。
            return RailCapsuleClear(from, to, oldUp) && RailCapsuleClear(to, to, newUp) &&
                RailCapsuleClear(from, to, Vector3.up);
        }
        private void RenderRailPose()
        {
            if (_railMotion == null) return;
            Vector3 velocity = _railMotion.Tangent * _railMotion.Speed;
            float horizontal = Vector3.Dot(velocity, _follower.Path.Tangent(_follower.S));
            _rules.UpdateRailPresentation(horizontal, velocity.y);
            if (_railVisualRoot)
            {
                Vector3 forward = Vector3.Cross(_railMotion.Tangent, _railMotion.Up);
                _railVisualRoot.rotation = Quaternion.LookRotation(forward, _railMotion.Up);
            }
        }
        private void StepLoopRail(float dt)
        {
            if (_railMotion == null) return;
            if (!_railMotion.Valid || !_rules.RailMotionActive)
            { StopLoopRail(false); return; }
            float remaining = dt;
            int steps = 0;
            while (remaining > .0000001f && _railMotion != null)
            {
                if (++steps > 1024) { StopLoopRail(false); break; }
                float part = Mathf.Min(remaining, Mathf.Min(.002f, .025f / Mathf.Max(1f, _railMotion.Speed)));
                Vector3 from = transform.position, up = _railMotion.Up;
                _railMotion.Advance(part, _input.Move);
                if (_railMotion.Elapsed > _railMotion.MaxDuration) { StopLoopRail(false); break; }
                Vector3 to = _railMotion.Position;
                if (!RailPoseClear(from, to, up, _railMotion.Up)) { StopLoopRail(false); break; }
                transform.position = to;
                float reach = _railMotion.ProjectionReach;
                _follower.CommitPosition(_follower.Path.Table.ProjectIntervalXZ(to, _railEntryS - reach, _railEntryS + reach));
                RenderRailPose();
                if (_railMotion.Completed) { StopLoopRail(true); break; }
                remaining -= part;
            }
            if (_visual && _rules != null) _visual.Render(new PlayerRenderSnapshot(_rules));
        }
        private void StopLoopRail(bool launch)
        {
            if (_railMotion == null) return;
            Vector3 velocity = _railMotion.Tangent * _railMotion.Speed;
            _railMotion = null;
            if (_railVisualRoot) _railVisualRoot.localRotation = _railVisualRotation;
            if (_controller) _controller.enabled = _railControllerWasEnabled;
            _motor?.ClearGroundSupport();
            SweptTriggerBox.ResetPlayer(this);
            if (_rules != null && launch && _rules.RailMotionActive)
            {
                Vector3 tangent = _follower.Path.Tangent(_follower.S); tangent.y = 0;
                _rules.TryReleaseRailMotion(Vector3.Dot(velocity, tangent.normalized), velocity.y);
            }
            else _rules?.CancelAcceleration();
            _stepPrepared = false;
        }
    }
}
