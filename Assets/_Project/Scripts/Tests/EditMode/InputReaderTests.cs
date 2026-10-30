using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TeachersCat.Core;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace TeachersCat.Tests
{
    /// <summary>通过真实输入动作和虚拟键盘验证输入回调至消费队列的链路，不替换输入运行时。</summary>
    public sealed class InputReaderTests
    {
        private Keyboard _keyboard;
        private InputReader _reader;
        private InputSettings.UpdateMode _previousUpdateMode;
        private object _inputManager;
        private PropertyInfo _runPlayerUpdates;
        private bool _previousRunPlayerUpdates;

        [SetUp]
        public void SetUp()
        {
            // 编辑模式的默认更新是 Editor，只更新编辑器状态而不派发玩法动作。
            // 临时允许 Dynamic 并显式推进该更新，测试后恢复项目原设置。
            _previousUpdateMode = InputSystem.settings.updateMode;
            InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsInDynamicUpdate;
            _inputManager = typeof(InputSystem).GetField("s_Manager", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            _runPlayerUpdates = _inputManager.GetType().GetProperty("runPlayerUpdatesInEditMode");
            Assert.That(_runPlayerUpdates, Is.Not.Null, "[InputReaderTests] 未找到编辑模式玩法更新测试开关。");
            _previousRunPlayerUpdates = (bool)_runPlayerUpdates.GetValue(_inputManager);
            _runPlayerUpdates.SetValue(_inputManager, true);
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _reader = new InputReader();
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            UpdateDynamic();
            Drain();
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                _reader?.Dispose();
                if (_keyboard != null && _keyboard.added) InputSystem.RemoveDevice(_keyboard);
            }
            finally
            {
                InputSystem.settings.updateMode = _previousUpdateMode;
                if (_runPlayerUpdates != null) _runPlayerUpdates.SetValue(_inputManager, _previousRunPlayerUpdates);
            }
        }

        private static void UpdateDynamic()
        {
            // 指定更新类型的重载是输入包内部 API；测试反射调用以避免默认 Editor 更新吞掉玩法动作。
            var update = typeof(InputSystem).GetMethod("Update", BindingFlags.Static | BindingFlags.NonPublic,
                null, new[] { typeof(InputUpdateType) }, null);
            Assert.That(update, Is.Not.Null, "[InputReaderTests] 未找到指定更新类型的输入系统更新入口。");
            update.Invoke(null, new object[] { InputUpdateType.Dynamic });
        }

        private List<GameplayInputCommand> Drain()
        {
            var commands = new List<GameplayInputCommand>();
            while (_reader.TryDequeue(out var command)) commands.Add(command);
            return commands;
        }

        [Test]
        public void KeyboardDirectionAndJumpCanBeConsumedAtCurrentTime()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.D, Key.Space));
            UpdateDynamic();
            Assert.That(_reader.Move, Is.EqualTo(1), "[InputReaderTests] D 键必须进入逻辑方向状态。");
            Assert.That(_reader.JumpHeld, Is.True, "[InputReaderTests] 空格键必须进入按住状态。");
            var commands = Drain();
            Assert.That(commands.Exists(c => c.Kind == GameplayInputCommandKind.MoveChanged && c.Move == 1), Is.True,
                "[InputReaderTests] 当前设备时钟必须能消费方向回调。");
            Assert.That(commands.Exists(c => c.Kind == GameplayInputCommandKind.JumpPressed), Is.True,
                "[InputReaderTests] 当前设备时钟必须能消费跳跃回调。");
            foreach (var command in commands)
                Assert.That(command.Timestamp, Is.LessThanOrEqualTo(_reader.CurrentTime),
                    "[InputReaderTests] 回调与消费时钟必须位于同一时间域。");
            Assert.That(_reader.PendingCommandCount, Is.Zero);
        }

        [Test]
        public void DeliveredCommandsDoNotBlockWhenConsumerClockIsBehind()
        {
            // 模拟已投递命令的时间领先于消费时钟；显式时间边界仍阻止提前消费。
            var field = typeof(InputReader).GetField("_queue", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null);
            var queue = (InputCommandQueue)field.GetValue(_reader);
            queue.RecordMove(1, _reader.CurrentTime + 3600);
            Assert.That(_reader.TryDequeueThrough(_reader.CurrentTime, out _), Is.False);
            Assert.That(_reader.TryDequeue(out var command), Is.True,
                "[InputReaderTests] 已投递的命令不得因消费时钟落后而堵塞固定步输入。");
            Assert.That(command.Kind, Is.EqualTo(GameplayInputCommandKind.MoveChanged));
            Assert.That(command.Move, Is.EqualTo(1));
            Assert.That(_reader.PendingCommandCount, Is.Zero);
        }

        [Test]
        public void AxisOppositesCancelAndReleaseRestoresRemainingDirection()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.A));
            UpdateDynamic();
            Assert.That(_reader.Move, Is.EqualTo(-1));
            Drain();
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.A, Key.D));
            UpdateDynamic();
            Assert.That(_reader.Move, Is.Zero, "[InputReaderTests] 同时按下相反方向应抵消。");
            Drain();
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.D));
            UpdateDynamic();
            Assert.That(_reader.Move, Is.EqualTo(1));
            Assert.That(Drain().Exists(c => c.Kind == GameplayInputCommandKind.MoveChanged && c.Move == 1), Is.True);
        }

        [Test]
        public void FocusRecoverySynchronizesHeldThenAllowsFreshEdges()
        {
            // 仅模拟应用通知；真实编辑器窗口的事件顺序仍需现场日志确认。
            var focus = typeof(InputReader).GetMethod("OnFocusChanged", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(focus, Is.Not.Null);
            focus.Invoke(_reader, new object[] { false });
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.D, Key.Space));
            UpdateDynamic();
            Assert.That(Drain().Exists(c => c.Kind == GameplayInputCommandKind.JumpPressed), Is.False);
            focus.Invoke(_reader, new object[] { true });
            UpdateDynamic();
            Assert.That(Drain().Exists(c => c.Kind == GameplayInputCommandKind.JumpPressed), Is.False,
                "[InputReaderTests] 恢复焦点时不得将按住的跳跃合成为新按下。");
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            UpdateDynamic();
            Drain();
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.A, Key.Space));
            UpdateDynamic();
            var commands = Drain();
            Assert.That(commands.Exists(c => c.Kind == GameplayInputCommandKind.MoveChanged && c.Move == -1), Is.True);
            Assert.That(commands.Exists(c => c.Kind == GameplayInputCommandKind.JumpPressed), Is.True);
        }

        [Test]
        public void ClearWhileHeldDoesNotInventJumpAndFreshPressStillArrives()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Space));
            UpdateDynamic();
            Drain();
            _reader.ClearGameplayState();
            Assert.That(Drain().Exists(c => c.Kind == GameplayInputCommandKind.JumpPressed), Is.False);
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            UpdateDynamic();
            Drain();
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Space));
            UpdateDynamic();
            Assert.That(Drain().Exists(c => c.Kind == GameplayInputCommandKind.JumpPressed), Is.True);
        }
    }
}
