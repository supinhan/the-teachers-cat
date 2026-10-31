using TeachersCat.Gameplay;
using UnityEditor;
using UnityEngine;

namespace TeachersCat.Editor
{
    /// <summary>保留默认角色检查面板，额外提供仅运行时可用的手动配置应用入口。</summary>
    [CustomEditor(typeof(PlayerRuntimeSetup))]
    public sealed class PlayerControllerEditor : UnityEditor.Editor
    {
        private static void DrawSkill(SerializedProperty debug, string field, string label) =>
            EditorGUILayout.PropertyField(debug.FindPropertyRelative(field), new GUIContent(label));

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            serializedObject.Update();
            var debug = serializedObject.FindProperty("_debugAbilities");
            if (debug != null)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("技能调试（仅 Unity Editor）", EditorStyles.boldLabel);
                EditorGUI.BeginChangeCheck();
                EditorGUILayout.PropertyField(debug.FindPropertyRelative("OverrideChapter"), new GUIContent("覆盖章节技能权限"));
                using (new EditorGUI.DisabledScope(!debug.FindPropertyRelative("OverrideChapter").boolValue))
                {
                    DrawSkill(debug, "Jump", "A 跳");
                    DrawSkill(debug, "DoubleJump", "B 跳（依赖 A）");
                    DrawSkill(debug, "WallReset", "蹬墙跳（依赖 A）");
                    DrawSkill(debug, "Dash", "地面短冲");
                    DrawSkill(debug, "AirDash", "空中短冲（依赖 A、短冲）");
                    DrawSkill(debug, "Roll", "翻滚（依赖短冲，尚未实现）");
                    DrawSkill(debug, "Crouch", "下蹲（尚未实现）");
                    DrawSkill(debug, "IdleStretch", "待机伸展（安全静止 5 秒）");
                }
                bool changed = EditorGUI.EndChangeCheck();
                serializedObject.ApplyModifiedProperties();
                if (changed && Application.isPlaying && !((PlayerRuntimeSetup)target).ApplyDebugAbilityOverride())
                    EditorGUILayout.HelpBox("技能调试尚未应用，请检查控制台中的原因。", MessageType.Warning);
                EditorGUILayout.HelpBox("适用于 Sandbox 和正式章节。开启后忽略技能解锁章数，未勾选的前置不会自动开启，依赖不满足的技能不生效。运行中修改立即应用，重开保持当前覆盖；关闭后恢复当前章节权限。不会解除章节输入禁用，不修改配置资产、不写存档、不补动作次数。所有打包版本（含 Development Build）均忽略此覆盖，使用正式章节权限。", MessageType.Info);
            }
            EditorGUILayout.Space();
            EditorGUILayout.HelpBox("修改 GameConfig 资产后，点击下方按钮重新应用。仅在角色接地且未执行跳跃时可用；同时重新解析当前章节权限，清空输入缓冲，不改变角色位置。配置资产的运行时编辑可能保留到退出运行模式后。", MessageType.Info);
            var setup = (PlayerRuntimeSetup)target;
            var player = setup.GetComponent<PlayerController>();
            if (Application.isPlaying && player)
            {
                var snapshot = player.Snapshot;
                EditorGUILayout.LabelField("安全待机计时", snapshot.IdleElapsed.ToString("F2") + " / 5 秒");
                EditorGUILayout.LabelField("伸懒腰", snapshot.IdleStretchActive ? "已触发（输入立即打断）" : "未触发");
                Repaint();
            }
            using (new EditorGUI.DisabledScope(!Application.isPlaying || !setup.isActiveAndEnabled || !player || !player.isActiveAndEnabled))
            {
                if (GUILayout.Button("运行时重新应用配置"))
                {
                    // 默认面板的修改先提交，保证按钮读取的是当前引用和章节值。
                    serializedObject.ApplyModifiedProperties();
                    setup.ReapplyRuntimeConfiguration();
                }
            }
        }
    }
}
