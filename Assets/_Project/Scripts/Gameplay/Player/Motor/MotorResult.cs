namespace TeachersCat.Gameplay
{
    /// <summary>碰撞归约后的单路径运动事实，法线使用纯数值供规则投影。</summary>
    public readonly struct MotorResult
    {
        public readonly float ActualDeltaS, ActualDeltaY;
        public readonly bool Grounded, CeilingHit, SideHit;
        public readonly float WallNormalX, WallNormalZ;
        /// <summary>最终位置的连续墙接触周期；换面不增加，完全离开后再接触才增加。</summary>
        public readonly int WallContactEpoch;
        public readonly bool WallContact;
        /// <summary>墙法线在水平路径切线上的符号，不是世界 X 方向。</summary>
        public readonly int WallAwayDirection;
        public readonly GroundSurfaceMotion GroundSurface;
        public MotorResult(float deltaS, float deltaY, bool grounded, bool ceilingHit = false,
            bool sideHit = false, float wallNormalX = 0, float wallNormalZ = 0, int wallContactEpoch = 0,
            bool wallContact = false, int wallAwayDirection = 0, GroundSurfaceMotion groundSurface = default)
        {
            ActualDeltaS = deltaS; ActualDeltaY = deltaY; Grounded = grounded;
            CeilingHit = ceilingHit; SideHit = sideHit; WallNormalX = wallNormalX;
            WallNormalZ = wallNormalZ; WallContactEpoch = wallContactEpoch;
            WallContact = wallContact; WallAwayDirection = wallAwayDirection;
            GroundSurface = groundSurface;
        }
    }
}
