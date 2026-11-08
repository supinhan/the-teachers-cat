using System;
using TeachersCat.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace TeachersCat.UI
{
    /// <summary>关卡内按 ESC 的菜单（11-07 起：游戏画面的毛玻璃上放木色卡片和木牌按钮）：继续、重新开始本章、设置、回到标题。打开时暂停。</summary>
    public sealed class PauseMenu : MenuBase
    {
        [SerializeField] private VisualTreeAsset _pausePage;
        [SerializeField, Tooltip("主菜单的场景名")] private string _titleScene;

        public event Action RestartRequested;
        public event Action LeavingToTitle;

        protected override bool BlurGameBehindSettings => true;

        private bool IsOpen => Router != null && Router.Depth > 0;

        protected override void OnDisable()
        {
            if (IsOpen) Close();
            base.OnDisable();
        }

        private void Update()
        {
            if (!GameServices.Input.PausePressed || IsRebinding) return;
            // 别的界面（章节开头的技能页）暂停着时不打开，免得关菜单时把它的暂停也放掉
            if (!IsOpen && GameServices.Time.IsPaused) return;
            if (!IsOpen) Open();
            else if (Router.Depth > 1) Back();
            else Close();
        }

        private void Open()
        {
            GameServices.Time.Pause();
            var page = Router.Push(_pausePage);
            BlurGame(page.Q(className: "pause-page"));
            page.Q<Button>("resume").clicked += Close;
            page.Q<Button>("restart").clicked += Restart;
            page.Q<Button>("settings").clicked += OpenSettings;
            page.Q<Button>("title").clicked += ToTitle;
            UIRouter.FocusFirst(page);
        }

        private void Close()
        {
            Router.Clear();
            ReleaseBlur();
            GameServices.Time.Resume();
        }

        private void Restart()
        {
            Close();
            RestartRequested?.Invoke();
        }

        private void ToTitle()
        {
            // 单章试玩包里没有标题场景，按了不做事
            if (!Application.CanStreamedLevelBeLoaded(_titleScene)) return;
            Close();
            LeavingToTitle?.Invoke();
            SceneManager.LoadScene(_titleScene);
        }
    }
}
