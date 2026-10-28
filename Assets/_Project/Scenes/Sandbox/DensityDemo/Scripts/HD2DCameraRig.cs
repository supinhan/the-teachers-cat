using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Serialization;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 像素密度对比场景的调试相机：围绕角色旋转，按屏幕放大倍率（1 个角色像素对应的屏幕像素数）换算相机距离，
    /// 并提供调试面板。仅用于 Sandbox，直接读取鼠标与中文调试文本属规范允许的例外。
    /// </summary>
    [DefaultExecutionOrder(-10), RequireComponent(typeof(Camera))]
    public class HD2DCameraRig : MonoBehaviour
    {
        [FormerlySerializedAs("cat")]
        [SerializeField] private CatController _cat;
        [FormerlySerializedAs("targetOffset")]
        [SerializeField] private Vector3 _targetOffset = new(0, .45f, 0);

        [Header("相机")]
        [FormerlySerializedAs("fov")]
        [SerializeField, Range(5, 75)] private float _fov = 25;
        [FormerlySerializedAs("pitch")]
        [SerializeField, Range(3, 88)] private float _pitch = 35;
        [FormerlySerializedAs("yaw")]
        [SerializeField, Range(-180, 180)] private float _yaw;
        [FormerlySerializedAs("distance")]
        [SerializeField] private float _distance = 20;
        [FormerlySerializedAs("startMagnification")]
        [SerializeField] private float _startMagnification = 3;
        [FormerlySerializedAs("keepMagnificationOnFov")]
        [SerializeField] private bool _keepMagnificationOnFov = true;

        [Header("对比区域")]
        [FormerlySerializedAs("zoneCenters")]
        [SerializeField] private float[] _zoneCenters = { -12, 0, 12 };
        [FormerlySerializedAs("zoneDensities")]
        [SerializeField] private int[] _zoneDensities = { 32, 48, 64 };
        [FormerlySerializedAs("zoneSpawnOffset")]
        [SerializeField] private Vector3 _zoneSpawnOffset = new(0, 0, -1.5f);

        [Header("后期")]
        [FormerlySerializedAs("volume")]
        [SerializeField] private Volume _volume;
        [FormerlySerializedAs("dofStartOffset")]
        [SerializeField] private float _dofStartOffset = 2;
        [FormerlySerializedAs("dofRange")]
        [SerializeField] private float _dofRange = 14;

        private Camera _camera;
        private DepthOfField _dof;
        private Bloom _bloom;
        private Renderer _catRenderer;
        private bool _showPanel = true;
        private bool _dragging;
        private Rect _panelRect;
        private GUIStyle _bigStyle;

        private float TanHalfFov => Mathf.Tan(_fov * .5f * Mathf.Deg2Rad);

        /// <summary>相机距离为 d 时，1 个角色像素在屏幕上所占的像素数。</summary>
        public float MagnificationAt(float d) => Screen.height / (2 * d * TanHalfFov) / _cat.Ppu;

        public float DistanceFor(float magnification) => Screen.height / (2 * TanHalfFov * _cat.Ppu * magnification);

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _catRenderer = _cat.SpriteRenderer;
            if (_volume)
            {
                _volume.profile.TryGet(out _dof);
                _volume.profile.TryGet(out _bloom);
            }
        }

        private void Start() => _distance = DistanceFor(_startMagnification);

        private void LateUpdate()
        {
            HandleMouse();
            _camera.fieldOfView = _fov;
            var target = _cat.transform.position + _targetOffset;
            float e = _pitch * Mathf.Deg2Rad, y = _yaw * Mathf.Deg2Rad;
            transform.position = target + _distance * new Vector3(Mathf.Cos(e) * Mathf.Sin(y), Mathf.Sin(e), -Mathf.Cos(e) * Mathf.Cos(y));
            transform.LookAt(target);
            if (_dof)
            {
                _dof.gaussianStart.value = _distance + _dofStartOffset;
                _dof.gaussianEnd.value = _distance + _dofStartOffset + _dofRange;
            }
        }

        private void HandleMouse()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;
            var p = mouse.position.ReadValue();
            bool overPanel = _panelRect.Contains(new Vector2(p.x, Screen.height - p.y));
            if (mouse.leftButton.wasPressedThisFrame && !overPanel) _dragging = true;
            if (!mouse.leftButton.isPressed) _dragging = false;
            if (_dragging)
            {
                var d = mouse.delta.ReadValue();
                _yaw = Mathf.Repeat(_yaw + d.x * .25f + 180, 360) - 180;
                _pitch = Mathf.Clamp(_pitch - d.y * .25f, 3, 88);
            }
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll != 0 && !overPanel) _distance = Mathf.Clamp(_distance * (scroll > 0 ? .9f : 1.1f), 1, 250);
        }

        private int CurrentZone()
        {
            float x = _cat.transform.position.x;
            int best = 0;
            for (int i = 1; i < _zoneCenters.Length; i++)
                if (Mathf.Abs(x - _zoneCenters[i]) < Mathf.Abs(x - _zoneCenters[best])) best = i;
            return best;
        }

        private void OnGUI()
        {
            _bigStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, .85f, .55f) } };
            _panelRect = new Rect(10, 10, 320, _showPanel ? 500 : 34);
            GUILayout.BeginArea(_panelRect, GUI.skin.box);
            if (GUILayout.Button(_showPanel ? "隐藏面板" : "显示面板")) _showPanel = !_showPanel;
            if (!_showPanel) { GUILayout.EndArea(); return; }

            int zone = CurrentZone(), density = _zoneDensities[zone];
            float mag = MagnificationAt(_distance);
            GUILayout.Label($"当前区域：背景 {density} px/m · 猫 {_cat.Ppu} PPU");
            GUILayout.Label($"猫 1 像素 = {mag:F2} 屏幕像素", _bigStyle);
            GUILayout.Label($"背景 1 像素 = {mag * _cat.Ppu / density:F2} 屏幕像素", _bigStyle);
            GUILayout.Label($"屏幕 {Screen.width}×{Screen.height} · 距离 {_distance:F1} m · 猫约 {_cat.SpritePixels.y * mag:F0} px 高");

            GUILayout.Label($"屏幕放大倍率 {mag:F2}×");
            float newMag = GUILayout.HorizontalSlider(mag, .5f, 12f);
            if (Mathf.Abs(newMag - mag) > .005f) _distance = DistanceFor(newMag);

            GUILayout.Label($"FOV {_fov:F0}°");
            float newFov = GUILayout.HorizontalSlider(_fov, 5f, 75f);
            if (Mathf.Abs(newFov - _fov) > .01f)
            {
                _fov = newFov;
                if (_keepMagnificationOnFov) _distance = DistanceFor(mag);
            }
            _keepMagnificationOnFov = GUILayout.Toggle(_keepMagnificationOnFov, "改 FOV 时保持倍率");

            GUILayout.Label($"俯角 {_pitch:F0}°");
            _pitch = GUILayout.HorizontalSlider(_pitch, 3f, 88f);
            GUILayout.Label($"水平角 {_yaw:F0}°");
            _yaw = GUILayout.HorizontalSlider(_yaw, -180f, 180f);

            GUILayout.BeginHorizontal();
            for (int i = 0; i < _zoneCenters.Length; i++)
            {
                GUI.color = i == zone ? new Color(1f, .75f, .35f) : Color.white;
                if (GUILayout.Button($"{_zoneDensities[i]} px/m"))
                    _cat.Teleport(new Vector3(_zoneCenters[i], 0, 0) + _zoneSpawnOffset);
            }
            GUI.color = Color.white;
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (_dof) _dof.active = GUILayout.Toggle(_dof.active, "景深");
            if (_bloom) _bloom.active = GUILayout.Toggle(_bloom.active, "泛光");
            bool castShadow = _catRenderer.shadowCastingMode != ShadowCastingMode.Off;
            bool newCastShadow = GUILayout.Toggle(castShadow, "精灵投影");
            if (newCastShadow != castShadow) _catRenderer.shadowCastingMode = newCastShadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            GUILayout.EndHorizontal();

            GUILayout.Label("WASD/方向键 移动 · 左键拖动旋转 · 滚轮缩放");
            GUILayout.EndArea();
        }
    }
}
