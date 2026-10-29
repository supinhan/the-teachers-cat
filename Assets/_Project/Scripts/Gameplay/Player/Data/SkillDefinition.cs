using System;
using System.Collections.Generic;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>可编辑的技能权限与本地化元数据；高级技能默认禁用且尚未配置解锁章节。</summary>
    [CreateAssetMenu(fileName = "Skill_", menuName = "TeachersCat/Skill Definition")]
    public sealed class SkillDefinition : ScriptableObject
    {
        [SerializeField, Tooltip("稳定且区分大小写的技能标识，须使用既定标识。")] private string _id;
        [SerializeField, Tooltip("是否启用此技能；关闭时不授予权限。")] private bool _enabled;
        [SerializeField, Range(0, 7), Tooltip("解锁章节；启用时为1–7，禁用时可用0表示尚未配置。")] private int _unlockChapter;
        [SerializeField, Tooltip("前置技能标识列表，不得循环依赖或晚于当前技能解锁。")] private string[] _dependencies = Array.Empty<string>();
        [SerializeField, Tooltip("技能名称的本地化键。")] private string _nameKey;
        [SerializeField, Tooltip("技能描述的本地化键。")] private string _descriptionKey;
        [SerializeField, Tooltip("技能显示图标。")] private Sprite _icon;

        public string Id => _id;
        public bool Enabled => _enabled;
        public int UnlockChapter => _unlockChapter;
        public IReadOnlyList<string> Dependencies => Array.AsReadOnly(_dependencies ?? Array.Empty<string>());
        public string NameKey => _nameKey;
        public string DescriptionKey => _descriptionKey;
        public Sprite Icon => _icon;
        public SkillRule CreateRule() => new SkillRule(_id, _enabled, _unlockChapter, _dependencies);
    }
}
