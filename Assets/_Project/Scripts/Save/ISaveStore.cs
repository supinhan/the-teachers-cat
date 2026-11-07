namespace TeachersCat.Save
{
    /// <summary>存档的读写入口；游戏用 SaveService（文件），测试用内存实现。</summary>
    public interface ISaveStore
    {
        /// <summary>读取存档；没有存档或文件损坏时返回 null。</summary>
        SaveData Load();
        void Write(SaveData data);
        void Delete();
    }
}
