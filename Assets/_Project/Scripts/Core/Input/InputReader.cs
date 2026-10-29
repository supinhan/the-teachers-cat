using System;
using UnityEngine;

namespace TeachersCat.Core
{
    /// <summary>
    /// 输入的唯一访问入口：把 Input Action 转换为玩法意图。业务代码不得直接访问输入设备。
    /// </summary>
    public sealed class InputReader : IDisposable
    {
        private readonly TeachersCatInputActions _actions = new();

        public InputReader()
        {
            _actions.Gameplay.Enable();
            _actions.DebugCamera.Enable();
        }

        /// <summary>水平移动，-1（左）到 1（右）。</summary>
        public float Move => _actions.Gameplay.Move.ReadValue<float>();

        public bool JumpPressed => _actions.Gameplay.Jump.WasPressedThisFrame();

        public bool JumpHeld => _actions.Gameplay.Jump.IsPressed();

        public bool CrouchHeld => _actions.Gameplay.Crouch.IsPressed();

        public bool DashHeld => _actions.Gameplay.Dash.IsPressed();

        public bool PausePressed => _actions.Gameplay.Pause.WasPressedThisFrame();

        /// <summary>调试相机：按住鼠标右键时为 true。</summary>
        public bool CameraOrbitHeld => _actions.DebugCamera.OrbitHold.IsPressed();

        /// <summary>调试相机：本帧鼠标位移（像素）。</summary>
        public Vector2 CameraOrbitDelta => _actions.DebugCamera.Orbit.ReadValue<Vector2>();

        /// <summary>调试相机：本帧滚轮值，向上为正。</summary>
        public float CameraZoom => _actions.DebugCamera.Zoom.ReadValue<float>();

        public void Dispose()
        {
            _actions.Disable();
            _actions.Dispose();
        }
    }
}
