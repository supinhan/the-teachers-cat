using UnityEngine;

namespace TeachersCat.Core
{
    /// <summary>
    /// 服务注册入口。Boot 场景建立前，服务在首次访问时创建。
    /// </summary>
    public static class GameServices
    {
        private static InputReader _input;

        public static InputReader Input => _input ??= new InputReader();

        // 关闭"进入播放模式时重载域"时，静态字段会跨越播放保留，须在每次播放前清理
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetServices()
        {
            _input?.Dispose();
            _input = null;
        }
    }
}
