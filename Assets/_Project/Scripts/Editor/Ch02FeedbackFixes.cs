using System.Linq;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using TeachersCat.Narrative;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 第 2 章 11-06 测试反馈：T3、T4 的触发区，修女的话飘在头上，老师和伞换成像素贴图，修女和老师的补光。
    /// 可重复运行；Build Ch02 Flow 重建演出后要再跑。
    /// </summary>
    public static class Ch02FeedbackFixes
    {
        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch02_Rain.unity";
        private const string TeacherTexture = "Assets/_Project/Art/Characters/Teacher/T_Teacher.png";   // 面朝左：老师从右边走来
        private const string TeacherMaterial = "Assets/_Project/Art/Characters/Teacher/M_Teacher_Lit.mat";
        private const string UmbrellaTexture = "Assets/_Project/Art/Characters/Teacher/T_Umbrella.png";
        private const string UmbrellaMaterial = "Assets/_Project/Art/Characters/Teacher/M_Umbrella.mat";
        private const string BubbleTexture = "Assets/_Project/Art/Effects/T_Bubble_Annoyed.png";
        private const string BubbleMaterial = "Assets/_Project/Art/Effects/M_Bubble_Annoyed.mat";
        private const string HeartTexture = "Assets/_Project/Art/Effects/T_Heart.png";
        private const string HeartMaterial = "Assets/_Project/Art/Effects/M_Heart.mat";
        private const float PixelsPerMeter = 32;
        private const string SpriteName = "Sprite";

        [MenuItem("Tools/TeachersCat/Apply Ch02 Feedback (11-06)")]
        private static void FromMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Apply(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        public static void Apply(Scene scene)
        {
            var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToList();
            Transform Named(string name) => all.First(t => t && t.name == name);

            // 窗户 NPC 的触发区只留窗户附近：窗前平台那一带。T3 还要猫在木棚顶那一层（y 8）及以上
            Zone(all, "Trigger_28_19", new Vector3(31, 4.9f, 0), new Vector3(37.5f, 12, 0));
            Zone(all, "Trigger_47_8", new Vector3(47, 15.5f, 0), new Vector3(54, 21, 0));
            Zone(all, "Trigger_99_12", new Vector3(94, 7.6f, 0), new Vector3(101, 15, 0));
            // T4：跳上教堂左墙的窗（地图的触发点 4，窗台 Terrain_201_16 顶面 y 9）才触发；从窗跳进去落在里面的 Platform_202_17 也算，免得跳过去不落地就错过
            Zone(all, "Trigger_201_15", new Vector3(200.9f, 7.9f, 0), new Vector3(205, 12.5f, 0));
            NunLines();
            OpeningTiming();
            StartHouse(scene, all);
            CatWet(all.Select(t => t.GetComponent<PlayerController>()).First(c => c));
            WetSlide(all);
            EndingSameLayer(all);
            EndHeart(all);
            TrunkBlocksCat(all);
            // demo：通关后回主菜单的章节选择，不进还没做完的第 3 章
            foreach (var completion in all.Where(t => t).Select(t => t.GetComponent<ChapterCompletion>()).Where(c => c))
            {
                var completionSo = new SerializedObject(completion);
                completionSo.FindProperty("_nextScene").stringValue = "MainMenu";
                completionSo.ApplyModifiedPropertiesWithoutUndo();
            }

            var nun = Named("Nun");
            var teacher = Named("Teacher");
            // 修女不再是透视目标：她一进画面教堂正面就透明了。要照到她的灯另外记在 LocalLightBake
            var focus = all.Where(t => t).Select(t => t.GetComponent<SeeThroughFocus>()).First(c => c);
            var so = new SerializedObject(focus);
            var actors = so.FindProperty("_actors");
            actors.arraySize = 1;
            actors.GetArrayElementAtIndex(0).objectReferenceValue = teacher;
            so.ApplyModifiedPropertiesWithoutUndo();

            Sprite(teacher, TeacherTexture, TeacherMaterial, new Vector3(0, 70 / PixelsPerMeter / 2 - .85f, 0));
            // 伞：提着的地方在手边，伞面盖过头顶。挂在 Teacher_Umbrella 下面，Timeline 里的位移不用改
            Sprite(Named("Teacher_Umbrella"), UmbrellaTexture, UmbrellaMaterial, new Vector3(-.2f, -.15f, .02f));

            // 烦躁气泡：不受光，黑暗里也看得清
            if (!AssetDatabase.LoadAssetAtPath<Material>(BubbleMaterial))
                AssetDatabase.CreateAsset(new Material(Shader.Find("HD2D/CutoutSprite")), BubbleMaterial);
            Sprite(Named("Bubble_Annoyed"), BubbleTexture, BubbleMaterial, new Vector3(.05f, .2f, 0));

            var lighting = Named("[Lighting]");
            var old = lighting.Find("ActorLights");
            if (old) Object.DestroyImmediate(old.gameObject);
            var lights = new GameObject("ActorLights").transform;
            lights.SetParent(lighting, false);
            AddLight(lights, "StartDoor_Lamp", new Vector3(4.5f, 2.6f, -2.6f), new Color(1, .78f, .5f), 1.6f, 4);
            AddLight(lights, "Nun_Candles", nun.position + new Vector3(-.4f, .9f, -1.2f), new Color(1, .78f, .5f), 2.5f, 4);
            AddLight(lights, "Teacher_End", new Vector3(222.3f, 5.5f, teacher.position.z - 1.2f), new Color(.85f, .9f, 1), 1.6f, 4.5f);

            var bake = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<LocalLightBake>(true)).FirstOrDefault();
            if (bake)
            {
                var bakeSo = new SerializedObject(bake);
                var lit = bakeSo.FindProperty("_alsoLit");
                lit.arraySize = 1;
                lit.GetArrayElementAtIndex(0).objectReferenceValue = nun;
                bakeSo.ApplyModifiedPropertiesWithoutUndo();
            }
            Debug.Log("[Ch02FeedbackFixes] 完成");
        }

        private static void Zone(System.Collections.Generic.List<Transform> all, string prefix, Vector3 min, Vector3 max)
        {
            var point = all.First(t => t.name.StartsWith(prefix) && t.GetComponent<ChapterTrigger>());
            var box = point.GetComponent<BoxCollider>();
            float z = point.position.z;
            var bounds = new Bounds();
            bounds.SetMinMax(new Vector3(min.x, min.y, z - 4), new Vector3(max.x, max.y, z + 4));
            box.center = bounds.center - point.position;
            box.size = bounds.size;
            EditorUtility.SetDirty(box);
        }

        // 开场：门后的人开口 1 秒后猫才往外走，出去了门才关。和 Ch02FlowBuilder 的数字一致
        private const string DoorTrackPrefix = "DoorLeaf";
        // 猫按时间往外走时，走多远看帧率和湿滑地面，每次停的位置不同，门落下时还可能压在门口：
        // 开场先放到出生点，走到门外固定的位置就停，走的时间留足，门等猫停下再关
        private const double WalkStart = 7.5, WalkEnd = 8.5;
        /// <summary>开场关门的时刻（Setup Audio 在这里放关门声）。</summary>
        internal const double Slam = 8.5;
        private const float StartX = 2.9f, WalkStopX = 5.4f;

        // 开局猫在小屋里（门后面、被正面墙挡住），男人说话后才走出来，然后门关上。
        // 门扇开着和关着是两个模型（Ch02AlleyBuilder.StartDoor），Timeline 在关门那一刻切换；Door_Start 不再显示，只带着碰撞落下来，猫回不去
        private static void StartHouse(Scene scene, System.Collections.Generic.List<Transform> all)
        {
            Transform Named(string name) => all.First(t => t && t.name == name);
            var path = all.Where(t => t).Select(t => t.GetComponent<GameplayPath>()).First(p => p && p.name == "P1");
            var inside = path.Evaluate(path.Project(new Vector3(StartX, 0, 0)));
            var spawn = Named("PlayerSpawn");
            spawn.position = new Vector3(inside.x, spawn.position.y, inside.z);
            var player = all.Where(t => t).Select(t => t.GetComponent<PlayerController>()).First(c => c).transform;
            player.position = new Vector3(inside.x, player.position.y, inside.z);

            var door = Named("Door_Start");
            door.GetComponent<MeshRenderer>().enabled = false;
            if (!door.TryGetComponent<BoxCollider>(out var box)) box = door.gameObject.AddComponent<BoxCollider>();
            box.size = new Vector3(.2f, 3, 2);
            var open = Named("StartDoor_Open").gameObject;
            var closed = Named("StartDoor_Closed").gameObject;
            open.SetActive(true);
            closed.SetActive(false);

            var director = all.Where(t => t).Select(t => t.GetComponent<UnityEngine.Playables.PlayableDirector>())
                .First(d => d && d.playableAsset is TimelineAsset t && t.name.Contains("Opening"));
            var timeline = (TimelineAsset)director.playableAsset;
            foreach (var track in timeline.GetOutputTracks().Where(t => t.name.StartsWith(DoorTrackPrefix)).ToList())
                timeline.DeleteTrack(track);
            void Leaf(string name, GameObject target, double start, double duration, ActivationTrack.PostPlaybackState after)
            {
                var track = timeline.CreateTrack<ActivationTrack>(null, DoorTrackPrefix + name);
                track.postPlaybackState = after;
                var clip = track.CreateDefaultClip();
                clip.start = start;
                clip.duration = duration;
                director.SetGenericBinding(track, target);
            }
            Leaf("Open", open, 0, Slam, ActivationTrack.PostPlaybackState.Inactive);
            Leaf("Closed", closed, Slam, 11 - Slam, ActivationTrack.PostPlaybackState.Active);
            EditorUtility.SetDirty(timeline);
            EditorUtility.SetDirty(director);
        }

        private static void OpeningTiming()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:TimelineAsset", new[] { "Assets/_Project/Timelines/Ch02" }))
            {
                var timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(AssetDatabase.GUIDToAssetPath(guid));
                if (!timeline.name.Contains("Opening")) continue;
                foreach (var track in timeline.GetOutputTracks())
                {
                    var clips = track.GetClips().OrderBy(c => c.start).ToList();
                    if (track is PlayerCutsceneTrack && clips.Count == 3)
                    {
                        (clips[0].start, clips[0].duration) = (0, WalkStart);
                        (clips[1].start, clips[1].duration) = (WalkStart, WalkEnd - WalkStart);
                        (clips[2].start, clips[2].duration) = (WalkEnd, 11 - WalkEnd);
                        var stand = (PlayerCutsceneClip)clips[0].asset;
                        stand.Place = true;
                        stand.PlaceX = StartX;
                        var walk = (PlayerCutsceneClip)clips[1].asset;
                        walk.Move = 1;
                        walk.Stop = true;
                        walk.StopX = WalkStopX;
                        EditorUtility.SetDirty(stand);
                        EditorUtility.SetDirty(walk);
                    }
                    else if (track is TransformMoveTrack && clips.Count == 1) clips[0].start = Slam;
                    else if (track.name.StartsWith(DoorTrackPrefix)) continue;
                    else if (track is ActivationTrack && clips.Count == 1) (clips[0].start, clips[0].duration) = (Slam + .6, 11 - Slam - .6);
                    else if (track is CameraFocusTrack && clips.Count == 1) clips[0].duration = 11.3;
                    else if (track is DialogueTrack)
                    {
                        foreach (var clip in clips)
                            if (clip.displayName == "ch02.opening.door") clip.start = 6.5;
                    }
                }
                EditorUtility.SetDirty(timeline);
            }
        }

        // 猫淋湿：CatWetness + 滴水，M_Cat 响应湿度（只有挂了 CatWetness 的章节才有湿度）
        // 湿滑多滑 1 格：猫的步长按 GameConfig 的走路速度算减速度
        private static void WetSlide(System.Collections.Generic.List<Transform> all)
        {
            var surface = all.Where(t => t).Select(t => t.GetComponent<WorldSurface>()).First(s => s);
            var director = all.Where(t => t).Select(t => t.GetComponent<ChapterDirector>()).First(d => d);
            var config = new SerializedObject(director).FindProperty("_gameConfig").objectReferenceValue;
            float walkSpeed = new SerializedObject(config).FindProperty("_walkSpeed").floatValue;
            surface.Deceleration = GroundSurfaceMotion.WetDeceleration(walkSpeed, Ch02FlowBuilder.SlideDistance, Time.fixedDeltaTime);
            EditorUtility.SetDirty(surface);
        }

        // 结尾老师走来蹲下：原来比猫靠后 0.9 米（演出人物那一层），和猫看着不在一处。放到猫那条路线上，只往后 5 厘米免得和猫的贴图打架。
        // 湿滑多滑到 1 米后，猫出门淋雨和最后贴近老师的两段自动行走缩短，免得滑下门口台阶或越过老师
        private const float EndActorBehind = .05f;
        // 门口平地 x 220–222（y 3），教堂的门在 x 218–219：猫往回走到 220.3 停，湿地再滑 1 米进门里；老师走到 221.3 蹲下
        // 11-07 第二次：猫往回走到门里 219.3 立刻站住（不再靠湿地滑，位置每次一样），原地转身朝外、不再走动；
        // 老师蹲下后猫走到老师怀里（x 221.1，老师在 221.3），摸头的手跟着往后挪
        // 11-07 第三次：猫只跑到老师面前（x 220.3）站住，两张贴图不重叠
        private const float ShelterStopX = 219.3f, TeacherOldX = 222.3f, TeacherNearX = 221.3f, ArmsX = 220.3f;
        private const double WaitStart = 2.41, ToArmsStart = 8, ToArmsEnd = 8.6;
        private static void EndingSameLayer(System.Collections.Generic.List<Transform> all)
        {
            var path = all.Where(t => t).Select(t => t.GetComponent<GameplayPath>()).First(p => p && p.name == "P1");
            float z = path.Evaluate(path.Project(new Vector3(222.3f, 0, 0))).z + EndActorBehind;
            var movers = new System.Collections.Generic.HashSet<string> { "Teacher", "Teacher_Umbrella" };
            foreach (var t in all.Where(t => t && movers.Contains(t.name)))
            {
                t.position = new Vector3(t.position.x, t.position.y, z);
                EditorUtility.SetDirty(t);
            }
            var director = all.Where(t => t).Select(t => t.GetComponent<UnityEngine.Playables.PlayableDirector>())
                .First(d => d && d.playableAsset is TimelineAsset a && a.name.Contains("Ch02_End"));
            var timeline = (TimelineAsset)director.playableAsset;
            foreach (var track in timeline.GetOutputTracks())
            {
                if (track is TransformMoveTrack && director.GetGenericBinding(track) is Transform bound && movers.Contains(bound.name))
                    foreach (var clip in track.GetClips())
                    {
                        var move = (TransformMoveClip)clip.asset;
                        move.From.z = z;
                        move.To.z = z;
                        // 猫退到门里躲雨，老师走到门口蹲下（原来停在 x 222.3）
                        if (Mathf.Abs(move.From.x - TeacherOldX) < .05f) move.From.x = TeacherNearX;
                        if (Mathf.Abs(move.To.x - TeacherOldX) < .05f) move.To.x = TeacherNearX;
                        EditorUtility.SetDirty(move);
                    }
                if (track is PlayerCutsceneTrack)
                {
                    var clips = track.GetClips().OrderBy(c => c.start).ToList();
                    if (clips.Count < 6) continue;
                    // 策划 11-07：淋到雨后跑回雨淋不到的门里，再回头看门外。原来只往回走 0.2 秒、一直朝左
                    var nudge = clips.First(c => System.Math.Abs(c.start - 8) < .01);
                    var rest = clips.OrderByDescending(c => c.end).First();
                    var wait = clips.FirstOrDefault(c => System.Math.Abs(c.start - WaitStart) < .01);
                    if (wait == null)
                    {
                        wait = track.CreateClip<PlayerCutsceneClip>();
                        wait.displayName = "Lock";
                    }
                    (clips[0].start, clips[0].duration) = (0, .12);
                    (clips[1].start, clips[1].duration) = (.12, 1.33);
                    var back = (PlayerCutsceneClip)clips[2].asset;
                    (clips[2].start, clips[2].duration) = (1.45, .9);
                    back.Move = -1;
                    back.Stop = true;
                    back.StopX = ShelterStopX;
                    back.StopDead = true;
                    var turn = (PlayerCutsceneClip)clips[3].asset;
                    (clips[3].start, clips[3].duration) = (2.35, WaitStart - 2.35);
                    turn.Move = 0;
                    turn.Face = 1;
                    turn.Stop = false;
                    (wait.start, wait.duration) = (WaitStart, 8 - WaitStart);
                    ((PlayerCutsceneClip)wait.asset).Move = 0;
                    var arms = (PlayerCutsceneClip)nudge.asset;
                    (nudge.start, nudge.duration) = (ToArmsStart, ToArmsEnd - ToArmsStart);
                    arms.Move = 1;
                    arms.Stop = true;
                    arms.StopX = ArmsX;
                    arms.StopDead = true;
                    EditorUtility.SetDirty(arms);
                    double end = rest.end;
                    (rest.start, rest.duration) = (ToArmsEnd, end - ToArmsEnd);
                    EditorUtility.SetDirty(back);
                    EditorUtility.SetDirty(turn);
                    EditorUtility.SetDirty(wait.asset);
                }
            }
            // 用户 11-07：摸头的手只有黑色占位方块，去掉（轨道和物体都删），猫头上改冒爱心（EndHeart）
            foreach (var track in timeline.GetOutputTracks().OfType<ActivationTrack>()
                         .Where(t => director.GetGenericBinding(t) is GameObject g && g && g.name.StartsWith("Hand_")).ToList())
                timeline.DeleteTrack(track);
            foreach (var hand in all.Where(t => t && t.name.StartsWith("Hand_")).ToList()) Object.DestroyImmediate(hand.gameObject);
            EditorUtility.SetDirty(timeline);
        }

        // 用户 11-07：结尾猫蹭老师时头上冒一颗爱心（不带气泡），蹭到之后到黑屏前显示。和烦躁气泡一样挂在猫身上、不受光
        private const string HeartName = "Heart_Love";
        private const double HeartStart = 8.8, HeartEnd = 10.5;
        private static void EndHeart(System.Collections.Generic.List<Transform> all)
        {
            var player = all.Where(t => t).Select(t => t.GetComponent<PlayerController>()).First(c => c).transform;
            var heart = player.Find(HeartName);
            if (!heart)
            {
                heart = new GameObject(HeartName).transform;
                heart.SetParent(player, false);
            }
            heart.localPosition = new Vector3(.1f, 1.1f, 0);
            if (!AssetDatabase.LoadAssetAtPath<Material>(HeartMaterial))
                AssetDatabase.CreateAsset(new Material(Shader.Find("HD2D/CutoutSprite")), HeartMaterial);
            Sprite(heart, HeartTexture, HeartMaterial, Vector3.zero);
            heart.gameObject.SetActive(false);

            var director = all.Where(t => t).Select(t => t.GetComponent<UnityEngine.Playables.PlayableDirector>())
                .First(d => d && d.playableAsset is TimelineAsset a && a.name.Contains("Ch02_End"));
            var timeline = (TimelineAsset)director.playableAsset;
            string trackName = $"Active {HeartName}";
            foreach (var old in timeline.GetOutputTracks().Where(t => t.name == trackName).ToList()) timeline.DeleteTrack(old);
            var track = timeline.CreateTrack<ActivationTrack>(null, trackName);
            track.postPlaybackState = ActivationTrack.PostPlaybackState.Revert;
            director.SetGenericBinding(track, heart.gameObject);
            var clip = track.CreateDefaultClip();
            clip.start = HeartStart;
            clip.duration = HeartEnd - HeartStart;
            EditorUtility.SetDirty(timeline);
            EditorUtility.SetDirty(director);
        }

        // 策划 11-07：F 大树的树干只在挡住猫的时候半透明。原来树干和叶子一起用 F 的透视范围，猫到树干左右 1.5 米整棵树都透。
        // 树干换回不跟房屋透视的材质，改成一个不属于任何房屋的洞口：猫在树干后面（镜头看过去被树干盖住）时，树干那一块按洞口透
        private const string TrunkSuffix = "~Trunk", TrunkTag = "_TrunkBlock";
        private static void TrunkBlocksCat(System.Collections.Generic.List<Transform> all)
        {
            var tree = all.First(t => t && t.name.StartsWith("F ") && t.parent && t.parent.name == "House2");
            var trunks = tree.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name.EndsWith(TrunkSuffix)).ToList();
            if (trunks.Count == 0) { Debug.LogWarning("[Ch02FeedbackFixes] F 大树没有拆出的树干"); return; }
            // 树干网格里有几根分开的树干（大树三段收分的主干、旁边一根细的）：按左右挨着的分组，每组一个洞口
            var parts = new System.Collections.Generic.List<Bounds>();
            foreach (var r in trunks)
            {
                r.sharedMaterials = r.sharedMaterials.Select(TrunkMaterial).ToArray();
                EditorUtility.SetDirty(r);
                parts.AddRange(Pieces(r));
            }
            var groups = new System.Collections.Generic.List<Bounds>();
            foreach (var part in parts.OrderBy(p => p.min.x))
            {
                if (groups.Count > 0 && part.min.x <= groups[^1].max.x + .5f) { var g = groups[^1]; g.Encapsulate(part); groups[^1] = g; }
                else groups.Add(part);
            }
            var focus = all.Where(t => t).Select(t => t.GetComponent<SeeThroughFocus>()).First(c => c);
            var so = new SerializedObject(focus);
            var list = so.FindProperty("_openings");
            for (int i = list.arraySize - 1; i >= 0; i--)
                if (list.GetArrayElementAtIndex(i).FindPropertyRelative("House").intValue <= TrunkHouse) list.DeleteArrayElementAtIndex(i);
            foreach (var g in groups)
            {
                // 猫在这根树干左右范围里、并且在树干正面之后（镜头看过去被它盖住）才透
                var sill = new Bounds();
                sill.SetMinMax(new Vector3(g.min.x - .3f, g.min.y - .5f, g.min.z + .05f), new Vector3(g.max.x + .3f, g.max.y + 1, g.max.z + 4));
                list.arraySize++;
                var item = list.GetArrayElementAtIndex(list.arraySize - 1);
                item.FindPropertyRelative("Box").boundsValue = new Bounds();
                item.FindPropertyRelative("Stand").boundsValue = new Bounds();
                item.FindPropertyRelative("Sill").boundsValue = sill;
                var mounted = item.FindPropertyRelative("Mounted");
                mounted.arraySize = 1;
                var box = g;
                box.Expand(.02f);
                mounted.GetArrayElementAtIndex(0).boundsValue = box;
                item.FindPropertyRelative("House").intValue = TrunkHouse;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log($"[Ch02FeedbackFixes] F 树干 {groups.Count} 根：" + string.Join("；", groups.Select(g => $"x {g.min.x:F1}–{g.max.x:F1} z {g.min.z:F2}–{g.max.z:F2}")));
        }

        // -2 起：不属于任何房屋，只让 Mounted 透；重跑时按它找到上次加的
        private const int TrunkHouse = -2;

        // 网格里连在一起的几块（共用位置的顶点算连着），各自的世界包围盒
        private static System.Collections.Generic.IEnumerable<Bounds> Pieces(MeshRenderer renderer)
        {
            var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            var v = mesh.vertices;
            var tri = mesh.triangles;
            var parent = Enumerable.Range(0, v.Length).ToArray();
            int Root(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
            var byPosition = new System.Collections.Generic.Dictionary<Vector3, int>();
            for (int i = 0; i < v.Length; i++)
            {
                if (byPosition.TryGetValue(v[i], out int other)) parent[Root(i)] = Root(other);
                else byPosition[v[i]] = i;
            }
            for (int i = 0; i < tri.Length; i += 3)
            {
                parent[Root(tri[i + 1])] = Root(tri[i]);
                parent[Root(tri[i + 2])] = Root(tri[i]);
            }
            foreach (var group in tri.Distinct().GroupBy(Root))
            {
                var b = new Bounds(renderer.transform.TransformPoint(v[group.First()]), Vector3.zero);
                foreach (int i in group) b.Encapsulate(renderer.transform.TransformPoint(v[i]));
                yield return b;
            }
        }

        private static Material TrunkMaterial(Material material)
        {
            if (!material || material.name.EndsWith(TrunkTag)) return material;
            string baseName = material.name.Replace("_SeeThrough_F", "");
            string dir = System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(material)).Replace('\\', '/');
            string path = $"{dir}/{baseName}{TrunkTag}.mat";
            var variant = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!variant)
            {
                variant = new Material(material);
                AssetDatabase.CreateAsset(variant, path);
            }
            variant.CopyPropertiesFromMaterial(material);
            variant.SetFloat("_SeeThrough", 0);
            EditorUtility.SetDirty(variant);
            return variant;
        }

        private static void CatWet(PlayerController player)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Rendering/Materials/M_Cat.mat");
            material.SetFloat("_WetResponse", 1);
            EditorUtility.SetDirty(material);

            var cat = player.gameObject;
            var wet = cat.GetComponent<CatWetness>() ?? cat.AddComponent<CatWetness>();
            var old = player.transform.Find("WetDrips");
            if (old) Object.DestroyImmediate(old.gameObject);
            var go = new GameObject("WetDrips");
            go.transform.SetParent(player.transform, false);
            go.transform.localPosition = new Vector3(0, .35f, 0);
            var drips = go.AddComponent<ParticleSystem>();
            drips.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = drips.main;
            main.startLifetime = .4f;
            main.startSpeed = 0;
            // 水滴也是暗淡的细条：1 × 4 美术像素
            main.startSize3D = true;
            main.startSizeX = 1f / PixelsPerMeter;
            main.startSizeY = 4f / PixelsPerMeter;
            main.startSizeZ = 1f / PixelsPerMeter;
            main.gravityModifier = .9f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 24;
            var emission = drips.emission;
            emission.rateOverTime = 0;
            var shape = drips.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(.55f, .35f, .02f);
            var renderer = drips.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            const string dripPath = "Assets/_Project/Art/Effects/M_WetDrip.mat";
            var drip = AssetDatabase.LoadAssetAtPath<Material>(dripPath);
            if (!drip)
            {
                drip = new Material(Shader.Find("HD2D/CutoutSprite"));
                AssetDatabase.CreateAsset(drip, dripPath);
            }
            drip.SetTexture("_BaseMap", Texture2D.whiteTexture);
            drip.SetColor("_BaseColor", new Color(.17f, .2f, .26f, 1));
            EditorUtility.SetDirty(drip);
            renderer.sharedMaterial = drip;

            var so = new SerializedObject(wet);
            so.FindProperty("_drips").objectReferenceValue = drips;
            so.FindProperty("_dripRate").floatValue = 10;
            so.FindProperty("_roofMask").intValue = player.gameObject.layer == 0 ? ~0 : ~(1 << player.gameObject.layer);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void NunLines()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:TimelineAsset", new[] { "Assets/_Project/Timelines/Ch02" }))
            {
                var timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(AssetDatabase.GUIDToAssetPath(guid));
                foreach (var track in timeline.GetOutputTracks())
                {
                    if (track is not DialogueTrack) continue;
                    foreach (var clip in track.GetClips())
                    {
                        if (!clip.displayName.StartsWith("ch02.t4.") || clip.asset is not DialogueClip line) continue;
                        line.Style = DialogueStyle.Floating;
                        line.Portrait = null;
                        line.Offset = new Vector3(0, 1.3f, 0);   // 修女中心往上：头顶再高一点
                        EditorUtility.SetDirty(line);
                    }
                }
            }
        }

        // 占位方块换成贴图：物体本身不动（Timeline 的位移和显示都在它身上），贴图放到子物体上
        private static void Sprite(Transform actor, string texturePath, string materialPath, Vector3 offset)
        {
            if (actor.TryGetComponent(out TexelBlock block)) Object.DestroyImmediate(block);
            if (actor.TryGetComponent(out MeshRenderer oldRenderer)) Object.DestroyImmediate(oldRenderer);
            if (actor.TryGetComponent(out MeshFilter oldFilter)) Object.DestroyImmediate(oldFilter);
            if (actor.TryGetComponent(out BoxCollider oldBox)) Object.DestroyImmediate(oldBox);

            var importer = (TextureImporter)AssetImporter.GetAtPath(texturePath);
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (!material)
            {
                material = new Material(Shader.Find("HD2D/SpriteLit"));
                AssetDatabase.CreateAsset(material, materialPath);
            }
            material.SetTexture("_BaseMap", texture);
            EditorUtility.SetDirty(material);

            var sprite = actor.Find(SpriteName);
            if (!sprite)
            {
                sprite = new GameObject(SpriteName, typeof(MeshFilter), typeof(MeshRenderer)).transform;
                sprite.SetParent(actor, false);
            }
            sprite.localPosition = offset;
            sprite.localScale = new Vector3(texture.width / PixelsPerMeter, texture.height / PixelsPerMeter, 1);
            sprite.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var renderer = sprite.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            EditorUtility.SetDirty(actor.gameObject);
        }

        private static void AddLight(Transform parent, string name, Vector3 position, Color color, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
        }
    }
}
