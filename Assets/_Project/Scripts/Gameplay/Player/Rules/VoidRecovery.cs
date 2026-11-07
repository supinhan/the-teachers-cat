namespace TeachersCat.Gameplay
{
    /// <summary>掉进虚空（下方没有任何可踩的东西）时的复原时机：纯规则，位置由 PlayerController 找。</summary>
    public sealed class VoidRecovery
    {
        public enum Action { None, RestoreHere, RestoreRight }

        public const float FallSeconds = 1f, RetrySeconds = .2f, RightCells = 1f;

        private float _timer;
        private bool _restored;

        public void Reset()
        {
            _timer = 0;
            _restored = false;
        }

        /// <summary>每个模拟步调用一次。复原后还在虚空，下一次不再等 1 秒，等 0.2 秒就往右一格；再往后重新计时。</summary>
        public Action Tick(float dt, bool inVoid)
        {
            if (!inVoid)
            {
                Reset();
                return Action.None;
            }
            _timer += dt;
            if (_timer < (_restored ? RetrySeconds : FallSeconds)) return Action.None;
            var action = _restored ? Action.RestoreRight : Action.RestoreHere;
            _restored = !_restored;
            _timer = 0;
            return action;
        }
    }
}
