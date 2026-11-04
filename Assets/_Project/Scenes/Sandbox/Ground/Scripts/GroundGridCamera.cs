using UnityEngine;
using UnityEngine.InputSystem;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 地面试验的俯视正交相机：WASD / 方向键平移，滚轮缩放（以鼠标位置为中心），F 重新框住整张网格。
    /// 仅用于 Sandbox，直接读取键盘与鼠标属规范允许的例外。
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class GroundGridCamera : MonoBehaviour
    {
        [SerializeField] private GroundGrid _grid;
        [SerializeField, Min(.1f)] private float _panSpeed = 1.2f;   // 每秒平移的屏幕高度比例
        [SerializeField, Min(1.01f)] private float _zoomStep = 1.15f;
        [SerializeField, Min(.5f)] private float _minSize = 2f;

        private Camera _camera;

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _camera.orthographic = true;
            transform.rotation = Quaternion.Euler(90, 0, 0);
            Frame();
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (keyboard == null) return;

            if (keyboard.fKey.wasPressedThisFrame) Frame();

            var move = Vector2.zero;
            if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) move.x -= 1;
            if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) move.x += 1;
            if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) move.y -= 1;
            if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) move.y += 1;
            float speed = _panSpeed * _camera.orthographicSize * 2 * Time.unscaledDeltaTime;
            transform.position += new Vector3(move.x, 0, move.y) * speed;

            float scroll = mouse != null ? mouse.scroll.ReadValue().y : 0;
            if (scroll == 0) return;
            Vector3 before = _camera.ScreenToWorldPoint(mouse.position.ReadValue());
            float max = _grid ? Mathf.Max(_grid.Width, _grid.Depth) * _grid.CellSize : 100;
            _camera.orthographicSize = Mathf.Clamp(_camera.orthographicSize * (scroll > 0 ? 1 / _zoomStep : _zoomStep), _minSize, max);
            Vector3 after = _camera.ScreenToWorldPoint(mouse.position.ReadValue());
            transform.position += new Vector3(before.x - after.x, 0, before.z - after.z);
        }

        private void Frame()
        {
            if (!_grid) return;
            float w = _grid.Width * _grid.CellSize, d = _grid.Depth * _grid.CellSize;
            transform.position = _grid.transform.TransformPoint(new Vector3(w / 2, 30, d / 2));   // 高度在阴影距离（50 米）以内，否则看不到影子
            _camera.orthographicSize = Mathf.Max(d, w / _camera.aspect) / 2 * 1.05f;
        }

        private void OnGUI()
        {
            if (Mouse.current == null || !_grid) return;
            Vector3 world = _camera.ScreenToWorldPoint(Mouse.current.position.ReadValue());
            Vector3 local = _grid.transform.InverseTransformPoint(world);
            int x = Mathf.FloorToInt(local.x / _grid.CellSize), z = Mathf.FloorToInt(local.z / _grid.CellSize);
            GUI.Label(new Rect(10, Screen.height - 30, 600, 24), $"WASD 平移  滚轮缩放  F 全图    鼠标所在格 {x},{z}");
        }
    }
}
