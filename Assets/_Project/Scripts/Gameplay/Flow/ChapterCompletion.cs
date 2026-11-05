using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

namespace TeachersCat.Gameplay
{
    /// <summary>
    /// 章节收尾：结尾演出播完后进入下一章。通关存档尚未实现；主流程（Boot 按 Additive 加载章节）建立后改由 ChapterDirector 调度。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ChapterCompletion : MonoBehaviour
    {
        [SerializeField] private PlayableDirector _ending;
        [SerializeField, Tooltip("下一章的场景名，须在 Build Settings 中")] private string _nextScene = "";

        private bool _loading;

        private void Update()
        {
            if (_loading || !_ending || _ending.state != PlayState.Playing || string.IsNullOrEmpty(_nextScene)) return;
            if (_ending.time < _ending.duration - .02) return;
            _loading = true;
            SceneManager.LoadScene(_nextScene);
        }
    }
}
