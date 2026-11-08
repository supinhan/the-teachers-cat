namespace TeachersCat.Core
{
    /// <summary>
    /// 演出片段（Timeline 片段资源）实现它，表示加速对白不能跳过这一段：比如猫自动走到固定位置，跳过去猫就停在半路。
    /// DialogueLineSkipper 跳转时停在这种片段的开头，片段播放中不跳。
    /// </summary>
    public interface ISkipBarrier
    {
        bool BlocksSkip { get; }
    }
}
