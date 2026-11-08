using System;
using System.Linq;
using TeachersCat.Gameplay;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 技能页的实机演示自动录制（菜单 Tools/TeachersCat/Record Skill Demos，可重复运行）：
    /// 逐段打开章节、进 Play、跳过开场、把猫放到固定位置，按脚本操作猫（演出控制，不走玩家按键），
    /// 用 Unity Recorder 录 Game 视图到 Art/UI/SkillDemos/<名字>.mp4，录完退出 Play 再录下一段。录完重跑 Setup Menus 接到技能页。
    /// 录制时停用场景里全部 UI Toolkit 面板（音符条、开发者面板等）和技能页本身。
    /// </summary>
    [InitializeOnLoad]
    public static class SkillDemoRecorder
    {
        private const string IndexKey = "SkillDemo.Index", PhaseKey = "SkillDemo.Phase", MissingKey = "SkillDemo.OnlyMissing", OnlyKey = "SkillDemo.Only";
        private const string OutDir = "Assets/_Project/Art/UI/SkillDemos/";
        private const string Ch01 = "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity", Ch02 = "Assets/_Project/Scenes/Chapters/Ch02_Rain.unity";
        private const float Settle = 1.4f;   // 放好猫后等镜头跟上再开录
        private const int Width = 1280, Height = 720, Fps = 30;

        /// <summary>一帧的操作：水平方向（-1…1）与跳跃键是否按住。</summary>
        private readonly struct Step
        {
            public readonly float Move;
            public readonly bool Jump;
            public Step(float move, bool jump) { Move = move; Jump = jump; }
        }

        private sealed class Demo
        {
            public string Name, Scene;
            public float X, Y, Duration;
            public int Facing;
            public bool Lightning;
            // 镜头：注视点（NaN 为跟着猫）与放大倍率的倍数；游玩镜头拉得很远，技能页的小画面里猫太小
            public float FocusX = float.NaN, FocusY = .9f, Zoom = 1.7f;          // 不锁操作（锁着时落雷暂停），开录时安排一道雷劈在猫这一列
            public Func<float, Step> Script;
        }

        // 跳跃键在 [a, b) 内按住
        private static bool Held(float t, float a, float b) => t >= a && t < b;
        // 在 [a, b) 内连按（按 0.06 秒、松 0.06 秒），贴上墙的那一刻一定有一次按下
        private static bool Mash(float t, float a, float b) => Held(t, a, b) && (int)((t - a) / .06f) % 2 == 0;

        private static readonly Demo[] Demos =
        {
            // 第 1 章主街 x 49–57：头顶只有单向平台
            new() { Name = "Ch01_Move", Scene = Ch01, X = 49, Y = .5f, Facing = 1, Duration = 3.2f,
                Script = t => new Step(t < 1.6f ? 1 : -1, false) },
            new() { Name = "Ch01_Jump", Scene = Ch01, X = 49, FocusX = 50.5f, FocusY = 1.3f, Y = .5f, Facing = 1, Duration = 3.2f,
                Script = t => new Step(t < .55f ? 1 : t >= 1.6f && t < 2.15f ? -1 : 0, Held(t, .05f, .35f) || Held(t, 1.65f, 1.95f)) },
            // 第 1 章 x 31–40 的平地，左边 Terrain_30_42 是 5 米高的墙：往左跑、起跳贴墙、蹬墙弹回右边
            new() { Name = "Ch01_WallJump", Scene = Ch01, X = 35, FocusX = 33.5f, FocusY = 1.6f, Zoom = 1.5f, Y = .5f, Facing = -1, Duration = 3.2f,
                // 11-07：蹬墙那一下同时往右，按住跳跃到最高点，弧线的上半段往右走，像真的蹬出去（原来蹬完停着、到 1.9 秒才往右）
                Script = t => new Step(t < .8f ? -1 : t < 1.7f ? 1 : 0, Held(t, .4f, .6f) || Mash(t, .66f, .76f) || Held(t, .78f, 1.1f)) },
            // 第 2 章主街 x 45–49：两边的单向平台之间，原地二段跳
            new() { Name = "Ch02_DoubleJump", Scene = Ch02, X = 47, FocusX = 47, FocusY = 1.9f, Zoom = 1.4f, Y = .5f, Facing = 1, Duration = 3.2f,
                Script = t => new Step(0, Held(t, .1f, .4f) || Held(t, .62f, .9f)) },
            // 第 2 章 x 127–132：左边 Terrain_126_11 是 14 米高的墙。往左跑、起跳、空中二段跳、贴墙连按跳蹬墙弹回右边
            new() { Name = "Ch02_DoubleWallJump", Scene = Ch02, X = 130.5f, FocusX = 128.8f, FocusY = 2.6f, Zoom = 1.3f, Y = .5f, Facing = -1, Duration = 3.4f,
                Script = t => new Step(t < 1.05f ? -1 : t < 2.1f ? 1 : 0, Held(t, .25f, .45f) || Held(t, .62f, .82f) || Mash(t, .9f, 1.02f) || Held(t, 1.02f, 1.4f)) },
            new() { Name = "Ch02_Lightning", Scene = Ch02, X = 47, Y = .5f, Facing = 1, Duration = 3.4f, Lightning = true,
                Script = t => new Step(0, false) },
        };

        private static RecorderController _controller;
        private static float _phaseStart;
        private static bool _jumpWasHeld;

        static SkillDemoRecorder()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.update += Tick;
        }

        private static int Index
        {
            get => SessionState.GetInt(IndexKey, -1);
            set => SessionState.SetInt(IndexKey, value);
        }

        // 0 等进 Play；1 跳过开场、放猫；2 等镜头；3 录制中；4 等退出
        private static int Phase
        {
            get => SessionState.GetInt(PhaseKey, 0);
            set => SessionState.SetInt(PhaseKey, value);
        }

        [MenuItem("Tools/TeachersCat/Record Skill Demos")]
        public static void RecordAll()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[SkillDemoRecorder] 先退出 Play"); return; }
            System.IO.Directory.CreateDirectory(OutDir);
            SessionState.SetBool(MissingKey, false);
            SessionState.EraseString(OnlyKey);
            Index = 0;
            StartCurrent();
        }

        /// <summary>只录还没有视频文件的几段（新加的演示）。</summary>
        [MenuItem("Tools/TeachersCat/Record Missing Skill Demos")]
        public static void RecordMissing()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[SkillDemoRecorder] 先退出 Play"); return; }
            System.IO.Directory.CreateDirectory(OutDir);
            SessionState.SetBool(MissingKey, true);
            SessionState.EraseString(OnlyKey);
            Index = 0;
            StartCurrent();
        }

        /// <summary>只重录两段蹬墙跳（11-07 改了输入）。</summary>
        [MenuItem("Tools/TeachersCat/Record Wall Jump Demos")]
        public static void RecordWallJumps()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[SkillDemoRecorder] 先退出 Play"); return; }
            System.IO.Directory.CreateDirectory(OutDir);
            SessionState.SetBool(MissingKey, false);
            SessionState.SetString(OnlyKey, "Ch01_WallJump,Ch02_DoubleWallJump");
            Index = 0;
            StartCurrent();
        }

        private static bool Skip(Demo demo)
        {
            string only = SessionState.GetString(OnlyKey, "");
            if (only.Length > 0) return Array.IndexOf(only.Split(','), demo.Name) < 0;
            return SessionState.GetBool(MissingKey, false) && System.IO.File.Exists(OutDir + demo.Name + ".mp4");
        }

        private static void StartCurrent()
        {
            if (Index < 0) return;
            while (Index < Demos.Length && Skip(Demos[Index])) Index++;
            if (Index >= Demos.Length)
            {
                Index = -1;
                SessionState.EraseString(OnlyKey);
                EditorSceneManager.OpenScene(Ch01, OpenSceneMode.Single);
                AssetDatabase.Refresh();
                Debug.Log("[SkillDemoRecorder] 全部录完，重跑 Setup Menus 接到技能页");
                return;
            }
            var demo = Demos[Index];
            var scene = EditorSceneManager.OpenScene(demo.Scene, OpenSceneMode.Single);
            // 技能页会暂停游戏：只在这次 Play 里关掉（不存盘，下一段重新打开场景时丢掉）
            foreach (var t in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).Where(t => t.name == "SkillIntro"))
                t.gameObject.SetActive(false);
            Phase = 0;
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (Index < 0) return;
            if (change == PlayModeStateChange.EnteredPlayMode)
            {
                Phase = 1;
                _phaseStart = -1;
            }
            else if (change == PlayModeStateChange.EnteredEditMode)
            {
                Index++;
                EditorApplication.delayCall += StartCurrent;
            }
        }

        private static void Tick()
        {
            if (Index < 0 || Index >= Demos.Length || !EditorApplication.isPlaying) return;
            var demo = Demos[Index];
            var player = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
            if (!player) return;
            if (Phase >= 2) Frame(demo, player);
            switch (Phase)
            {
                case 1:
                    if (Time.frameCount < 10) return;
                    foreach (var document in UnityEngine.Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None)) document.enabled = false;
                    var director = UnityEngine.Object.FindFirstObjectByType<ChapterDirector>();
                    if (director) director.SkipToPlay();
                    player.SetCutsceneControl(true, 0);
                    player.PlaceAt(demo.X, demo.Y);
                    player.HaltInPlace(demo.Facing);
                    _phaseStart = Time.time;
                    Phase = 2;
                    break;
                case 2:
                    player.SetCutsceneControl(true, 0);
                    if (Time.time - _phaseStart < Settle) return;
                    if (demo.Lightning) player.SetCutsceneControl(false);
                    BeginRecording(demo.Name);
                    if (demo.Lightning)
                    {
                        var strikes = UnityEngine.Object.FindFirstObjectByType<LightningStrikes>();
                        if (strikes)
                        {
                            strikes.DemoStrike(1.4f, 0);
                            var cat = player;
                            strikes.Struck += (at, hit) => Debug.Log($"[SkillDemoRecorder] 落雷 x {at.x:F2}，猫 x {cat.transform.position.x:F2}，劈中 {hit}");
                        }
                        else Debug.LogWarning("[SkillDemoRecorder] 场景里没有 LightningStrikes");
                    }
                    _jumpWasHeld = false;
                    _phaseStart = Time.time;
                    Phase = 3;
                    break;
                case 3:
                    float t = Time.time - _phaseStart;
                    if (!demo.Lightning)
                    {
                        var input = demo.Script(t);
                        player.SetCutsceneControl(true, input.Move);
                        if (input.Jump != _jumpWasHeld) player.CutsceneJump(input.Jump);
                        _jumpWasHeld = input.Jump;
                    }
                    if (t < demo.Duration) return;
                    _controller?.StopRecording();
                    _controller = null;
                    Debug.Log($"[SkillDemoRecorder] 录好 {demo.Name}");
                    Phase = 4;
                    EditorApplication.isPlaying = false;
                    break;
            }
        }

        private static void Frame(Demo demo, PlayerController player)
        {
            var camera = UnityEngine.Object.FindFirstObjectByType<TeachersCat.Rendering.PathOrbitCamera>();
            if (!camera) return;
            var cat = player.transform.position;
            var point = float.IsNaN(demo.FocusX) ? new Vector3(cat.x, cat.y + demo.FocusY, cat.z) : new Vector3(demo.FocusX, demo.FocusY, cat.z);
            camera.SetFocusOverride(point, 1, demo.Zoom);
        }

        private static void BeginRecording(string name)
        {
            var settings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
            var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
            movie.name = name;
            movie.Enabled = true;
            movie.EncoderSettings = new CoreEncoderSettings
            {
                Codec = CoreEncoderSettings.OutputCodec.MP4,
                EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High,
            };
            movie.CaptureAlpha = false;
            movie.CaptureAudio = false;
            movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = Width, OutputHeight = Height };
            movie.OutputFile = System.IO.Path.GetFullPath(OutDir + name);
            settings.AddRecorderSettings(movie);
            settings.SetRecordModeToManual();
            settings.FrameRate = Fps;
            settings.FrameRatePlayback = FrameRatePlayback.Constant;
            settings.CapFrameRate = true;
            _controller = new RecorderController(settings);
            _controller.PrepareRecording();
            _controller.StartRecording();
        }
    }
}
