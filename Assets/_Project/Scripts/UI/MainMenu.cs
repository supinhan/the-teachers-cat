using System.Collections;
using TeachersCat.Core;
using TeachersCat.Progress;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace TeachersCat.UI
{
    /// <summary>主菜单（按 UI 原型的标题页）：开始旅程、继续旅程、章节、设置、退出。进度从 ProgressService 读。</summary>
    public sealed class MainMenu : MenuBase
    {
        [SerializeField] private VisualTreeAsset _mainPage;
        [SerializeField] private VisualTreeAsset _chapterPage;
        [SerializeField] private VisualTreeAsset _confirmPage;
        [SerializeField] private ChapterNoteTotals _noteTotals;
        [SerializeField, Tooltip("五章的场景名，按章节顺序")] private string[] _chapterScenes;
        [SerializeField, Min(1), Tooltip("最多开放到第几章，后面的章节在章节选择里置灰；开发者模式不受限")] private int _openChapters = 2;

        private Button _resume;
        private VisualElement _scene;
        private VisualElement _logo;
        private Label _version;
        private Button _langZh, _langEn;
        private Label _thanks;
        private VisualElement _chapterList;
        private VisualElement _overallFill, _overallNote;
        private VisualElement _catCard;
        private bool _entering;

        private const float EnterSeconds = .25f;

        private static ProgressService Progress => GameServices.Get<ProgressService>();

        protected override void OnEnable()
        {
            base.OnEnable();
            Progress.Changed += Refresh;
            StartCoroutine(Open());
        }

        protected override void OnDisable()
        {
            Progress.Changed -= Refresh;
            base.OnDisable();
        }

        private IEnumerator Open()
        {
            yield return LocalizationSettings.InitializationOperation;
            var page = Router.Push(_mainPage);
            page.Q<Button>("start").clicked += StartJourney;
            _resume = page.Q<Button>("continue");
            _scene = page.Q(className: "title-scene");
            _logo = page.Q("logo");
            _version = page.Q<Label>("version");
            _resume.clicked += () => Load(ContinueIndex);
            page.Q<Button>("chapters").clicked += OpenChapters;
            page.Q<Button>("settings").clicked += OpenSettings;
            page.Q<Button>("quit").clicked += Quit;
            // 策划 11-07：左下角切换语言（中 / EN），当前语言高亮、另一个灰
            _langZh = page.Q<Button>("lang-zh");
            _langEn = page.Q<Button>("lang-en");
            _langZh.clicked += () => SetLanguage("zh-Hans");
            _langEn.clicked += () => SetLanguage("en");
            Refresh();
            UIRouter.FocusFirst(page);
            // 通关开放的最后一章后回到这里：直接进章节选择，能看到致谢
            if (Progress.TakeJustCompleted()) OpenChapters();
        }

        private void Refresh()
        {
            if (_resume != null) _resume.style.display = Progress.HasSave ? DisplayStyle.Flex : DisplayStyle.None;
            _scene?.EnableInClassList("title-scene-lit", AllOpenCollected);
            // 标题是手写字的贴图：中文一张、英文一张
            _logo?.EnableInClassList("title-logo-en", LocalizationSettings.SelectedLocale?.Identifier.Code == "en");
            if (_version != null) _version.text = string.Format(UIText.Get("ui.version"), Application.version);
            bool en = LocalizationSettings.SelectedLocale?.Identifier.Code == "en";
            _langZh?.EnableInClassList("lang-current", !en);
            _langEn?.EnableInClassList("lang-current", en);
            if (_chapterList?.panel != null) FillChapters();
        }

        // 有存档时先确认：开始新旅程会清掉存档
        private static void SetLanguage(string code)
        {
            GameServices.Settings.Data.Language = code;
            SettingsApplier.Language();
            GameServices.Settings.Save();
        }

        private void StartJourney()
        {
            if (!Progress.HasSave)
            {
                BeginNewGame();
                return;
            }
            var page = Router.Push(_confirmPage);
            page.Q<Button>("no").clicked += Back;
            page.Q<Button>("yes").clicked += BeginNewGame;
            UIRouter.FocusFirst(page);
        }

        private void BeginNewGame()
        {
            Progress.NewGame();
            Load(0);
        }

        private void OpenChapters()
        {
            var page = Router.Push(_chapterPage);
            page.Q<Button>("back").clicked += Back;
            _chapterList = page.Q("list");
            _thanks = page.Q<Label>("thanks");
            // 11-07：总进度是木色进度条槽里的橙色填充（不再画线），圆圈音符（T_UI_NoteBadge）站在填充的末端
            var overall = page.Q("overall");
            var track = Decoration("chapter-overall-track");
            _overallFill = Decoration("chapter-overall-fill");
            track.Add(_overallFill);
            overall.Add(track);
            var rail = Decoration("chapter-overall-rail");
            _overallNote = Decoration("chapter-overall-note");
            rail.Add(_overallNote);
            overall.Add(rail);
            FillChapters();
            // 键盘从猫所在的章节开始；选中样式等真的按了方向键才显示
            _catCard?.Q<Button>().Focus();
        }

        private void FillChapters()
        {
            _chapterList.Clear();
            _catCard = null;
            int collected = 0, total = 0;
            for (int i = 0; i < _chapterScenes.Length; i++)
            {
                int chapter = i + 1;
                int chapterTotal = _noteTotals.For(chapter);
                int chapterCollected = Progress.CollectedCount(chapter);
                total += chapterTotal;
                collected += Mathf.Min(chapterCollected, chapterTotal);
                var card = ChapterCard(i, UIText.NoteCount(chapterCollected, chapterTotal));
                _chapterList.Add(card);
                if (i == ContinueIndex) MoveCat(card);
            }
            float progress = total > 0 ? (float)collected / total : 0;
            _overallFill.style.width = Length.Percent(progress * 100);
            _overallNote.style.left = Length.Percent(progress * 100);
            // 通关开放的最后一章（现在是第 2 章）：谢谢游玩，后面的还在做
            if (_thanks != null) _thanks.style.display = Progress.IsCompleted(Mathf.Min(_openChapters, _chapterScenes.Length)) ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private VisualElement ChapterCard(int index, string notes)
        {
            int chapter = index + 1;
            var card = new VisualElement { pickingMode = PickingMode.Ignore };
            card.AddToClassList("chapter-card");
            card.AddToClassList($"chapter-{chapter}");
            card.Add(Decoration("chapter-glow"));
            var button = new Button { text = $"{UIText.Get($"ui.chapter.short.{chapter:00}")}\n\n{notes}" };
            button.AddToClassList("chapter-button");
            card.Add(button);
            card.Add(Decoration("chapter-cat"));
            bool open = IsOpen(chapter);
            button.SetEnabled(open);
            // 没解锁的按钮灰色，鼠标放上去没有任何反应
            if (!open) return card;
            button.clicked += () => StartCoroutine(Enter(card, index));
            button.RegisterCallback<PointerEnterEvent>(_ => Select(card));
            button.RegisterCallback<PointerLeaveEvent>(_ => card.RemoveFromClassList("chapter-selected"));
            button.RegisterCallback<FocusInEvent>(_ =>
            {
                if (Root.ClassListContains(KeyboardClass)) Select(card);
            });
            button.RegisterCallback<FocusOutEvent>(_ => card.RemoveFromClassList("chapter-selected"));
            return card;
        }

        private static VisualElement Decoration(string className)
        {
            var element = new VisualElement { pickingMode = PickingMode.Ignore };
            element.AddToClassList(className);
            return element;
        }

        private void Select(VisualElement card)
        {
            card.AddToClassList("chapter-selected");
            MoveCat(card);
        }

        // 猫跳过去的动效以后再做，现在直接换位置
        private void MoveCat(VisualElement card)
        {
            _catCard?.RemoveFromClassList("chapter-has-cat");
            _catCard = card;
            card.AddToClassList("chapter-has-cat");
        }

        private IEnumerator Enter(VisualElement card, int index)
        {
            if (_entering) yield break;
            _entering = true;
            card.AddToClassList("chapter-entering");
            yield return new WaitForSecondsRealtime(EnterSeconds);
            Load(index);
        }

        // 开放的章节（现在是前两章）音符全部收集完，主页的画换成全亮的那张
        private bool AllOpenCollected
        {
            get
            {
                for (int chapter = 1; chapter <= Mathf.Min(_openChapters, _chapterScenes.Length); chapter++)
                {
                    int total = _noteTotals.For(chapter);
                    if (total == 0 || Progress.CollectedCount(chapter) < total) return false;
                }
                return true;
            }
        }

        protected override void LocaleChanged() => Refresh();

        private bool IsOpen(int chapter) => Progress.IsDeveloperOverlay || (chapter <= _openChapters && Progress.IsUnlocked(chapter));

        // 存档记的下一章可能还没开放（第 2 章通关后是第 3 章）：先回到开放的最后一章
        private int ContinueIndex
        {
            get
            {
                int chapter = Progress.IsDeveloperOverlay ? Progress.CurrentChapter : Mathf.Min(Progress.CurrentChapter, _openChapters);
                return Mathf.Clamp(chapter, 1, _chapterScenes.Length) - 1;
            }
        }

        private void Load(int chapter) => SceneManager.LoadScene(_chapterScenes[chapter]);

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void Update()
        {
            if (GameServices.Input.PausePressed && !IsRebinding && Router.Depth > 1) Back();
        }
    }
}
