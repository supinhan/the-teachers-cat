using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>共用的最小章节身份定义；能力由数据库技能规则推导，不在此重复配置。</summary>
    [CreateAssetMenu(fileName = "Chapter_", menuName = "TeachersCat/Chapter Definition")]
    public sealed class ChapterDefinition : ScriptableObject
    {
        [SerializeField, Range(1, 7), Tooltip("当前章节标识，范围为1–7。")] private int _chapterId = 1;
        [SerializeField, Tooltip("章节名称的本地化键。")] private string _nameKey;
        [SerializeField, Tooltip("章节对应的场景名称。")] private string _sceneName;
        [SerializeField, Tooltip("是否允许玩家输入；演出章节必须关闭，不影响技能权限计算。")] private bool _playerInputEnabled = true;

        public int ChapterId => _chapterId;
        public string NameKey => _nameKey;
        public string SceneName => _sceneName;
        /// <summary>装配时必须禁用演出章节的玩家输入；此开关不授予或撤销技能权限。</summary>
        public bool PlayerInputEnabled => _playerInputEnabled;
    }
}
