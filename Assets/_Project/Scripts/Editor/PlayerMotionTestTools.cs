using TeachersCat.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TeachersCat.Editor
{
    /// <summary>仅对正在运行的角色试验场注入临时测试权限，不修改技能资产或正式解锁章节。</summary>
    public static class PlayerMotionTestTools
    {
        [MenuItem("Tools/TeachersCat/PlayerMotion/临时启用 B 跳（仅运行中）")]
        public static void EnableDoubleJump() => Apply(true);

        [MenuItem("Tools/TeachersCat/PlayerMotion/恢复初始权限（仅运行中）")]
        public static void RestoreInitial() => Apply(false);

        [MenuItem("Tools/TeachersCat/PlayerMotion/临时启用蹬墙跳与 B（仅运行中）")]
        public static void EnableWallJump() => Apply(true, true);

        [MenuItem("Tools/TeachersCat/PlayerMotion/临时启用蹬墙跳但禁用 B（仅运行中）")]
        public static void EnableWallJumpWithoutB() => Apply(false, true);

        private static void Apply(bool doubleJump, bool wallReset = false)
        {
            var scene = SceneManager.GetActiveScene();
            if (!Application.isPlaying || !scene.path.StartsWith("Assets/_Project/Scenes/Sandbox/PlayerMotion/", System.StringComparison.Ordinal))
            {
                Debug.LogWarning("[PlayerMotionTestTools] 请在 PlayerMotion 试验场的运行模式中使用临时权限工具。");
                return;
            }
            var skills = new System.Collections.Generic.List<string> { SkillIds.Jump };
            if (doubleJump) skills.Add(SkillIds.DoubleJump);
            if (wallReset) skills.Add(SkillIds.WallReset);
            var abilities = new ChapterAbilitySet(skills);
            int count = 0;
            foreach (var player in Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
            {
                if (player.gameObject.scene != scene || !player.isActiveAndEnabled) continue;
                if (!player.IsGrounded)
                {
                    Debug.LogWarning("[PlayerMotionTestTools] 请等待角色落地后修改临时测试权限。", player);
                    continue;
                }
                player.SetAbilities(abilities);
                count++;
            }
            Debug.Log($"[PlayerMotionTestTools] 已为 {count} 个试验角色应用 A{(doubleJump ? "+B" : "")}{(wallReset ? "+蹬墙跳" : "")}权限；未修改配置资产，退出运行或重新应用正式配置后恢复。");
        }
    }
}
