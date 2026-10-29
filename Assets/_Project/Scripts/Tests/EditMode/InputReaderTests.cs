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

        [SetUp]
        public void SetUp()
        {
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _reader = new InputReader();
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            InputSystem.Update();
            Drain();
        }

        [TearDown]
        public void TearDown()
        {
            _reader?.Dispose();
            if (_keyboard != null && _keyboard.added) InputSystem.RemoveDevice(_keyboard);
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
            InputSystem.Update();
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
            InputSystem.Update();
            Assert.That(_reader.Move, Is.EqualTo(-1));
            Drain();
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.A, Key.D));
            InputSystem.Update();
            Assert.That(_reader.Move, Is.Zero, "[InputReaderTests] 同时按下相反方向应抵消。");
            Drain();
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.D));
            InputSystem.Update();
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
            InputSystem.Update();
            Assert.That(Drain().Exists(c => c.Kind == GameplayInputCommandKind.JumpPressed), Is.False);
            focus.Invoke(_reader, new object[] { true });
            InputSystem.Update();
            Assert.That(Drain().Exists(c => c.Kind == GameplayInputCommandKind.JumpPressed), Is.False,
                "[InputReaderTests] 恢复焦点时不得将按住的跳跃合成为新按下。");
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            InputSystem.Update();
            Drain();
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.A, Key.Space));
            InputSystem.Update();
            var commands = Drain();
            Assert.That(commands.Exists(c => c.Kind == GameplayInputCommandKind.MoveChanged && c.Move == -1), Is.True);
            Assert.That(commands.Exists(c => c.Kind == GameplayInputCommandKind.JumpPressed), Is.True);
        }

        [Test]
        public void ClearWhileHeldDoesNotInventJumpAndFreshPressStillArrives()
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Space));
            InputSystem.Update();
            Drain();
            _reader.ClearGameplayState();
            Assert.That(Drain().Exists(c => c.Kind == GameplayInputCommandKind.JumpPressed), Is.False);
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            InputSystem.Update();
            Drain();
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Space));
            InputSystem.Update();
            Assert.That(Drain().Exists(c => c.Kind == GameplayInputCommandKind.JumpPressed), Is.True);
        }
    }
}
