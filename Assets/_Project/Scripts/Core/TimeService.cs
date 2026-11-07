using UnityEngine;

namespace TeachersCat.Core
{
    /// <summary>暂停：停时间、停玩法输入，恢复时还原暂停前的输入状态。</summary>
    public sealed class TimeService
    {
        private readonly InputReader _input;
        private bool _inputWasEnabled;

        public bool IsPaused { get; private set; }

        public TimeService(InputReader input) => _input = input;

        public void Pause()
        {
            if (IsPaused) return;
            IsPaused = true;
            _inputWasEnabled = _input.GameplayEnabled;
            _input.SetGameplayEnabled(false);
            _input.MenuOpen = true;
            Time.timeScale = 0;
        }

        public void Resume()
        {
            if (!IsPaused) return;
            IsPaused = false;
            Time.timeScale = 1;
            _input.MenuOpen = false;
            _input.SetGameplayEnabled(_inputWasEnabled);
        }
    }
}
