using System.Linq;
using TeachersCat.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;

namespace TeachersCat.Editor
{
    /// <summary>调试：进 Play 直接走到第 2 章结尾触发区，结尾演出放到几个时间点时截 Game 视图到 Temp/Ch02Ending_<秒>.png。</summary>
    [InitializeOnLoad]
    public static class Ch02EndingCapture
    {
        private const string ActiveKey = "Ch02EndingCapture.Active", ShotKey = "Ch02EndingCapture.Shot";
        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch02_Rain.unity";
        private static readonly float[] Times = { 9.2f, 10.2f };
        private static int _frames;

        static Ch02EndingCapture() => EditorApplication.update += Tick;

        [MenuItem("Tools/TeachersCat/Debug/Capture Ch02 Ending")]
        public static void Run()
        {
            if (EditorApplication.isPlaying) return;
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            foreach (var t in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).Where(t => t.name == "SkillIntro"))
                t.gameObject.SetActive(false);
            SessionState.SetBool(ActiveKey, true);
            SessionState.SetInt(ShotKey, -1);
            _frames = 0;
            EditorApplication.isPlaying = true;
        }

        private static void Tick()
        {
            if (!SessionState.GetBool(ActiveKey, false)) return;
            if (!EditorApplication.isPlaying) { if (SessionState.GetInt(ShotKey, -1) >= Times.Length) SessionState.SetBool(ActiveKey, false); return; }
            int shot = SessionState.GetInt(ShotKey, -1);
            if (shot < 0)
            {
                if (++_frames < 10) return;
                var director = Object.FindFirstObjectByType<ChapterDirector>();
                if (director) director.SkipToPlay();
                var player = Object.FindFirstObjectByType<PlayerController>();
                if (!player) return;
                player.PlaceAt(220.5f, 3.2f);
                SessionState.SetInt(ShotKey, 0);
                return;
            }
            var end = Object.FindObjectsByType<PlayableDirector>(FindObjectsSortMode.None).FirstOrDefault(d => d.playableAsset && d.playableAsset.name.Contains("Ch02_End"));
            if (!end || end.state != PlayState.Playing) return;
            if (shot >= Times.Length) return;
            if (end.time < Times[shot]) return;
            ScreenCapture.CaptureScreenshot($"Temp/Ch02Ending_{Times[shot]:F1}.png");
            Debug.Log($"[Ch02EndingCapture] 截图 {Times[shot]:F1}s");
            SessionState.SetInt(ShotKey, shot + 1);
            if (shot + 1 >= Times.Length) EditorApplication.delayCall += () => EditorApplication.isPlaying = false;
        }
    }
}
