using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 房屋试验里的比例猫：在地面上左右走动，用于在各栋房屋前对照尺度与透视。沿街站点贴着第 1 章游戏平面（P1 折线的 XZ 坐标），
    /// 排列区站点固定在该站的 z。A/D 或 ←/→ 走动（按住 Shift 加速），[ / ] 或 PageUp / PageDown 跳到上一栋 / 下一栋，
    /// 1 跳到沿街第一栋，2 跳到排列区第一栋，Home 回到第一站。
    /// 仅用于 Sandbox，直接读取键盘属规范允许的例外。
    /// </summary>
    public sealed class HouseStreetWalker : MonoBehaviour
    {
        [Serializable]
        public struct Stop
        {
            public string Name;
            public float X;
            [Tooltip("勾选时 z 取游戏平面折线；不勾选时使用下面的 Z")] public bool OnRoute;
            public float Z;
        }

        [SerializeField, Tooltip("游戏平面折线（世界坐标，按 x 递增），只取 XZ")] private Vector3[] _route = Array.Empty<Vector3>();
        [SerializeField, Tooltip("可跳转的站点：各栋房屋正面中心的 x")] private Stop[] _stops = Array.Empty<Stop>();
        [SerializeField, Min(0)] private float _speed = 4.5f;
        [SerializeField, Min(1)] private float _fastMultiplier = 4f;
        [SerializeField] private bool _showHint = true;

        private int _stop;
        private GUIStyle _hintStyle;

        public void Configure(Vector3[] route, Stop[] stops)
        {
            _route = route;
            _stops = stops;
        }

        private void Start() => JumpTo(FirstStop(true));

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (keyboard.homeKey.wasPressedThisFrame) JumpTo(0);
            if (keyboard.digit1Key.wasPressedThisFrame) JumpTo(FirstStop(true));
            if (keyboard.digit2Key.wasPressedThisFrame) JumpTo(FirstStop(false));
            if (keyboard.rightBracketKey.wasPressedThisFrame || keyboard.pageDownKey.wasPressedThisFrame) JumpTo(_stop + 1);
            if (keyboard.leftBracketKey.wasPressedThisFrame || keyboard.pageUpKey.wasPressedThisFrame) JumpTo(_stop - 1);

            float move = 0;
            if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) move -= 1;
            if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) move += 1;
            if (move == 0) return;
            float speed = _speed * (keyboard.shiftKey.isPressed ? _fastMultiplier : 1);
            PlaceAt(transform.position.x + move * speed * Time.deltaTime);
        }

        private void JumpTo(int index)
        {
            if (_stops.Length == 0) return;
            _stop = (index % _stops.Length + _stops.Length) % _stops.Length;
            PlaceAt(_stops[_stop].X);
        }

        /// <summary>沿街（onRoute）或排列区的第一栋房屋；没有时返回 0。</summary>
        private int FirstStop(bool onRoute)
        {
            for (int i = 0; i < _stops.Length; i++)
                if (_stops[i].OnRoute == onRoute && _stops[i].Name.StartsWith("House_")) return i;
            return 0;
        }

        /// <summary>跳到第 index 站。</summary>
        public void JumpToStop(int index) => JumpTo(index);

        /// <summary>放到当前站所在行 x 处的地面（y = 0）：沿街取折线的 z，排列区取该站的 z。</summary>
        public void PlaceAt(float x)
        {
            bool onRoute = _stops.Length == 0 || _stops[_stop].OnRoute;
            transform.position = new Vector3(x, 0, onRoute ? RouteZ(x) : _stops[_stop].Z);
        }

        private float RouteZ(float x)
        {
            if (_route.Length == 0) return transform.position.z;
            if (x <= _route[0].x) return _route[0].z;
            for (int i = 1; i < _route.Length; i++)
            {
                if (x > _route[i].x) continue;
                float span = _route[i].x - _route[i - 1].x;
                float t = span > 1e-4f ? (x - _route[i - 1].x) / span : 1;
                return Mathf.Lerp(_route[i - 1].z, _route[i].z, t);
            }
            return _route[^1].z;
        }

        // 调试提示仅供开发使用，不进入字符串表
        private void OnGUI()
        {
            if (!_showHint || Event.current.type != EventType.Repaint) return;
            float scale = Mathf.Max(1, Screen.height / 1080f);
            _hintStyle ??= new GUIStyle(GUI.skin.label);
            _hintStyle.fontSize = Mathf.RoundToInt(20 * scale);
            _hintStyle.normal.textColor = Color.white;
            string current = _stops.Length > 0 ? _stops[_stop].Name : "-";
            GUI.Label(new Rect(12 * scale, Screen.height - 40 * scale, 1600 * scale, 32 * scale),
                $"A/D 走动  Shift 加速  [ ] 换一栋  1 沿街  2 排列区  Home 第一站  右键拖动旋转  滚轮缩放  R 默认镜头    当前：{current}  x = {transform.position.x:F1}", _hintStyle);
        }
    }
}
