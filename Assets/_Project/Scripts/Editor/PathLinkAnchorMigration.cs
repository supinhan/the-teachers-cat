using System;
using TeachersCat.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TeachersCat.Editor
{
    /// <summary>将首章旧连接盒转换为显式局部锚点；场景保存始终由Unity完成。</summary>
    public static class PathLinkAnchorMigration
    {
        public static void MigrateChapterOne()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("[PathLinkAnchorMigration] 存在未保存场景，拒绝迁移。");
            const string scenePath = "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity";
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            int count = 0;
            foreach (var root in scene.GetRootGameObjects())
            foreach (var link in root.GetComponentsInChildren<PathLink>(true))
            {
                if (!link.From || !link.To) throw new InvalidOperationException("[PathLinkAnchorMigration] 连接缺少路径。");
                // 仅迁移已审查的首章，投影仅在编辑器建立锚点时使用。
                float from = link.From.Project(link.transform.position);
                float to = link.To.Project(link.transform.position);
                var data = new SerializedObject(link);
                data.FindProperty("_fromS").floatValue = from;
                data.FindProperty("_toS").floatValue = to;
                data.FindProperty("_range").floatValue = .5f;
                data.ApplyModifiedPropertiesWithoutUndo();
                if (!link.IsConfigurationValid(out string reason))
                    throw new InvalidOperationException("[PathLinkAnchorMigration] 无效连接：" + link.name + "；" + reason);
                Debug.Log("[PathLinkAnchorMigration] " + link.name + "：" + from + " → " + to);
                count++;
            }
            if (count != 3) throw new InvalidOperationException("[PathLinkAnchorMigration] 首章连接数量已变化，拒绝保存。");
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("[PathLinkAnchorMigration] 场景保存失败。");
        }
    }
}
