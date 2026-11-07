using System;
using System.Collections.Generic;
using System.IO;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using TeachersCat.Narrative;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.Localization;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;
using UnityEngine.Timeline;
using Object = UnityEngine.Object;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 生成第二章流程（占位版），做法同 Ch01FlowBuilder：字符串表、黑色方片人物、色块窗户、开场、4 个触发点与结尾的 Timeline；并接上湿滑、落雷、音符拾取。
    /// 可重复运行：先删除上次生成的物体与 Timeline 再重建，不改动白模。场景需先有路径（P1），位置按路径的 z 摆放。
    /// CG 为占位文件（见 Ch02PlaceholderAssets，同名替换）；气泡、手和窗板是占位方块；不含音乐音效和下雨特效；通关存档暂不实现，结尾直接进入第三章。
    /// </summary>
    public static class Ch02FlowBuilder
    {
        /// <summary>湿地满速松键后多滑的距离（米）。11-07 测试反馈：原来 0.5 米，改为 1 格。</summary>
        internal const float SlideDistance = 1f;

        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch02_Rain.unity";
        private const string TimelineDir = "Assets/_Project/Timelines/Ch02";
        private const string MaterialDir = "Assets/_Project/Rendering/Materials/Placeholders";
        private const string FontPath = "Assets/_Project/Localization/Fonts/FusionPixel/FusionPixel12_zh_hans.ttf";
        private const string DialogueTable = "Dialogue";
        private const string ChaptersTable = "Chapters";
        private const string FlowRootName = "Ch02_Flow";
        // 11-07：第 3 章还没做完，demo 通关后回主菜单，直接打开章节选择（MainMenu 看 ProgressService.JustCompleted）
        private const string NextScene = "MainMenu";
        private const float ActorZ = .9f;
        private const float SpeakerHeight = 1.15f;
        private const float WindowHeight = .85f;
        private const string NunTexture = "Assets/_Project/Art/Characters/Nun/T_Nun.png";
        private const string NunMaterial = "Assets/_Project/Art/Characters/Nun/M_Nun.mat";
        private const float SpritePixelsPerMeter = 32;
        private const string ShutterMaterial = "Assets/_Project/Art/Environment/Ch02_Rain/Houses/Materials/M_House2_HTPost.mat";

        // 文案取自 Docs/chapter2 执行策划；狗吠的文字是音效到位前的占位
        private static readonly (string table, string key, string zh, string en)[] Lines =
        {
            (ChaptersTable, "ch02.title", "雷雨天", "Thunder and rain"),
            (DialogueTable, "ch02.opening.door", "哪来的野猫，出去出去！", "Where did this stray cat come from? Shoo, shoo!"),
            (DialogueTable, "ch02.t1.01", "可怜的猫咪", "Poor little cat"),
            (DialogueTable, "ch02.t1.02", "看看你都饿成什么样了", "Aw, look how starving you are"),
            (DialogueTable, "ch02.t2.01", "好大的雨呐，还好我回家得早", "What a downpour! Lucky I came home early"),
            (DialogueTable, "ch02.t2.02", "不然就被淋湿了", "Or I'd have gotten drenched"),
            (DialogueTable, "ch02.t3.01", "亲爱的，狗在叫", "Honey, the dog's barking"),
            (DialogueTable, "ch02.t3.02", "窗户外面有动静。什么人？出来！", "Some movements outside the window. Who's there? Come out!"),
            (DialogueTable, "ch02.t3.03", "别担心亲爱的，只是一只不知道哪来的野猫", "Don't worry dear, it's just some stray cat"),
            (DialogueTable, "ch02.t3.04", "野猫？快把它赶走", "A stray cat? Shoo it away"),
            (DialogueTable, "ch02.t3.05", "别让它蹿进来把窗帘弄脏了", "Don't let it get in and mess up the curtains"),
            (DialogueTable, "ch02.t4.01", "可怜的家伙，你从哪里来", "Poor thing, where did you come from"),
            (DialogueTable, "ch02.t4.02", "下如此大的雨，希望你没有生病", "With all this rain, hopefully you're not sick"),
            (DialogueTable, "ch02.t4.03", "抱歉，可怜的家伙，今天的救济面包已经全都发出去了", "Sorry, poor thing, all of today's charity bread is already gone"),
            (DialogueTable, "ch02.t4.04", "你如果饿着肚子的话，只能去别处找东西吃了", "If you're starving, you'll have to look for food elsewhere"),
            (DialogueTable, "ch02.end.sub.01", "小猫，雨下得越来越大了哦", "Hey little cat, it's raining harder and harder now"),
            (DialogueTable, "ch02.end.sub.02", "还在打雷呢...你不害怕吗", "There's still thunder... aren't you afraid?"),
            (DialogueTable, "ch02.end.sub.03", "你看起来好像很饿，你很久没吃东西了吗", "Aw, you look starving. Has it been a while since you last ate?"),
            (DialogueTable, "ch02.end.sub.04", "那...跟我回去吧", "Well then... come with me"),
            (DialogueTable, "ch02.end.sub.05", "别怕，今后这里就是你的家了。", "Don't be afraid. This is your home now."),
        };

        [MenuItem("Tools/TeachersCat/Build Ch02 Flow")]
        public static void BuildFromMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("[Ch02FlowBuilder] 请退出运行模式后再生成。");
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
        }

        public static void Build()
        {
            Ch02PlaceholderAssets.Ensure();
            WriteLines();
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var ctx = new Context(scene);
            ctx.Clean();
            ctx.CreateActors();
            ctx.CreateTimelines();
            ctx.CreateMechanics();
            ChapterNotesSetup.Apply(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("[Ch02FlowBuilder] 场景保存失败。");
            AssetDatabase.SaveAssets();
            Debug.Log("[Ch02FlowBuilder] 第二章流程已生成。");
        }

        private static void WriteLines()
        {
            foreach (string tableName in new[] { DialogueTable, ChaptersTable })
            {
                var collection = LocalizationEditorSettings.GetStringTableCollection(tableName)
                    ?? throw new InvalidOperationException($"[Ch02FlowBuilder] 缺少字符串表 {tableName}。");
                if (collection.SharedData.Contains("ch02.t3.bark")) collection.RemoveEntry("ch02.t3.bark");   // 狗吠改用音效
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
            if (!table) throw new InvalidOperationException($"[Ch02FlowBuilder] 字符串表 {collection.TableCollectionName} 缺少语言 {code}。");
            table.AddEntry(key, value);
            EditorUtility.SetDirty(table);
        }

        private static Material LoadMaterial(string name) =>
            AssetDatabase.LoadAssetAtPath<Material>($"{MaterialDir}/{name}.mat") ?? throw new InvalidOperationException($"[Ch02FlowBuilder] 缺少占位材质 {name}。");

        private sealed class Context
        {
            private readonly Scene _scene;
            private readonly Material _actorMaterial = LoadMaterial("M_Placeholder_Actor");
            private readonly Material _stoneMaterial = LoadMaterial("M_Placeholder_Stone");
            private readonly Transform _system, _paths, _gameplay, _cutscenes;
            private readonly Transform _player, _spawn;
            private readonly PlayerController _playerController;
            private readonly ChapterDirector _chapter;
            private readonly PathOrbitCamera _camera;
            private readonly List<Vector3> _knots = new();
            private Transform _flow, _actors, _timelines;
            private DialogueOverlay _overlay;
            private readonly Dictionary<string, Transform> _named = new();

            public Context(Scene scene)
            {
                _scene = scene;
                _system = Root("[System]");
                _paths = Root("[Paths]");
                _gameplay = Root("[Gameplay]");
                _cutscenes = Root("[Cutscenes]");
                _player = Child(_system, "Player");
                _spawn = Child(_system, "PlayerSpawn");
                _playerController = _player.GetComponent<PlayerController>();
                _camera = Child(_system, "Main Camera").GetComponent<PathOrbitCamera>();
                _chapter = Root("ChapterDirector").GetComponent<ChapterDirector>();
                var spline = Child(_paths, "P1").GetComponent<SplineContainer>().Splines[0];
                foreach (var knot in spline) _knots.Add(new Vector3(knot.Position.x, knot.Position.y, knot.Position.z));
            }

            private Transform Root(string name)
            {
                foreach (var go in _scene.GetRootGameObjects())
                    if (go.name == name) return go.transform;
                throw new InvalidOperationException($"[Ch02FlowBuilder] 场景缺少根物体 {name}。");
            }

            private static Transform Child(Transform parent, string path) =>
                parent.Find(path) ?? throw new InvalidOperationException($"[Ch02FlowBuilder] 缺少 {parent.name}/{path}。");

            // 路径在 x 处的 z
            private float Z(float x)
            {
                if (x <= _knots[0].x) return _knots[0].z;
                for (int i = 0; i + 1 < _knots.Count; i++)
                    if (x <= _knots[i + 1].x)
                        return Mathf.Lerp(_knots[i].z, _knots[i + 1].z, (x - _knots[i].x) / (_knots[i + 1].x - _knots[i].x));
                return _knots[^1].z;
            }

            public void Clean()
            {
                var triggers = Child(_gameplay, "Triggers");
                foreach (var t in new[] { _cutscenes.Find(FlowRootName), triggers.Find("Trigger_Opening"), triggers.Find("Trigger_47_8_触发点2"), triggers.Find("Trigger_End") })
                    if (t) Object.DestroyImmediate(t.gameObject);
                foreach (Transform trigger in triggers)
                {
                    if (trigger.TryGetComponent(out ChapterTrigger old)) Object.DestroyImmediate(old);
                    if (trigger.TryGetComponent(out BoxCollider box)) Object.DestroyImmediate(box);
                }
                foreach (string name in new[] { "Bubble_Annoyed", "Hand_Up", "Hand_Down" })
                {
                    var extra = _player.Find(name);
                    if (extra) Object.DestroyImmediate(extra.gameObject);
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

            // 修女：贴图面片（50×70 像素，和老师同一像素密度），和猫一样受光，脚底落在 feet
            private Transform Nun(Vector3 feet)
            {
                AssetDatabase.ImportAsset(NunTexture);
                var importer = (TextureImporter)AssetImporter.GetAtPath(NunTexture);
                importer.filterMode = FilterMode.Point;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(NunTexture);
                var shader = Shader.Find("HD2D/SpriteLit");
                var material = AssetDatabase.LoadAssetAtPath<Material>(NunMaterial);
                if (!material)
                {
                    material = new Material(shader);
                    AssetDatabase.CreateAsset(material, NunMaterial);
                }
                material.shader = shader;
                material.SetTexture("_BaseMap", texture);
                EditorUtility.SetDirty(material);

                var go = new GameObject("Nun");
                go.transform.SetParent(_actors, false);
                float w = texture.width / SpritePixelsPerMeter, h = texture.height / SpritePixelsPerMeter;
                go.transform.position = feet + new Vector3(0, h / 2, 0);
                go.transform.localScale = new Vector3(w, h, 1);
                go.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _named["Nun"] = go.transform;
                return go.transform;
            }

            private Transform Person(string name, Vector3 feet, float height = 1.7f, bool active = true)
            {
                var go = Block(_actors, name, feet + new Vector3(0, height / 2, 0), new Vector3(.6f, height, .1f), _actorMaterial);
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
                // 开场：起点的门（地图第 2–4 列），门后的人只出声
                float doorZ = Z(3.5f);
                _named["Door_Start"] = Block(_actors, "Door_Start", new Vector3(3.9f, 4.6f, doorZ), new Vector3(.2f, 3f, 2f), _stoneMaterial).transform;
                Marker("Voice_Door", new Vector3(3.5f, 2.6f, doorZ));
                Marker("Focus_Door", new Vector3(5.5f, 1, doorZ));

                // 窗户：只是说话的位置，对应沿街房屋模型上离地图标注最近的窗（B 矮楼亮灯的窗、C 屋顶小窗、G 有狗的人家），房屋重新生成后要核对
                Marker("Window_T1", new Vector3(34, 8.83f, 1.36f));
                Marker("Window_T2", new Vector3(50.4f, 17.65f, -.26f));
                Marker("Window_T3", new Vector3(97.5f, 12.68f, 1.74f));
                // 触发点 3：两扇木窗板，关着时盖住 G 的窗，演出中拉开又合上
                var shutter = AssetDatabase.LoadAssetAtPath<Material>(ShutterMaterial) ?? throw new InvalidOperationException($"[Ch02FlowBuilder] 缺少 {ShutterMaterial}。");
                foreach (var (name, x) in new[] { ("Shutter_L", 97.29f), ("Shutter_R", 97.71f) })
                    _named[name] = Block(_actors, name, new Vector3(x, 12.68f, 1.7f), new Vector3(.42f, .86f, .04f), shutter).transform;
                Marker("Focus_T1", new Vector3(31, 7, Z(31)));
                Marker("Focus_T2", new Vector3(48, 17, Z(48)));
                Marker("Focus_T3", new Vector3(98.5f, 12, Z(98.5f)));

                // 教堂：祭台前的修女（祭台平台顶面 y = 7）
                Nun(new Vector3(210.5f, 7, Z(210.5f) + ActorZ));
                Marker("Focus_T4", new Vector3(208, 8.5f, Z(208)));

                // 结尾：老师撑伞从右边走来；地图第 220–222 列为门外平地（y = 3），往东每 3 列低 1 米
                var teacher = Person("Teacher", new Vector3(233, 0, Z(226) + ActorZ), 1.7f, false);
                var umbrella = Block(_actors, "Teacher_Umbrella", teacher.position + new Vector3(0, 1.3f, 0), new Vector3(2f, .2f, .1f), _actorMaterial);
                umbrella.SetActive(false);
                _named["Teacher_Umbrella"] = umbrella.transform;
                Marker("Focus_End", new Vector3(222, 4, Z(222)));

                // 猫头上的烦躁气泡、摸头的手：跟着猫走，由 Timeline 显示
                var bubbleMaterial = Placeholder("M_Placeholder_Bubble", Color.white);
                var bubble = Block(_player, "Bubble_Annoyed", _player.position + new Vector3(.5f, 1.35f, 0), new Vector3(.7f, .5f, .05f), bubbleMaterial);
                Block(bubble.transform, "Mark_A", bubble.transform.position + new Vector3(-.12f, 0, -.04f), new Vector3(.28f, .07f, .02f), _actorMaterial).transform.localRotation = Quaternion.Euler(0, 0, 40);
                Block(bubble.transform, "Mark_B", bubble.transform.position + new Vector3(.12f, 0, -.04f), new Vector3(.28f, .07f, .02f), _actorMaterial).transform.localRotation = Quaternion.Euler(0, 0, -40);
                bubble.SetActive(false);
                _named["Bubble_Annoyed"] = bubble.transform;
                foreach (var (name, y) in new[] { ("Hand_Up", .95f), ("Hand_Down", .78f) })
                {
                    var hand = Block(_player, name, _player.position + new Vector3(.25f, y, -.1f), new Vector3(.42f, .14f, .05f), _actorMaterial);
                    hand.SetActive(false);
                    _named[name] = hand.transform;
                }

                var focus = _player.GetComponent<SeeThroughFocus>();
                if (!focus) return;
                var so = new SerializedObject(focus);
                var actors = so.FindProperty("_actors");
                actors.arraySize = 2;
                actors.GetArrayElementAtIndex(0).objectReferenceValue = this["Nun"];
                actors.GetArrayElementAtIndex(1).objectReferenceValue = teacher;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // ---------- 玩法机制：湿滑、落雷、音符 ----------

            private const string ShockDir = "Assets/_Project/Art/Characters/Cat/Shock";

            public void CreateMechanics()
            {
                // 湿滑：[Collision] 下所有可站立的方块都按父物体取到同一个表面
                var collision = Root("[Collision]");
                var surface = collision.GetComponent<WorldSurface>();
                if (!surface) surface = collision.gameObject.AddComponent<WorldSurface>();
                var config = new SerializedObject(_chapter).FindProperty("_gameConfig").objectReferenceValue;
                if (!config) throw new InvalidOperationException("[Ch02FlowBuilder] ChapterDirector 缺少 GameConfig。");
                float walkSpeed = new SerializedObject(config).FindProperty("_walkSpeed").floatValue;
                surface.Type = SurfaceType.Wet;
                surface.SpeedMultiplier = 1;
                surface.Acceleration = 0;
                surface.Deceleration = GroundSurfaceMotion.WetDeceleration(walkSpeed, SlideDistance, Time.fixedDeltaTime);
                surface.InstantReverse = true;
                EditorUtility.SetDirty(surface);

                var follower = _player.GetComponent<PathFollower>();
                var fragments = Child(_gameplay, "Fragments");
                var field = fragments.GetComponent<ChapterNoteField>();
                if (!field) field = fragments.gameObject.AddComponent<ChapterNoteField>();
                var notes = new SerializedObject(field);
                var list = notes.FindProperty("_notes");
                list.arraySize = fragments.childCount;
                for (int i = 0; i < fragments.childCount; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = fragments.GetChild(i);
                notes.FindProperty("_player").objectReferenceValue = _playerController;
                notes.FindProperty("_follower").objectReferenceValue = follower;
                notes.FindProperty("_chapter").objectReferenceValue = _chapter;
                notes.ApplyModifiedPropertiesWithoutUndo();

                // 落雷：预警柱和雷柱都是一列宽的占位方块
                var hazards = Child(_gameplay, "Hazards");
                var old = hazards.Find("Lightning");
                if (old) Object.DestroyImmediate(old.gameObject);
                var root = new GameObject("Lightning").transform;
                root.SetParent(hazards, false);
                var warning = Block(root, "Warning", new Vector3(0, 20, 0), new Vector3(1, 44, .1f), LightningMaterial("M_Placeholder_LightningWarning", new Color(1f, .85f, .3f, .3f)));
                var bolt = Block(root, "Bolt", new Vector3(0, 20, 0), new Vector3(.5f, 44, .1f), LightningMaterial("M_Placeholder_LightningBolt", new Color(1f, 1f, .92f, 1f)));
                var strikes = root.gameObject.AddComponent<LightningStrikes>();
                var so = new SerializedObject(strikes);
                so.FindProperty("_player").objectReferenceValue = _playerController;
                so.FindProperty("_follower").objectReferenceValue = follower;
                so.FindProperty("_notes").objectReferenceValue = field;
                so.FindProperty("_chapter").objectReferenceValue = _chapter;
                so.FindProperty("_warning").objectReferenceValue = warning;
                so.FindProperty("_bolt").objectReferenceValue = bolt;
                so.FindProperty("_minColumn").intValue = 0;
                so.FindProperty("_maxColumn").intValue = Mathf.FloorToInt(_knots[^1].x);
                so.ApplyModifiedPropertiesWithoutUndo();

                // 被劈中时播放“被电”帧
                var flipbook = _player.GetComponentInChildren<PlayerSpriteFlipbook>(true);
                if (!flipbook) throw new InvalidOperationException("[Ch02FlowBuilder] 猫缺少 PlayerSpriteFlipbook，请先运行小镇生成。");
                var book = new SerializedObject(flipbook);
                var shock = book.FindProperty("_shock");
                shock.arraySize = 6;
                for (int i = 0; i < 6; i++)
                {
                    string path = $"{ShockDir}/T_Cat_Shock_{i + 1:00}.png";
                    shock.GetArrayElementAtIndex(i).objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>(path) ?? throw new InvalidOperationException($"[Ch02FlowBuilder] 缺少 {path}。");
                }
                book.ApplyModifiedPropertiesWithoutUndo();
            }

            private Material Placeholder(string name, Color color) => LightningMaterial(name, color);

            private Material LightningMaterial(string name, Color color)
            {
                string path = $"{MaterialDir}/{name}.mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!material)
                {
                    material = new Material(_actorMaterial);
                    AssetDatabase.CreateAsset(material, path);
                }
                material.SetColor("_BaseColor", color);
                EditorUtility.SetDirty(material);
                return material;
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
                private ScreenImageTrack _image;
                private readonly Dictionary<Object, TrackAsset> _perObject = new();

                public Builder(Context ctx, string name, DirectorWrapMode wrap)
                {
                    _ctx = ctx;
                    Asset = ScriptableObject.CreateInstance<TimelineAsset>();
                    AssetDatabase.CreateAsset(Asset, $"{TimelineDir}/TL_Ch02_{name}.playable");
                    var go = new GameObject($"TL_Ch02_{name}");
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

                public void Focus(double start, double duration, Transform target, float blend, float zoom = 1.25f)
                {
                    Clip(Track(ref _camera, "Camera Focus", _ctx._camera), start, duration, out CameraFocusClip clip).displayName = target.name;
                    clip.Target = Expose(target);
                    clip.Blend = blend;
                    clip.Zoom = zoom;
                }

                public void Image(double start, double duration, Texture2D image, float fadeIn)
                {
                    _image ??= Asset.CreateTrack<ScreenImageTrack>(null, "CG");
                    Director.SetGenericBinding(_image, _ctx._overlay);
                    Clip(_image, start, duration, out ScreenImageClip clip).displayName = image.name;
                    clip.Image = image;
                    clip.FadeIn = fadeIn;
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

            private ChapterTrigger Trigger(Transform point, PlayableDirector director, Vector3 size, Vector3 center, bool requireGrounded, Transform requireInShot = null)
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
                so.FindProperty("_requireInShot").objectReferenceValue = requireInShot;
                so.FindProperty("_camera").objectReferenceValue = requireInShot ? _camera.GetComponent<Camera>() : null;
                so.ApplyModifiedPropertiesWithoutUndo();
                return trigger;
            }

            // 窗后人声的触发区：只罩住路线在这几列经过的高度（世界 y 从 bottom 到 top），进深 8 米；
            // 猫在区域内落地、且说话的窗户出现在镜头画面内才开口
            private void WindowTrigger(Transform point, PlayableDirector director, Transform window, float bottom, float top, float x0, float x1) =>
                Trigger(point, director, new Vector3(x1 - x0, top - bottom, 8),
                    new Vector3((x0 + x1) * .5f - point.position.x, (bottom + top) * .5f - point.position.y, 0), true, window);

            private Transform TriggerPoint(string prefix)
            {
                foreach (Transform t in Child(_gameplay, "Triggers"))
                    if (t.name.StartsWith(prefix, StringComparison.Ordinal)) return t;
                throw new InvalidOperationException($"[Ch02FlowBuilder] 缺少触发点 {prefix}*。");
            }

            private Transform NewTriggerPoint(string name, Vector3 position)
            {
                var go = new GameObject(name);
                go.transform.SetParent(Child(_gameplay, "Triggers"), false);
                go.transform.position = position;
                return go.transform;
            }

            // 对话：猫落地后触发，猫停下、镜头移到说话者，对白结束后交还操作与镜头
            private void Conversation(string name, Transform focus, Transform point, (float bottom, float top, float x0, float x1) zone, float height, params (string key, Transform speaker)[] lines)
            {
                var timeline = NewTimeline(name);
                double end = timeline.Sequence(.6, 2.6, .2, DialogueStyle.Overhead, height, lines);
                timeline.Player(0, end + .4, 0);
                timeline.Focus(0, end + .8, focus, .8f);
                timeline.Save();
                WindowTrigger(point, timeline.Director, lines[0].speaker, zone.bottom, zone.top, zone.x0, zone.x1);
            }

            private static void HoldAfterEnd(TimelineClip clip)
            {
                var setter = typeof(TimelineClip).GetProperty(nameof(TimelineClip.postExtrapolationMode))?.GetSetMethod(true)
                    ?? throw new InvalidOperationException("[Ch02FlowBuilder] 无法设置片段外推模式。");
                setter.Invoke(clip, new object[] { TimelineClip.ClipExtrapolation.Hold });
            }

            public void CreateTimelines()
            {
                const DialogueStyle overhead = DialogueStyle.Overhead, sub = DialogueStyle.Subtitle;
                var post = ActivationTrack.PostPlaybackState.Revert;

                // 开场：黑屏章节名（音乐、猫叫留空）→ 渐显 → 小猫跑出门，门重重关上（气泡留空）→ 门后人声 → 交还操作
                var opening = NewTimeline("Opening");
                var door = this["Door_Start"];
                opening.Fade(0, 5, 1, 1);
                opening.Fade(5, 1.5, 1, 0);
                opening.Say(1, 3.5, "ch02.title", DialogueStyle.Title, table: ChaptersTable);
                // 门后的人先开口，1 秒后猫才往外走，出去了门才关
                opening.Player(0, 7.5, 0);
                opening.Player(7.5, .6, 1);
                opening.Player(8.1, 2.9, 0);
                opening.Move(door, 8.1, .2, door.position, new Vector3(door.position.x, 1.5f, door.position.z), false);
                opening.Say(6.5, 3, "ch02.opening.door", overhead, this["Voice_Door"], WindowHeight);
                opening.Show(this["Bubble_Annoyed"], 8.7, 2.3, post);
                opening.Focus(0, 11.3, this["Focus_Door"], .8f);
                opening.Save();
                var openingTrigger = Trigger(NewTriggerPoint("Trigger_Opening", _spawn.position), opening.Director, new Vector3(6, 8, 8), new Vector3(0, 2, 0), false);
                var director = new SerializedObject(_chapter);
                director.FindProperty("_opening").objectReferenceValue = openingTrigger;
                director.ApplyModifiedPropertiesWithoutUndo();

                // 触发点 1：右边窗户后的人声
                var w1 = this["Window_T1"];
                Conversation("T1", this["Focus_T1"], TriggerPoint("Trigger_28_19"), (0, 9, 27, 30), WindowHeight + 1, ("ch02.t1.01", w1), ("ch02.t1.02", w1));

                // 触发点 2：地图未标记，放在屋顶小窗旁（第 47 列）；路线在第 47 列只经过 4–7 米、看不到 17.5 米高的小窗，
                // 区域向东延到猫爬上屋顶的第 54 列
                var w2 = this["Window_T2"];
                var point2 = NewTriggerPoint("Trigger_47_8_触发点2", new Vector3(47.5f, 16, Z(47.5f)));
                Conversation("T2", this["Focus_T2"], point2, (0, 18, 46, 54), WindowHeight + 1, ("ch02.t2.01", w2), ("ch02.t2.02", w2));

                // 触发点 3：狗吠 → 夫妇对话 → 窗户打开又关上 → 继续对话
                var w3 = this["Window_T3"];
                var t3 = NewTimeline("T3");
                double each = 2.6, gap = .2;
                double t = t3.Sequence(.6, each, gap, overhead, WindowHeight + 1, ("ch02.t3.01", w3), ("ch02.t3.02", w3));
                Transform shutterL = this["Shutter_L"], shutterR = this["Shutter_R"];
                Vector3 closedL = shutterL.position, closedR = shutterR.position, openL = closedL + Vector3.left * .44f, openR = closedR + Vector3.right * .44f;
                t3.Move(shutterL, t + .1, .35, closedL, openL);
                t3.Move(shutterR, t + .1, .35, closedR, openR);
                t3.Move(shutterL, t + 1.9, .25, openL, closedL);
                t3.Move(shutterR, t + 1.9, .25, openR, closedR);
                t = t3.Sequence(t + 2.4, each, gap, overhead, WindowHeight + 1, ("ch02.t3.03", w3), ("ch02.t3.04", w3), ("ch02.t3.05", w3));
                t3.Player(0, t + .4, 0);
                t3.Focus(0, t + .8, this["Focus_T3"], .8f);
                t3.Save();
                WindowTrigger(TriggerPoint("Trigger_99_12"), t3.Director, w3, 0, 14, 98, 101);

                // 触发点 4：教堂祭台前的修女
                var nun = this["Nun"];
                var t4 = NewTimeline("T4");
                double t4End = t4.Sequence(.6, 3.2, .2, overhead, 2.2f, ("ch02.t4.01", nun), ("ch02.t4.02", nun), ("ch02.t4.03", nun), ("ch02.t4.04", nun));
                t4.Player(0, t4End + .4, 0);
                t4.Focus(0, t4End + .8, this["Focus_T4"], .8f);
                t4.Save();
                Trigger(TriggerPoint("Trigger_201_15"), t4.Director, new Vector3(3, 8, 8), new Vector3(0, 2, 0), true);

                // 结尾：小猫走到门外淋雨又退回（门外平地只有 2 米，加上湿滑多滑的 0.5 米也不能走下台阶，否则走不回来）→ 老师撑伞从右边走来，蹲下摸头
                // → 黑屏四句字幕 → CG 留空（黑屏）→ 最后一句 → 保持黑屏（下一章跳转与通关存档暂不实现）
                var end = NewTimeline("End", DirectorWrapMode.Hold);
                var teacher = this["Teacher"];
                var umbrella = this["Teacher_Umbrella"];
                float z = teacher.position.z;
                Vector3 far = new(233, .85f, z), step = new(223.6f, 2.85f, z), near = new(222.3f, 3.85f, z), crouch = new(222.3f, 3.45f, z);
                Vector3 up = new(0, 1.3f, 0);
                end.Focus(0, 11.5, this["Focus_End"], 1.2f, 1.5f);
                // 走出门淋到雨，退回，烦躁
                end.Player(0, .2, 1);
                end.Player(.2, 1.25, 0);
                end.Player(1.45, .2, -1);
                end.Show(this["Bubble_Annoyed"], 1.8, 2, post);
                // 老师撑伞从右边走来，走到小猫面前蹲下
                end.Show(teacher, 3, 8.5, post);
                end.Show(umbrella, 3, 8.5, post);
                end.Move(teacher, 3, 3.5, far, step, false);
                end.Move(umbrella, 3, 3.5, far + up, step + up, false);
                end.Move(teacher, 6.5, .8, step, near, false);
                end.Move(umbrella, 6.5, .8, step + up, near + up, false);
                end.Move(teacher, 7.4, .4, near, crouch);
                end.Move(umbrella, 7.4, .4, near + up, crouch + up);
                // 抚摸小猫的头，小猫贴近老师（靠湿滑多滑一点）
                end.Player(1.65, 6.35, 0);
                end.Player(8, .05, 1);
                for (int i = 0; i < 6; i++)
                    end.Show(this[i % 2 == 0 ? "Hand_Up" : "Hand_Down"], 8.2 + i * .4, .4, post);
                // 黑屏四句字幕 → CG 渐入→ 直接黑屏 → 最后一句 → 第二章结束
                end.Fade(10.5, 1.5, 0, 1);
                double subEnd = end.Sequence(12.5, 3.4, .3, sub, SpeakerHeight, ("ch02.end.sub.01", null), ("ch02.end.sub.02", null), ("ch02.end.sub.03", null), ("ch02.end.sub.04", null));
                double cgStart = subEnd + .3, cgEnd = cgStart + 6.5;
                var cg = AssetDatabase.LoadAssetAtPath<Texture2D>(Ch02PlaceholderAssets.CgPath) ?? throw new InvalidOperationException("[Ch02FlowBuilder] 缺少 CG。");
                end.Image(cgStart, 6.5, cg, 1.5f);
                end.Say(cgEnd + .4, 3.5, "ch02.end.sub.05", sub);
                double total = cgEnd + 4.6;
                HoldAfterEnd(end.Fade(12, total - 12, 1, 1));
                end.Player(8.05, total - 8.05, 0);
                end.Save();
                var completion = new SerializedObject(end.Director.gameObject.AddComponent<ChapterCompletion>());
                completion.FindProperty("_ending").objectReferenceValue = end.Director;
                completion.FindProperty("_nextScene").stringValue = NextScene;
                completion.ApplyModifiedPropertiesWithoutUndo();
                Trigger(NewTriggerPoint("Trigger_End", new Vector3(220.5f, 3, Z(220.5f))), end.Director, new Vector3(1.5f, 6, 8), new Vector3(0, 2, 0), true);
            }
        }
    }
}
