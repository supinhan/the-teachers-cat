using System;
using System.Collections.Generic;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>可编辑的技能权限与本地化元数据；解锁章节默认零表示尚未配置，校验时将报错。</summary>
    [CreateAssetMenu(fileName = "Skill_", menuName = "TeachersCat/Skill Definition")]
    public sealed class SkillDefinition : ScriptableObject
    {
        [SerializeField, Tooltip("稳定且区分大小写的技能标识，须使用既定标识。")] private string _id;
        [SerializeField, Range(0, 7), Tooltip("解锁章节必须为1–7；默认0表示尚未配置并会校验报错，不表示禁用，也不会自动指定章节。Jump必须为1。")] private int _unlockChapter = 0;
        [SerializeField, Tooltip("前置技能标识列表，不得循环依赖或晚于当前技能解锁。")] private string[] _dependencies = Array.Empty<string>();
        [SerializeField, Tooltip("技能名称的本地化键。")] private string _nameKey;
        [SerializeField, Tooltip("技能描述的本地化键。")] private string _descriptionKey;
        [SerializeField, Tooltip("技能显示图标。")] private Sprite _icon;

        public string Id => _id;
        public int UnlockChapter => _unlockChapter;
        public IReadOnlyList<string> Dependencies => Array.AsReadOnly(_dependencies ?? Array.Empty<string>());
        public string NameKey => _nameKey;
        public string DescriptionKey => _descriptionKey;
        public Sprite Icon => _icon;
        public SkillRule CreateRule() => new SkillRule(_id, _unlockChapter, _dependencies);
    }
}
