using System;
using System.IO;
using UnityEngine;

namespace TeachersCat.Core
{
    /// <summary>玩家设置（settings.json，与存档分开）：声音、画面、键位、语言。</summary>
    [Serializable]
    public sealed class SettingsData
    {
        public float Master = 1, Music = .3f, Sfx = .2f, Ambience = .2f;   // 策划 11-07：音乐 30%，音效和环境音 20%
        public int DisplayMode;     // 0 全屏，1 无边框窗口，2 窗口
        public int ResolutionWidth, ResolutionHeight;   // 0 为不改
        public bool VSync;
        public int FrameRateLimit = 120;   // 0 为不限
        public string Language = "";
        public string Bindings = "";
        public bool DashWithKey;    // 加速方式：false 双击方向键，true 单键
    }

    /// <summary>读写 settings.json：先写临时文件再替换，写入中断不会损坏旧文件。</summary>
    public sealed class SettingsService
    {
        private readonly string _path;

        public SettingsData Data { get; }

        public SettingsService() : this(Path.Combine(Application.persistentDataPath, "settings.json")) { }

        public SettingsService(string path)
        {
            _path = path;
            Data = Load(path);
        }

        private static SettingsData Load(string path)
        {
            try
            {
                if (File.Exists(path)) return JsonUtility.FromJson<SettingsData>(File.ReadAllText(path)) ?? new SettingsData();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SettingsService] 读取失败，使用默认设置：{e.Message}");
            }
            return new SettingsData();
        }

        public void Save()
        {
            string temp = _path + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(Data, true));
            if (File.Exists(_path)) File.Delete(_path);
            File.Move(temp, _path);
        }
    }
}
