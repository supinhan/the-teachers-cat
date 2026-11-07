using TeachersCat.Gameplay;
using TeachersCat.UI;
using UnityEngine;

namespace TeachersCat.Bootstrap
{
    /// <summary>把 ESC 菜单接到章节：UI 和 Gameplay 互不引用，由这里连接。</summary>
    [RequireComponent(typeof(PauseMenu))]
    public sealed class ChapterPauseBinder : MonoBehaviour
    {
        [SerializeField] private ChapterDirector _director;

        private PauseMenu _menu;

        private void Awake() => _menu = GetComponent<PauseMenu>();

        private void OnEnable()
        {
            _menu.RestartRequested += Restart;
            _menu.LeavingToTitle += Leave;
        }

        private void OnDisable()
        {
            _menu.RestartRequested -= Restart;
            _menu.LeavingToTitle -= Leave;
        }

        private void Restart()
        {
            if (_director) _director.RestartChapter();
        }

        private void Leave()
        {
            if (_director) _director.LeaveChapter();
        }
    }
}
