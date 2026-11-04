namespace TeachersCat.Sandbox
{
    /// <summary>第 1 章无内饰房屋的类型（维多利亚贫民区），决定底层做法、各层窗型与屋顶。</summary>
    public enum HouseType
    {
        Terrace,        // R1 联排小屋：2–3 层，每户一门一窗，屋脊沿街
        Tenement,       // R2 廉租公寓：4–6 层，拱形公共入口，粗石墙基
        LodgingHouse,   // R3 寄宿屋：窄高，每层窗楣不同，山墙朝街
        Shack,          // R4 棚屋：石墙残段加木板补建
        ShopDwelling,   // S1 店铺住宅：底层店面，二层拱窗
        PublicHouse,    // S2 酒馆：分格大窗、挂灯、吊牌、厚檐口
        Undertaker,     // S3 殡葬店：全黑店面，门边立棺
        Warehouse,      // W1 作坊仓库：马车门、逐层装卸门与吊臂
    }
}
