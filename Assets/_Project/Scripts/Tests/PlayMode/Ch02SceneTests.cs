using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using TeachersCat.Progress;
using TeachersCat.Save;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TeachersCat.Tests
{
    /// <summary>加载真实的 Ch02_Rain：路线碰撞、开场、触发点、湿滑、眩晕、音符与落雷。需要编辑器窗口在前台（输入与模拟依赖焦点）。</summary>
    public sealed class Ch02SceneTests
    {
        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch02_Rain.unity";

        private Scene _scene;
        private ChapterDirector _chapter;
        private PlayerController _player;
        private PathFollower _follower;
        private CharacterController _character;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            var loading = SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Additive);
            Assert.That(loading, Is.Not.Null, "Ch02_Rain 不在 Build Settings 中");
            yield return loading;
            _scene = SceneManager.GetSceneByPath(ScenePath);
            SceneManager.SetActiveScene(_scene);
            yield return null;
            yield return null;
            _chapter = Find<ChapterDirector>();
            _player = Find<PlayerController>();
            _follower = _player.GetComponent<PathFollower>();
            _character = _player.GetComponent<CharacterController>();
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

        private ChapterTrigger Trigger(string prefix)
        {
            foreach (var root in _scene.GetRootGameObjects())
                foreach (var trigger in root.GetComponentsInChildren<ChapterTrigger>(true))
                    if (trigger.name.StartsWith(prefix, System.StringComparison.Ordinal)) return trigger;
            Assert.Fail($"缺少触发点 {prefix}");
            return null;
        }

        private static IEnumerator Fixed(int steps)
        {
            for (int i = 0; i < steps; i++) yield return new WaitForFixedUpdate();
        }

        private IEnumerator StartPlaying()
        {
            Assert.That(Application.isFocused, Is.True, "这组测试需要编辑器窗口在前台");
            Assert.That(_chapter.SkipToPlay(), Is.True);
            yield return Fixed(10);
            Assert.That(_player.IsGrounded, Is.True, "猫应站在出生点的地面上");
        }

        private void Teleport(float x, float y)
        {
            var path = _follower.Path;
            float s = path.Project(new Vector3(x, 0, _player.transform.position.z));
            Vector3 position = path.Evaluate(s);
            position.y = y;
            _character.enabled = false;
            _follower.Initialize(path, s);
            _player.transform.position = position;
            _character.enabled = true;
            Physics.SyncTransforms();
        }

        // ---------- 路线与流程 ----------

        [UnityTest]
        public IEnumerator EntersChapterTwoWithDoubleJumpStage()
        {
            yield return null;
            Assert.That(_chapter.CurrentChapterId, Is.EqualTo(2));
            Assert.That(_player.IsReady, Is.True);
            Assert.That(_follower.HasPath, Is.True);
        }

        [UnityTest]
        public IEnumerator EveryColumnOfTheRouteHasGroundUnderIt()
        {
            yield return null;
            var path = _follower.Path;
            for (float x = 1.5f; x < 236; x += 1)
            {
                Vector3 onPath = path.Evaluate(path.Project(new Vector3(x, 0, 0)));
                Assert.That(onPath.x, Is.EqualTo(x).Within(.6f), $"路线在第 {x} 列偏离");
                bool hit = Physics.Raycast(new Vector3(onPath.x, 40, onPath.z), Vector3.down, 60, ~0, QueryTriggerInteraction.Ignore);
                Assert.That(hit, Is.True, $"第 {x} 列的路线（z = {onPath.z:F2}）下方没有碰撞");
            }
        }

        [UnityTest]
        public IEnumerator EveryPlatformContainsTheRoute()
        {
            yield return null;
            var path = _follower.Path;
            foreach (var platform in _scene.GetRootGameObjects())
            {
                if (platform.name != "[Collision]") continue;
                foreach (var box in platform.GetComponentsInChildren<BoxCollider>(true))
                {
                    var bounds = box.bounds;
                    for (float x = bounds.min.x + .1f; x < bounds.max.x; x += .5f)
                    {
                        float z = path.Evaluate(path.Project(new Vector3(x, 0, bounds.center.z))).z;
                        Assert.That(z, Is.InRange(bounds.min.z, bounds.max.z), $"{box.name} 在 x = {x:F1} 处没有盖住路线（z = {z:F2}）");
                    }
                }
            }
        }

        [UnityTest]
        public IEnumerator OpeningPlaysAndHandsBackControl()
        {
            Assert.That(Application.isFocused, Is.True, "这组测试需要编辑器窗口在前台");
            yield return Fixed(5);
            var opening = Trigger("Trigger_Opening");
            Assert.That(opening.HasFired, Is.True, "开场应在进入章节后自动触发");
            Assert.That(_player.IsCutsceneControlled, Is.True);
            Assert.That(_chapter.SkipToPlay(), Is.True);
            yield return Fixed(10);
            Assert.That(_player.IsCutsceneControlled, Is.False);
        }

        [UnityTest]
        public IEnumerator EachStoryTriggerFiresWhereTheCatWalks()
        {
            yield return StartPlaying();
            foreach (var (name, x, y) in new[]
                     {
                         ("Trigger_28_19", 28.5f, 8.1f), ("Trigger_47_8", 49.5f, 16.1f), ("Trigger_99_12", 99.5f, 8.1f),
                         ("Trigger_201_15", 201.5f, 9.5f), ("Trigger_End", 220.5f, 3.1f),
                     })
            {
                var trigger = Trigger(name);
                Assert.That(trigger.GetComponent<BoxCollider>(), Is.Not.Null, name);
                Teleport(x, y);
                for (int i = 0; i < 200 && !trigger.HasFired; i++) yield return new WaitForFixedUpdate();
                Assert.That(trigger.HasFired, Is.True, $"{name} 没有触发，猫在 {_player.transform.position}，接地 {_player.IsGrounded}");
                yield return Fixed(3);
                Assert.That(_player.IsCutsceneControlled, Is.True, $"{name} 触发后应锁定操作");
                trigger.Skip();
                yield return Fixed(3);
                Assert.That(_player.IsCutsceneControlled, Is.False, $"{name} 跳过后应交还操作");
            }
        }

        // 窗后人声：触发区只罩住路线经过的高度；窗户不在画面里时不开口（第 47 列街上看不到 17.5 米高的屋顶小窗），爬上屋顶后才开口
        [UnityTest]
        public IEnumerator WindowTriggersWaitUntilTheWindowIsInShot()
        {
            yield return StartPlaying();
            foreach (var name in new[] { "Trigger_28_19", "Trigger_47_8", "Trigger_99_12" })
                Assert.That(Trigger(name).GetComponent<BoxCollider>().bounds.max.y, Is.LessThanOrEqualTo(18.01f), $"{name} 不应罩住整列");
            var trigger = Trigger("Trigger_47_8");
            Teleport(47.5f, .1f);
            yield return Fixed(60);
            Assert.That(_player.IsGrounded, Is.True);
            Assert.That(trigger.HasFired, Is.False, "看不到窗户时不应触发");
            Teleport(49.5f, 16.1f);
            for (int i = 0; i < 200 && !trigger.HasFired; i++) yield return new WaitForFixedUpdate();
            Assert.That(trigger.HasFired, Is.True, $"窗户进入画面后应触发，猫在 {_player.transform.position}");
        }

        [UnityTest]
        public IEnumerator AllTimelinesAreBound()
        {
            yield return null;
            int count = 0;
            foreach (var root in _scene.GetRootGameObjects())
                foreach (var director in root.GetComponentsInChildren<PlayableDirector>(true))
                {
                    Assert.That(director.playableAsset, Is.Not.Null, director.name);
                    count++;
                }
            Assert.That(count, Is.EqualTo(6), "开场、4 个触发点与结尾");
        }

        // ---------- 湿滑 ----------

        [UnityTest]
        public IEnumerator WetGroundSlidesHalfAUnitAfterReleasingAtFullSpeed()
        {
            yield return StartPlaying();
            Assert.That(_player.Snapshot.SurfaceType, Is.EqualTo(SurfaceType.Wet), "地面应为湿滑");
            _player.SetCutsceneControl(true, 1);
            yield return Fixed(15);
            float speed = _player.Snapshot.GroundSpeed;
            Assert.That(speed, Is.GreaterThan(1), "应在满速行走");
            float start = _player.transform.position.x;
            _player.SetCutsceneControl(true, 0);
            for (int i = 0; i < 100 && _player.Snapshot.GroundSpeed != 0; i++) yield return new WaitForFixedUpdate();
            Assert.That(_player.Snapshot.GroundSpeed, Is.Zero);
            Assert.That(_player.transform.position.x - start, Is.EqualTo(.5f).Within(.08f));
        }

        [UnityTest]
        public IEnumerator WetGroundReversesAtOnce()
        {
            yield return StartPlaying();
            _player.SetCutsceneControl(true, 1);
            yield return Fixed(15);
            _player.SetCutsceneControl(true, 0);
            yield return Fixed(2);
            Assert.That(_player.Snapshot.GroundSpeed, Is.GreaterThan(0), "正在打滑");
            _player.SetCutsceneControl(true, -1);
            yield return Fixed(2);
            Assert.That(_player.Snapshot.GroundSpeed, Is.LessThan(-1));
        }

        // ---------- 眩晕 ----------

        [UnityTest]
        public IEnumerator StunLocksMovementForOneSecond()
        {
            yield return StartPlaying();
            _player.SetCutsceneControl(true, 1);
            yield return Fixed(5);
            _player.Stun(1);
            yield return Fixed(2);
            Assert.That(_player.IsStunned, Is.True);
            Assert.That(_player.Snapshot.Stunned, Is.True);
            float x = _player.transform.position.x;
            int steps = 0;
            while (_player.IsStunned && steps < 200)
            {
                yield return new WaitForFixedUpdate();
                steps++;
            }
            Assert.That(steps, Is.InRange(44, 50));
            Assert.That(_player.transform.position.x, Is.EqualTo(x).Within(.11f), "眩晕期间不能移动");
            yield return Fixed(5);
            Assert.That(_player.transform.position.x, Is.GreaterThan(x + .2f), "眩晕结束后恢复行走");
        }

        // ---------- 音符与落雷 ----------

        [UnityTest]
        public IEnumerator NotesAreCollectedDroppedAndResetOnRestart()
        {
            yield return StartPlaying();
            var field = Find<ChapterNoteField>();
            Assert.That(field.Total, Is.EqualTo(25));
            var notes = (Transform[])typeof(ChapterNoteField).GetField("_notes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(field);
            Vector3 origin = notes[0].position;
            notes[0].position = _player.transform.position + Vector3.up * .4f;
            yield return null;
            yield return null;
            Assert.That(field.Held, Is.EqualTo(1));
            Assert.That(notes[0].gameObject.activeSelf, Is.False);

            field.DropHeld(.5);
            Assert.That(field.Held, Is.Zero);
            Assert.That(notes[0].gameObject.activeSelf, Is.True);
            Assert.That(Mathf.Abs(notes[0].position.x - _player.transform.position.x), Is.LessThanOrEqualTo(2.05f));
            yield return null;
            yield return null;
            Assert.That(field.Held, Is.Zero, "刚掉落的音符不能立刻被捡回");

            field.DropHeld(.5);   // 没有音符时不掉落也不报错
            Assert.That(_chapter.RestartChapter(), Is.True);
            yield return null;
            Assert.That(notes[0].position, Is.EqualTo(origin));
            Assert.That(field.Held, Is.Zero);
        }

        private sealed class MemorySaveStore : ISaveStore
        {
            private SaveData _data;

            public SaveData Load() => _data;
            public void Write(SaveData data) => _data = data;
            public void Delete() => _data = null;
        }

        [UnityTest]
        public IEnumerator EveryRunPutsAllNotesBackHoweverManyAreSaved()
        {
            yield return StartPlaying();
            var field = Find<ChapterNoteField>();
            field.CollectAll();
            Assert.That(field.Held, Is.EqualTo(field.Total));

            var ids = new List<string>();
            field.CopyHeldIds(ids);
            var progress = new ProgressService(new MemorySaveStore());
            progress.CompleteChapter(_chapter.CurrentChapterId, ids);
            Assert.That(progress.CollectedCount(_chapter.CurrentChapterId), Is.EqualTo(field.Total));

            Assert.That(_chapter.RestartChapter(), Is.True);
            yield return null;
            Assert.That(field.Held, Is.Zero);
            var notes = (Transform[])typeof(ChapterNoteField).GetField("_notes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(field);
            foreach (var note in notes) Assert.That(note.gameObject.activeSelf, Is.True, note.name);
            Assert.That(progress.CollectedCount(_chapter.CurrentChapterId), Is.EqualTo(field.Total), "归位不影响累计");
        }

        [UnityTest]
        public IEnumerator LightningWarnsThenStrikesAndHitsTheCatInItsColumn()
        {
            yield return StartPlaying();
            var strikes = Find<LightningStrikes>();
            var field = Find<ChapterNoteField>();
            var warning = strikes.transform.Find("Warning").gameObject;
            var bolt = strikes.transform.Find("Bolt").gameObject;
            Assert.That(warning.activeSelf, Is.False);
            Assert.That(bolt.activeSelf, Is.False);

            // 固定随机数 0.5：间隔 4 秒，列为猫所在列，必定命中
            typeof(LightningStrikes).GetField("_schedule", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(strikes, new LightningSchedule(() => .5, 0, 236));

            var notes = (Transform[])typeof(ChapterNoteField).GetField("_notes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(field);
            notes[1].position = _player.transform.position + Vector3.up * .4f;
            yield return null;
            yield return null;
            Assert.That(field.Held, Is.EqualTo(1));

            float start = Time.time, warned = -1, struck = -1;
            while (Time.time - start < 7 && struck < 0)
            {
                if (warned < 0 && warning.activeSelf)
                {
                    warned = Time.time;
                    Assert.That(warning.transform.position.x, Is.EqualTo(Mathf.Floor(_player.transform.position.x) + .5f).Within(.01f));
                }
                if (bolt.activeSelf) struck = Time.time;
                yield return null;
            }
            Assert.That(warned, Is.GreaterThan(0), "应先出现预警");
            Assert.That(struck, Is.GreaterThan(0), "应劈下");
            Assert.That(warned - start, Is.EqualTo(2.75f).Within(.3f), "间隔 4 秒，提前 1.25 秒预警");
            Assert.That(struck - warned, Is.EqualTo(1.25f).Within(.15f));
            Assert.That(warning.activeSelf, Is.False);
            yield return Fixed(3);
            Assert.That(_player.IsStunned, Is.True, "同列应被劈中");
            Assert.That(field.Held, Is.Zero, "被劈中应掉落音符");
            yield return new WaitForSeconds(.3f);
            Assert.That(bolt.activeSelf, Is.False, "落雷只短暂显示");
        }

        [UnityTest]
        public IEnumerator LightningWaitsDuringCutscenes()
        {
            Assert.That(Application.isFocused, Is.True);
            yield return Fixed(3);
            var strikes = Find<LightningStrikes>();
            typeof(LightningStrikes).GetField("_schedule", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(strikes, new LightningSchedule(() => 0, 0, 236, 1.5f, 1.5f));
            var warning = strikes.transform.Find("Warning").gameObject;
            var bolt = strikes.transform.Find("Bolt").gameObject;
            float start = Time.time;
            while (Time.time - start < 2.5f)
            {
                Assert.That(_player.IsCutsceneControlled, Is.True, "开场还在播放");
                Assert.That(warning.activeSelf || bolt.activeSelf, Is.False, "演出期间不落雷");
                yield return null;
            }
        }
    }
}
