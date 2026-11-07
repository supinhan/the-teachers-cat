using System.Linq;
using TeachersCat.Narrative;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Timeline;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 第 1 章开场的钢琴 CG（菜单 Tools/TeachersCat/Apply Ch01 Opening CG，可重复运行）：占位图换成钢琴与信封的画（2000 × 1125），
    /// 原来一张图渐入渐出，改成运镜——从左上顺着光拍到琴键（光里飘着浮尘），从右边慢慢移到信封、推近，最后全景 2 秒。
    /// 后面的片段整体往后挪。重跑 Build Ch01 Flow / Rebuild Ch01 Opening 后要再跑，然后跑 Setup Audio（开场音效按新的时间放）。
    /// </summary>
    public static class Ch01OpeningCg
    {
        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity";
        private const string PianoPath = "Assets/_Project/Art/CG/Ch01/T_CG_Ch01_Piano.png";
        private const string SecondTrack = "CG Piano B";

        // 镜头（原图像素的取景框，只用左上角和宽）：开场黑场 2 秒后开始
        private const double Start = 2;
        private static readonly Shot[] Shots =
        {
            // 从左上沿着光拍到琴键左边亮的那段，光里有浮尘；取景框右边停在 x 700，信封（x 730 起）不进画面
            new(Start, 5.6, new Rect(0, 0, 700, 0), new Rect(100, 380, 600, 0), 1.2f, .8f, 70, false),
            // 从右边的琴键慢慢移到信封
            new(Start + 4.8, 5.2, new Rect(1100, 560, 900, 0), new Rect(560, 430, 900, 0), .8f, 0, 25, true),
            // 推近信封
            new(Start + 10.0, 3.0, new Rect(560, 430, 900, 0), new Rect(790, 520, 420, 0), 0, .6f, 0, true),
            // 全景约 2 秒
            new(Start + 12.4, 3.4, new Rect(0, 0, 2000, 0), new Rect(0, 0, 2000, 0), .6f, .9f, 40, false),
        };

        // 光从左上照到琴键：浮尘带（原图像素）
        private static readonly LayerDust Beam = new() { From = new Vector2(150, 0), To = new Vector2(1050, 820), Width = 420 };

        private readonly struct Shot
        {
            public readonly double Start, Duration;
            public readonly Rect From, To;
            public readonly float FadeIn, FadeOut;
            public readonly int Dust;
            public readonly bool OnSecond;

            public Shot(double start, double duration, Rect from, Rect to, float fadeIn, float fadeOut, int dust, bool onSecond)
            {
                Start = start; Duration = duration; From = from; To = to; FadeIn = fadeIn; FadeOut = fadeOut; Dust = dust; OnSecond = onSecond;
            }
        }

        /// <summary>运镜最后一个镜头结束的时刻（Setup Audio 在这之后放吱呀声）。</summary>
        public static double End => Shots.Max(s => s.Start + s.Duration);

        // 起点左边看不见的墙原来在 x -14.5，猫往左两步就撞上；挪到墓园草地尽头。路径比它短时猫走到路径头就停，墙放在路径头外面
        private const float GraveyardEndX = -60f;
        private static void MoveStartWall(UnityEngine.SceneManagement.Scene scene)
        {
            var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToList();
            var wall = all.FirstOrDefault(t => t.name == "Start_Wall");
            var path = all.Select(t => t.GetComponent<TeachersCat.Core.GameplayPath>()).FirstOrDefault(p => p && p.name == "P1");
            if (!wall || !path) { Debug.LogWarning("[Ch01OpeningCg] 没找到 Start_Wall 或 P1"); return; }
            float pathStart = Mathf.Min(path.Evaluate(0).x, path.Evaluate(path.Length).x);
            float x = Mathf.Max(GraveyardEndX, pathStart - .8f);
            wall.position = new Vector3(x, wall.position.y, wall.position.z);
            EditorUtility.SetDirty(wall);
            var floor = Physics.Raycast(new Vector3(x + 1, 3, path.Evaluate(0).z), Vector3.down, 6) ? "有" : "没有";
            Debug.Log($"[Ch01OpeningCg] Start_Wall 挪到 x {x:F1}（路径从 x {pathStart:F1} 起，墙边{floor}地面）");
        }

        [MenuItem("Tools/TeachersCat/Apply Ch01 Opening CG")]
        public static void Apply()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var piano = AssetDatabase.LoadAssetAtPath<Texture2D>(PianoPath);
            var director = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<UnityEngine.Playables.PlayableDirector>(true))
                .First(d => d.playableAsset is TimelineAsset t && t.name.Contains("Ch01_Opening"));
            var timeline = (TimelineAsset)director.playableAsset;
            var layerTracks = timeline.GetOutputTracks().OfType<ScreenLayerTrack>().ToList();
            var old = layerTracks.SelectMany(t => t.GetClips().Select(c => (Track: t, Clip: c)))
                .Where(x => x.Clip.asset is ScreenLayerClip l && l.Image == piano).ToList();
            if (old.Count == 0) { Debug.LogWarning("[Ch01OpeningCg] 开场里没有钢琴 CG 的片段"); return; }

            // 已经换过的也一样：按这次的镜头和上次结束时刻的差值挪后面的片段
            double oldEnd = old.Max(x => x.Clip.end);
            var main = old[0].Track;
            var overlay = director.GetGenericBinding(main);
            foreach (var x in old) x.Track.DeleteClip(x.Clip);
            var second = layerTracks.FirstOrDefault(t => t.name == SecondTrack);
            if (second == null)
            {
                second = timeline.CreateTrack<ScreenLayerTrack>(null, SecondTrack);
                director.SetGenericBinding(second, overlay);
            }

            if (System.Math.Abs(End - oldEnd) > .001)
            {
                double delta = End - oldEnd;
                foreach (var track in timeline.GetOutputTracks())
                {
                    if (track == second) continue;
                    foreach (var clip in track.GetClips())
                    {
                        if (clip.start >= oldEnd - .001) clip.start += delta;
                        else if (clip.end > oldEnd + .001) clip.duration += delta;
                    }
                }
                Debug.Log($"[Ch01OpeningCg] 钢琴 CG 由 {oldEnd:F1} 秒结束改为 {End:F1} 秒，后面的片段往后挪 {delta:F1} 秒");
            }

            foreach (var shot in Shots)
            {
                var clip = (shot.OnSecond ? second : main).CreateClip<ScreenLayerClip>();
                clip.start = shot.Start;
                clip.duration = shot.Duration;
                clip.displayName = "T_CG_Ch01_Piano";
                var layer = (ScreenLayerClip)clip.asset;
                layer.Image = piano;
                layer.Camera = true;
                layer.ViewFrom = shot.From;
                layer.ViewTo = shot.To;
                layer.FadeIn = shot.FadeIn;
                layer.FadeOut = shot.FadeOut;
                layer.Order = 0;
                var dust = Beam;
                dust.Count = shot.Dust;
                layer.Dust = dust;
                EditorUtility.SetDirty(layer);
            }
            EditorUtility.SetDirty(timeline);
            EditorUtility.SetDirty(director);
            MoveStartWall(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }
    }
}
