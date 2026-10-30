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

        private static void Apply(bool doubleJump)
        {
            var scene = SceneManager.GetActiveScene();
            if (!Application.isPlaying || !scene.path.StartsWith("Assets/_Project/Scenes/Sandbox/PlayerMotion/", System.StringComparison.Ordinal))
            {
                Debug.LogWarning("[PlayerMotionTestTools] 请在 PlayerMotion 试验场的运行模式中使用临时权限工具。");
                return;
            }
            var abilities = doubleJump ? new ChapterAbilitySet(new[] { SkillIds.Jump, SkillIds.DoubleJump }) : ChapterAbilitySet.Initial;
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
            Debug.Log($"[PlayerMotionTestTools] 已为 {count} 个试验角色应用{(doubleJump ? "A+B" : "初始 A")}权限；未修改配置资产，退出运行或重新应用正式配置后恢复。");
        }
    }
}
