namespace TeachersCat.Sandbox
{
    public struct PlaneBuilding
    {
        public int X0, X1;      // 关卡列（含两端）
        public float Height;    // 墙高（米）；尖顶只计墙
        public bool Entered;    // 猫进入的房屋：正面凸出街线 2 格，游戏平面从室内穿过
    }

    /// <summary>
    /// 游戏平面的章节数据：第 1 章地图（Docs/chapter1/chapter1 map1.0.json，侧视 220 列）中的建筑。
    /// 以两侧从地面通到顶的墙为建筑边界；路径起点为关卡第 0 列，墓地自起点向左延伸 60 米。
    /// </summary>
    public static class ChapterPlane
    {
        public const int Ch01Length = 220, Ch01Cemetery = 60;

        /// <summary>
        /// 游戏平面在主街上、紧贴沿街房屋正面（猫的平台大多在外立面上，见 Docs/chapter1/第1章房屋与路线规划.md）：
        /// 路线距房屋正面 StreetInset 格；起点前 22 格到 2 格之间由墓地的 z 斜接过来；进入的房屋正面凸出 EnteredProtrude 格。
        /// </summary>
        public const bool StreetFront = true;
        public const float StreetInset = .65f;
        public const int EnteredProtrude = 2;

        public static readonly PlaneBuilding[] Ch01 =
        {
            new() { X0 = 24, X1 = 30, Height = 10 },    // A
            new() { X0 = 32, X1 = 40, Height = 11 },    // B
            new() { X0 = 47, X1 = 63, Height = 20, Entered = true },    // C（西段 16）
            new() { X0 = 71, X1 = 82, Height = 13 },    // D 尖顶，屋脊 15
            new() { X0 = 90, X1 = 101, Height = 19 },   // E
            new() { X0 = 109, X1 = 118, Height = 14 },  // F
            new() { X0 = 123, X1 = 132, Height = 12 },  // G
            new() { X0 = 140, X1 = 163, Height = 12 },  // H 尖顶，屋脊 15
            new() { X0 = 173, X1 = 188, Height = 17, Entered = true },  // I
            new() { X0 = 193, X1 = 198, Height = 10 },  // J（东侧 6）
            new() { X0 = 203, X1 = 209, Height = 15 },  // K
        };
    }
}
