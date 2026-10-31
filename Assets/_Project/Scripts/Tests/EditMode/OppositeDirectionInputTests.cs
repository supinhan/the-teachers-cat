using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace TeachersCat.Tests
{
    /// <summary>
    /// Real InputSystem keyboard events, through InputReader's queue into the controller's
    /// independent direction-edge recognizer path. MoveChanged remains movement-only.
    /// </summary>
    public sealed class OppositeDirectionInputTests
    {
        private Keyboard _keyboard;
        private InputReader _reader;
        private DirectionDoubleTap _recognizer;
        private PlayerRules _rules;
        private InputSettings.UpdateMode _previousUpdateMode;
        private object _inputManager;
        private PropertyInfo _runPlayerUpdates;
        private bool _previousRunPlayerUpdates;
        private readonly List<float> _moves = new();
        private int _rightDashCount;
        private readonly List<GameplayInputCommand> _lastCommands = new();

        [SetUp]
        public void SetUp()
        {
            _previousUpdateMode = InputSystem.settings.updateMode;
            InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsInDynamicUpdate;
            _inputManager = typeof(InputSystem).GetField("s_Manager", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            _runPlayerUpdates = _inputManager.GetType().GetProperty("runPlayerUpdatesInEditMode");
            Assert.That(_runPlayerUpdates, Is.Not.Null);
            _previousRunPlayerUpdates = (bool)_runPlayerUpdates.GetValue(_inputManager);
            _runPlayerUpdates.SetValue(_inputManager, true);
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _reader = new InputReader();
            _recognizer = new DirectionDoubleTap(.25);
            _rules = new PlayerRules(PlayerMotionConfig.Default,
                new ChapterAbilitySet(new[] { SkillIds.Jump, SkillIds.Dash }));
            _rules.Reset(true);
            _moves.Clear();
            _rightDashCount = 0;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            UpdateDynamic();
            while (_reader.TryDequeue(out _)) { }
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

        [TestCase(0, TestName = "OppositeDirection_ReleaseABeforeFirstD")]
        [TestCase(1, TestName = "OppositeDirection_ReleaseADuringFirstD")]
        [TestCase(2, TestName = "OppositeDirection_ReleaseAAfterFirstDRelease")]
        public void TwoRightPressesAfterLeftPreserveFirstRightPress(int releaseTiming)
        {
            // All three release A before the second D. This does NOT require dash
            // while continuously holding both opposites, nor change movement-axis priority.
            Step("A down", Key.A);
            if (releaseTiming == 0)
            {
                Step("A up before D1");
                Step("D1 down", Key.D);
                Step("D1 up");
            }
            else
            {
                Step("D1 down, A held", Key.A, Key.D);
                if (releaseTiming == 1)
                {
                    Step("A up during D1", Key.D);
                    Step("D1 up");
                }
                else
                {
                    Step("D1 up, A held", Key.A);
                    Step("A up after D1");
                }
            }
            Step("D2 down", Key.D);
            TestContext.WriteLine($"releaseTiming={releaseTiming}; MoveChanged=[{string.Join(",", _moves)}]; rightDashCount={_rightDashCount}");
            Assert.That(_rightDashCount, Is.GreaterThanOrEqualTo(1),
                "Two physical D presses within the window should retain the first D when A is released before D2. See per-step real-event trace.");
            var motion = _rules.BeginStep(.02f);
            Assert.That(_rules.DashStartedThisStep, Is.True, "The real keyboard chain must start gameplay dash, not just report an intent.");
            Assert.That(motion.DeltaS, Is.GreaterThan(0));
            Assert.That(motion.DeltaS, Is.EqualTo(PlayerMotionConfig.Default.DashSpeed * .02f).Within(.00001f));
        }

        [Test]
        public void SameDirectionAliasHandoffDoesNotInventSecondPress()
        {
            Step("D down", Key.D);
            Step("rightArrow joins D", Key.D, Key.RightArrow);
            Step("D up, rightArrow held", Key.RightArrow);
            Step("D rejoins rightArrow", Key.D, Key.RightArrow);
            Assert.That(_rightDashCount, Is.Zero, "A continuously held logical direction is not a second tap.");
            Step("release all");
            Step("fresh rightArrow down", Key.RightArrow);
            Assert.That(_rightDashCount, Is.EqualTo(1), "A full logical release followed by a fresh press is the second tap.");
        }

        [Test]
        public void FocusResetDoesNotInventHeldFirstTap()
        {
            Step("old D first tap", Key.D);
            Step("old D release");
            var focus = typeof(InputReader).GetMethod("OnFocusChanged", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(focus, Is.Not.Null);
            focus.Invoke(_reader, new object[] { false });
            Step("D pressed while unfocused", Key.D);
            Assert.That(_lastCommands.Exists(c => c.Kind == GameplayInputCommandKind.DirectionPressed), Is.False);
            focus.Invoke(_reader, new object[] { true });
            Step("recover focus while D held", Key.D);
            Assert.That(_lastCommands.Exists(c => c.Kind == GameplayInputCommandKind.DirectionPressed), Is.False,
                "Held focus recovery must not synthesize a first tap.");
            Step("release recovered D");
            Step("first fresh D", Key.D);
            Assert.That(_rightDashCount, Is.Zero, "Reset must discard pre-focus history and must not use recovered held state as first tap.");
            Step("fresh D release");
            Step("second fresh D", Key.D);
            Assert.That(_rightDashCount, Is.EqualTo(1));
        }

        private void Step(string label, params Key[] keys)
        {
            _lastCommands.Clear();
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(keys));
            UpdateDynamic();
            TestContext.WriteLine($"{label}: A={_keyboard.aKey.isPressed}, D={_keyboard.dKey.isPressed}, reader.Move={_reader.Move}");
            int commands = 0;
            while (_reader.TryDequeue(out var command))
            {
                ++commands;
                _lastCommands.Add(command);
                int dash = 0;
                if (command.Kind == GameplayInputCommandKind.MoveChanged)
                {
                    _moves.Add(command.Move);
                    _rules.AcceptMove(command.Move);
                }
                else if (command.Kind == GameplayInputCommandKind.DirectionPressed ||
                         command.Kind == GameplayInputCommandKind.DirectionReleased)
                {
                    dash = _recognizer.ObserveDirection(command.Direction,
                        command.Kind == GameplayInputCommandKind.DirectionPressed, command.Timestamp, command.Sequence);
                    if (dash != 0) _rules.AcceptDash(dash);
                    if (dash == 1) ++_rightDashCount;
                }
                else if (command.Kind == GameplayInputCommandKind.Reset)
                {
                    _recognizer.Reset(command.Move);
                    _rules.ClearInput(command.Move, command.JumpHeld);
                }
                TestContext.WriteLine($"  event kind={command.Kind}, move={command.Move}, direction={command.Direction}, time={command.Timestamp:R}, sequence={command.Sequence}, dash={dash}");
            }
            if (commands == 0) TestContext.WriteLine("  events=[]");
        }

        private static void UpdateDynamic()
        {
            // Same real InputSystem.Update(Dynamic) entry point as InputReaderTests;
            // the public parameterless overload otherwise selects Editor in EditMode.
            var update = typeof(InputSystem).GetMethod("Update", BindingFlags.Static | BindingFlags.NonPublic,
                null, new[] { typeof(InputUpdateType) }, null);
            Assert.That(update, Is.Not.Null);
            update.Invoke(null, new object[] { InputUpdateType.Dynamic });
        }
    }
}
