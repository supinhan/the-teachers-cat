using System;
using System.Collections.Generic;
using UnityEngine;

namespace TeachersCat.Core
{
    /// <summary>
    /// 服务注册入口。Boot 场景建立前，服务在首次访问时创建；Core 以外模块的服务（如进度）由 Bootstrap 注册。
    /// </summary>
    public static class GameServices
    {
        private static readonly Dictionary<Type, object> _registered = new();
        private static InputReader _input;
        private static TimeService _time;
        private static SettingsService _settings;

        public static InputReader Input => _input ??= new InputReader();
        public static TimeService Time => _time ??= new TimeService(Input);
        public static SettingsService Settings => _settings ??= new SettingsService();

        /// <summary>注册 Core 不能引用的上层服务。</summary>
        public static void Register<T>(T service) where T : class => _registered[typeof(T)] = service;

        /// <summary>取注册过的服务，没有时返回 null。</summary>
        public static T Get<T>() where T : class => _registered.TryGetValue(typeof(T), out object service) ? (T)service : null;

        // 关闭"进入播放模式时重载域"时，静态字段会跨越播放保留，须在每次播放前清理
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetServices()
        {
            _input?.Dispose();
            _input = null;
            _time = null;
            _settings = null;
            _registered.Clear();
        }
    }
}
