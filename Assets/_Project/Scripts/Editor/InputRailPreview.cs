using TeachersCat.Gameplay;
using UnityEditor;
using UnityEngine;

namespace TeachersCat.Editor
{
    [CustomEditor(typeof(SplineInputRail))]
    public sealed class SplineInputRailInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.HelpBox("编辑样条或参数后重建缓存。绿色段按右，黄色段按左；选中显示参考出口抛物线（入轨20m/s、重力30）。参考轨迹不含障碍和实际入轨速度变化。", MessageType.Info);
            if (GUILayout.Button("重建轨道缓存与预览"))
            {
                var rail = (SplineInputRail)target;
                rail.Rebuild();
                EditorUtility.SetDirty(rail);
                SceneView.RepaintAll();
            }
        }
    }
    /// <summary>只在编辑器显示轨道朝向、方向切换点与按正确输入模拟的出口抛物线。</summary>
    public static class InputRailPreview
    {
        [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected)]
        private static void Draw(SplineInputRail rail, GizmoType type)
        {
            if (!rail || !rail.IsValid) return;
            for (int i = 0; i <= 80; i++)
            {
                float s = rail.Length * i / 80f;
                Vector3 p = rail.EvaluateDistance(s);
                int input = rail.GetRequiredInput(s);
                Handles.color = input > 0 ? Color.green : Color.yellow;
                if (i < 80) Handles.DrawLine(p, rail.EvaluateDistance(rail.Length * (i + 1) / 80f));
                if (i % 8 == 0)
                {
                    Handles.DrawLine(p, p + rail.UpDistance(s) * .5f);
                    Handles.Label(p + rail.UpDistance(s) * .6f, input > 0 ? "按右 →" : "← 按左");
                }
            }
            if ((type & GizmoType.Selected) == 0) return;
            // 参考预测，非关卡承诺：20m/s接入，基础重力30，按当前段要求输入。
            var motion = new InputRailMotion(rail, 20, 30);
            for (int i = 0; i < 2000 && !motion.Completed && motion.Elapsed < rail.MaxDuration; i++)
                motion.Advance(.02f, motion.CurrentRequiredInput);
            if (!motion.Completed) { Handles.Label(motion.Position, "正确输入参考轨迹未到达出口：检查加速度/时限"); return; }
            Vector3 origin = motion.Position, velocity = motion.Tangent * motion.Speed, previous = origin;
            Handles.color = Color.cyan;
            for (int i = 1; i <= 100; i++)
            {
                float time = i * .03f;
                Vector3 p = origin + velocity * time + Vector3.down * (15 * time * time);
                Handles.DrawDottedLine(previous, p, 3);
                previous = p;
            }
            Handles.Label(origin + Vector3.up, $"参考出口速度 {motion.Speed:F1}m/s（入轨20，重力30，正确换向）");
        }
    }
}
