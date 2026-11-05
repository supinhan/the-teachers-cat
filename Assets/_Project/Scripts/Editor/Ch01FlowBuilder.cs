using System;
using System.Collections.Generic;
using System.IO;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using TeachersCat.Narrative;
using TeachersCat.Rendering;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.Localization;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;
using UnityEngine.Timeline;
using Object = UnityEngine.Object;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 生成第一章流程（占位版）：字符串表、占位材质、墓地空地与色块、黑色方片人物、开场与 8 个触发点的 Timeline。
    /// 可重复运行：先删除上次生成的物体与 Timeline 再重建，不改动白模与其他章节。
    /// CG、音乐音效、表情气泡、猫的坐下与倚靠、可动道具、通关存档暂不实现。
    /// </summary>
    public static class Ch01FlowBuilder
    {
        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity";
        private const string TimelineDir = "Assets/_Project/Timelines/Ch01";
        private const string MaterialDir = "Assets/_Project/Rendering/Materials/Placeholders";
        private const string LocalizationDir = "Assets/_Project/Localization";
        private const string FontPath = LocalizationDir + "/Fonts/FusionPixel/FusionPixel12_zh_hans.ttf";
        private const string DialogueTable = "Dialogue";
        private const string ChaptersTable = "Chapters";
        private const string FlowRootName = "Ch01_Flow";
        private const float GraveyardLength = 60f;
        private const float ActorZ = .9f;
        private const float GhostZ = .3f;
        private const float SpeakerHeight = 1.15f;
        private const float WindowHeight = .85f;

        // 文案取自 Docs/chapter1 执行策划 1.1；当前仅显示英文（启动语言为 en），中文同步录入
        private static readonly (string table, string key, string zh, string en)[] Lines =
        {
            (ChaptersTable, "ch01.title", "葬礼", "Funeral"),
            (DialogueTable, "ch01.opening.crowd.01", "请节哀", "My condolences."),
            (DialogueTable, "ch01.opening.crowd.02", "天堂不会再有病痛了", "Heaven has no more suffering."),
            (DialogueTable, "ch01.opening.crowd.03", "她是个善良的人", "She was a kind soul."),
            (DialogueTable, "ch01.opening.crowd.04", "她在那边会过得很好的", "She'll be at peace over there."),
            (DialogueTable, "ch01.opening.sub.01", "那是...老师吗", "Is that her... Miss?"),
            (DialogueTable, "ch01.opening.sub.02", "你要去哪里呢", "Where are you off to?"),
            (DialogueTable, "ch01.opening.sub.03", "别走...", "Please don't go..."),
            (DialogueTable, "ch01.t1.01", "这是老师收养的那只小猫吧", "That's the cat she took in, right?"),
            (DialogueTable, "ch01.t1.02", "真可怜啊...", "Oh. Poor thing..."),
            (DialogueTable, "ch01.t1.03", "好像本来是一只流浪猫", "It used to be a stray, I remember."),
            (DialogueTable, "ch01.t1.04", "它应该也很舍不得...", "It must miss her so much too..."),
            (DialogueTable, "ch01.t2.01", "老师...你想去什么地方？", "Miss... where do you wanna go?"),
            (DialogueTable, "ch01.t2.02", "等等我", "Wait for me."),
            (DialogueTable, "ch01.t3.01", "你听说了吗，那个音乐老师刚去世了", "Have you heard? The music teacher just passed away."),
            (DialogueTable, "ch01.t3.02", "啊...那么年轻的人，可惜了", "Ah... such a young lady. What a shame."),
            (DialogueTable, "ch01.t3.03", "愿上帝保佑她上天堂", "God bless her. May she rest in heaven."),
            (DialogueTable, "ch01.t3.04", "她那么好的人，一定会到达天堂的", "She was so kind, definitely going to heaven."),
            (DialogueTable, "ch01.t5.01", "听说那个音乐老师的家人也赶来了", "I heard the teacher's family showed up too."),
            (DialogueTable, "ch01.t5.02", "她的家人该有多伤心呐", "How heartbroken her family must be."),
            (DialogueTable, "ch01.t5.03", "老师一直是独居，居然没人照料她", "She lived by herself all that time. No one even looked after her."),
            (DialogueTable, "ch01.t5.04", "真是可怜...", "That's so sad..."),
            (DialogueTable, "ch01.t5.05", "她是我们这里...教得最好的音乐老师", "She was... the best music teacher here."),
            (DialogueTable, "ch01.t5.06", "我还准备今年冬天把我家孩子送去学钢琴", "I was thinking of sending my kid to piano lessons this winter."),
            (DialogueTable, "ch01.t5.07", "世事无常啊", "Life is so uncertain."),
            (DialogueTable, "ch01.t6.01", "这天气越来越冷了", "Days are getting colder."),
            (DialogueTable, "ch01.t6.02", "别把宝宝冻感冒了", "Don't let the baby catch a cold."),
            (DialogueTable, "ch01.t8.01", "让我再摸一摸你吧", "Let me pet you one more time."),
            (DialogueTable, "ch01.t8.02", "我的小猫", "My little cat."),
            (DialogueTable, "ch01.t8.sub.01", "很熟悉的感觉", "Such a familiar feeling."),
            (DialogueTable, "ch01.t8.sub.02", "再见", "Goodbye."),
        };

        [MenuItem("Tools/TeachersCat/Build Ch01 Flow")]
        public static void BuildFromMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("[Ch01FlowBuilder] 请退出运行模式后再生成。");
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
        }

        /// <summary>批处理入口：-executeMethod TeachersCat.Editor.Ch01FlowBuilder.BuildBatch</summary>
        public static void BuildBatch()
        {
            try
            {
                Build();
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void Build()
        {
            EnsureLocalization();
            var materials = new Materials();
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var ctx = new Context(scene, materials);
            ctx.Clean();
            ctx.ExtendPathAndGround();
            ctx.CreateActors();
            ctx.CreateTimelines();
            Ch01TeacherSetup.Apply(scene);   // 老师的贴图和街上的路径
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("[Ch01FlowBuilder] 场景保存失败。");
            AssetDatabase.SaveAssets();
            Debug.Log("[Ch01FlowBuilder] 第一章流程已生成。");
        }

        // ---------- 字符串表 ----------

        private static void EnsureLocalization()
        {
            var settings = LocalizationEditorSettings.ActiveLocalizationSettings;
            if (!settings)
            {
                Directory.CreateDirectory(LocalizationDir);
                settings = ScriptableObject.CreateInstance<LocalizationSettings>();
                AssetDatabase.CreateAsset(settings, LocalizationDir + "/LocalizationSettings.asset");
                LocalizationEditorSettings.ActiveLocalizationSettings = settings;
            }
            foreach (string code in new[] { "zh-Hans", "en" })
            {
                var id = new LocaleIdentifier(code);
                if (LocalizationEditorSettings.GetLocale(id)) continue;
                Directory.CreateDirectory(LocalizationDir + "/Locales");
                var locale = Locale.CreateLocale(id);
                AssetDatabase.CreateAsset(locale, $"{LocalizationDir}/Locales/{code}.asset");
                LocalizationEditorSettings.AddLocale(locale);
            }
            // 当前先做英文：启动时固定选择 en；改回按系统语言时删除此选择器即可
            var selectors = settings.GetStartupLocaleSelectors();
            if (!selectors.Exists(s => s is SpecificLocaleSelector specific && specific.LocaleId.Code == "en"))
                selectors.Insert(0, new SpecificLocaleSelector { LocaleId = new LocaleIdentifier("en") });
            EditorUtility.SetDirty(settings);

            foreach (string tableName in new[] { DialogueTable, ChaptersTable })
            {
                var collection = LocalizationEditorSettings.GetStringTableCollection(tableName) ??
                    LocalizationEditorSettings.CreateStringTableCollection(tableName, LocalizationDir + "/Tables");
                foreach (var line in Lines)
                {
                    if (line.table != tableName) continue;
                    SetEntry(collection, "zh-Hans", line.key, line.zh);
                    SetEntry(collection, "en", line.key, line.en);
                }
                EditorUtility.SetDirty(collection.SharedData);
            }
        }

        private static void SetEntry(StringTableCollection collection, string code, string key, string value)
        {
            var table = collection.GetTable(new LocaleIdentifier(code)) as StringTable;
            if (!table) throw new InvalidOperationException($"[Ch01FlowBuilder] 字符串表 {collection.TableCollectionName} 缺少语言 {code}。");
            table.AddEntry(key, value);
            EditorUtility.SetDirty(table);
        }

        // ---------- 占位材质 ----------

        private sealed class Materials
        {
            public readonly Material Actor, Stone, Note, Window;

            public Materials()
            {
                Directory.CreateDirectory(MaterialDir);
                Actor = Get("M_Placeholder_Actor", Color.black, true);
                Stone = Get("M_Placeholder_Stone", new Color(.42f, .44f, .46f), false);
                Note = Get("M_Placeholder_Note", new Color(1f, .82f, .2f), false);
                Window = Get("M_Placeholder_Window", new Color(.95f, .78f, .45f), false);
            }

            // URP Unlit 纯色；人物为透明混合，供渐显渐隐
            private static Material Get(string name, Color color, bool transparent)
            {
                string path = $"{MaterialDir}/{name}.mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!material)
                {
                    var shader = Shader.Find("Universal Render Pipeline/Unlit");
                    if (!shader) throw new InvalidOperationException("[Ch01FlowBuilder] 未找到 URP Unlit 着色器。");
                    material = new Material(shader);
                    AssetDatabase.CreateAsset(material, path);
                }
                material.SetColor("_BaseColor", color);
                if (transparent)
                {
                    material.SetFloat("_Surface", 1);
                    material.SetFloat("_Blend", 0);
                    material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    material.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
                    material.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    material.SetFloat("_ZWrite", 0);
                    material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    material.SetOverrideTag("RenderType", "Transparent");
                    material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                }
                EditorUtility.SetDirty(material);
                return material;
            }
        }

        // ---------- 场景 ----------

        private sealed class Context
        {
            private readonly Scene _scene;
            private readonly Materials _materials;
            private readonly Transform _system, _paths, _collision, _gameplay, _environment, _cutscenes;
            private readonly Transform _player, _spawn;
            private readonly PlayerController _playerController;
            private readonly ChapterDirector _chapter;
            private readonly PathOrbitCamera _camera;
            private Transform _flow, _actors, _timelines;
            private DialogueOverlay _overlay;
            private readonly Dictionary<string, Transform> _named = new();
            private Vector3 _spawnPosition;

            public Context(Scene scene, Materials materials)
            {
                _scene = scene;
                _materials = materials;
                _system = Root("[System]");
                _paths = Root("[Paths]");
                _collision = Root("[Collision]");
                _gameplay = Root("[Gameplay]");
                _environment = Root("[Environment]");
                _cutscenes = Root("[Cutscenes]");
                _player = Child(_system, "Player");
                _spawn = Child(_system, "PlayerSpawn");
                _playerController = _player.GetComponent<PlayerController>();
                _camera = Child(_system, "Main Camera").GetComponent<PathOrbitCamera>();
                _chapter = Root("ChapterDirector").GetComponent<ChapterDirector>();
            }

            private Transform Root(string name)
            {
                foreach (var go in _scene.GetRootGameObjects())
                    if (go.name == name) return go.transform;
                throw new InvalidOperationException($"[Ch01FlowBuilder] 场景缺少根物体 {name}。");
            }

            private static Transform Child(Transform parent, string path) =>
                parent.Find(path) ?? throw new InvalidOperationException($"[Ch01FlowBuilder] 缺少 {parent.name}/{path}。");

            // 删除上次生成的内容；触发区组件按需重建
            public void Clean()
            {
                foreach (var t in new[] { _cutscenes.Find(FlowRootName), Child(_collision, "Terrain").Find("Graveyard_Ground"),
                             Child(_collision, "Terrain").Find("Graveyard_Tombstone"), _environment.Find("Graveyard"),
                             Child(_gameplay, "Triggers").Find("Trigger_Opening"), Child(_gameplay, "Triggers").Find("Trigger_7_Approach") })
                    if (t) Object.DestroyImmediate(t.gameObject);
                foreach (Transform trigger in Child(_gameplay, "Triggers"))
                {
                    if (trigger.TryGetComponent(out ChapterTrigger old)) Object.DestroyImmediate(old);
                    if (trigger.TryGetComponent(out BoxCollider box)) Object.DestroyImmediate(box);
                }
                if (Directory.Exists(TimelineDir)) AssetDatabase.DeleteAsset(TimelineDir);
                Directory.CreateDirectory(TimelineDir);
                AssetDatabase.Refresh();
                _flow = new GameObject(FlowRootName).transform;
                _flow.SetParent(_cutscenes, false);
                _actors = new GameObject("Actors").transform;
                _actors.SetParent(_flow, false);
                _timelines = new GameObject("Timelines").transform;
                _timelines.SetParent(_flow, false);
                var overlay = new GameObject("DialogueOverlay");
                overlay.transform.SetParent(_flow, false);
                _overlay = overlay.AddComponent<DialogueOverlay>();
                var so = new SerializedObject(_overlay);
                so.FindProperty("_font").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
                so.FindProperty("_camera").objectReferenceValue = _camera.GetComponent<Camera>();
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // 墓地：路径起点向左延伸 60 米，地面复制现有白模地块；主墓碑带碰撞，猫从墓碑上出生
            public void ExtendPathAndGround()
            {
                var path = Child(_paths, "P1");
                var container = path.GetComponent<SplineContainer>();
                var spline = container.Splines[0];
                var first = spline[0];
                first.Position = new float3(-GraveyardLength + .5f, 0, 0);
                spline.SetKnot(0, first);
                EditorUtility.SetDirty(container);
                path.GetComponent<GameplayPath>().Rebuild();

                var terrain = Child(_collision, "Terrain");
                var template = Child(terrain, "Terrain_0_47");
                var ground = Object.Instantiate(template.gameObject, terrain);
                ground.name = "Graveyard_Ground";
                SetBlock(ground, new Vector3(-GraveyardLength / 2, -1, 0), new Vector3(GraveyardLength, 2, 4));

                var tomb = Object.Instantiate(template.gameObject, terrain);
                tomb.name = "Graveyard_Tombstone";
                SetBlock(tomb, new Vector3(-38, .6f, 0), new Vector3(1.2f, 1.2f, 1));
                tomb.GetComponent<MeshRenderer>().sharedMaterial = _materials.Stone;

                var decor = new GameObject("Graveyard").transform;
                decor.SetParent(_environment, false);
                foreach (float x in new[] { -52f, -47f, -43f, -33f, -28f, -22f })
                    Block(decor, $"Tombstone_{-x:0}", new Vector3(x, .5f, 1.6f), new Vector3(.8f, 1f, .3f), _materials.Stone);

                _spawnPosition = new Vector3(-38, 1.2f, 0);
                _spawn.position = _spawnPosition;
                _player.position = _spawnPosition;
            }

            private static void SetBlock(GameObject go, Vector3 center, Vector3 size)
            {
                go.transform.position = center;
                go.GetComponent<TexelBlock>().Size = size;
                go.GetComponent<TexelBlock>().Rebuild();
                if (go.TryGetComponent(out BoxCollider box))
                {
                    box.size = size;
                    box.center = Vector3.zero;
                }
            }

            // 色块：TexelBlock 网格，无碰撞
            private static GameObject Block(Transform parent, string name, Vector3 center, Vector3 size, Material material)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.transform.position = center;
                go.AddComponent<MeshFilter>();
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var block = go.AddComponent<TexelBlock>();
                block.Size = size;
                block.Rebuild();
                return go;
            }

            // 人物：黑色方片，脚底在 feet；height 为身高
            private Transform Person(string name, Vector3 feet, float height = 1.7f, bool active = true)
            {
                var go = Block(_actors, name, feet + new Vector3(0, height / 2, 0), new Vector3(.6f, height, .1f), _materials.Actor);
                go.SetActive(active);
                _named[name] = go.transform;
                return go.transform;
            }

            private Transform Marker(string name, Vector3 position)
            {
                var go = new GameObject(name);
                go.transform.SetParent(_actors, false);
                go.transform.position = position;
                _named[name] = go.transform;
                return go.transform;
            }

            private Transform this[string name] => _named[name];

            public void CreateActors()
            {
                // 开场：墓碑前吊唁的人群（老夫妻、打伞的长发女子、牵着父母的小女孩、其他吊唁者）
                foreach (var (name, x, h) in new[]
                         {
                             ("Crowd_OldMan", -35.6f, 1.65f), ("Crowd_OldWoman", -34.9f, 1.55f), ("Crowd_UmbrellaWoman", -33.9f, 1.75f),
                             ("Crowd_Father", -31.4f, 1.8f), ("Crowd_Girl", -30.8f, 1.1f), ("Crowd_Mother", -30.2f, 1.65f),
                             ("Crowd_Mourner_A", -27.8f, 1.7f), ("Crowd_Mourner_B", -26.6f, 1.75f), ("Crowd_Mourner_C", -24.9f, 1.6f),
                         })
                    Person(name, new Vector3(x, 0, ActorZ), h);
                // 触发点 1：人群议论
                foreach (var (name, x) in new[] { ("T1_Mourner_A", 3.5f), ("T1_Mourner_B", 5.3f), ("T1_Mourner_C", 8.4f), ("T1_Mourner_D", 10.2f) })
                    Person(name, new Vector3(x, 0, ActorZ));
                // 触发点 5：前方街道的两个 NPC
                Person("T5_NPC_1", new Vector3(86.5f, 0, ActorZ));
                Person("T5_NPC_2", new Vector3(87.4f, 0, ActorZ), 1.6f);
                // 老师（灵魂）：各段演出各用一个，初始隐藏，由 Timeline 显示与渐隐
                Person("Teacher_Opening", new Vector3(-16, 0, GhostZ), 1.7f, false);
                Person("Teacher_T2", new Vector3(30, 0, GhostZ), 1.7f, false);
                Person("Teacher_T4", new Vector3(79.5f, 14, GhostZ), 1.7f, false);
                Person("Teacher_T7", new Vector3(172.5f, 10, GhostZ), 1.7f, false);
                Person("Teacher_T8", new Vector3(209.5f, 13, GhostZ), 1.7f, false);
                // 触发点 4：老师化成的音符（色块）。演出显示 Visual 后，猫碰到即吃掉并消失
                var note = new GameObject("Note_T4");
                note.transform.SetParent(_actors, false);
                note.transform.position = new Vector3(79.5f, 14.6f, 0);
                var visual = Block(note.transform, "Visual", note.transform.position, new Vector3(.5f, .5f, .1f), _materials.Note);
                visual.SetActive(false);
                var pickup = new SerializedObject(note.AddComponent<FragmentPickup>());
                pickup.FindProperty("_id").stringValue = "ch01_frag_note_t4";
                pickup.FindProperty("_visual").objectReferenceValue = visual;
                pickup.FindProperty("_player").objectReferenceValue = _player;
                pickup.FindProperty("_chapter").objectReferenceValue = _chapter;
                pickup.ApplyModifiedPropertiesWithoutUndo();
                _named["Note_T4"] = visual.transform;
                // 触发点 3、6：传出交谈的窗户（暂不做开关动画）。这里只是占位，生成房屋时
                // HouseFacadeGenerator.PlaceTalkMarkers 把它们和注视点移到真实的窗并隐藏色块；重建流程后要再生成一次房屋
                _named["Window_T3"] = Block(_actors, "Window_T3", new Vector3(56.5f, 9f, 1.9f), new Vector3(1f, 1.2f, .1f), _materials.Window).transform;
                _named["Window_T6"] = Block(_actors, "Window_T6", new Vector3(108.5f, 11.5f, 1.9f), new Vector3(1f, 1.2f, .1f), _materials.Window).transform;
                // 镜头横摇与对话时的注视点（放在路径平面上，避免镜头前后移动）
                Marker("Focus_Opening", new Vector3(-58, 1, 0));
                Marker("Focus_T1", new Vector3(6.85f, 1, 0));
                Marker("Focus_T3", new Vector3(56.5f, 8.5f, 0));
                Marker("Focus_T5", new Vector3(86.95f, 1, 0));
                Marker("Focus_T6", new Vector3(108.5f, 11f, 0));
            }

            // ---------- Timeline ----------

            private sealed class Builder
            {
                public TimelineAsset Asset;
                public PlayableDirector Director;
                private readonly Context _ctx;
                private DialogueTrack _dialogue;
                private ScreenFadeTrack _fade;
                private CameraFocusTrack _camera;
                private PlayerCutsceneTrack _player;
                private readonly Dictionary<Object, TrackAsset> _perObject = new();

                public Builder(Context ctx, string name, DirectorWrapMode wrap)
                {
                    _ctx = ctx;
                    Asset = ScriptableObject.CreateInstance<TimelineAsset>();
                    AssetDatabase.CreateAsset(Asset, $"{TimelineDir}/TL_Ch01_{name}.playable");
                    var go = new GameObject($"TL_Ch01_{name}");
                    go.transform.SetParent(ctx._timelines, false);
                    Director = go.AddComponent<PlayableDirector>();
                    go.AddComponent<DialogueLineSkipper>();
                    Director.playableAsset = Asset;
                    Director.playOnAwake = false;
                    Director.extrapolationMode = wrap;
                }

                private T Track<T>(ref T track, string name, Object binding) where T : TrackAsset, new()
                {
                    if (track) return track;
                    track = Asset.CreateTrack<T>(null, name);
                    Director.SetGenericBinding(track, binding);
                    return track;
                }

                private static TimelineClip Clip<T>(TrackAsset track, double start, double duration, out T asset) where T : PlayableAsset, new()
                {
                    var clip = track.CreateClip<T>();
                    clip.start = start;
                    clip.duration = duration;
                    asset = (T)clip.asset;
                    return clip;
                }

                private ExposedReference<Transform> Expose(Transform target)
                {
                    var reference = new ExposedReference<Transform> { exposedName = new PropertyName(GUID.Generate().ToString()) };
                    Director.SetReferenceValue(reference.exposedName, target);
                    return reference;
                }

                public void Say(double start, double duration, string key, DialogueStyle style, Transform speaker = null, float height = SpeakerHeight, string table = DialogueTable)
                {
                    Clip(Track(ref _dialogue, "Dialogue", _ctx._overlay), start, duration, out DialogueClip clip).displayName = key;
                    clip.Line = new LocalizedString(table, key);
                    clip.Style = style;
                    clip.Offset = new Vector3(0, height, 0);
                    if (speaker) clip.Speaker = Expose(speaker);
                }

                public TimelineClip Fade(double start, double duration, float from, float to)
                {
                    var timelineClip = Clip(Track(ref _fade, "Screen Fade", _ctx._overlay), start, duration, out ScreenFadeClip clip);
                    clip.From = from;
                    clip.To = to;
                    timelineClip.displayName = $"Black {from:0.#}→{to:0.#}";
                    return timelineClip;
                }

                public void Focus(double start, double duration, Transform target, float blend)
                {
                    Clip(Track(ref _camera, "Camera Focus", _ctx._camera), start, duration, out CameraFocusClip clip).displayName = target.name;
                    clip.Target = Expose(target);
                    clip.Blend = blend;
                }

                public void Player(double start, double duration, float move)
                {
                    Clip(Track(ref _player, "Player Cutscene", _ctx._playerController), start, duration, out PlayerCutsceneClip clip)
                        .displayName = move == 0 ? "Lock" : move > 0 ? "Walk →" : "Walk ←";
                    clip.Move = move;
                }

                public void Show(Transform target, double start, double duration, ActivationTrack.PostPlaybackState after)
                {
                    var track = Asset.CreateTrack<ActivationTrack>(null, $"Active {target.name}");
                    track.postPlaybackState = after;
                    Director.SetGenericBinding(track, target.gameObject);
                    var clip = track.CreateDefaultClip();
                    clip.start = start;
                    clip.duration = duration;
                }

                public void Alpha(Transform target, double start, double duration, float from, float to)
                {
                    var renderer = target.GetComponent<Renderer>();
                    if (!_perObject.TryGetValue(renderer, out var track))
                    {
                        track = Asset.CreateTrack<RendererFadeTrack>(null, $"Fade {target.name}");
                        Director.SetGenericBinding(track, renderer);
                        _perObject[renderer] = track;
                    }
                    Clip(track, start, duration, out RendererFadeClip clip).displayName = $"{from:0.#}→{to:0.#}";
                    clip.From = from;
                    clip.To = to;
                }

                public void Move(Transform target, double start, double duration, Vector3 from, Vector3 to, bool ease = true)
                {
                    if (!_perObject.TryGetValue(target, out var track))
                    {
                        track = Asset.CreateTrack<TransformMoveTrack>(null, $"Move {target.name}");
                        Director.SetGenericBinding(track, target);
                        _perObject[target] = track;
                    }
                    Clip(track, start, duration, out TransformMoveClip clip).displayName = "Move";
                    clip.From = from;
                    clip.To = to;
                    clip.Ease = ease;
                }

                // 依次说出多句；返回结束时间
                public double Sequence(double start, double each, double gap, DialogueStyle style, params (string key, Transform speaker)[] lines) =>
                    Sequence(start, each, gap, style, SpeakerHeight, lines);

                public double Sequence(double start, double each, double gap, DialogueStyle style, float height, params (string key, Transform speaker)[] lines)
                {
                    double t = start;
                    foreach (var (key, speaker) in lines)
                    {
                        Say(t, each, key, style, speaker, height);
                        t += each + gap;
                    }
                    return t - gap;
                }

                public void Save()
                {
                    EditorUtility.SetDirty(Asset);
                    EditorUtility.SetDirty(Director);
                }
            }

            private Builder NewTimeline(string name, DirectorWrapMode wrap = DirectorWrapMode.None) => new(this, name, wrap);

            // 触发区：以触发点为中心的竖直盒子
            private void Trigger(Transform point, PlayableDirector director, Vector3 size, Vector3 center, bool requireGrounded = false)
            {
                var box = point.gameObject.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = size;
                box.center = center;
                var trigger = point.gameObject.AddComponent<ChapterTrigger>();
                var so = new SerializedObject(trigger);
                so.FindProperty("_director").objectReferenceValue = director;
                so.FindProperty("_player").objectReferenceValue = _player;
                so.FindProperty("_chapter").objectReferenceValue = _chapter;
                so.FindProperty("_requireGrounded").boolValue = requireGrounded;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // NPC 对话：猫落地后触发，猫停下、镜头移到说话者，对白结束后交还操作与镜头
            private Builder Conversation(string name, Transform focus, Transform point, DialogueStyle style, float height,
                params (string key, Transform speaker)[] lines)
            {
                var timeline = NewTimeline(name);
                double end = timeline.Sequence(.6, 2.6, .2, style, height, lines);
                timeline.Player(0, end + .4, 0);
                timeline.Focus(0, end + .8, focus, .8f);
                timeline.Save();
                Trigger(point, timeline.Director, TriggerSize, TriggerCenter, true);
                return timeline;
            }

            private Transform TriggerPoint(string prefix)
            {
                foreach (Transform t in Child(_gameplay, "Triggers"))
                    if (t.name.StartsWith(prefix, StringComparison.Ordinal)) return t;
                throw new InvalidOperationException($"[Ch01FlowBuilder] 缺少触发点 {prefix}*。");
            }

            private Transform NewTriggerPoint(string name, Vector3 position)
            {
                var go = new GameObject(name);
                go.transform.SetParent(Child(_gameplay, "Triggers"), false);
                go.transform.position = position;
                return go.transform;
            }

            // TimelineClip 的外推模式只有内部 setter；结尾黑场需在演出结束后保持
            private static void HoldAfterEnd(TimelineClip clip)
            {
                var setter = typeof(TimelineClip).GetProperty(nameof(TimelineClip.postExtrapolationMode))?.GetSetMethod(true)
                    ?? throw new InvalidOperationException("[Ch01FlowBuilder] 无法设置片段外推模式。");
                setter.Invoke(clip, new object[] { TimelineClip.ClipExtrapolation.Hold });
            }

            private static readonly Vector3 TriggerSize = new(3, 8, 8);
            private static readonly Vector3 TriggerCenter = new(0, 2, 0);

            public void CreateTimelines()
            {
                const DialogueStyle overhead = DialogueStyle.Overhead, sub = DialogueStyle.Subtitle;
                var post = ActivationTrack.PostPlaybackState.Revert;

                // 开场：黑场（CG 留空）→ 章节名 → 镜头从墓园左侧摇到墓碑 → 人群致哀 → 镜头右移，老师灵魂渐显并向右走
                // → 黑场字幕 → 回到小猫，小猫起身走过人群后交还操作
                var opening = NewTimeline("Opening");
                opening.Player(0, 37, 0);
                opening.Player(37, 2.2, 1);
                opening.Fade(0, 6, 1, 1);
                opening.Fade(6, 1.5, 1, 0);
                opening.Say(2, 3.5, "ch01.title", DialogueStyle.Title, table: ChaptersTable);
                opening.Focus(0, 20.5, this["Focus_Opening"], 1);
                opening.Move(this["Focus_Opening"], 6, 6, new Vector3(-58, 1, 0), new Vector3(-38, 1, 0));
                opening.Move(this["Focus_Opening"], 12, 1.5, new Vector3(-38, 1, 0), new Vector3(-32.5f, 1, 0));
                opening.Sequence(12.5, 2, .1, overhead, ("ch01.opening.crowd.01", this["Crowd_OldMan"]),
                    ("ch01.opening.crowd.02", this["Crowd_UmbrellaWoman"]), ("ch01.opening.crowd.03", this["Crowd_Mourner_A"]),
                    ("ch01.opening.crowd.04", this["Crowd_Mother"]));
                var teacher = this["Teacher_Opening"];
                opening.Show(teacher, 20, 8.5, post);
                opening.Alpha(teacher, 20.5, 2, 0, 1);
                opening.Move(teacher, 22, 6, new Vector3(-16, .85f, GhostZ), new Vector3(-8, .85f, GhostZ), false);
                opening.Focus(20, 8.5, teacher, 1.5f);
                opening.Fade(27, 1, 0, 1);
                opening.Fade(28, 7, 1, 1);
                opening.Fade(35, 1.5f, 1, 0);
                opening.Sequence(28.3, 2.2, .2, sub, ("ch01.opening.sub.01", null), ("ch01.opening.sub.02", null), ("ch01.opening.sub.03", null));
                opening.Save();
                Trigger(NewTriggerPoint("Trigger_Opening", _spawnPosition), opening.Director, new Vector3(6, 8, 8), TriggerCenter);

                // 触发点 1：人群议论
                Conversation("T1", this["Focus_T1"], TriggerPoint("Trigger_6_46"), overhead, SpeakerHeight,
                    ("ch01.t1.01", this["T1_Mourner_A"]), ("ch01.t1.02", this["T1_Mourner_B"]),
                    ("ch01.t1.03", this["T1_Mourner_C"]), ("ch01.t1.04", this["T1_Mourner_D"]));

                // 触发点 2：镜头右移追上走路的老师，老师渐隐 → 黑场字幕 → 画面渐显
                var t2 = NewTimeline("T2");
                var teacher2 = this["Teacher_T2"];
                t2.Player(0, 12.5, 0);
                t2.Show(teacher2, 0, 6, post);
                t2.Alpha(teacher2, 0, 1, 0, 1);
                t2.Move(teacher2, 0, 5, new Vector3(30, .85f, GhostZ), new Vector3(35, .85f, GhostZ), false);
                t2.Alpha(teacher2, 4, 1.5, 1, 0);
                t2.Focus(0, 12, teacher2, 2);
                t2.Fade(5.5, 1, 0, 1);
                t2.Fade(6.5, 4.5, 1, 1);
                t2.Fade(11, 1, 1, 0);
                t2.Sequence(6.6, 2.2, .2, sub, ("ch01.t2.01", null), ("ch01.t2.02", null));
                t2.Save();
                Trigger(TriggerPoint("Trigger_17_46"), t2.Director, TriggerSize, TriggerCenter);

                // 触发点 3：窗内交谈（文字浮现在窗户上方）
                var window3 = this["Window_T3"];
                Conversation("T3", this["Focus_T3"], TriggerPoint("Trigger_50_40"), overhead, WindowHeight,
                    ("ch01.t3.01", window3), ("ch01.t3.02", window3), ("ch01.t3.03", window3), ("ch01.t3.04", window3));

                // 触发点 4：老师坐在房顶看天，渐隐后化成音符
                var t4 = NewTimeline("T4");
                var teacher4 = this["Teacher_T4"];
                t4.Show(teacher4, 0, 5, post);
                t4.Alpha(teacher4, 0, 1.2, 0, 1);
                t4.Alpha(teacher4, 3.5, 1.5, 1, 0);
                t4.Show(this["Note_T4"], 4.5, .5, ActivationTrack.PostPlaybackState.LeaveAsIs);
                t4.Save();
                Trigger(TriggerPoint("Trigger_76_32"), t4.Director, TriggerSize, TriggerCenter);

                // 触发点 5：街道上两个 NPC 交谈
                Transform a = this["T5_NPC_1"], b = this["T5_NPC_2"];
                Conversation("T5", this["Focus_T5"], TriggerPoint("Trigger_83_43"), overhead, SpeakerHeight,
                    ("ch01.t5.01", a), ("ch01.t5.02", b), ("ch01.t5.03", a), ("ch01.t5.04", b),
                    ("ch01.t5.05", a), ("ch01.t5.06", a), ("ch01.t5.07", b));

                // 触发点 6：窗户被关上（暂无动画），窗内交谈
                var window6 = this["Window_T6"];
                Conversation("T6", this["Focus_T6"], TriggerPoint("Trigger_106_36"), overhead, WindowHeight,
                    ("ch01.t6.01", window6), ("ch01.t6.02", window6));

                // 触发点 7：靠近时老师渐显坐在树枝上；走到触发点后小猫走到老师身边（坐下、倚靠留空），老师渐隐
                var teacher7 = this["Teacher_T7"];
                var t7a = NewTimeline("T7_Approach");
                t7a.Show(teacher7, 0, 2, ActivationTrack.PostPlaybackState.LeaveAsIs);
                t7a.Alpha(teacher7, 0, 2, 0, 1);
                t7a.Save();
                Trigger(NewTriggerPoint("Trigger_7_Approach", new Vector3(163, 10, 0)), t7a.Director, new Vector3(8, 10, 8), TriggerCenter);
                var t7 = NewTimeline("T7");
                t7.Player(0, .45, 1);
                t7.Player(.45, 6, 0);
                t7.Show(teacher7, 0, 5, ActivationTrack.PostPlaybackState.Inactive);
                t7.Alpha(teacher7, 3, 2, 1, 0);
                t7.Save();
                Trigger(TriggerPoint("Trigger_170_36"), t7.Director, TriggerSize, TriggerCenter);

                // 触发点 8（结尾）：老师在高处渐显，小猫走过去（抚摸、爱心留空）→ 黑场字幕 → 老师后退到楼边外渐隐，小猫跟到边缘
                // → 黑场"再见"并保持（通关存档暂不实现）
                var t8 = NewTimeline("T8", DirectorWrapMode.Hold);
                var teacher8 = this["Teacher_T8"];
                t8.Player(0, 1.5, 0);
                t8.Player(1.5, .3, 1);
                t8.Player(1.8, 11.7, 0);
                t8.Player(13.5, .15, 1);
                t8.Player(13.65, 1.35, 0);
                t8.Player(15, .15, 1);
                t8.Player(15.15, 10.85, 0);
                t8.Show(teacher8, 0, 21, post);
                t8.Alpha(teacher8, 0, 1.5, 0, 1);
                t8.Focus(0, 22, teacher8, 1.5f);
                t8.Sequence(2.5, 2.2, .2, overhead, ("ch01.t8.01", teacher8), ("ch01.t8.02", teacher8));
                t8.Fade(7.3, .1, 0, 1);
                t8.Fade(7.4, 4.6, 1, 1);
                t8.Say(8.5, 2.5, "ch01.t8.sub.01", sub);
                t8.Fade(12, 1, 1, 0);
                t8.Move(teacher8, 13, 6, new Vector3(209.5f, 13.85f, GhostZ), new Vector3(212.5f, 13.85f, GhostZ));
                t8.Alpha(teacher8, 18, 2, 1, 0);
                t8.Fade(20, 1.5, 0, 1);
                HoldAfterEnd(t8.Fade(21.5, 4.5, 1, 1));
                t8.Say(22, 3, "ch01.t8.sub.02", sub);
                t8.Save();
                Trigger(TriggerPoint("Trigger_207_32"), t8.Director, TriggerSize, TriggerCenter);
            }
        }
    }
}
