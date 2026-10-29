namespace TeachersCat.Gameplay
{
    /// <summary>单路径坐标中的一次目标位移，不持有引擎对象。</summary>
    public readonly struct PathMotionRequest
    {
        public readonly float DeltaS;
        public readonly float DeltaY;
        public PathMotionRequest(float deltaS, float deltaY) { DeltaS = deltaS; DeltaY = deltaY; }
    }
}
