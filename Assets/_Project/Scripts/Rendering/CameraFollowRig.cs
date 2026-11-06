using System;
using UnityEngine;

namespace TeachersCat.Rendering
{
    [Serializable]
    public sealed class CameraFollowSettings
    {
        [Header("水平")]
        [Tooltip("猫在这个范围内走动，镜头不跟（米）")]
        [Min(0)] public float DeadZoneX = 1.5f;
        [Tooltip("镜头追上猫的时间（秒）")]
        [Min(.01f)] public float SmoothX = .7f;
        [Tooltip("满速时注视点领先猫的距离（米），猫前方的画面更多")]
        [Min(0)] public float LeadDistance = 3f;
        [Tooltip("停下时保留的领先比例")]
        [Range(0, 1)] public float IdleLead = .45f;
        [Tooltip("领先距离的过渡时间（秒），掉头时镜头慢慢越过猫")]
        [Min(.01f)] public float LeadTime = 1.8f;
        [Tooltip("达到这个水平速度算满速（米/秒）")]
        [Min(.1f)] public float RunSpeed = 6f;
        [Tooltip("注视点离猫的最大水平距离（米），猫不会跑到画面边缘")]
        [Min(0)] public float MaxOffsetX = 8f;

        [Header("竖直")]
        [Tooltip("猫跳到比取景高度高出多少时镜头才跟（米）；小跳镜头不动")]
        [Min(0)] public float DeadZoneUp = 4f;
        [Tooltip("猫落到比取景高度低多少时镜头才跟（米）")]
        [Min(0)] public float DeadZoneDown = 2.5f;
        [Tooltip("竖直速度低于它并持续 SettleTime 秒，算站稳，镜头重新取景（米/秒）")]
        [Min(0)] public float SettleSpeed = .3f;
        [Min(0)] public float SettleTime = .25f;
        [Tooltip("镜头升降的时间（秒）")]
        [Min(.01f)] public float SmoothY = 1f;

        [Tooltip("注视点最多比猫高多少（米）：长距离下落时猫不会掉出画面")]
        [Min(0)] public float MaxOffsetAbove = 4.5f;
        [Tooltip("注视点最多比猫低多少（米）")]
        [Min(0)] public float MaxOffsetBelow = 6f;

        [Header("进深")]
        [Min(.01f)] public float SmoothZ = .8f;

        [Header("落地")]
        [Tooltip("下落速度超过它时落地才有镜头下沉（米/秒）")]
        [Min(0)] public float LandingSpeed = 6f;
        [Tooltip("每 1 米/秒下落速度带来的下沉初速度")]
        [Min(0)] public float LandingKick = .04f;
        [Tooltip("下沉初速度上限（米/秒）")]
        [Min(0)] public float LandingKickMax = .8f;
        [Tooltip("回弹频率（弧度/秒），越大回得越快")]
        [Min(.1f)] public float LandingSpring = 6f;

        [Header("站定")]
        [Tooltip("站定多久后镜头开始慢慢推近（秒）")]
        [Min(0)] public float IdleDelay = 2.5f;
        [Tooltip("推近的过渡时间（秒）")]
        [Min(.01f)] public float IdlePushTime = 2f;
        [Tooltip("重新走动时退回的过渡时间（秒）")]
        [Min(.01f)] public float IdleReleaseTime = .5f;

        [Tooltip("一步移动超过它算瞬移（重开、传送），镜头直接到位（米）")]
        [Min(.1f)] public float TeleportDistance = 6f;
    }

    /// <summary>
    /// 镜头跟随的规则：水平死区加领先，竖直站稳后才重新取景，落地下沉。不读取时间和场景，方便测试。
    /// 与角色一样按固定步长推进：猫每个物理步移动一次，镜头在别的时刻移动会让猫相对画面抖动。
    /// </summary>
    public sealed class CameraFollowRig
    {
        private readonly CameraFollowSettings _settings;
        private Vector3 _previous;
        private float _anchorX, _anchorY, _lead, _direction = 1, _settleTimer, _idleTimer;
        private float _lagSpeed;
        private float _velocityX, _velocityY, _velocityZ, _leadVelocity, _dip, _dipVelocity, _speedX, _idle, _lastVerticalSpeed;
        private Vector3 _focus;

        public CameraFollowRig(CameraFollowSettings settings) => _settings = settings;

        /// <summary>注视点：领先和取景后的位置，已包含落地下沉。</summary>
        public Vector3 Focus => _focus + Vector3.up * _dip;

        /// <summary>领先的方向和程度，-1（向左）到 1（向右）。</summary>
        public float Lead => _settings.LeadDistance > 0 ? _lead / _settings.LeadDistance : 0;

        /// <summary>站定推近的程度，0 到 1。</summary>
        public float Idle => _idle;

        public void Reset(Vector3 target)
        {
            _previous = target;
            _anchorX = target.x;
            _anchorY = target.y;
            _lead = _settings.LeadDistance * _settings.IdleLead * _direction;
            _focus = target + Vector3.right * _lead;
            _velocityX = _velocityY = _velocityZ = _leadVelocity = 0;
            _lagSpeed = _dip = _dipVelocity = _speedX = _settleTimer = _idleTimer = _idle = _lastVerticalSpeed = 0;
        }

        /// <param name="leadScale">当前构图的领先比例</param>
        public void Step(Vector3 target, float leadScale, float deltaTime)
        {
            if (deltaTime <= 0) return;
            if ((target - _previous).magnitude > _settings.TeleportDistance)
            {
                Reset(target);
                return;
            }

            float verticalSpeed = (target.y - _previous.y) / deltaTime;
            float horizontalSpeed = (target.x - _previous.x) / deltaTime;
            _speedX = Mathf.Lerp(_speedX, horizontalSpeed, 1 - Mathf.Exp(-deltaTime / .1f));
            _previous = target;

            StepHorizontal(target.x, leadScale, deltaTime);
            StepVertical(target.y, verticalSpeed, deltaTime);
            _focus.z = Mathf.SmoothDamp(_focus.z, target.z, ref _velocityZ, _settings.SmoothZ, Mathf.Infinity, deltaTime);
            StepLanding(verticalSpeed, deltaTime);
            StepIdle(verticalSpeed, deltaTime);
        }

        private void StepHorizontal(float x, float leadScale, float deltaTime)
        {
            float speed = Mathf.Abs(_speedX);
            if (speed > .5f) _direction = Mathf.Sign(_speedX);
            float amount = Mathf.Lerp(_settings.IdleLead, 1, Mathf.Clamp01(speed / _settings.RunSpeed));
            float lead = _direction * _settings.LeadDistance * amount * leadScale;
            _lead = Mathf.SmoothDamp(_lead, lead, ref _leadVelocity, _settings.LeadTime, Mathf.Infinity, deltaTime);

            _anchorX = Mathf.Clamp(_anchorX, x - _settings.DeadZoneX, x + _settings.DeadZoneX);
            // SmoothDamp 追匀速目标时会落后 速度 × 时间：提前这么多抵消，阻尼再大，匀速走时猫也不会跑到镜头前面
            _lagSpeed = Mathf.Lerp(_lagSpeed, _speedX, 1 - Mathf.Exp(-deltaTime / .5f));
            float target = _anchorX + _lead + _lagSpeed * _settings.SmoothX;
            _focus.x = Mathf.SmoothDamp(_focus.x, target, ref _velocityX, _settings.SmoothX, Mathf.Infinity, deltaTime);
            _focus.x = Mathf.Clamp(_focus.x, x - _settings.MaxOffsetX, x + _settings.MaxOffsetX);
        }

        private void StepVertical(float y, float verticalSpeed, float deltaTime)
        {
            _settleTimer = Mathf.Abs(verticalSpeed) < _settings.SettleSpeed ? _settleTimer + deltaTime : 0;
            if (_settleTimer >= _settings.SettleTime) _anchorY = y;
            _anchorY = Mathf.Clamp(_anchorY, y - _settings.DeadZoneUp, y + _settings.DeadZoneDown);
            _focus.y = Mathf.SmoothDamp(_focus.y, _anchorY, ref _velocityY, _settings.SmoothY, Mathf.Infinity, deltaTime);
            _focus.y = Mathf.Clamp(_focus.y, y - _settings.MaxOffsetBelow, y + _settings.MaxOffsetAbove);
        }

        private void StepLanding(float verticalSpeed, float deltaTime)
        {
            if (_lastVerticalSpeed < -_settings.LandingSpeed && Mathf.Abs(verticalSpeed) < _settings.SettleSpeed)
                _dipVelocity -= Mathf.Min(-_lastVerticalSpeed * _settings.LandingKick, _settings.LandingKickMax);
            _lastVerticalSpeed = verticalSpeed;

            // 临界阻尼的弹簧：沉下去再回来，不来回晃
            float w = _settings.LandingSpring;
            _dipVelocity += (-w * w * _dip - 2 * w * _dipVelocity) * deltaTime;
            _dip += _dipVelocity * deltaTime;
        }

        private void StepIdle(float verticalSpeed, float deltaTime)
        {
            bool still = Mathf.Abs(_speedX) < .2f && Mathf.Abs(verticalSpeed) < _settings.SettleSpeed;
            _idleTimer = still ? _idleTimer + deltaTime : 0;
            bool push = _idleTimer >= _settings.IdleDelay;
            float time = push ? _settings.IdlePushTime : _settings.IdleReleaseTime;
            _idle = Mathf.Lerp(_idle, push ? 1 : 0, 1 - Mathf.Exp(-deltaTime / time));
        }
    }
}
