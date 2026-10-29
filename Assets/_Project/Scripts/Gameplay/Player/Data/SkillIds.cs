using System;
using System.Collections.Generic;

namespace TeachersCat.Gameplay
{
    /// <summary>配置与动作规则共用的稳定能力标识，区分大小写。</summary>
    public static class SkillIds
    {
        public const string Jump = "Jump";
        public const string DoubleJump = "DoubleJump";
        public const string WallReset = "WallReset";
        public const string Dash = "Dash";
        public const string AirDash = "AirDash";
        public const string Roll = "Roll";
        public const string Crouch = "Crouch";
        public const string IdleStretch = "IdleStretch";
        public static IReadOnlyList<string> All { get; } = Array.AsReadOnly(new[]
        {
            Jump, DoubleJump, WallReset, Dash, AirDash, Roll, Crouch, IdleStretch
        });

        public static bool IsKnown(string id)
        {
            for (int i = 0; i < All.Count; i++)
                if (string.Equals(All[i], id, StringComparison.Ordinal)) return true;
            return false;
        }
    }
}
