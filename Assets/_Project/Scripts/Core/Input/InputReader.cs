using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace TeachersCat.Core
{
    /// <summary>
    /// 唯一的设备输入入口。回调只记录输入边沿，不执行玩法逻辑。
    /// 队列只能由一个固定步消费者持有；轮询属性不会消费队列。
    /// </summary>
    public sealed class InputReader : IDisposable
    {
        private readonly TeachersCatInputActions _actions = new();
        private readonly InputCommandQueue _queue = new();
        private readonly InputAction _negativeDirection = new("NegativeDirection", InputActionType.Button);
        private readonly InputAction _positiveDirection = new("PositiveDirection", InputActionType.Button);
        private readonly InputAction _skipToPlay = new("SkipToPlay", InputActionType.Button);
        private bool _hasFocus = true;
        private bool _synchronizeAfterUpdate;
        private bool _disposed;

        public InputReader()
        {
            // 玩法输入被禁用时仍启用输入动作：保持按住状态同步，并保留暂停和调试相机输入。
            // 重新启用玩法输入时，不得凭空生成跳跃按下事件。
            _actions.Gameplay.Move.performed += OnMove;
            _actions.Gameplay.Move.canceled += OnMove;
            _actions.Gameplay.Jump.performed += OnJump;
            _actions.Gameplay.Jump.canceled += OnJump;
            _actions.Gameplay.Crouch.performed += OnCrouch;
            _actions.Gameplay.Crouch.canceled += OnCrouch;
            Application.focusChanged += OnFocusChanged;
            InputSystem.onAfterUpdate += OnAfterInputUpdate;
            // 每个方向单独聚合同义键；避免合成轴将反向按键重叠抵消后丢失手势首击。
            _negativeDirection.AddBinding("<Keyboard>/a");
            _negativeDirection.AddBinding("<Keyboard>/leftArrow");
            _positiveDirection.AddBinding("<Keyboard>/d");
            _positiveDirection.AddBinding("<Keyboard>/rightArrow");
            _negativeDirection.performed += OnNegativeDirection;
            _negativeDirection.canceled += OnNegativeDirection;
            _positiveDirection.performed += OnPositiveDirection;
            _positiveDirection.canceled += OnPositiveDirection;
            _negativeDirection.Enable();
            _positiveDirection.Enable();
            // 调试：M 重开本章并跳过开场演出，直接回到开始游玩时
            _skipToPlay.AddBinding("<Keyboard>/m");
            _skipToPlay.Enable();
            _actions.Gameplay.Enable();
            _actions.DebugCamera.Enable();
        }

        /// <summary>设备实时时钟，而非游戏时间；收到重置命令时应重建模拟时间基准。</summary>
        public double CurrentTime => InputState.currentTime;
        public float Move => _queue.Move;
        public bool JumpHeld => _queue.JumpHeld;
        public bool CrouchHeld => _queue.CrouchHeld;
        public bool GameplayEnabled => _queue.GameplayEnabled;
        public int PendingCommandCount => _queue.Count;
        public long OverflowCount => _queue.OverflowCount;

        // 仅供旧版渲染帧逻辑观察；新的固定步玩法逻辑必须消费输入队列。
        public bool JumpPressed => GameplayEnabled && _hasFocus && !_synchronizeAfterUpdate &&
                                   _actions.Gameplay.Jump.WasPressedThisFrame();
        public bool PausePressed => _actions.Gameplay.Pause.WasPressedThisFrame();
        public bool RestartPressed => GameplayEnabled && _hasFocus && _actions.Gameplay.Restart.WasPressedThisFrame();
        /// <summary>重开本章并跳过开场演出；开场演出锁定玩法输入期间同样有效。</summary>
        public bool SkipToPlayPressed => _hasFocus && _skipToPlay.WasPressedThisFrame();
        /// <summary>推进对白（空格或鼠标左键）；演出锁定期间同样有效。</summary>
        public bool AdvancePressed => _hasFocus && _actions.Gameplay.Advance.WasPressedThisFrame();
        public bool CameraOrbitHeld => _actions.DebugCamera.OrbitHold.IsPressed();
        public Vector2 CameraOrbitDelta => _actions.DebugCamera.Orbit.ReadValue<Vector2>();
        public float CameraZoom => _actions.DebugCamera.Zoom.ReadValue<float>();
        public bool DiagnosticPressed => Keyboard.current != null && Keyboard.current.f8Key.wasPressedThisFrame;

        /// <summary>在下一个可用模拟步按顺序消费已由输入回调投递的命令。</summary>
        public bool TryDequeue(out GameplayInputCommand command) =>
            // 回调已经证明输入到达；不能再次用跨编辑器/固定步的设备时钟阻塞队首。
            _queue.TryDequeue(out command);

        public bool TryDequeueThrough(double timestamp, out GameplayInputCommand command) =>
            _queue.TryDequeueThrough(Math.Min(timestamp, CurrentTime), out command);

        /// <summary>
        /// 丢弃待处理输入边沿并加入重置命令，同步按住状态但不生成跳跃按下事件。
        /// 消费者应清空请求缓冲与手势历史，并重建其时钟基准。
        /// </summary>
        public void ClearGameplayState()
        {
            _queue.ClearGameplayState(CurrentTime, _actions.Gameplay.Move.ReadValue<float>(),
                _actions.Gameplay.Jump.IsPressed(), _actions.Gameplay.Crouch.IsPressed());
        }

        public void SetGameplayEnabled(bool enabled)
        {
            if (GameplayEnabled == enabled) return;
            _queue.SetGameplayEnabled(enabled, CurrentTime);
            ClearGameplayState();
        }

        private void OnNegativeDirection(InputAction.CallbackContext context) => OnDirection(context, -1);
        private void OnPositiveDirection(InputAction.CallbackContext context) => OnDirection(context, 1);
        private void OnDirection(InputAction.CallbackContext context, int direction)
        {
            if (_hasFocus && !_synchronizeAfterUpdate)
                _queue.RecordDirection(direction, context.action.IsPressed(), context.time);
        }

        private void OnMove(InputAction.CallbackContext context)
        {
            if (_hasFocus && !_synchronizeAfterUpdate)
                _queue.RecordMove(context.ReadValue<float>(), context.time);
        }

        private void OnJump(InputAction.CallbackContext context)
        {
            if (_hasFocus && !_synchronizeAfterUpdate)
                _queue.RecordJump(context.action.IsPressed(), context.time);
        }

        private void OnCrouch(InputAction.CallbackContext context)
        {
            if (_hasFocus && !_synchronizeAfterUpdate)
                _queue.RecordCrouch(context.action.IsPressed(), context.time);
        }

        private void OnFocusChanged(bool focused)
        {
            _hasFocus = focused;
            // 焦点变化时，输入系统可能重置或恢复设备。抑制这些合成回调，直到下一次输入更新结束，
            // 再采样按住状态，不生成按下边沿。
            _synchronizeAfterUpdate = true;
            ClearGameplayState();
        }

        private void OnAfterInputUpdate()
        {
            if (!_synchronizeAfterUpdate) return;
            ClearGameplayState();
            _synchronizeAfterUpdate = false;
        }

        /// <summary>按需输出输入链路诊断，不在每帧打印，也不改变输入状态。</summary>
        public string GetDiagnosticInfo()
        {
            var keyboard = Keyboard.current;
            return $"[InputReader] 应用焦点={Application.isFocused}，输入焦点={_hasFocus}，" +
                $"等待焦点同步={_synchronizeAfterUpdate}，玩法门控={GameplayEnabled}，动作映射启用={_actions.Gameplay.enabled}，" +
                $"键盘={(keyboard == null ? "无" : keyboard.displayName)}，键盘启用={keyboard?.enabled}，" +
                $"A={keyboard?.aKey.isPressed}，D={keyboard?.dKey.isPressed}，空格={keyboard?.spaceKey.isPressed}，" +
                $"动作方向={_actions.Gameplay.Move.ReadValue<float>()}，队列方向={Move}，" +
                $"待处理命令={PendingCommandCount}，溢出次数={OverflowCount}，设备时间={CurrentTime:F3}";
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Application.focusChanged -= OnFocusChanged;
            InputSystem.onAfterUpdate -= OnAfterInputUpdate;
            _actions.Gameplay.Move.performed -= OnMove;
            _actions.Gameplay.Move.canceled -= OnMove;
            _actions.Gameplay.Jump.performed -= OnJump;
            _actions.Gameplay.Jump.canceled -= OnJump;
            _actions.Gameplay.Crouch.performed -= OnCrouch;
            _actions.Gameplay.Crouch.canceled -= OnCrouch;
            _negativeDirection.performed -= OnNegativeDirection;
            _negativeDirection.canceled -= OnNegativeDirection;
            _positiveDirection.performed -= OnPositiveDirection;
            _positiveDirection.canceled -= OnPositiveDirection;
            _negativeDirection.Dispose();
            _positiveDirection.Dispose();
            _skipToPlay.Dispose();
            _actions.Disable();
            // 生成包装类使用延迟销毁；编辑模式必须立即销毁运行时创建的输入资产。
            if (Application.isPlaying) _actions.Dispose();
            else UnityEngine.Object.DestroyImmediate(_actions.asset);
        }
    }
}
