namespace TeachersCat.Sandbox
{
    /// <summary>建筑风格：第 2 章石屋与维多利亚建筑交错；教堂单列。</summary>
    public enum Ch02Style : byte
    {
        Stone,
        Victorian,
        Church,
    }

    public enum Ch02NodeKind : byte
    {
        Start,
        Trigger,
        Inferred,   // 地图未标记，位置为推断
        End,
    }

    public struct Ch02Building
    {
        public string Name;
        public int X0, X1;          // 关卡列（含两端）
        public float Height;        // 地图上这段立面最高的落脚点（米）：地面第 25 行减最高一行；房子本身比它高，见 Ch02TownLayout
        public float Ridge;         // 屋脊高（米）；0 表示按风格决定
        public Ch02Style Style;
        public int Depth;           // 南北进深（格）；0 为随机 10–16
        public bool Porch;          // 起点的门廊：从立面伸到街上，东侧开门
        public int BackRow;         // 后景第几排；0 不属于后景（关卡建筑表不用填）
    }

    public struct Ch02Node
    {
        public int Column;
        public Ch02NodeKind Kind;
        public string Label;
    }

    /// <summary>
    /// 第 2 章地图（Docs/chapter2/chapter02.map2.0.json，侧视 256 列，铺到第 236 列）的建筑与路线节点。
    /// 猫走在街上、贴着这排房子的外立面：地图里的平台是窗台、阳台、雨棚和檐口，实心竖墙是立面上的壁柱和凸出的体量，背景块是立面本身。只有教堂会进入室内。风格由本沙盒指定，石屋与维多利亚交错，可直接改这张表。
    /// 第 -10 至 3 列的起点房子只有第 3 列在地图上，西侧为推断。
    /// </summary>
    public static class Ch02Plane
    {
        public const int RouteStart = 5, RouteEnd = 236;   // 猫的路线：起点格到地面尽头
        public const int MoundX0 = 192, MoundX1 = 228;     // 教堂土丘
        public const int LaneStart = 229;                  // 土丘以东：老师走来的小路

        public static readonly Ch02Building[] Buildings =
        {
            new() { Name = "起点的家", X0 = -10, X1 = 3, Height = 16, Style = Ch02Style.Stone },
            new() { Name = "起点门廊", X0 = -2, X1 = 3, Height = 4, Style = Ch02Style.Stone, Depth = 4, Porch = true },
            new() { Name = "A", X0 = 9, X1 = 18, Height = 16, Style = Ch02Style.Victorian },
            new() { Name = "B 矮楼", X0 = 26, X1 = 36, Height = 11, Style = Ch02Style.Stone },
            new() { Name = "C 屋顶小窗", X0 = 39, X1 = 54, Height = 16, Style = Ch02Style.Victorian },
            new() { Name = "D 矮楼", X0 = 55, X1 = 59, Height = 5, Style = Ch02Style.Stone, Depth = 12 },
            new() { Name = "E 阶梯立面", X0 = 64, X1 = 75, Height = 13, Style = Ch02Style.Victorian },
            new() { Name = "F 窄高楼", X0 = 79, X1 = 80, Height = 19, Style = Ch02Style.Stone, Depth = 8 },
            new() { Name = "G 有狗的人家", X0 = 88, X1 = 103, Height = 16, Style = Ch02Style.Victorian },
            new() { Name = "H 宽立面", X0 = 106, X1 = 126, Height = 15, Style = Ch02Style.Stone },
            new() { Name = "I 全章高点", X0 = 132, X1 = 154, Height = 22, Style = Ch02Style.Victorian },
            new() { Name = "J", X0 = 160, X1 = 172, Height = 20, Style = Ch02Style.Stone },
            new() { Name = "K", X0 = 173, X1 = 178, Height = 15, Style = Ch02Style.Victorian },
            new() { Name = "L", X0 = 179, X1 = 185, Height = 8, Style = Ch02Style.Stone },
            new() { Name = "教堂", X0 = 201, X1 = 219, Height = 17, Ridge = 23, Style = Ch02Style.Church, Depth = 14 },
        };

        public static readonly Ch02Node[] Nodes =
        {
            new() { Column = 5, Kind = Ch02NodeKind.Start, Label = "起点" },
            new() { Column = 28, Kind = Ch02NodeKind.Trigger, Label = "触发点1" },
            new() { Column = 47, Kind = Ch02NodeKind.Inferred, Label = "触发点2（推断）" },
            new() { Column = 99, Kind = Ch02NodeKind.Trigger, Label = "触发点3" },
            new() { Column = 201, Kind = Ch02NodeKind.Trigger, Label = "触发点4" },
            new() { Column = 220, Kind = Ch02NodeKind.End, Label = "终点·过场" },
            new() { Column = 233, Kind = Ch02NodeKind.End, Label = "第二终点（未用）" },
        };
    }
}
