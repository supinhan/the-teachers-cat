using System;
using System.Linq;
using TeachersCat.Narrative;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.Localization;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 第 1 章 11-06 测试反馈里不经过生成器的部分（可重复运行）：
    /// - I 右墙底下开 2 米高的门（碰撞 Terrain_188_32 与外观分段 SideRMid_0 都抬到 2 米，之后要重新生成房屋并重烘局部光源）；
    /// - I 左右墙 16 米高处开洞口（猫从这里穿过 I），左墙洞口外的小平台加一盏暖光，提示这里能进屋；
    /// - T1 的对话加入小女孩的"......"（ch01.t1.05，放在第 2 句之后，后面的片段顺延）。
    /// 开场 CG、老师镜像、对话贴图由 Rebuild Ch01 Opening（Ch01FlowBuilder、Ch01TeacherSetup、DialoguePortraitSetup）处理。
    /// </summary>
    public static class Ch01FeedbackFixes
    {
        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity";
        private const string T1Path = "Assets/_Project/Timelines/Ch01/TL_Ch01_T1.playable";
        private const string GirlKey = "ch01.t1.05", AfterKey = "ch01.t1.02";

        // 洞口提示灯：与室内走廊灯同色，范围只罩住石托一带
        private static readonly Color LampColor = new(1f, .72f, .42f);
        private const float HintIntensity = 2.2f, HintRange = 1.8f;

        [MenuItem("Tools/TeachersCat/Apply Ch01 Feedback (11-06)")]
        public static void Apply()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            OpenDoor(scene);
            HintLight(scene);
            AddGirlLine();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("[Ch01FeedbackFixes] 场景保存失败");
            AssetDatabase.SaveAssets();
        }

        // Terrain_188_32：x 188.5、y -2…15 的竖墙（地图上 I 的右墙），只留 2 米以上
        private static void OpenDoor(Scene scene)
        {
            RaiseBottom(Find(scene, "Terrain_188_32"));
            DoorFloor(scene);
            // 外观由侧墙分段生成：分段下面空出来，重新生成房屋后就是门洞（隅石、石过梁由 OpeningPlanner 加）
            var house = Find(scene, "House_08_I");
            RaiseBottom(house.Find("SideRMid_0") ?? throw new InvalidOperationException("[Ch01FeedbackFixes] I 没有 SideRMid_0"));
            OpenRoofPassage(house, "SideLMid_15");
            OpenRoofPassage(house, "SideRMid_0");
        }

        // 猫沿 16 米高的 Terrain_173_31、Platform_175_31、Terrain_180_31 穿过 I（地图上是屋顶，屋顶加高 3 米后在屋里）。
        // 那里没有碰撞，外观分段却是实的：分段切成 16 米以下和 18.5 米以上，中间 2.5 米留洞口，重新生成后 OpeningPlanner 加隅石、过梁和墙外小平台
        private static void OpenRoofPassage(Transform house, string segment)
        {
            const float sill = 16f, lintel = 18.5f;
            string upperName = $"{segment[..5]}Mid_{lintel:0.#}";
            if (house.Find(upperName)) { Debug.Log($"[Ch01FeedbackFixes] {upperName} 已经开过"); return; }
            var lower = house.Find(segment) ?? throw new InvalidOperationException($"[Ch01FeedbackFixes] I 没有 {segment}");
            var block = lower.GetComponent<TexelBlock>();
            float bottom = lower.position.y - block.Size.y / 2, top = lower.position.y + block.Size.y / 2;

            var upper = UnityEngine.Object.Instantiate(lower.gameObject, house).transform;
            upper.name = upperName;
            upper.position = new Vector3(lower.position.x, (lintel + top) / 2, lower.position.z);
            var upperBlock = upper.GetComponent<TexelBlock>();
            upperBlock.Size = new Vector3(block.Size.x, top - lintel, block.Size.z);
            upperBlock.Rebuild();
            EditorUtility.SetDirty(upperBlock);

            block.Size = new Vector3(block.Size.x, sill - bottom, block.Size.z);
            lower.position = new Vector3(lower.position.x, (bottom + sill) / 2, lower.position.z);
            block.Rebuild();
            EditorUtility.SetDirty(block);
            EditorUtility.SetDirty(lower);
            Debug.Log($"[Ch01FeedbackFixes] {segment} 开洞口 y {sill}…{lintel}");
        }

        // 这堵墙原来通到地下，兼做这一格（x 188–189）的地板；抬高之后门洞底下就空了，猫会掉下去。按右边的地板补一块
        private static void DoorFloor(Scene scene)
        {
            const string name = "Terrain_188_DoorFloor";
            var template = Find(scene, "Terrain_189_47");
            foreach (var old in template.parent.Cast<Transform>().Where(t => t.name == name).ToList())
                UnityEngine.Object.DestroyImmediate(old.gameObject);
            var floor = UnityEngine.Object.Instantiate(template.gameObject, template.parent);
            floor.name = name;
            var block = floor.GetComponent<TexelBlock>();
            var size = block.Size;
            size.x = 1;
            block.Size = size;
            var center = template.position;
            center.x = 188.5f;
            floor.transform.position = center;
            if (floor.TryGetComponent(out BoxCollider box)) box.size = size;
            block.Rebuild();
        }

        private static void RaiseBottom(Transform wall)
        {
            var block = wall.GetComponent<TexelBlock>();
            const float bottom = 2f;
            float top = wall.position.y + block.Size.y / 2;
            if (top - bottom >= block.Size.y - .01f) { Debug.Log($"[Ch01FeedbackFixes] {wall.name} 已经开过"); return; }
            var size = new Vector3(block.Size.x, top - bottom, block.Size.z);
            block.Size = size;
            wall.position = new Vector3(wall.position.x, (top + bottom) / 2, wall.position.z);
            if (wall.TryGetComponent(out BoxCollider box))
            {
                box.size = size;
                EditorUtility.SetDirty(box);
            }
            block.Rebuild();
            EditorUtility.SetDirty(block);
            EditorUtility.SetDirty(wall);
            Debug.Log($"[Ch01FeedbackFixes] {wall.name} 底下开门：改为 y {bottom}…{top}");
        }

        private static void HintLight(Scene scene)
        {
            var lighting = scene.GetRootGameObjects().First(g => g.name == "[Lighting]").transform;
            var group = lighting.Find("EntranceHints") ?? new GameObject("EntranceHints").transform;
            group.SetParent(lighting, false);
            foreach (string name in new[] { "Hint_I_L11", "Hint_I_L16" })
                if (group.Find(name) is { } old) UnityEngine.Object.DestroyImmediate(old.gameObject);
            // 小平台由房屋生成器造：第一次开洞口时还没有，生成后再跑一次
            var ledge = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).FirstOrDefault(t => t.name == "Ledge_House_08_I_L16_Out");
            if (!ledge) { Debug.LogWarning("[Ch01FeedbackFixes] 还没有 Ledge_House_08_I_L16_Out，重新生成房屋后再跑一次"); return; }
            var go = new GameObject("Hint_I_L16");
            go.transform.SetParent(group, false);
            // 石托外侧斜上方、靠镜头一侧：照亮石托顶面和朝街的阶梯
            go.transform.position = ledge.position + new Vector3(-.35f, .55f, -.6f);
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = LampColor;
            light.intensity = HintIntensity;
            light.range = HintRange;
            light.shadows = LightShadows.None;
        }

        private static void AddGirlLine()
        {
            var collection = LocalizationEditorSettings.GetStringTableCollection("Dialogue") ?? throw new InvalidOperationException("[Ch01FeedbackFixes] 没有 Dialogue 字符串表");
            foreach (var table in collection.StringTables)
            {
                if (table.GetEntry(GirlKey) == null) table.AddEntry(GirlKey, "......");
                EditorUtility.SetDirty(table);
            }
            EditorUtility.SetDirty(collection.SharedData);

            var timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(T1Path) ?? throw new InvalidOperationException("[Ch01FeedbackFixes] 缺少 " + T1Path);
            var dialogue = timeline.GetOutputTracks().OfType<DialogueTrack>().First();
            var lines = dialogue.GetClips().OrderBy(c => c.start).ToList();
            if (lines.Any(c => c.displayName == GirlKey)) return;
            int i = lines.FindIndex(c => c.displayName == AfterKey);
            if (i < 0 || i + 1 >= lines.Count) throw new InvalidOperationException("[Ch01FeedbackFixes] T1 里找不到 " + AfterKey);
            var after = lines[i];
            double gap = lines[i + 1].start - after.end, start = after.end + gap, shift = after.duration + gap;
            // 插入点之后的片段顺延；跨过插入点的（锁定操作、镜头）拉长
            foreach (var track in timeline.GetOutputTracks())
                foreach (var clip in track.GetClips())
                {
                    if (clip.start >= start - 1e-4) clip.start += shift;
                    else if (clip.end > start) clip.duration += shift;
                }
            var added = dialogue.CreateClip<DialogueClip>();
            added.start = start;
            added.duration = after.duration;
            added.displayName = GirlKey;
            var line = (DialogueClip)added.asset;
            var source = (DialogueClip)after.asset;
            line.Line = new LocalizedString("Dialogue", GirlKey);
            line.Style = source.Style;
            line.Offset = source.Offset;
            line.Fade = source.Fade;
            EditorUtility.SetDirty(timeline);
            Debug.Log($"[Ch01FeedbackFixes] T1 在 {start:0.00} 秒加入小女孩的\"......\"，后面顺延 {shift:0.00} 秒");
        }

        private static Transform Find(Scene scene, string name) =>
            scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).FirstOrDefault(t => t.name == name)
            ?? throw new InvalidOperationException($"[Ch01FeedbackFixes] 场景里没有 {name}");
    }
}
