using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using TeachersCat.Audio;
using TeachersCat.Bootstrap;
using TeachersCat.Gameplay;
using TeachersCat.Narrative;
using TeachersCat.Progress;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 音频接入（菜单 Tools/TeachersCat/Setup Audio，可重复运行）：用钢琴采样按主题曲翻奏的音符表渲染各章音符旋律和界面音（不用 Jam 的录音），
    /// 设置背景钢琴曲的导入方式，给第 1、2 章接上背景音乐、音符旋律、猫与雷电的音效、环境音和演出里的音效。素材来源见 Audio/CREDITS.md。
    /// </summary>
    public static class AudioSetup
    {
        private const string AudioDir = "Assets/_Project/Audio/";
        private const string NotesPath = AudioDir + "Melody/ThemeCover.txt";
        private const string MelodyDir = AudioDir + "Melody";
        private const string PianoDir = AudioDir + "Melody/Piano/";
        private const string MusicDir = AudioDir + "Music/";
        private const string DropPath = AudioDir + "SFX/SFX_NoteDrop.wav";
        private const string UiDir = AudioDir + "SFX/UI/";
        /// <summary>主页的背景音乐：Game Jam 的主题曲，原样使用（规则只许原样用在参赛作品里）。</summary>
        public const string ThemePath = AudioDir + "Music/MUS_Theme_Jam.wav";
        private const string DataDir = "Assets/_Project/Data/Audio";
        private const string TotalsPath = "Assets/_Project/Data/Progress/ChapterNoteTotals.asset";
        private const string AudioName = "Audio";
        private const string CueTrackName = "SoundCue";
        private const int Rate = 44100;
        private const float Tail = 1.4f;
        // 界面音：F 小调音阶，主菜单的钢琴键从上到下弹上去
        private static readonly int[] KeyNotes = { 65, 67, 68, 70, 72, 73, 75, 77 };
        private static readonly string[] NoteNames = { "C", "Cs", "D", "Ds", "E", "F", "Fs", "G", "Gs", "A", "As", "B" };

        private static readonly (int Chapter, string Scene, string[] Tracks, string Ambience, string Sheltered)[] Chapters =
        {
            (1, "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity", new[] { "MUS_Ch01_Chopin_Tristesse.mp3", "MUS_Ch01_Debussy_FlaxenHair.mp3" }, "AMB_Ch01_Wind.ogg", null),
            (2, "Assets/_Project/Scenes/Chapters/Ch02_Rain.unity", new[] { "MUS_Ch02_Bach_Chaconne.mp3" }, "AMB_Ch02_Rain.ogg", "AMB_Ch02_RainRoof.ogg"),
        };

        private struct Note
        {
            public float Time, Duration, Velocity;
            public int Midi;
        }

        private static readonly Dictionary<int, float[]> Samples = new();

        /// <summary>给 AudioListener 所在的物体加总输出限幅（主页由 Setup Menus 调用）。</summary>
        public static void AddLimiter(GameObject listener)
        {
            // 按名字取类型：新加的脚本有时要等编辑器程序集编过一次才进 Audio 程序集
            var type = System.Type.GetType("TeachersCat.Audio.OutputLimiter, TeachersCat.Audio");
            if (type == null) { Debug.LogWarning("[AudioSetup] 还没编进 OutputLimiter，限幅没加上，再跑一次"); return; }
            if (!listener.GetComponent(type)) listener.AddComponent(type);
        }

        // 编辑器在 Play 里时新建的脚本有时不进程序集（刷新也看不到）：强制重新导入 Audio 下的脚本
        [MenuItem("Tools/TeachersCat/Debug/Reimport Audio Scripts")]
        public static void ReimportScripts()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets/_Project/Scripts/Audio" }))
                AssetDatabase.ImportAsset(AssetDatabase.GUIDToAssetPath(guid), ImportAssetOptions.ForceUpdate);
            
        }

        [MenuItem("Tools/TeachersCat/Setup Audio")]
        public static void Setup()
        {
            foreach (var chapter in Chapters)
                foreach (string track in chapter.Tracks) ImportMusic(MusicDir + track);
            Samples.Clear();

            var totals = AssetDatabase.LoadAssetAtPath<ChapterNoteTotals>(TotalsPath);
            var steps = new int[totals.Count];
            for (int i = 0; i < steps.Length; i++) steps[i] = totals.For(i + 1);
            var blocks = Split(ReadNotes(), steps);

            WriteWav(DropPath, Render(new List<Note>
            {
                new() { Time = 0, Midi = 77, Duration = .1f, Velocity = .5f },
                new() { Time = .08f, Midi = 73, Duration = .1f, Velocity = .45f },
                new() { Time = .16f, Midi = 68, Duration = .3f, Velocity = .4f },
            }, .8f));
            for (int i = 0; i < KeyNotes.Length; i++)
                WriteWav($"{UiDir}SFX_UI_Key_{i + 1:00}.wav", Render(new List<Note> { new() { Midi = KeyNotes[i], Duration = .25f, Velocity = .45f } }, .9f));
            WriteWav(UiDir + "SFX_UI_Click.wav", Render(new List<Note>
            {
                new() { Midi = 65, Duration = .35f, Velocity = .7f },
                new() { Midi = 72, Duration = .35f, Velocity = .7f },
            }, .9f));
            var paths = new List<(string[] Steps, string Phrase)>();
            for (int k = 0; k < steps.Length; k++) paths.Add(WriteChapter(k + 1, blocks[k], steps[k]));
            AssetDatabase.Refresh();

            Directory.CreateDirectory(DataDir);
            var melodies = new ChapterMelody[steps.Length];
            for (int k = 0; k < steps.Length; k++) melodies[k] = SaveMelody(k + 1, paths[k]);
            AssetDatabase.SaveAssets();

            ImportMusic(ThemePath);
            foreach (var chapter in Chapters) WireScene(chapter);
            Debug.Log($"[AudioSetup] 完成：各章分段 {string.Join(", ", steps)}，音符表 {blocks.Sum(b => b.Count)} 个音。重跑 Setup Menus 接上界面音");
        }

        /// <summary>主菜单和 ESC 菜单的界面音（Setup Menus 调用）。</summary>
        public static void AssignMenuSounds(SerializedObject menu)
        {
            var keys = menu.FindProperty("_keyNotes");
            var clips = Enumerable.Range(1, KeyNotes.Length).Select(i => AssetDatabase.LoadAssetAtPath<AudioClip>($"{UiDir}SFX_UI_Key_{i:00}.wav")).Where(c => c).ToArray();
            keys.arraySize = clips.Length;
            for (int i = 0; i < clips.Length; i++) keys.GetArrayElementAtIndex(i).objectReferenceValue = clips[i];
            menu.FindProperty("_click").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(UiDir + "SFX_UI_Click.wav");
            // 策划 11-07：界面按键音再小一半（原来 0.5）
            menu.FindProperty("_soundVolume").floatValue = .25f;
        }

        // 背景钢琴曲很长，边播边解码，不整首读进内存
        public static void ImportMusic(string path)
        {
            if (AssetImporter.GetAtPath(path) is not AudioImporter importer) return;
            var settings = importer.defaultSampleSettings;
            if (settings.loadType == AudioClipLoadType.Streaming && settings.compressionFormat == AudioCompressionFormat.Vorbis) return;
            settings.loadType = AudioClipLoadType.Streaming;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = .6f;
            importer.defaultSampleSettings = settings;
            importer.SaveAndReimport();
        }

        private static List<Note> ReadNotes()
        {
            var notes = new List<Note>();
            foreach (string raw in File.ReadAllLines(NotesPath))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                var p = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                notes.Add(new Note
                {
                    Time = float.Parse(p[0], CultureInfo.InvariantCulture),
                    Midi = int.Parse(p[1], CultureInfo.InvariantCulture),
                    Duration = float.Parse(p[2], CultureInfo.InvariantCulture),
                    Velocity = float.Parse(p[3], CultureInfo.InvariantCulture),
                });
            }
            notes.Sort((a, b) => a.Time.CompareTo(b.Time));
            return notes;
        }

        // 音符表按各章分段数切成连续的几段：切口挑在按比例的位置附近停顿最长的地方，让每章收在乐句的尾巴上
        private static List<List<Note>> Split(List<Note> notes, int[] steps)
        {
            int total = steps.Sum();
            if (notes.Count < total) throw new InvalidOperationException($"[AudioSetup] 音符表只有 {notes.Count} 个音，少于 {total} 个分段");
            var blocks = new List<List<Note>>();
            int start = 0, done = 0;
            for (int k = 0; k < steps.Length; k++)
            {
                int end = notes.Count;
                if (k < steps.Length - 1)
                {
                    done += steps[k];
                    int target = Mathf.RoundToInt((float)notes.Count * done / total);
                    int min = start + steps[k], max = notes.Count - (total - done);
                    float best = -1;
                    for (int j = Mathf.Max(min, target - 4); j <= Mathf.Min(max, target + 4); j++)
                    {
                        float gap = notes[j].Time - notes[j - 1].Time;
                        if (gap > best) { best = gap; end = j; }
                    }
                    if (best < 0) end = Mathf.Clamp(target, min, max);
                }
                blocks.Add(notes.GetRange(start, end - start));
                start = end;
            }
            return blocks;
        }

        private static (string[] Steps, string Phrase) WriteChapter(int chapter, List<Note> block, int steps)
        {
            string dir = $"{MelodyDir}/Ch{chapter:00}";
            if (Directory.Exists(dir))
                foreach (string old in Directory.GetFiles(dir, "Step_*.wav")) AssetDatabase.DeleteAsset(old.Replace('\\', '/'));
            Directory.CreateDirectory(dir);
            var paths = new string[steps];
            for (int g = 0; g < steps; g++)
            {
                int a = g * block.Count / steps, b = (g + 1) * block.Count / steps;
                paths[g] = $"{dir}/Step_{g + 1:00}.wav";
                WriteWav(paths[g], Render(Shift(block.GetRange(a, b - a)), Tail));
            }
            string phrase = $"{dir}/Phrase.wav";
            WriteWav(phrase, Render(Shift(block), Tail + .6f));
            return (paths, phrase);
        }

        private static List<Note> Shift(List<Note> notes)
        {
            float t0 = notes[0].Time;
            return notes.Select(n => new Note { Time = n.Time - t0, Midi = n.Midi, Duration = n.Duration, Velocity = n.Velocity }).ToList();
        }

        private static ChapterMelody SaveMelody(int chapter, (string[] Steps, string Phrase) paths)
        {
            string path = $"{DataDir}/Melody_Ch{chapter:00}.asset";
            var melody = AssetDatabase.LoadAssetAtPath<ChapterMelody>(path);
            if (!melody)
            {
                melody = ScriptableObject.CreateInstance<ChapterMelody>();
                AssetDatabase.CreateAsset(melody, path);
            }
            var so = new SerializedObject(melody);
            var list = so.FindProperty("_steps");
            list.arraySize = paths.Steps.Length;
            for (int i = 0; i < paths.Steps.Length; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(paths.Steps[i]);
            so.FindProperty("_phrase").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(paths.Phrase);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(melody);
            return melody;
        }

        private static AudioClip Clip(string path) => AssetDatabase.LoadAssetAtPath<AudioClip>(AudioDir + path);

        // 一组变体：文件名以 prefix 开头的全部片段（如 SFX_Cat_Jump_01…04）
        private static AudioClip[] Set(string folder, string prefix) =>
            Directory.Exists(AudioDir + folder)
                ? Directory.GetFiles(AudioDir + folder).Where(f => !f.EndsWith(".meta") && Path.GetFileName(f).StartsWith(prefix))
                    .OrderBy(f => f).Select(f => AssetDatabase.LoadAssetAtPath<AudioClip>(f.Replace('\\', '/'))).Where(c => c).ToArray()
                : new AudioClip[0];

        private static void SetClips(SerializedObject so, string field, AudioClip[] clips)
        {
            var list = so.FindProperty(field);
            list.arraySize = clips.Length;
            for (int i = 0; i < clips.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = clips[i];
        }

        // 换场景时没人引用的资产会被卸载：旋律资产、掉落声都在开好场景之后才读（原来先读、换场景后引用变空，音符没有声音）
        private static void WireScene((int Chapter, string Scene, string[] Tracks, string Ambience, string Sheltered) chapter)
        {
            var scene = EditorSceneManager.OpenScene(chapter.Scene, OpenSceneMode.Single);
            var melody = AssetDatabase.LoadAssetAtPath<ChapterMelody>($"{DataDir}/Melody_Ch{chapter.Chapter:00}.asset");
            var drop = AssetDatabase.LoadAssetAtPath<AudioClip>(DropPath);
            var roots = scene.GetRootGameObjects();
            T Find<T>() where T : Component => roots.SelectMany(g => g.GetComponentsInChildren<T>(true)).FirstOrDefault();
            var system = roots.FirstOrDefault(g => g.name == "[System]")?.transform;
            var old = system ? system.Find(AudioName) : null;
            if (old) UnityEngine.Object.DestroyImmediate(old.gameObject);
            var go = new GameObject(AudioName);
            if (system) go.transform.SetParent(system, false);

            var music = go.AddComponent<ChapterMusic>();
            var musicSo = new SerializedObject(music);
            // 几种声音叠起来会爆：各自留余量，总输出再加限幅（OutputLimiter）
            musicSo.FindProperty("_cgVolume").floatValue = .8f;
            SetClips(musicSo, "_tracks", chapter.Tracks.Select(t => Clip("Music/" + t)).ToArray());
            musicSo.ApplyModifiedPropertiesWithoutUndo();

            var player = go.AddComponent<MelodyPlayer>();
            var playerSo = new SerializedObject(player);
            playerSo.FindProperty("_melody").objectReferenceValue = melody;
            playerSo.FindProperty("_drop").objectReferenceValue = drop;
            playerSo.FindProperty("_volume").floatValue = .7f;
            playerSo.ApplyModifiedPropertiesWithoutUndo();

            var binder = new SerializedObject(go.AddComponent<ChapterAudioBinder>());
            binder.FindProperty("_director").objectReferenceValue = Find<ChapterDirector>();
            binder.FindProperty("_notes").objectReferenceValue = Find<ChapterNoteField>();
            binder.FindProperty("_overlay").objectReferenceValue = Find<DialogueOverlay>();
            binder.FindProperty("_music").objectReferenceValue = music;
            binder.FindProperty("_melody").objectReferenceValue = player;
            binder.ApplyModifiedPropertiesWithoutUndo();
            if (!Find<DialogueOverlay>()) Debug.LogWarning($"[AudioSetup] {scene.name} 没有 DialogueOverlay，背景音乐一直按游玩音量");

            var sfx = go.AddComponent<SfxPlayer>();
            var ambience = go.AddComponent<AmbiencePlayer>();
            var ambienceSo = new SerializedObject(ambience);
            ambienceSo.FindProperty("_open").objectReferenceValue = Clip("Ambience/" + chapter.Ambience);
            ambienceSo.FindProperty("_sheltered").objectReferenceValue = chapter.Sheltered != null ? Clip("Ambience/" + chapter.Sheltered) : null;
            ambienceSo.FindProperty("_volume").floatValue = chapter.Chapter == 1 ? .3f : .55f;  // 第 1 章风声轻一些
            ambienceSo.ApplyModifiedPropertiesWithoutUndo();
            binder.FindProperty("_ambience").objectReferenceValue = ambience;
            // 第 1 章开场：钢琴 CG 和后面的吱呀声里只有脚步和吱呀，背景音乐和风声等它们过去再进来
            binder.FindProperty("_openingQuiet").floatValue = chapter.Chapter == 1 ? (float)Ch01OpeningCg.End + 1.2f : 0;
            binder.ApplyModifiedPropertiesWithoutUndo();
            var listener = Find<AudioListener>();
            if (listener) AddLimiter(listener.gameObject);

            var sfxBinder = new SerializedObject(go.AddComponent<ChapterSfxBinder>());
            sfxBinder.FindProperty("_player").objectReferenceValue = Find<PlayerController>();
            sfxBinder.FindProperty("_lightning").objectReferenceValue = Find<LightningStrikes>();
            sfxBinder.FindProperty("_storm").objectReferenceValue = Find<StormController>();
            sfxBinder.FindProperty("_wetness").objectReferenceValue = Find<CatWetness>();
            sfxBinder.FindProperty("_sfx").objectReferenceValue = sfx;
            sfxBinder.FindProperty("_ambience").objectReferenceValue = ambience;
            foreach (var (field, prefix) in new[]
            {
                ("_stepWet", "SFX_Cat_Step_Wet"),
                ("_doubleJump", "SFX_Cat_DoubleJump"), ("_land", "SFX_Cat_Land"), ("_meow", "SFX_Cat_Meow"),
                ("_wallKick", "SFX_Cat_WallKick"), ("_dash", "SFX_Cat_Dash"), ("_shock", "SFX_Cat_Shock"),
            }) SetClips(sfxBinder, field, Set("SFX/Cat", prefix));
            SetClips(sfxBinder, "_strike", Set("SFX/Storm", "SFX_Storm_Strike"));
            SetClips(sfxBinder, "_farThunder", Set("SFX/Storm", "SFX_Storm_FarThunder"));
            sfxBinder.ApplyModifiedPropertiesWithoutUndo();

            var cue = new GameObject("Cues").AddComponent<AudioSource>();
            cue.transform.SetParent(go.transform, false);
            cue.playOnAwake = false;
            cue.spatialBlend = 0;
            AddCues(roots, chapter.Chapter, cue);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        // 演出里的音效：第 1 章开场的脚步和吱呀声；第 2 章开场关门、T3 窗板开关
        private static void AddCues(GameObject[] roots, int chapter, AudioSource source)
        {
            var directors = roots.SelectMany(g => g.GetComponentsInChildren<PlayableDirector>(true)).Where(d => d.playableAsset is TimelineAsset).ToList();
            PlayableDirector Named(string part) => directors.FirstOrDefault(d => d.playableAsset.name.Contains(part));
            if (chapter == 1)
            {
                // 黑场里的脚步一直走进钢琴 CG；运镜结束后的黑场里吱呀一声
                Cues(Named("Ch01_Opening"), source, (0, Clip("SFX/Cutscene/SFX_Ch01_Footsteps.wav"), .7f), (Ch01OpeningCg.End + .1, Clip("SFX/Cutscene/SFX_Ch01_Creak.wav"), .8f));
                // 猫叫只放在策划案写了的地方（伸懒腰、对话后都不叫）。第 1 章 T8：黑屏 → 一声喵叫 → 字幕“很熟悉的感觉”
                var t8 = Named("Ch01_T8");
                double? sub = t8 ? ClipStart(t8, "ch01.t8.sub.01") : null;
                if (sub.HasValue) Cues(t8, source, (sub.Value - MeowLead, Meow(), .7f));
                else Debug.LogWarning("[AudioSetup] TL_Ch01_T8 里找不到字幕 ch01.t8.sub.01，没有加猫叫");
            }
            else if (chapter == 2)
            {
                // 第 2 章策划案：一声猫叫，然后实机过场渐显（猫跑出门、门关上）
                Cues(Named("Ch02_Opening"), source, (Ch02MeowAt, Meow(), .7f), (Ch02FeedbackFixes.Slam, Clip("SFX/Cutscene/SFX_Door_Slam.ogg"), .9f));
                var t3 = Named("Ch02_T3");
                if (!t3) return;
                var shutter = ((TimelineAsset)t3.playableAsset).GetOutputTracks().OfType<TransformMoveTrack>()
                    .FirstOrDefault(t => t.name.Contains("Shutter_L"));
                if (shutter == null) { Debug.LogWarning("[AudioSetup] TL_Ch02_T3 没有窗板的位移轨道，窗板不出声"); return; }
                var moves = shutter.GetClips().OrderBy(c => c.start).ToList();
                var open = Clip("SFX/Cutscene/SFX_Shutter_Open.ogg");
                var close = Clip("SFX/Cutscene/SFX_Shutter_Close.ogg");
                Cues(t3, source, moves.Select((c, i) => (c.start, i % 2 == 0 ? open : close, .8f)).ToArray());
            }
        }

        private const double MeowLead = .9, Ch02MeowAt = .3;
        private static AudioClip Meow() => Clip("SFX/Cat/SFX_Cat_Meow_01.wav");

        // Timeline 里显示名为 key 的片段（对白片段以字符串键命名）的开始时刻
        private static double? ClipStart(PlayableDirector director, string key) =>
            ((TimelineAsset)director.playableAsset).GetOutputTracks().SelectMany(t => t.GetClips())
                .Where(c => c.displayName == key).Select(c => (double?)c.start).FirstOrDefault();

        private static void Cues(PlayableDirector director, AudioSource source, params (double Time, AudioClip Clip, float Volume)[] cues)
        {
            if (!director) return;
            var timeline = (TimelineAsset)director.playableAsset;
            foreach (var old in timeline.GetOutputTracks().Where(t => t is SoundCueTrack).ToList()) timeline.DeleteTrack(old);
            var track = timeline.CreateTrack<SoundCueTrack>(null, CueTrackName);
            foreach (var (time, clip, volume) in cues)
            {
                if (!clip) continue;
                var timelineClip = track.CreateClip<SoundCueClip>();
                timelineClip.start = time;
                timelineClip.duration = Math.Max(.1, clip.length);
                timelineClip.displayName = clip.name;
                var asset = (SoundCueClip)timelineClip.asset;
                asset.Clip = clip;
                asset.Volume = volume;
                EditorUtility.SetDirty(asset);
            }
            director.SetGenericBinding(track, source);
            EditorUtility.SetDirty(timeline);
            EditorUtility.SetDirty(director);
        }

        // 用钢琴采样渲染：每个音取同音高的采样（C4–D6 每个半音都有，原件是 Opus（Unity 导入不了）已转成 wav，超出的按八度折进来），松键后余音收掉
        private static float[] Render(List<Note> notes, float tail)
        {
            float length = notes.Max(n => n.Time + n.Duration) + tail;
            var buffer = new float[Mathf.CeilToInt(length * Rate)];
            foreach (var note in notes) AddNote(buffer, note);
            // 每段响度对齐：单音和和弦听起来一样大，背景钢琴曲压低时也听得清
            float peak = buffer.Max(Mathf.Abs);
            float gain = peak > 0 ? .8f / peak : 0;
            for (int i = 0; i < buffer.Length; i++) buffer[i] = (float)Math.Tanh(buffer[i] * gain);
            return buffer;
        }

        private static void AddNote(float[] buffer, Note note)
        {
            var sample = Sample(note.Midi);
            int start = (int)(note.Time * Rate);
            int count = Math.Min(Math.Min(buffer.Length - start, sample.Length), (int)((note.Duration + Tail) * Rate));
            float gain = .35f + .65f * Mathf.Clamp01(note.Velocity);
            int release = (int)(note.Duration * Rate);
            for (int i = 0; i < count; i++)
            {
                float env = i <= release ? 1 : Mathf.Exp(-(i - release) / (.25f * Rate));
                buffer[start + i] += sample[i] * gain * env;
            }
        }

        private static float[] Sample(int midi)
        {
            while (midi < 60) midi += 12;
            while (midi > 86) midi -= 12;
            if (Samples.TryGetValue(midi, out var cached)) return cached;
            string path = $"{PianoDir}Piano_{NoteNames[midi % 12]}{midi / 12 - 1}.wav";
            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null) throw new InvalidOperationException($"[AudioSetup] 缺少钢琴采样 {path}");
            var settings = importer.defaultSampleSettings;
            if (settings.loadType != AudioClipLoadType.DecompressOnLoad)
            {
                settings.loadType = AudioClipLoadType.DecompressOnLoad;
                importer.defaultSampleSettings = settings;
                importer.SaveAndReimport();
            }
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            clip.LoadAudioData();
            var raw = new float[clip.samples * clip.channels];
            clip.GetData(raw, 0);
            // 混成单声道，按采样率换到 44100
            var mono = new float[clip.samples];
            for (int i = 0; i < clip.samples; i++)
            {
                float sum = 0;
                for (int c = 0; c < clip.channels; c++) sum += raw[i * clip.channels + c];
                mono[i] = sum / clip.channels;
            }
            double step = (double)clip.frequency / Rate;
            var result = new float[(int)(mono.Length / step)];
            for (int i = 0; i < result.Length; i++)
            {
                double x = i * step;
                int a = (int)x;
                float t = (float)(x - a);
                result[i] = a + 1 < mono.Length ? Mathf.Lerp(mono[a], mono[a + 1], t) : mono[Math.Min(a, mono.Length - 1)];
            }
            Samples[midi] = result;
            return result;
        }

        private static void WriteWav(string path, float[] samples)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using var writer = new BinaryWriter(File.Create(path));
            int bytes = samples.Length * 2;
            writer.Write("RIFF".ToCharArray());
            writer.Write(36 + bytes);
            writer.Write("WAVEfmt ".ToCharArray());
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(Rate);
            writer.Write(Rate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write("data".ToCharArray());
            writer.Write(bytes);
            foreach (float s in samples) writer.Write((short)Mathf.Clamp(Mathf.RoundToInt(s * 32767), -32768, 32767));
        }
    }
}
