namespace TeachersCat.Gameplay
{
    /// <summary>碰撞归约后的单路径运动事实，法线使用纯数值供规则投影。</summary>
    public readonly struct MotorResult
    {
        public readonly float ActualDeltaS, ActualDeltaY;
        public readonly bool Grounded, CeilingHit, SideHit;
        public readonly float WallNormalX, WallNormalZ;
        public readonly int WallContactEpoch;
        public MotorResult(float deltaS, float deltaY, bool grounded, bool ceilingHit = false,
            bool sideHit = false, float wallNormalX = 0, float wallNormalZ = 0, int wallContactEpoch = 0)
        {
            ActualDeltaS = deltaS; ActualDeltaY = deltaY; Grounded = grounded;
            CeilingHit = ceilingHit; SideHit = sideHit; WallNormalX = wallNormalX;
            WallNormalZ = wallNormalZ; WallContactEpoch = wallContactEpoch;
        }
    }
}
