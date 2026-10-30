using System;
using System.Collections.Generic;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>单角色调试权限；只决定允许的技能，不改变动作次数、接触或运动规则。</summary>
    [Serializable]
    public sealed class PlayerDebugAbilities
    {
        [Tooltip("仅在 Editor 或 Development Build 生效；关闭时使用当前章节配置。")] public bool OverrideChapter;
        public bool Jump = true;
        public bool DoubleJump;
        public bool WallReset;
        public bool Dash;
        public bool AirDash;
        public bool Roll;
        public bool Crouch;
        public bool IdleStretch;

        public ChapterAbilitySet CreateAbilities()
        {
            var ids = new List<string>();
            if (Jump) ids.Add(SkillIds.Jump);
            if (Jump && DoubleJump) ids.Add(SkillIds.DoubleJump);
            if (Jump && WallReset) ids.Add(SkillIds.WallReset);
            if (Dash) ids.Add(SkillIds.Dash);
            if (Jump && Dash && AirDash) ids.Add(SkillIds.AirDash);
            if (Dash && Roll) ids.Add(SkillIds.Roll);
            if (Crouch) ids.Add(SkillIds.Crouch);
            if (IdleStretch) ids.Add(SkillIds.IdleStretch);
            return new ChapterAbilitySet(ids);
        }
    }
}
