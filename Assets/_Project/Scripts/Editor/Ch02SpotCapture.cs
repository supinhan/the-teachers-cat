using System.Linq;
using TeachersCat.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TeachersCat.Editor
{
    /// <summary>调试：进 Play 把猫依次放到第 2 章几个位置（镜头跟上后），截 Game 视图到 Temp/Ch02Spot_<名字>.png。对照策划反馈用。</summary>
    [InitializeOnLoad]
    public static class Ch02SpotCapture
    {
        private const string ActiveKey = "Ch02SpotCapture.Active", IndexKey = "Ch02SpotCapture.Index";
        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch02_Rain.unity";
        private const float Settle = 1.6f;
        private static readonly (string Name, float X, float Y)[] Spots =
        {
            ("Note_51_10", 50.5f, 16.5f),
            ("J_Corner", 170.5f, .5f),
            ("K_Right", 176.5f, .5f),
        };
        private static int _frames;
        private static float _placedAt = -1;

        static Ch02SpotCapture() => EditorApplication.update += Tick;

        [MenuItem("Tools/TeachersCat/Debug/Capture Ch02 Spots")]
        public static void Run()
        {
            if (EditorApplication.isPlaying) return;
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            foreach (var t in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).Where(t => t.name == "SkillIntro"))
                t.gameObject.SetActive(false);
            SessionState.SetBool(ActiveKey, true);
            SessionState.SetInt(IndexKey, -1);
            _frames = 0;
            EditorApplication.isPlaying = true;
        }

        private static void Tick()
        {
            if (!SessionState.GetBool(ActiveKey, false)) return;
            int index = SessionState.GetInt(IndexKey, -1);
            if (!EditorApplication.isPlaying)
            {
                if (index >= Spots.Length) SessionState.SetBool(ActiveKey, false);
                return;
            }
            if (index >= Spots.Length) return;
            var player = Object.FindFirstObjectByType<PlayerController>();
            if (!player) return;
            if (index < 0)
            {
                if (++_frames < 10) return;
                var director = Object.FindFirstObjectByType<ChapterDirector>();
                if (director) director.SkipToPlay();
                index = 0;
                SessionState.SetInt(IndexKey, 0);
                _placedAt = -1;
            }
            var spot = Spots[index];
            player.SetCutsceneControl(true, 0);
            if (_placedAt < 0)
            {
                player.PlaceAt(spot.X, spot.Y);
                player.HaltInPlace(1);
                _placedAt = Time.time;
                return;
            }
            if (Time.time - _placedAt < Settle) return;
            ScreenCapture.CaptureScreenshot($"Temp/Ch02Spot_{spot.Name}.png");
            Debug.Log($"[Ch02SpotCapture] 截图 {spot.Name}");
            _placedAt = -1;
            SessionState.SetInt(IndexKey, index + 1);
            if (index + 1 >= Spots.Length) EditorApplication.delayCall += () => EditorApplication.isPlaying = false;
        }
    }
}
