using System;
using System.Collections;
using TeachersCat.Core;
using TeachersCat.Progress;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace TeachersCat.UI
{
    /// <summary>
    /// 开发者模式（T）的面板：逐章改累计音符、捡满本局、直接通关、清空存档。
    /// 改动只进 ProgressService 的内存副本，退出开发者模式就没了；只有“清空存档”会动存档文件，要按两次。
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class DeveloperPanel : MonoBehaviour
    {
        [SerializeField] private VisualTreeAsset _page;
        [SerializeField] private ChapterNoteTotals _totals;

        private VisualElement _root;
        private VisualElement _view;
        private Label[] _counts;
        private Button _clear;
        private string _clearText;
        private bool _clearArmed;

        /// <summary>关卡里才有的两个按钮，没有人接就不显示（ChapterProgressBinder 接）。</summary>
        public event Action CollectAllRequested;
        public event Action CompleteRequested;

        private static ProgressService Progress => GameServices.Get<ProgressService>();

        private void OnEnable()
        {
            _root = GetComponent<UIDocument>().rootVisualElement;
            _root.pickingMode = PickingMode.Ignore;
            GameServices.Input.DeveloperModeChanged += Sync;
            Sync();
        }

        private void OnDisable()
        {
            GameServices.Input.DeveloperModeChanged -= Sync;
            Hide();
        }

        // 开发者模式跨场景保留：每个场景的面板一启用就按当前状态同步
        private void Sync()
        {
            bool active = GameServices.Input.DeveloperMode;
            Progress?.SetDeveloperOverlay(active);
            if (active) StartCoroutine(Show());
            else Hide();
        }

        private IEnumerator Show()
        {
            yield return LocalizationSettings.InitializationOperation;
            if (_view != null || !GameServices.Input.DeveloperMode) yield break;
            _view = _page.Instantiate();
            _view.pickingMode = PickingMode.Ignore;
            _view.style.position = Position.Absolute;
            _view.style.left = _view.style.top = _view.style.right = _view.style.bottom = 0;
            _root.Add(_view);
            UIText.Apply(_view);

            var rows = _view.Q("rows");
            _counts = new Label[_totals.Count];
            for (int i = 0; i < _totals.Count; i++) rows.Add(Row(i + 1));
            Bind("collect", CollectAllRequested != null, () => CollectAllRequested?.Invoke());
            Bind("complete", CompleteRequested != null, () => CompleteRequested?.Invoke());
            _clear = Bind("clear", true, ClearSave);
            _clearText = _clear.text;
            _clearArmed = false;
            // 不拿焦点：不然点过按钮之后，空格跳跃会再按一次这个按钮
            _view.Query<Button>().ForEach(button => button.focusable = false);
            Progress.Changed += RefreshCounts;
            RefreshCounts();
        }

        private void Hide()
        {
            if (_view == null) return;
            if (Progress != null) Progress.Changed -= RefreshCounts;
            _view.RemoveFromHierarchy();
            _view = null;
        }

        private VisualElement Row(int chapter)
        {
            var row = new VisualElement();
            row.AddToClassList("dev-row");
            var name = new Label(UIText.Get($"ui.chapter.{chapter:00}"));
            name.AddToClassList("dev-name");
            row.Add(name);
            var count = new Label();
            count.AddToClassList("dev-count");
            row.Add(count);
            _counts[chapter - 1] = count;
            row.Add(new Button(() => Change(chapter, Progress.CollectedCount(chapter) - 1)) { text = "-" });
            row.Add(new Button(() => Change(chapter, Progress.CollectedCount(chapter) + 1)) { text = "+" });
            row.Add(new Button(() => Change(chapter, _totals.For(chapter))) { text = UIText.Get("ui.dev.fill") });
            row.Add(new Button(() => Change(chapter, 0)) { text = UIText.Get("ui.dev.empty") });
            return row;
        }

        private void Change(int chapter, int count) =>
            Progress.SetCollectedCount(chapter, Mathf.Clamp(count, 0, _totals.For(chapter)));

        private Button Bind(string name, bool available, Action action)
        {
            var button = _view.Q<Button>(name);
            button.style.display = available ? DisplayStyle.Flex : DisplayStyle.None;
            button.clicked += action;
            return button;
        }

        private void ClearSave()
        {
            if (!_clearArmed)
            {
                _clearArmed = true;
                _clear.text = UIText.Get("ui.dev.clear.confirm");
                return;
            }
            _clearArmed = false;
            _clear.text = _clearText;
            Progress.ClearSave();
        }

        private void RefreshCounts()
        {
            for (int i = 0; i < _counts.Length; i++)
                _counts[i].text = UIText.NoteCount(Progress.CollectedCount(i + 1), _totals.For(i + 1));
        }
    }
}
