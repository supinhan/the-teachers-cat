using TeachersCat.Core;
using TeachersCat.Progress;
using TeachersCat.Save;
using UnityEngine;

namespace TeachersCat.Bootstrap
{
    /// <summary>创建 Core 以外的服务并注册到 GameServices。Boot 场景建立前，在加载第一个场景之前做。</summary>
    public static class ServiceBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register() => GameServices.Register(new ProgressService(new SaveService()));
    }
}
