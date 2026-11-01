using System;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>数据库内嵌的章节条目，不再创建独立资产；技能权限仍由技能解锁规则推导。</summary>
    [Serializable]
    public sealed class ChapterDefinition
    {
        [SerializeField, Range(1, 5), Tooltip("章节标识，范围为1–5，数据库内必须唯一。")] private int _chapterId = 1;
        [SerializeField, Tooltip("是否允许玩家输入；演出章节必须关闭，不影响技能权限计算。")] private bool _playerInputEnabled = true;

        public ChapterDefinition(int chapterId = 1, bool playerInputEnabled = true)
        {
            _chapterId = chapterId;
            _playerInputEnabled = playerInputEnabled;
        }
        public int ChapterId => _chapterId;
        public bool PlayerInputEnabled => _playerInputEnabled;
    }
}
