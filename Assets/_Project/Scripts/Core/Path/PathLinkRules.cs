namespace TeachersCat.Core
{
    /// <summary>沿来源路径的行进方向条件。</summary>
    public enum PathTravelDirection
    {
        Any,
        /// <summary>沿来源路径 s 增大方向（屏幕向右）行进时切换。</summary>
        Forward,
        /// <summary>沿来源路径 s 减小方向（屏幕向左）行进时切换。</summary>
        Backward,
    }

    /// <summary>路径自动切换的判定规则（不含位置判定）。</summary>
    public static class PathLinkRules
    {
        /// <summary>低于该速度（米/秒）视为静止，不满足 Forward / Backward 条件。</summary>
        public const float MinTravelSpeed = .01f;

        /// <summary>两条路径在连接点的切线夹角余弦下限；低于该值时切换后左右方向会颠倒。</summary>
        public const float MinTangentAlignment = .5f;

        public static bool Allows(PathTravelDirection direction, float travelSpeed, bool requireGrounded, bool grounded)
        {
            if (requireGrounded && !grounded) return false;
            return direction switch
            {
                PathTravelDirection.Forward => travelSpeed > MinTravelSpeed,
                PathTravelDirection.Backward => travelSpeed < -MinTravelSpeed,
                _ => true,
            };
        }
    }
}
