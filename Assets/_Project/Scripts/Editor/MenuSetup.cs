using System.Collections.Generic;
using System.Linq;
using TeachersCat.Bootstrap;
using TeachersCat.Gameplay;
using TeachersCat.Progress;
using TeachersCat.UI;
using UnityEditor;
using UnityEditor.Localization;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 主菜单和 ESC 菜单（可重复运行）：UI 字符串表、PanelSettings、MainMenu 场景（构建列表第一个）、五章各加 PauseMenu、DeveloperPanel，
    /// 有音符的章节加进度条，并数出每章音符总数。重建章节流程（Build Ch01 Flow、Build Ch02 Flow）或改动音符后要再跑。
    /// </summary>
    public static class MenuSetup
    {
        private const string MenuScene = "Assets/_Project/Scenes/MainMenu.unity";
        private const string PreviewScene = "Assets/_Project/Scenes/Sandbox/MainMenuPreview/MainMenuPreview.unity";
        private const string ChapterDir = "Assets/_Project/Scenes/Chapters/";
        private const string Documents = "Assets/_Project/UI/Documents/";
        private const string PanelPath = "Assets/_Project/UI/PanelSettings/PS_Menu.asset";
        private const string ThemePath = "Assets/_Project/UI/Styles/Runtime.tss";
        private const string TableDir = "Assets/_Project/Localization/Tables";
        private const string NoteTotalsPath = "Assets/_Project/Data/Progress/ChapterNoteTotals.asset";
        private const string PauseName = "PauseMenu", HudName = "NoteHud", DeveloperName = "DeveloperPanel";
        private const string Ch01Ending = "TL_Ch01_T8";
        // 同一个 PanelSettings 上的叠放顺序：进度条在最下，ESC 菜单盖住它，开发者面板在最上
        private const float HudOrder = 0, PauseOrder = 1, DeveloperOrder = 2, SkillIntroOrder = 3;
        private const string SkillIntroName = "SkillIntro", SkillDemoDir = "Assets/_Project/Art/UI/SkillDemos/", CatArt = "Assets/_Project/Art/Characters/Cat/";
        // 进关前的技能页：第 1 章 左右走、跳跃、蹬墙跳；第 2 章 二段跳、雷电。视频放 Art/UI/SkillDemos/<名字>.mp4（实机录的循环片段），没有时显示猫的一帧
        private static readonly (string Video, string Hint, SkillIntroEntry.KeyKind Keys, string Fallback)[][] SkillPages =
        {
            new[]
            {
                ("Ch01_Move", "ui.skill.move", SkillIntroEntry.KeyKind.Move, "Run/T_Cat_Run_01.png"),
                ("Ch01_Jump", "ui.skill.jump", SkillIntroEntry.KeyKind.Jump, "Jump/T_Cat_Jump_03.png"),
                ("Ch01_WallJump", "ui.skill.walljump", SkillIntroEntry.KeyKind.Jump, "Jump/T_Cat_Jump_03.png"),
            },
            new[]
            {
                // 策划 11-07：第 2 章教二段跳和二段跳接蹬墙跳（落雷那页不要了）
                ("Ch02_DoubleJump", "ui.skill.doublejump", SkillIntroEntry.KeyKind.Jump, "Jump/T_Cat_Jump_03.png"),
                ("Ch02_DoubleWallJump", "ui.skill.doublewalljump", SkillIntroEntry.KeyKind.None, "Jump/T_Cat_Jump_03.png"),
            },
        };
        private static readonly string[] Chapters = { "Ch01_Funeral", "Ch02_Rain", "Ch03_PianoRoom", "Ch04_Classroom", "Ch05_LateNight" };

        private static readonly (string Key, string Zh, string En)[] Strings =
        {
            ("ui.title", "老师的猫", "The Teacher's Cat"),
            ("ui.title.sub", "一段旋律，一场告别。", "One melody, one farewell."),
            ("ui.language.short.zh", "中", "中"),
            ("ui.language.short.en", "EN", "EN"),
            ("ui.menu.start", "开始旅程", "Begin"),
            ("ui.menu.continue", "继续旅程", "Continue"),
            ("ui.menu.chapters", "章节", "Chapters"),
            ("ui.menu.settings", "设置", "Settings"),
            ("ui.menu.quit", "退出", "Quit"),
            ("ui.menu.back", "返回", "Back"),
            ("ui.confirm.overwrite", "开始新的旅程会覆盖现有存档。", "Starting over replaces your saved progress."),
            ("ui.confirm.yes", "覆盖并开始", "Replace and Begin"),
            ("ui.confirm.no", "取消", "Cancel"),
            ("ui.dev.title", "开发者模式（T 退出）", "Developer Mode (T to exit)"),
            ("ui.dev.keys", "M 跳过开场   F8 输入诊断", "M skip opening   F8 input log"),
            ("ui.dev.fill", "满", "Full"),
            ("ui.dev.empty", "清", "None"),
            ("ui.dev.collect", "捡满本局音符", "Collect All Notes"),
            ("ui.dev.complete", "直接通关本章", "Finish Chapter"),
            ("ui.dev.clear", "清空存档", "Delete Save"),
            ("ui.dev.clear.confirm", "再按一次确认", "Press Again to Confirm"),
            ("ui.chapters.back", "\u2190 返回", "\u2190 Back"),
            ("ui.chapters.thanks", "感谢您的游玩！更多章节正在开发中，敬请期待。", "Thank you for playing! More chapters are on the way."),
            ("ui.version", "v {0} demo", "v {0} demo"),
            ("ui.skill.move", "{0}  左右移动", "{0}  Move left and right"),
            ("ui.skill.jump", "{0}  跳跃", "{0}  Jump"),
            ("ui.skill.walljump", "贴着墙时按 {0}  蹬墙跳", "Press {0} against a wall to wall jump"),
            ("ui.skill.doublejump", "跳跃腾空时按 {0}  二段跳", "Press {0} while in the air to double jump"),
            ("ui.skill.doublewalljump", "二段跳可以和蹬墙跳配合使用", "Double jump works together with wall jumps"),
            ("ui.skill.lightning", "光柱亮起，这一列马上落雷：被劈中会掉音符", "When a column lights up, lightning strikes it: getting hit drops notes"),
            ("ui.skill.skip", "按任意键继续", "Press any key to continue"),
            ("ui.skill.nav.first", "{1}  下一项", "{1}  Next"),
            ("ui.skill.nav", "{0}  上一项　　　{1}  下一项", "{0}  Previous      {1}  Next"),
            ("ui.skill.nav.last", "{0}  上一项", "{0}  Previous"),
            ("ui.skill.nav.only", " ", " "),
            ("ui.skill.skip", "跳过", "Skip"),
            ("ui.skill.start", "开始", "Start"),
            ("ui.chapter.short.01", "第 1 章", "Chapter 1"),
            ("ui.chapter.short.02", "第 2 章", "Chapter 2"),
            ("ui.chapter.short.03", "第 3 章", "Chapter 3"),
            ("ui.chapter.short.04", "第 4 章", "Chapter 4"),
            ("ui.chapter.short.05", "第 5 章", "Chapter 5"),
            ("ui.chapter.01", "第一章 葬礼", "Chapter 1  The Funeral"),
            ("ui.chapter.02", "第二章 雷雨天", "Chapter 2  The Storm"),
            ("ui.chapter.03", "第三章 猫步成曲", "Chapter 3  Cat Steps, Piano Keys"),
            ("ui.chapter.04", "第四章 奇妙课堂夜", "Chapter 4  A Night in the Classroom"),
            ("ui.chapter.05", "第五章 远方的思念", "Chapter 5  Missing You from Afar"),
            ("ui.pause.title", "暂停", "Paused"),
            ("ui.pause.resume", "继续", "Resume"),
            ("ui.pause.restart", "重新开始本章", "Restart Chapter"),
            ("ui.pause.totitle", "回到标题", "Back to Title"),
            ("ui.settings.sound", "声音", "Sound"),
            ("ui.settings.display", "画面", "Display"),
            ("ui.settings.keys", "键位", "Keys"),
            ("ui.settings.language", "语言", "Language"),
            ("ui.settings.master", "主音量", "Master"),
            ("ui.settings.music", "音乐", "Music"),
            ("ui.settings.sfx", "音效", "Effects"),
            ("ui.settings.ambience", "环境音", "Ambience"),
            ("ui.settings.mode", "显示模式", "Mode"),
            ("ui.settings.fullscreen", "全屏", "Fullscreen"),
            ("ui.settings.borderless", "无边框窗口", "Borderless"),
            ("ui.settings.windowed", "窗口", "Windowed"),
            ("ui.settings.resolution", "分辨率", "Resolution"),
            ("ui.settings.vsync", "垂直同步", "V-Sync"),
            ("ui.settings.framerate", "帧率上限", "Frame Limit"),
            ("ui.settings.unlimited", "不限", "Unlimited"),
            ("ui.settings.on", "开", "On"),
            ("ui.settings.off", "关", "Off"),
            ("ui.settings.apply", "应用", "Apply"),
            ("ui.settings.cancel", "取消", "Cancel"),
            ("ui.settings.keep", "是否保留画面改动？", "Keep these display settings?"),
            ("ui.settings.keep.yes", "是", "Yes"),
            ("ui.settings.keep.no", "否（{0}）", "No ({0})"),
            ("ui.settings.reset", "恢复默认", "Reset to Default"),
            ("ui.settings.presskey", "请按键...", "Press a key..."),
            ("ui.language.zh", "简体中文", "简体中文"),
            ("ui.language.en", "English", "English"),
            ("ui.key.move.left", "向左", "Left"),
            ("ui.key.move.right", "向右", "Right"),
            ("ui.key.move.up", "向上", "Up"),
            ("ui.key.move.down", "向下", "Down"),
            ("ui.key.move.negative", "左移", "Move Left"),
            ("ui.key.move.positive", "右移", "Move Right"),
            ("ui.key.jump", "跳跃", "Jump"),
            ("ui.key.crouch", "下蹲", "Crouch"),
            ("ui.key.dash", "加速键", "Boost Key"),
            ("ui.key.advance", "推进对白", "Advance Dialogue"),
            ("ui.settings.conflict", "这个键已用于「{0}」，没有更改", "This key is already used for \"{0}\". Nothing changed."),
            ("ui.settings.reservedkey", "开发者模式", "Developer Mode"),
            ("ui.settings.dashmode", "加速方式", "Boost Mode"),
            ("ui.settings.dashmode.doubletap", "双击方向键", "Double-tap Direction"),
            ("ui.settings.dashmode.key", "单键", "Single Key"),
            ("ui.key.restart", "重开本章", "Restart"),
        };

        [MenuItem("Tools/TeachersCat/Setup Menus")]
        private static void Setup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            string previous = SceneManager.GetActiveScene().path;
            AddStrings();
            Panel();
            NoteTotals();
            BuildMenuScene(MenuScene);
            // 预览场景：不进构建列表，显示全部按钮（正式场景没有存档时不显示继续旅程）
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(PreviewScene));
            BuildMenuScene(PreviewScene);
            var totals = new int[Chapters.Length];
            for (int i = 0; i < Chapters.Length; i++) totals[i] = SetupChapter(ChapterDir + Chapters[i] + ".unity", i);
            WriteNoteTotals(totals);
            AddToBuild();
            AssetDatabase.SaveAssets();
            if (!string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
            Debug.Log("[MenuSetup] 完成");
        }

        private static void AddStrings()
        {
            var collection = LocalizationEditorSettings.GetStringTableCollection("UI")
                ?? LocalizationEditorSettings.CreateStringTableCollection("UI", TableDir);
            foreach (var table in collection.StringTables)
            {
                bool zh = table.LocaleIdentifier.Code.StartsWith("zh");
                foreach (var (key, chinese, english) in Strings) table.AddEntry(key, zh ? chinese : english);
                EditorUtility.SetDirty(table);
            }
            EditorUtility.SetDirty(collection.SharedData);
        }

        private static PanelSettings Panel()
        {
            var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelPath);
            if (!panel)
            {
                panel = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(panel, PanelPath);
            }
            panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1920, 1080);
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.match = 1;
            panel.sortingOrder = 100;
            EditorUtility.SetDirty(panel);
            return panel;
        }

        private static VisualTreeAsset Tree(string name) => AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(Documents + name + ".uxml");

        // 换场景时没人引用的资源会被卸载，手里的引用变成空的：PanelSettings 要在开好场景之后再读
        private static PanelSettings LoadPanel() => AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelPath);

        private static void BuildMenuScene(string path)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Main Camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.96f, .95f, .93f);
            // 原来没有 AudioListener，主页的按钮音一直没声音
            camera.gameObject.AddComponent<AudioListener>();
            AudioSetup.AddLimiter(camera.gameObject);
            EventSystemIn(scene);
            var music = new GameObject("Music").AddComponent<TeachersCat.Audio.ChapterMusic>();
            var musicSo = new SerializedObject(music);
            var tracks = musicSo.FindProperty("_tracks");
            tracks.arraySize = 1;
            tracks.GetArrayElementAtIndex(0).objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioSetup.ThemePath);
            musicSo.FindProperty("_playVolume").floatValue = .7f;
            musicSo.ApplyModifiedPropertiesWithoutUndo();
            var go = new GameObject("MainMenu");
            go.AddComponent<UIDocument>().panelSettings = LoadPanel();
            var menu = go.AddComponent<MainMenu>();
            var so = new SerializedObject(menu);
            so.FindProperty("_settingsPage").objectReferenceValue = Tree("SettingsPage");
            so.FindProperty("_blurShader").objectReferenceValue = BlurShader;
            AudioSetup.AssignMenuSounds(so);
            so.FindProperty("_mainPage").objectReferenceValue = Tree("MainMenuPage");
            so.FindProperty("_chapterPage").objectReferenceValue = Tree("ChapterSelectPage");
            so.FindProperty("_confirmPage").objectReferenceValue = Tree("ConfirmPage");
            so.FindProperty("_noteTotals").objectReferenceValue = NoteTotals();
            var scenes = so.FindProperty("_chapterScenes");
            scenes.arraySize = Chapters.Length;
            for (int i = 0; i < Chapters.Length; i++) scenes.GetArrayElementAtIndex(i).stringValue = Chapters[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            AddDeveloperPanel(null);
            EditorSceneManager.SaveScene(scene, path);
        }

        // 一章的菜单和进度：ESC 菜单、开发者面板、音符进度条。返回这一章的音符总数
        private static int SetupChapter(string path, int index)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var roots = scene.GetRootGameObjects();
            var parent = roots.FirstOrDefault(g => g.name == "[System]")?.transform;
            var old = parent ? parent.Find(PauseName) : null;
            if (old) Object.DestroyImmediate(old.gameObject);
            var go = new GameObject(PauseName);
            if (parent) go.transform.SetParent(parent, false);
            var document = go.AddComponent<UIDocument>();
            document.panelSettings = LoadPanel();
            document.sortingOrder = PauseOrder;
            var menu = go.AddComponent<PauseMenu>();
            var so = new SerializedObject(menu);
            so.FindProperty("_settingsPage").objectReferenceValue = Tree("SettingsPage");
            so.FindProperty("_blurShader").objectReferenceValue = BlurShader;
            AudioSetup.AssignMenuSounds(so);
            so.FindProperty("_pausePage").objectReferenceValue = Tree("PausePage");
            so.FindProperty("_titleScene").stringValue = System.IO.Path.GetFileNameWithoutExtension(MenuScene);
            so.ApplyModifiedPropertiesWithoutUndo();
            var binder = go.AddComponent<ChapterPauseBinder>();
            var director = roots.SelectMany(g => g.GetComponentsInChildren<ChapterDirector>(true)).FirstOrDefault();
            if (!director) Debug.LogWarning($"[MenuSetup] {scene.name} 没有 ChapterDirector，重新开始本章不会生效");
            var bind = new SerializedObject(binder);
            bind.FindProperty("_director").objectReferenceValue = director;
            bind.ApplyModifiedPropertiesWithoutUndo();
            var developer = AddDeveloperPanel(parent);
            AddSkillIntro(parent, index);
            int total = AddNoteHud(roots, parent, director, developer, index);
            EventSystemIn(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return total;
        }

        private static Shader BlurShader => AssetDatabase.LoadAssetAtPath<Shader>("Assets/_Project/Rendering/Shaders/UI/UI_GaussianBlur.shader");

        private static void AddSkillIntro(Transform parent, int index)
        {
            var old = parent ? parent.Find(SkillIntroName) : null;
            if (old) Object.DestroyImmediate(old.gameObject);
            if (index >= SkillPages.Length) return;
            var go = new GameObject(SkillIntroName);
            if (parent) go.transform.SetParent(parent, false);
            var document = go.AddComponent<UIDocument>();
            document.panelSettings = LoadPanel();
            document.sortingOrder = SkillIntroOrder;
            var intro = go.AddComponent<SkillIntro>();
            var so = new SerializedObject(intro);
            so.FindProperty("_page").objectReferenceValue = Tree("SkillIntroPage");
            so.FindProperty("_blurShader").objectReferenceValue = BlurShader;
            var list = so.FindProperty("_entries");
            var pages = SkillPages[index];
            list.arraySize = pages.Length;
            for (int i = 0; i < pages.Length; i++)
            {
                var item = list.GetArrayElementAtIndex(i);
                var video = AssetDatabase.LoadAssetAtPath<UnityEngine.Video.VideoClip>(SkillDemoDir + pages[i].Video + ".mp4");
                if (!video) Debug.Log($"[MenuSetup] 技能页还没有视频：{SkillDemoDir}{pages[i].Video}.mp4");
                item.FindPropertyRelative("Video").objectReferenceValue = video;
                item.FindPropertyRelative("Fallback").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>(CatArt + pages[i].Fallback);
                item.FindPropertyRelative("HintKey").stringValue = pages[i].Hint;
                item.FindPropertyRelative("Keys").enumValueIndex = (int)pages[i].Keys;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static DeveloperPanel AddDeveloperPanel(Transform parent)
        {
            var old = parent ? parent.Find(DeveloperName) : null;
            if (old) Object.DestroyImmediate(old.gameObject);
            var go = new GameObject(DeveloperName);
            if (parent) go.transform.SetParent(parent, false);
            var document = go.AddComponent<UIDocument>();
            document.panelSettings = LoadPanel();
            document.sortingOrder = DeveloperOrder;
            var panel = go.AddComponent<DeveloperPanel>();
            var so = new SerializedObject(panel);
            so.FindProperty("_page").objectReferenceValue = Tree("DeveloperPanel");
            so.FindProperty("_totals").objectReferenceValue = NoteTotals();
            so.ApplyModifiedPropertiesWithoutUndo();
            return panel;
        }

        // 第 3–5 章还没有 ChapterNoteField（音符捡不了），只数总数
        private static int AddNoteHud(GameObject[] roots, Transform parent, ChapterDirector director, DeveloperPanel developer, int index)
        {
            var all = roots.SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToList();
            var fragments = all.FirstOrDefault(t => t.name == "Fragments");
            var pickups = roots.SelectMany(g => g.GetComponentsInChildren<FragmentPickup>(true)).ToArray();
            int total = (fragments ? fragments.childCount : 0) + pickups.Length;
            var old = parent ? parent.Find(HudName) : null;
            if (old) Object.DestroyImmediate(old.gameObject);
            var field = roots.SelectMany(g => g.GetComponentsInChildren<ChapterNoteField>(true)).FirstOrDefault();
            if (!field) return total;

            var fieldSo = new SerializedObject(field);
            var list = fieldSo.FindProperty("_pickups");
            list.arraySize = pickups.Length;
            for (int i = 0; i < pickups.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = pickups[i];
            fieldSo.ApplyModifiedPropertiesWithoutUndo();

            var go = new GameObject(HudName);
            if (parent) go.transform.SetParent(parent, false);
            var document = go.AddComponent<UIDocument>();
            document.panelSettings = LoadPanel();
            document.sortingOrder = HudOrder;
            var hud = go.AddComponent<NoteHud>();
            var hudSo = new SerializedObject(hud);
            hudSo.FindProperty("_page").objectReferenceValue = Tree("NoteHud");
            hudSo.ApplyModifiedPropertiesWithoutUndo();
            var binder = new SerializedObject(go.AddComponent<ChapterProgressBinder>());
            binder.FindProperty("_director").objectReferenceValue = director;
            binder.FindProperty("_notes").objectReferenceValue = field;
            binder.FindProperty("_completion").objectReferenceValue = CompletionOf(roots, all, index);
            binder.FindProperty("_player").objectReferenceValue = roots.SelectMany(g => g.GetComponentsInChildren<PlayerController>(true)).FirstOrDefault();
            binder.FindProperty("_developerPanel").objectReferenceValue = developer;
            binder.ApplyModifiedPropertiesWithoutUndo();
            return total;
        }

        // 第 2 章的通关组件由 Ch02FlowBuilder 放；第 1 章的结尾原来停在黑场，这里补上，播完结算并进第 2 章
        private static ChapterCompletion CompletionOf(GameObject[] roots, List<Transform> all, int index)
        {
            var completion = roots.SelectMany(g => g.GetComponentsInChildren<ChapterCompletion>(true)).FirstOrDefault();
            if (completion || index != 0) return completion;
            var ending = all.FirstOrDefault(t => t.name == Ch01Ending)?.GetComponent<PlayableDirector>();
            if (!ending)
            {
                Debug.LogWarning($"[MenuSetup] 第 1 章没有 {Ch01Ending}，通关不会结算");
                return null;
            }
            completion = ending.gameObject.AddComponent<ChapterCompletion>();
            var so = new SerializedObject(completion);
            so.FindProperty("_ending").objectReferenceValue = ending;
            so.FindProperty("_nextScene").stringValue = Chapters[1];
            so.ApplyModifiedPropertiesWithoutUndo();
            return completion;
        }

        private static ChapterNoteTotals NoteTotals()
        {
            var asset = AssetDatabase.LoadAssetAtPath<ChapterNoteTotals>(NoteTotalsPath);
            if (asset) return asset;
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Data/Progress")) AssetDatabase.CreateFolder("Assets/_Project/Data", "Progress");
            asset = ScriptableObject.CreateInstance<ChapterNoteTotals>();
            AssetDatabase.CreateAsset(asset, NoteTotalsPath);
            return asset;
        }

        private static void WriteNoteTotals(int[] totals)
        {
            var asset = NoteTotals();
            var so = new SerializedObject(asset);
            var list = so.FindProperty("_totals");
            list.arraySize = totals.Length;
            for (int i = 0; i < totals.Length; i++) list.GetArrayElementAtIndex(i).intValue = totals[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
            Debug.Log($"[MenuSetup] 每章音符数：{string.Join(", ", totals)}");
        }

        // 只启用新 Input System：UI Toolkit 的导航和点击经 EventSystem 的这个模块
        private static void EventSystemIn(Scene scene)
        {
            if (scene.GetRootGameObjects().Any(g => g.GetComponentInChildren<EventSystem>(true))) return;
            var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            SceneManager.MoveGameObjectToScene(go, scene);
        }

        private static void AddToBuild()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes.Where(s => s.path != MenuScene));
            scenes.Insert(0, new EditorBuildSettingsScene(MenuScene, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
