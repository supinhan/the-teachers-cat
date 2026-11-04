using TeachersCat.Core;
using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 调试用自由相机：跟随 PathFollower，俯角以水平面为 0°。
    /// 默认侧视方向固定（水平角以 _fixedSide 为 0°），路径倾斜或转弯时镜头朝向不变，只跟随位置；
    /// 勾选 _followPathDirection 后改为以当前路径的相机侧为 0°，并在 _sideBlendTime 内平滑过渡。
    /// 相机距离由屏幕放大倍率（1 个角色像素对应的屏幕像素数）换算。
    /// 操作：滚轮在 _zoomRange 内缩放；默认锁定角度（_lockAngle），取消勾选后按住鼠标右键拖动旋转。左上角显示当前数值。
    /// 正式相机将由 Cinemachine 路径相机取代。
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
        [SerializeField, Range(.5f, 12f)] private float _magnification = 1.4f;
        [SerializeField, Range(-10f, 89f)] private float _pitch = 10f;
        [SerializeField, Range(-180f, 180f)] private float _yaw = 5f;

        [Header("操作")]
        [Tooltip("勾选后玩家不能改变俯角与水平角，只能缩放")]
        [SerializeField] private bool _lockAngle = true;
        [Tooltip("玩家可调的放大倍率范围（最小、最大）")]
        [SerializeField] private Vector2 _zoomRange = new(1.4f, 4f);
        [SerializeField, Min(0)] private float _orbitSensitivity = .2f;
        [SerializeField, Min(1.01f)] private float _zoomStep = 1.1f;
        [SerializeField] private bool _showOverlay = true;

        private Camera _camera;
        private InputReader _input;
        private Vector3 _side = Vector3.back;
        private float _distance;
        private GUIStyle _overlayStyle;
        private Vector3 _focusOverride;
        private float _focusOverrideWeight;
        private float _focusOverrideZoom = 1;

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
            _magnification = Mathf.Clamp(_magnification, _zoomRange.x, _zoomRange.y);
        }

        private void Start() => _side = TargetSide();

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

            var focus = Vector3.Lerp(_follower.transform.position, _focusOverride, _focusOverrideWeight) + _targetOffset;
            var horizontal = Quaternion.AngleAxis(_yaw, Vector3.up) * _side;
            float pitch = _pitch * Mathf.Deg2Rad;
            var direction = horizontal * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch);

            _distance = DistanceFor(EffectiveMagnification);
            transform.position = focus + direction * _distance;
            transform.LookAt(focus);
        }

        private void HandleInput()
        {
            if (!_lockAngle && _input.CameraOrbitHeld)
            {
                var delta = _input.CameraOrbitDelta;
                _yaw = Mathf.Repeat(_yaw + delta.x * _orbitSensitivity + 180, 360) - 180;
                _pitch = Mathf.Clamp(_pitch - delta.y * _orbitSensitivity, -10, 89);
            }

            float zoom = _input.CameraZoom;
            if (zoom != 0)
                _magnification = Mathf.Clamp(_magnification * (zoom > 0 ? _zoomStep : 1 / _zoomStep), _zoomRange.x, _zoomRange.y);
        }

        private Vector3 TargetSide()
        {
            if (_followPathDirection && _follower && _follower.HasPath)
                return Vector3.Cross(Vector3.up, _follower.Path.SmoothTangent(_follower.S));

            var side = new Vector3(_fixedSide.x, 0, _fixedSide.z);
            return side.sqrMagnitude > 1e-6f ? side.normalized : Vector3.back;
        }

        // 演出锁定镜头时按权重乘以缩放系数；调试信息显示的也是这个实际倍率
        private float EffectiveMagnification => _magnification * Mathf.Lerp(1, _focusOverrideZoom, _focusOverrideWeight);

        private float DistanceFor(float magnification)
        {
            float tanHalfFov = Mathf.Tan(_camera.fieldOfView * .5f * Mathf.Deg2Rad);
            return Screen.height / (2 * tanHalfFov * _referencePpu * magnification);
        }

        // 调试信息仅供开发使用，不进入字符串表。左上角半透明底板，字号随分辨率缩放（1080p 下 22），画在其它界面之上
        private void OnGUI()
        {
            if (!_showOverlay || Event.current.type != EventType.Repaint) return;
            float scale = Mathf.Max(1, Screen.height / 1080f);
            _overlayStyle ??= new GUIStyle(GUI.skin.label);
            _overlayStyle.fontSize = Mathf.RoundToInt(22 * scale);
            _overlayStyle.normal.textColor = Color.white;
            GUI.depth = -200;

            string text = $"Pitch  {_pitch:F0}°\nZoom  {EffectiveMagnification:F2}x\nYaw  {_yaw:F0}°\nDistance  {_distance:F1} m";
            var size = _overlayStyle.CalcSize(new GUIContent(text));
            var rect = new Rect(12 * scale, 10 * scale, size.x + 16 * scale, size.y + 8 * scale);
            var color = GUI.color;
            GUI.color = new Color(0, 0, 0, .55f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = color;
            GUI.Label(new Rect(rect.x + 8 * scale, rect.y + 4 * scale, size.x, size.y), text, _overlayStyle);
        }
    }
}
