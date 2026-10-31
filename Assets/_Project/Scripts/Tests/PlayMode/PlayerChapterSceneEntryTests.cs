using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TeachersCat.Tests
{
    /// <summary>真实正式场景入口验收；依赖 Builder 完成六个单路径章节的迁移。</summary>
    public sealed class PlayerChapterSceneEntryTests
    {
        private static readonly string[] SceneNames =
        {
            "Ch02_Rain", "Ch03_PianoRoom", "Ch04_Classroom",
            "Ch05_LateNight", "Ch06_Student", "Ch07_End"
        };

        private bool _inputWasEnabled;
        private float _timeScale;
        private string _ownedScenePath;
        private AsyncOperation _loading;
        private AsyncOperation _unloading;

        [SetUp]
        public void SetUp()
        {
            _inputWasEnabled = GameServices.Input.GameplayEnabled;
            _timeScale = Time.timeScale;
            Time.timeScale = 1;
            // Prevent physical keyboard input during the real Start / FixedUpdate frames.
            GameServices.Input.SetGameplayEnabled(false);
            GameServices.Input.ClearGameplayState();
            DrainInput();
        }

        [UnityTest]
        public IEnumerator FormalSinglePathChapters_EnterThroughSceneStart()
        {
            for (int i = 0; i < SceneNames.Length; i++)
            {
                int chapterId = i + 2;
                string scenePath = "Assets/_Project/Scenes/Chapters/" + SceneNames[i] + ".unity";
                Assert.That(SceneManager.GetSceneByPath(scenePath).isLoaded, Is.False,
                    "验收场景已加载，不能由测试接管并卸载：" + scenePath);
                Assert.That(Application.CanStreamedLevelBeLoaded(scenePath), Is.True,
                    "正式场景必须加入启用的 Build Settings：" + scenePath);

                _ownedScenePath = scenePath;
                try
                {
                    _loading = SceneManager.LoadSceneAsync(scenePath, LoadSceneMode.Additive);
                    Assert.That(_loading, Is.Not.Null, scenePath);
                    yield return _loading;
                    _loading = null;
                    // Allow all scene Start methods, then exercise real fixed-step initialization.
                    yield return null;
                    GameServices.Input.SetGameplayEnabled(false);
                    GameServices.Input.ClearGameplayState();
                    DrainInput();
                    yield return new WaitForFixedUpdate();
                    yield return new WaitForFixedUpdate();

                    Scene scene = SceneManager.GetSceneByPath(scenePath);
                    Assert.That(scene.IsValid() && scene.isLoaded, Is.True, scenePath);
                    Assert.That(scene.path, Is.EqualTo(scenePath));
                    var directors = Components<ChapterDirector>(scene);
                    var players = Components<PlayerController>(scene);
                    var paths = Components<GameplayPath>(scene);
                    Assert.That(directors, Has.Count.EqualTo(1), scenePath);
                    Assert.That(players, Has.Count.EqualTo(1), scenePath);
                    Assert.That(paths, Has.Count.EqualTo(1), scenePath);

                    ChapterDirector director = directors[0];
                    PlayerController player = players[0];
                    PlayerRuntimeSetup setup = player.GetComponent<PlayerRuntimeSetup>();
                    Assert.That(setup, Is.Not.Null, scenePath);
                    GameplayPath path = paths[0];
                    Assert.That(director.isActiveAndEnabled, Is.True, scenePath);
                    Assert.That(player.IsReady, Is.True, scenePath);
                    Assert.That(setup.IsChapterActive, Is.True, scenePath);
                    Assert.That(director.CurrentChapterId, Is.EqualTo(chapterId), scenePath);
                    Assert.That(setup.CurrentChapterId, Is.EqualTo(chapterId), scenePath);
                    // Other loaded chapters may also own the global input gate.
                    Assert.That(setup.IsChapterInputEnabled,
                        Is.EqualTo(chapterId != 5 && chapterId != 7), scenePath);
                    Assert.That(Read<PlayerController>(director, "_player"), Is.SameAs(player));
                    Assert.That(Read<GameplayPath>(director, "_path"), Is.SameAs(path));
                    PathFollower follower = player.GetComponent<PathFollower>();
                    Assert.That(follower, Is.Not.Null, scenePath);
                    Assert.That(follower.HasPath, Is.True, scenePath);
                    Assert.That(follower.Path, Is.SameAs(path), scenePath);
                    Assert.That(follower.Path.gameObject.scene, Is.EqualTo(scene));

                    Transform spawn = Read<Transform>(director, "_spawnTransform");
                    Assert.That(spawn, Is.Not.Null, scenePath);
                    Assert.That(spawn.name, Is.EqualTo("PlayerSpawn"));
                    Assert.That(spawn.gameObject.scene, Is.EqualTo(scene));
                    float spawnS = path.Project(spawn.position);
                    Assert.That(follower.S, Is.EqualTo(spawnS).Within(.1f), scenePath);
                    Vector3 projectedSpawn = path.Evaluate(spawnS);
                    Vector3 position = player.transform.position;
                    // Gravity / ground resolution can already have changed Y after two fixed steps.
                    Assert.That(Vector2.Distance(new Vector2(position.x, position.z),
                        new Vector2(projectedSpawn.x, projectedSpawn.z)), Is.LessThan(.1f), scenePath);
                    Assert.That(float.IsNaN(position.y) || float.IsInfinity(position.y), Is.False);

                    GameConfig config = Read<GameConfig>(director, "_gameConfig");
                    ChapterDatabase database = Read<ChapterDatabase>(director, "_chapterDatabase");
                    Assert.That(config, Is.Not.Null, scenePath);
                    Assert.That(database, Is.Not.Null, scenePath);
                    Assert.That(config.name, Is.EqualTo("GameConfig_Player"));
                    Assert.That(database.name, Is.EqualTo("ChapterDatabase_Player"));
                    Assert.That(Read<GameConfig>(setup, "_gameConfig"), Is.SameAs(config));
                    Assert.That(Read<ChapterDatabase>(setup, "_chapterDatabase"), Is.SameAs(database));
                    Assert.That(database.Validate(), Is.Empty, scenePath);
                    Assert.That(Read<ChapterDefinition[]>(database, "_chapters"), Has.Length.EqualTo(7));
                    Assert.That(Read<SkillDefinition[]>(database, "_skills"), Has.Length.EqualTo(SkillIds.All.Count));
                    for (int id = 1; id <= 7; id++)
                    {
                        Assert.That(database.TryGetChapter(id, out ChapterDefinition chapter), Is.True);
                        Assert.That(chapter.PlayerInputEnabled, Is.EqualTo(id != 5 && id != 7));
                        Assert.That(database.TryGetSkillsFor(id, out _, out var errors), Is.True,
                            "章 " + id + "：" + string.Join("；", errors));
                    }
                }
                finally
                {
                    // Iterators cannot yield in finally; TearDown awaits this operation after failures.
                    BeginUnload();
                }
                if (_unloading != null) yield return _unloading;
                _unloading = null;
                _ownedScenePath = null;
            }
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            try
            {
                if (_loading != null) yield return _loading;
                _loading = null;
                if (_unloading == null) BeginUnload();
                if (_unloading != null) yield return _unloading;
            }
            finally
            {
                _loading = null;
                _unloading = null;
                _ownedScenePath = null;
                Time.timeScale = _timeScale;
                GameServices.Input.SetGameplayEnabled(_inputWasEnabled);
                GameServices.Input.ClearGameplayState();
                DrainInput();
            }
        }

        private void BeginUnload()
        {
            if (_unloading != null || string.IsNullOrEmpty(_ownedScenePath)) return;
            Scene scene = SceneManager.GetSceneByPath(_ownedScenePath);
            if (scene.IsValid() && scene.isLoaded) _unloading = SceneManager.UnloadSceneAsync(scene);
        }

        private static List<T> Components<T>(Scene scene) where T : Component
        {
            var result = new List<T>();
            foreach (GameObject root in scene.GetRootGameObjects())
                result.AddRange(root.GetComponentsInChildren<T>(true));
            return result;
        }

        private static T Read<T>(object owner, string name)
        {
            FieldInfo field = owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, "装配字段已改变：" + owner.GetType().Name + "." + name);
            return (T)field.GetValue(owner);
        }

        private static void DrainInput()
        {
            while (GameServices.Input.TryDequeue(out _)) { }
        }
    }
}
