using UnityEngine;
using UnityEngine.InputSystem;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 受光测试：鼠标左键按住灯泡附近拖动点光源（在与相机平行、过光源的平面内移动），拖动时滚轮调前后深度。
    /// 左上角滑条调节太阳亮度、点光源亮度与范围、猫的轮廓高光，用于观察猫精灵的受光。仅用于 Sandbox，直接读取鼠标属规范允许的例外。
    /// </summary>
    [RequireComponent(typeof(Light))]
    public sealed class DraggableLightTester : MonoBehaviour
    {
        [SerializeField] private Light _sun;
        [SerializeField, Tooltip("猫精灵的渲染器：滑条改它的材质实例上的轮廓高光参数")] private Renderer _sprite;
        [SerializeField, Min(1), Tooltip("鼠标离灯泡屏幕位置多近可以抓起（像素）")] private float _grabRadius = 40;
        [SerializeField, Min(0), Tooltip("滚轮每格的前后移动距离（米）")] private float _depthStep = .25f;

        private Light _light;
        private Camera _camera;
        private bool _dragging;
        private Vector3 _grabOffset;
        private GUIStyle _style;

        private void Awake() => _light = GetComponent<Light>();

        private void Update()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;
            if (!_camera) _camera = Camera.main;
            if (!_camera) return;

            Vector2 pointer = mouse.position.ReadValue();
            pointer.y = Screen.height - pointer.y;   // 与 OnGUI 坐标一致，便于排除滑条区域
            bool overPanel = PanelRect.Contains(pointer);
            Vector2 screen = mouse.position.ReadValue();

            if (mouse.leftButton.wasPressedThisFrame && !overPanel)
            {
                Vector3 sp = _camera.WorldToScreenPoint(transform.position);
                if (sp.z > 0 && Vector2.Distance(screen, sp) <= _grabRadius)
                {
                    _dragging = true;
                    _grabOffset = transform.position - PointOnPlane(screen);
                }
            }
            if (!mouse.leftButton.isPressed) _dragging = false;
            if (!_dragging) return;

            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > .01f)
                transform.position += _camera.transform.forward * (Mathf.Sign(scroll) * _depthStep);
            transform.position = PointOnPlane(screen) + _grabOffset;
        }

        private Vector3 PointOnPlane(Vector2 screen)
        {
            var plane = new Plane(-_camera.transform.forward, transform.position);
            Ray ray = _camera.ScreenPointToRay(screen);
            return plane.Raycast(ray, out float t) ? ray.GetPoint(t) : transform.position;
        }

        private static readonly Rect PanelRect = new(8, 8, 300, 330);

        private void OnGUI()
        {
            if (!_light) return;
            _style ??= new GUIStyle(GUI.skin.label) { fontSize = 14 };
            GUI.Box(PanelRect, GUIContent.none);
            GUILayout.BeginArea(new Rect(PanelRect.x + 10, PanelRect.y + 6, PanelRect.width - 20, PanelRect.height - 10));
            if (_sun) _sun.intensity = Slider($"太阳亮度 {_sun.intensity:0.00}", _sun.intensity, 0, 3);
            _light.intensity = Slider($"点光源亮度 {_light.intensity:0.00}", _light.intensity, 0, 15);
            _light.range = Slider($"点光源范围 {_light.range:0.0} 米", _light.range, .5f, 15);
            if (_sprite && _sprite.material is { } material && material.HasProperty(RimIntensity))
            {
                material.SetFloat(RimIntensity, Slider($"轮廓高光强度 {material.GetFloat(RimIntensity):0.00}", material.GetFloat(RimIntensity), 0, 4));
                material.SetFloat(RimWidth, Mathf.Round(Slider($"轮廓高光宽度 {material.GetFloat(RimWidth):0} 像素", material.GetFloat(RimWidth), 1, 3)));
                material.SetFloat(RimThreshold, Slider($"朝光阈值 {material.GetFloat(RimThreshold):0.00}", material.GetFloat(RimThreshold), 0, 1));
                material.SetFloat(RimFalloff, Slider($"高光距离衰减 {material.GetFloat(RimFalloff):0.00}", material.GetFloat(RimFalloff), .25f, 4));
            }
            GUILayout.Label(_dragging ? "拖动中 · 滚轮调前后" : "左键拖动灯泡 · 拖动时滚轮调前后", _style);
            GUILayout.EndArea();
        }

        private static readonly int RimIntensity = Shader.PropertyToID("_RimIntensity");
        private static readonly int RimWidth = Shader.PropertyToID("_RimWidth");
        private static readonly int RimThreshold = Shader.PropertyToID("_RimThreshold");
        private static readonly int RimFalloff = Shader.PropertyToID("_RimFalloff");

        private float Slider(string label, float value, float min, float max)
        {
            GUILayout.Label(label, _style);
            return GUILayout.HorizontalSlider(value, min, max);
        }
    }
}
