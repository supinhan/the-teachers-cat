using System.Collections;
using NUnit.Framework;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using TeachersCat.Narrative;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TeachersCat.Tests
{
    /// <summary>加载真实的 Ch01_Funeral：开场 CG 的图层、交还操作、起点和左边的墙。需要编辑器窗口在前台。</summary>
    public sealed class Ch01OpeningTests
    {
        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity";

        private Scene _scene;
        private ChapterDirector _chapter;
        private PlayerController _player;
        private DialogueOverlay _overlay;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            var loading = SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Additive);
            Assert.That(loading, Is.Not.Null, "Ch01_Funeral 不在 Build Settings 中");
            yield return loading;
            _scene = SceneManager.GetSceneByPath(ScenePath);
            SceneManager.SetActiveScene(_scene);
            yield return null;
            yield return null;
            _chapter = Find<ChapterDirector>();
            _player = Find<PlayerController>();
            _overlay = Find<DialogueOverlay>();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_scene.IsValid() && _scene.isLoaded) yield return SceneManager.UnloadSceneAsync(_scene);
        }

        private T Find<T>() where T : Component
        {
            foreach (var root in _scene.GetRootGameObjects())
            {
                var found = root.GetComponentInChildren<T>(true);
                if (found) return found;
            }
            Assert.Fail($"场景中没有 {typeof(T).Name}");
            return null;
        }

        private ChapterTrigger Opening()
        {
            foreach (var root in _scene.GetRootGameObjects())
                foreach (var trigger in root.GetComponentsInChildren<ChapterTrigger>(true))
                    if (trigger.name == "Trigger_Opening") return trigger;
            Assert.Fail("缺少 Trigger_Opening");
            return null;
        }

        private PlayableDirector OpeningDirector()
        {
            foreach (var root in _scene.GetRootGameObjects())
                foreach (var director in root.GetComponentsInChildren<PlayableDirector>(true))
                    if (director.name == "TL_Ch01_Opening") return director;
            Assert.Fail("缺少 TL_Ch01_Opening");
            return null;
        }

        private static IEnumerator Fixed(int steps)
        {
            for (int i = 0; i < steps; i++) yield return new WaitForFixedUpdate();
        }

        [UnityTest]
        public IEnumerator OpeningPlaysAndHandsBackControlAtTheStart()
        {
            Assert.That(Application.isFocused, Is.True, "这组测试需要编辑器窗口在前台");
            yield return Fixed(5);
            Assert.That(Opening().HasFired, Is.True, "开场应在进入章节后自动触发");
            Assert.That(_player.IsCutsceneControlled, Is.True);
            Assert.That(_chapter.SkipToPlay(), Is.True);
            yield return Fixed(10);
            Assert.That(_player.IsCutsceneControlled, Is.False);
            Assert.That(_player.IsGrounded, Is.True, "猫应站在起点的地面上");
            Assert.That(_player.transform.position.x, Is.EqualTo(-12).Within(.5f));
        }

        [UnityTest]
        public IEnumerator CgLayersShowOnlyDuringTheCgPart()
        {
            yield return Fixed(5);
            var director = OpeningDirector();
            Assert.That(director.state, Is.EqualTo(PlayState.Playing));
            director.time = 1;
            director.Evaluate();
            Assert.That(_overlay.LayerCount, Is.EqualTo(0), "开头黑场");
            director.time = 4;
            director.Evaluate();
            Assert.That(_overlay.LayerCount, Is.EqualTo(1), "章节名之前的钢琴 CG");
            director.time = 10;
            director.Evaluate();
            Assert.That(_overlay.LayerCount, Is.EqualTo(0), "章节名期间没有 CG");
            director.time = 15;
            director.Evaluate();
            Assert.That(_overlay.LayerCount, Is.EqualTo(4), "背景、睡着的猫、左右两组龙套");
            director.time = 18;
            director.Evaluate();
            Assert.That(_overlay.LayerCount, Is.EqualTo(2), "对话时龙套已消失：背景和睡着的猫");
            director.time = 29;
            director.Evaluate();
            Assert.That(_overlay.LayerCount, Is.EqualTo(3), "背景、睡着的猫、飘过的老师");
            director.time = 35;
            director.Evaluate();
            Assert.That(_overlay.LayerCount, Is.EqualTo(2), "背景和坐着的猫");
            yield return null;
            director.time = 41;
            director.Evaluate();
            Assert.That(_overlay.LayerCount, Is.EqualTo(0), "黑场字幕");
        }

        [UnityTest]
        public IEnumerator CatCannotWalkBackPastTheStartWall()
        {
            Assert.That(_chapter.SkipToPlay(), Is.True);
            yield return Fixed(10);
            var wall = Physics.RaycastAll(_player.transform.position + Vector3.up, Vector3.left, 10);
            bool found = false;
            foreach (var hit in wall)
                if (hit.collider.name == "Start_Wall") found = true;
            Assert.That(found, Is.True, "猫左边应有 Start_Wall");
        }
    }
}
