using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace TeachersCat.Save
{
    /// <summary>读写单独的存档文件 save.json（不用 PlayerPrefs）：先写 save.tmp 再替换，写入中断不会损坏旧存档。</summary>
    public sealed class SaveService : ISaveStore
    {
        public const string FileName = "save.json";

        private readonly string _path;
        private readonly string _temp;

        public SaveService() : this(Path.Combine(Application.persistentDataPath, FileName)) { }

        public SaveService(string path)
        {
            _path = path;
            _temp = Path.ChangeExtension(path, ".tmp");
        }

        public SaveData Load()
        {
            try
            {
                if (!File.Exists(_path)) return null;
                var data = JsonUtility.FromJson<SaveData>(File.ReadAllText(_path));
                return data == null ? null : Upgrade(data);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SaveService] 读取存档失败，按没有存档处理：{e.Message}");
                return null;
            }
        }

        public void Write(SaveData data)
        {
            try
            {
                File.WriteAllText(_temp, JsonUtility.ToJson(data, true));
                if (File.Exists(_path)) File.Replace(_temp, _path, null);
                else File.Move(_temp, _path);
            }
            catch (Exception e)
            {
                // 写不了也不能卡住进下一章
                Debug.LogError($"[SaveService] 写入存档失败：{e.Message}");
            }
        }

        public void Delete()
        {
            if (File.Exists(_path)) File.Delete(_path);
            if (File.Exists(_temp)) File.Delete(_temp);
        }

        // 旧版本存档在这里按版本升级；文件里缺的列表补成默认值
        private static SaveData Upgrade(SaveData data)
        {
            data.UnlockedChapters ??= new List<int> { 1 };
            data.CompletedChapters ??= new List<int>();
            data.CollectedNotes ??= new List<string>();
            data.UnlockedSkills ??= new List<string>();
            if (data.Version < SaveData.LatestVersion) data.Version = SaveData.LatestVersion;
            return data;
        }
    }
}
