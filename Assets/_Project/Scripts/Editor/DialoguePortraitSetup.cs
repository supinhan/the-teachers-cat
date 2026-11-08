using System.Collections.Generic;
using System.Linq;
using TeachersCat.Narrative;
using UnityEditor;
using UnityEngine;
using UnityEngine.Timeline;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 给各章对话片段配说话者半身像（按字符串键），并把每句对话的时长统一成 LineSeconds。只改 Timeline 资源，可重复运行；重建流程后要再跑一次（Build 会自动跑）。
    /// 目前只有 3 个龙套、修女和老师的贴图，路人先复用龙套。窗内的声音（FloatingLines）不配贴图，改成浮现在窗户上方的文字。
    /// </summary>
    public static class DialoguePortraitSetup
    {
        private const string Dir = "Assets/_Project/Art/UI/Portraits";
        private const double LineSeconds = 2.5;
        private const string Girl = "Girl", Woman = "Woman", Man = "Man", Nun = "Nun", Teacher = "Teacher";

        private static readonly Dictionary<string, string> Speakers = new()
        {
            // 11-06 测试反馈：开场龙套的话改为浮在 CG 里说话人头顶（CanvasFloating，不配贴图）；T1 为男、男、小女孩、女、女
            ["ch01.t1.01"] = Man, ["ch01.t1.02"] = Man, ["ch01.t1.05"] = Girl, ["ch01.t1.03"] = Woman, ["ch01.t1.04"] = Woman,
            ["ch01.t8.01"] = Teacher, ["ch01.t8.02"] = Teacher,
            ["ch02.t4.01"] = Nun, ["ch02.t4.02"] = Nun, ["ch02.t4.03"] = Nun, ["ch02.t4.04"] = Nun,
        };

        private static readonly HashSet<string> FloatingLines = new()
        {
            "ch01.t3.01", "ch01.t3.02", "ch01.t3.03", "ch01.t3.04", "ch01.t6.01", "ch01.t6.02",
            // 11-06 测试反馈：T5 巷子深处的路人不用底部立绘，话浮在背景里人影头顶
            "ch01.t5.01", "ch01.t5.02", "ch01.t5.03", "ch01.t5.04", "ch01.t5.05", "ch01.t5.06", "ch01.t5.07",
            // 11-07：第 1 章触发点 4、7 老师的话浮现在老师头顶（Ch01FeedbackFixes.AddTeacherLines）
            "ch01.t4.01", "ch01.t4.02", "ch01.t4.03", "ch01.t7.01", "ch01.t7.02",
            // 11-07 测试反馈：开场门后的人只在屋里的方向冒出文字，不用立绘
            "ch02.opening.door",
            "ch02.t1.01", "ch02.t1.02", "ch02.t2.01", "ch02.t2.02",
            "ch02.t3.01", "ch02.t3.02", "ch02.t3.03", "ch02.t3.04", "ch02.t3.05",
            // 修女的话飘在她头上，不用底部对话框
            "ch02.t4.01", "ch02.t4.02", "ch02.t4.03", "ch02.t4.04",
        };

        [MenuItem("Tools/TeachersCat/Setup Dialogue Portraits")]
        public static void Apply()
        {
            var portraits = new Dictionary<string, Texture2D>();
            foreach (string name in new[] { Girl, Woman, Man, Nun, Teacher }) portraits[name] = Load(name, name != Teacher);
            int set = 0, retimed = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:TimelineAsset", new[] { "Assets/_Project/Timelines" }))
            {
                var timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(AssetDatabase.GUIDToAssetPath(guid));
                retimed += Retime(timeline);
                foreach (var track in timeline.GetOutputTracks())
                {
                    if (track is not DialogueTrack) continue;
                    foreach (var clip in track.GetClips())
                    {
                        if (clip.asset is not DialogueClip line || line.Style is not (DialogueStyle.Overhead or DialogueStyle.Floating)) continue;
                        if (FloatingLines.Contains(clip.displayName))
                        {
                            line.Style = DialogueStyle.Floating;
                            line.Portrait = null;
                            EditorUtility.SetDirty(line);
                            continue;
                        }
                        line.Portrait = Speakers.TryGetValue(clip.displayName, out string who) ? portraits[who] : null;
                        if (line.Portrait) set++;
                        else Debug.LogWarning($"[DialoguePortraitSetup] {timeline.name} 的 {clip.displayName} 没有贴图");
                        EditorUtility.SetDirty(line);
                    }
                }
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[DialoguePortraitSetup] 配好 {set} 句对话的贴图，改了 {retimed} 句的时长");
        }

        // 把每句对话改成 LineSeconds，同时按差值挪动整条 Timeline：在这句之后开始的片段跟着移，跨过这句结尾的片段（猫锁定、镜头等）跟着伸缩
        private static int Retime(TimelineAsset timeline)
        {
            const double epsilon = 1e-4;
            var tracks = timeline.GetOutputTracks().ToList();
            var lines = tracks.OfType<DialogueTrack>().SelectMany(t => t.GetClips())
                .Where(c => c.asset is DialogueClip { Style: DialogueStyle.Overhead or DialogueStyle.Floating }).OrderBy(c => c.start).ToList();
            int changed = 0;
            foreach (var line in lines)
            {
                double delta = LineSeconds - line.duration, end = line.end;
                if (System.Math.Abs(delta) < epsilon) continue;
                foreach (var clip in tracks.SelectMany(t => t.GetClips()))
                {
                    if (clip == line) continue;
                    if (clip.start >= end - epsilon) clip.start += delta;
                    else if (clip.end >= end - epsilon) clip.duration += delta;
                }
                line.duration = LineSeconds;
                changed++;
            }
            if (changed > 0) EditorUtility.SetDirty(timeline);
            return changed;
        }

        private static Texture2D Load(string name, bool pixelArt)
        {
            string path = $"{Dir}/T_Portrait_{name}.png";
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.filterMode = pixelArt ? FilterMode.Point : FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
