using TeachersCat.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 调试用自由相机：跟随 PathFollower，俯角以水平面为 0°。
    /// 默认侧视方向固定（水平角以 _fixedSide 为 0°），路径倾斜或转弯时镜头朝向不变，只跟随位置；
    /// 勾选 _followPathDirection 后改为以当前路径的相机侧为 0°，并在 _sideBlendTime 内平滑过渡。
    /// 相机距离由放大倍率（1080p 下 1 个角色像素对应的屏幕像素数）换算，与实际分辨率无关：其他分辨率按比例缩放画面，视野与 1080p 相同。
    /// 勾选 _dynamic 后是游玩镜头：跟随规则见 CameraFollowRig，各段构图见 CameraZone，再加轻微的手持晃动和随走向的水平角变化；放大倍率不低于 _magnification。
    /// 操作：默认锁定角度（_lockAngle），取消勾选后按住鼠标右键拖动旋转。左上角显示当前数值。
    /// </summary>
    [DefaultExecutionOrder(100), RequireComponent(typeof(Camera))]
    public class PathOrbitCamera : MonoBehaviour
    {
        [SerializeField] private PathFollower _follower;
        [SerializeField] private Vector3 _targetOffset = new(0, .45f, 0);

        [Header("朝向")]
        [Tooltip("相机所在的水平方向（从角色指向相机），水平角 0° 时使用")]
        [SerializeField] private Vector3 _fixedSide = Vector3.back;
        [Tooltip("勾选后侧视方向跟随路径切线旋转；默认不勾选，路径倾斜时镜头不转")]
        [SerializeField] private bool _followPathDirection;
        [Tooltip("跟随路径方向时，侧视方向过渡的时间常数（秒）")]
        [SerializeField, Min(0)] private float _sideBlendTime = .3f;

        [Header("构图")]
        [Tooltip("角色贴图的 PPU，用于换算放大倍率")]
        [SerializeField, Min(1)] private int _referencePpu = 32;
        [SerializeField, Range(.5f, 12f)] private float _magnification = 2f;
        [SerializeField, Range(-10f, 89f)] private float _pitch = 10f;
        [SerializeField, Range(-180f, 180f)] private float _yaw = 5f;

        [Header("操作")]
        [Tooltip("勾选后玩家不能改变俯角与水平角，只能缩放")]
        [SerializeField] private bool _lockAngle = true;
        [SerializeField, Min(0)] private float _orbitSensitivity = .2f;

        [Header("游玩镜头")]
        [Tooltip("不勾选时死锁在猫身上")]
        [SerializeField] private bool _dynamic;
        [SerializeField] private CameraFollowSettings _follow = new();
        [Tooltip("构图区域之间的过渡时间（秒）")]
        [SerializeField, Min(.01f)] private float _zoneBlendTime = 1.6f;
        [Tooltip("站定后推近的倍率增量")]
        [SerializeField, Min(0)] private float _idleZoomIn = .04f;
        [Tooltip("向左右走时水平角的变化（度），让前后景错开")]
        [SerializeField, Min(0)] private float _moveYaw = .6f;
        [Tooltip("手持晃动的位移（米）")]
        [SerializeField, Min(0)] private float _handheldShift = .015f;
        [Tooltip("手持晃动的倾斜（度）")]
        [SerializeField, Min(0)] private float _handheldRoll = .02f;
        [Tooltip("手持晃动的频率（赫兹）")]
        [SerializeField, Min(0)] private float _handheldRate = .12f;
        [Tooltip("画面右边不超过这个世界 x（猫所在深度上），右边是关卡尽头时不露出虚空；不勾选则不限")]
        [SerializeField] private bool _limitViewRight;
        [SerializeField] private float _viewRight;
        [Tooltip("这个 Volume 的景深按猫所在的距离换算范围")]
        [SerializeField] private Volume _focusVolume;
        [Tooltip("猫身后多远开始模糊（米）")]
        [SerializeField, Min(0)] private float _blurStart = 8;
        [Tooltip("猫身后多远模糊到最大（米）")]
        [SerializeField, Min(0)] private float _blurEnd = 45;

        private Camera _camera;
        private InputReader _input;
        private Vector3 _side = Vector3.back;
        private float _distance;
        private Vector3 _focusOverride;
        private float _focusOverrideWeight;
        private float _focusOverrideZoom = 1;
        private CameraFollowRig _rig;
        private CameraComposition _composition;
        // 镜头按物理步推进；渲染时在上一步与这一步之间插值（与猫的精灵同一进度），帧率与物理步对不齐时也不顿
        private struct StepState
        {
            public CameraComposition Composition;
            public Vector3 Follow;
            public float Lead, Idle;

            public static StepState Lerp(in StepState a, in StepState b, float t) => new()
            {
                Composition = CameraComposition.Lerp(a.Composition, b.Composition, t),
                Follow = Vector3.Lerp(a.Follow, b.Follow, t),
                Lead = Mathf.Lerp(a.Lead, b.Lead, t),
                Idle = Mathf.Lerp(a.Idle, b.Idle, t),
            };
        }

        private StepState _previousStep, _currentStep, _view;
        private FixedStepInterpolation _interpolation;
        private DepthOfField _depthOfField;

        /// <summary>
        /// 演出镜头：按权重把注视点从角色移向指定世界坐标，同时把放大倍率乘以 zoom（小于 1 时镜头略微拉远）；
        /// 权重 0 恢复跟随角色与原倍率。由 Timeline 每帧设置。
        /// </summary>
        public void SetFocusOverride(Vector3 point, float weight, float zoom = 1)
        {
            _focusOverride = point;
            _focusOverrideWeight = Mathf.Clamp01(weight);
            _focusOverrideZoom = Mathf.Max(.1f, zoom);
        }

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _input = GameServices.Input;
            if (_focusVolume) _focusVolume.profile.TryGet(out _depthOfField);
        }

        private void Start()
        {
            _side = TargetSide();
            if (_follower) _interpolation = _follower.GetComponent<FixedStepInterpolation>();
            if (!_dynamic || !_follower) return;
            _rig = new CameraFollowRig(_follow);
            _rig.Reset(_follower.transform.position);
            _composition = CameraZone.Evaluate(_follower.transform.position);
            Record();
            _previousStep = _view = _currentStep;
        }

        // 猫按物理步移动（执行顺序在它之后），镜头同步推进，猫相对画面才稳定
        private void FixedUpdate()
        {
            if (_rig == null || !_follower) return;
            var target = _follower.transform.position;
            float k = 1 - Mathf.Exp(-Time.fixedDeltaTime / _zoneBlendTime);
            _composition = CameraComposition.Lerp(_composition, CameraZone.Evaluate(target), k);
            _rig.Step(target, 1 + _composition.Lead, Time.fixedDeltaTime);
            Record();
        }

        private void Record()
        {
            _previousStep = _currentStep;
            _currentStep = new StepState { Composition = _composition, Follow = _rig.Focus + _composition.Offset, Lead = _rig.Lead, Idle = _rig.Idle };
        }

        private static float StepProgress =>
            Time.fixedDeltaTime > 0 ? Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime) : 1;

        private void LateUpdate()
        {
            if (!_follower) return;
            HandleInput();

            if (_followPathDirection)
            {
                float k = _sideBlendTime > 0 ? 1 - Mathf.Exp(-Time.deltaTime / _sideBlendTime) : 1;
                _side = Vector3.Slerp(_side, TargetSide(), k).normalized;
            }
            else _side = TargetSide();

            bool rig = _rig != null;
            if (rig) _view = StepState.Lerp(_previousStep, _currentStep, StepProgress);
            var follow = rig ? _view.Follow : _interpolation ? _interpolation.Position : _follower.transform.position;
            var focus = Vector3.Lerp(follow, _focusOverride, _focusOverrideWeight) + _targetOffset;
            float yaw = _yaw + (rig ? _view.Composition.Yaw + _view.Lead * _moveYaw : 0);
            var horizontal = Quaternion.AngleAxis(yaw, Vector3.up) * _side;
            float pitch = (_pitch + (rig ? _view.Composition.Pitch : 0)) * Mathf.Deg2Rad;
            var direction = horizontal * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch);

            _distance = DistanceFor(EffectiveMagnification);
            if (_limitViewRight)
            {
                float halfWidth = _distance * Mathf.Tan(_camera.fieldOfView * .5f * Mathf.Deg2Rad) * _camera.aspect;
                focus.x = Mathf.Min(focus.x, _viewRight - halfWidth);
            }
            transform.position = focus + direction * _distance;
            transform.LookAt(focus);
            if (rig) ApplyHandheld();
            if (_depthOfField != null)
            {
                _depthOfField.gaussianStart.value = _distance + _blurStart;
                _depthOfField.gaussianEnd.value = _distance + _blurEnd;
            }
        }

        private void HandleInput()
        {
            if (!_lockAngle && _input.CameraOrbitHeld)
            {
                var delta = _input.CameraOrbitDelta;
                _yaw = Mathf.Repeat(_yaw + delta.x * _orbitSensitivity + 180, 360) - 180;
                _pitch = Mathf.Clamp(_pitch - delta.y * _orbitSensitivity, -10, 89);
            }
        }

        private Vector3 TargetSide()
        {
            if (_followPathDirection && _follower && _follower.HasPath)
                return Vector3.Cross(Vector3.up, _follower.Path.SmoothTangent(_follower.S));

            var side = new Vector3(_fixedSide.x, 0, _fixedSide.z);
            return side.sqrMagnitude > 1e-6f ? side.normalized : Vector3.back;
        }

        // 手持感：缓慢的噪声，只平移和倾斜，注视点附近的猫几乎不动
        private void ApplyHandheld()
        {
            float t = Time.time * _handheldRate;
            float Wave(float seed) => (Mathf.PerlinNoise(t, seed) - .5f) * 2;
            transform.position += (transform.right * Wave(3.1f) + transform.up * Wave(7.7f)) * _handheldShift;
            transform.Rotate(0, 0, _view.Composition.Roll + Wave(11.3f) * _handheldRoll, Space.Self);
        }

        // 构图和站定推近只放大；演出锁定镜头时再按权重乘以缩放系数。调试信息显示的也是这个实际倍率
        private float EffectiveMagnification
        {
            get
            {
                float play = _rig != null ? 1 + _view.Composition.ZoomIn + _view.Idle * _idleZoomIn : 1;
                return _magnification * play * Mathf.Lerp(1, _focusOverrideZoom, _focusOverrideWeight);
            }
        }

        // 放大倍率按 1920×1080 定义：任何分辨率下看到的世界范围都和 1080p 相同，画面整体缩放；
        // 比 16:9 宽的屏幕左右多看一些，比 16:9 窄的（16:10、4:3）保持 16:9 的宽度、上下多看一些
        private float DistanceFor(float magnification)
        {
            float tanHalfFov = Mathf.Tan(_camera.fieldOfView * .5f * Mathf.Deg2Rad);
            float distance = ReferenceHeight / (2 * tanHalfFov * _referencePpu * magnification);
            float aspect = _camera.aspect;
            return aspect > 0 && aspect < ReferenceAspect ? distance * ReferenceAspect / aspect : distance;
        }

        private const float ReferenceHeight = 1080;
        private const float ReferenceAspect = 16f / 9f;
    }
}
