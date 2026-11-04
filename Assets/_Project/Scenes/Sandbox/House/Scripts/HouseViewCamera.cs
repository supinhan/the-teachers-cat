using UnityEngine;
using UnityEngine.InputSystem;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 房屋试验的观察相机：构图与 PathOrbitCamera 相同（俯角以水平面为 0°，水平角以 _fixedSide 为 0°，距离由屏幕放大倍率换算），
    /// 但直接跟随目标物体，不依赖玩法路径与 InputReader。按住鼠标右键拖动旋转，滚轮缩放，R 恢复默认构图。
    /// 仅用于 Sandbox，直接读取键盘与鼠标属规范允许的例外。
    /// </summary>
    [DefaultExecutionOrder(100), RequireComponent(typeof(Camera))]
    public sealed class HouseViewCamera : MonoBehaviour
    {
        private const float DefaultMagnification = 1.4f, DefaultPitch = 10f, DefaultYaw = 5f;

        [SerializeField] private Transform _target;
        [SerializeField] private Vector3 _targetOffset = new(0, .45f, 0);
        [Tooltip("相机所在的水平方向（从目标指向相机），水平角 0° 时使用")]
        [SerializeField] private Vector3 _fixedSide = Vector3.back;

        [Header("构图")]
        [Tooltip("角色贴图的 PPU，用于换算放大倍率")]
        [SerializeField, Min(1)] private int _referencePpu = 32;
        [SerializeField, Range(.1f, 12f)] private float _magnification = DefaultMagnification;
        [SerializeField, Range(-10f, 89f)] private float _pitch = DefaultPitch;
        [SerializeField, Range(-180f, 180f)] private float _yaw = DefaultYaw;

        [Header("操作")]
        [SerializeField, Min(0)] private float _orbitSensitivity = .2f;
        [SerializeField, Min(1.01f)] private float _zoomStep = 1.1f;
        [SerializeField] private bool _showOverlay = true;

        private Camera _camera;
        private float _distance;
        private GUIStyle _overlayStyle;

        public Transform Target { get => _target; set => _target = value; }

        private void Awake() => _camera = GetComponent<Camera>();

        private void LateUpdate()
        {
            HandleInput();
            Apply(Screen.height);
        }

        /// <summary>按当前构图放置相机；pixelHeight 为输出画面的高度（像素），编辑器截图时传入渲染目标的高度。</summary>
        public void Apply(float pixelHeight)
        {
            if (!_target) return;
            if (!_camera) _camera = GetComponent<Camera>();

            var side = new Vector3(_fixedSide.x, 0, _fixedSide.z);
            side = side.sqrMagnitude > 1e-6f ? side.normalized : Vector3.back;
            var focus = _target.position + _targetOffset;
            var horizontal = Quaternion.AngleAxis(_yaw, Vector3.up) * side;
            float pitch = _pitch * Mathf.Deg2Rad;
            var direction = horizontal * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch);

            float tanHalfFov = Mathf.Tan(_camera.fieldOfView * .5f * Mathf.Deg2Rad);
            _distance = pixelHeight / (2 * tanHalfFov * _referencePpu * _magnification);
            transform.position = focus + direction * _distance;
            transform.LookAt(focus);
        }

        private void HandleInput()
        {
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.rKey.wasPressedThisFrame)
            {
                _magnification = DefaultMagnification;
                _pitch = DefaultPitch;
                _yaw = DefaultYaw;
            }
            if (mouse == null) return;

            if (mouse.rightButton.isPressed)
            {
                var delta = mouse.delta.ReadValue();
                _yaw = Mathf.Repeat(_yaw + delta.x * _orbitSensitivity + 180, 360) - 180;
                _pitch = Mathf.Clamp(_pitch - delta.y * _orbitSensitivity, -10, 89);
            }

            float scroll = mouse.scroll.ReadValue().y;
            if (scroll != 0)
                _magnification = Mathf.Clamp(_magnification * (scroll > 0 ? _zoomStep : 1 / _zoomStep), .1f, 12f);
        }

        // 调试信息仅供开发使用，不进入字符串表；格式与 PathOrbitCamera 相同
        private void OnGUI()
        {
            if (!_showOverlay || Event.current.type != EventType.Repaint) return;
            float scale = Mathf.Max(1, Screen.height / 1080f);
            _overlayStyle ??= new GUIStyle(GUI.skin.label);
            _overlayStyle.fontSize = Mathf.RoundToInt(22 * scale);
            _overlayStyle.normal.textColor = Color.white;

            string text = $"Pitch  {_pitch:F0}°\nZoom  {_magnification:F2}x\nYaw  {_yaw:F0}°\nDistance  {_distance:F1} m";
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
