namespace TeachersCat.Core
{
    /// <summary>音符在存档里的标识：ch02_Fragment_88_12。章节前缀用来按章计数。</summary>
    public static class NoteIds
    {
        public static string Prefix(int chapter) => $"ch{chapter:00}_";
        public static string Make(int chapter, string name) => Prefix(chapter) + name;
    }
}
