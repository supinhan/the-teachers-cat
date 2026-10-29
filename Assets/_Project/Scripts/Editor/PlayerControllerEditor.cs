using TeachersCat.Gameplay;
using UnityEditor;
using UnityEngine;

namespace TeachersCat.Editor
{
    /// <summary>保留默认角色检查面板，额外提供仅运行时可用的手动配置应用入口。</summary>
    [CustomEditor(typeof(PlayerController))]
    public sealed class PlayerControllerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space();
            EditorGUILayout.HelpBox("修改 GameConfig 资产后，点击下方按钮重新应用。仅在角色接地且未执行跳跃时可用；同时重新解析当前章节权限，清空输入缓冲，不改变角色位置。配置资产的运行时编辑可能保留到退出运行模式后。", MessageType.Info);
            var player = (PlayerController)target;
            using (new EditorGUI.DisabledScope(!Application.isPlaying || !player.isActiveAndEnabled))
            {
                if (GUILayout.Button("运行时重新应用配置"))
                {
                    // 默认面板的修改先提交，保证按钮读取的是当前引用和章节值。
                    serializedObject.ApplyModifiedProperties();
                    player.ReapplyRuntimeConfiguration();
                }
            }
        }
    }
}
