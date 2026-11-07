using TeachersCat.Core;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace TeachersCat.UI
{
    /// <summary>主菜单和 ESC 菜单共用：页面栈、设置页、切换语言时刷新文字、等 Localization 初始化。</summary>
    [RequireComponent(typeof(UIDocument))]
    public abstract class MenuBase : MonoBehaviour
    {
        [SerializeField] private VisualTreeAsset _settingsPage;
        [SerializeField, Tooltip("移到按钮上弹的音，按按钮在同一行里的位置轮流取，像在按琴键")] private AudioClip[] _keyNotes = new AudioClip[0];
        [SerializeField] private AudioClip _click;
        [SerializeField, Range(0, 1)] private float _soundVolume = .5f;

        private AudioSource _sound;
        private Button _hovered;

        protected UIRouter Router { get; private set; }
        protected VisualElement Root { get; private set; }
        protected const string KeyboardClass = "keyboard-nav";

        private SettingsPage _settings;

        protected bool IsRebinding => _settings != null && _settings.IsRebinding;

        protected virtual void OnEnable()
        {
            Root = GetComponent<UIDocument>().rootVisualElement;
            Router = new UIRouter(Root);
            LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
            // 打开页面时第一个按钮就拿到焦点，键盘才能直接用；选中的样式要等真的按了方向键才显示，动鼠标就收起
            Root.RegisterCallback<NavigationMoveEvent>(OnNavigate, TrickleDown.TrickleDown);
            Root.RegisterCallback<PointerMoveEvent>(OnPointerMove, TrickleDown.TrickleDown);
            if (!TryGetComponent(out _sound)) _sound = gameObject.AddComponent<AudioSource>();
            _sound.playOnAwake = false;
            Root.RegisterCallback<PointerOverEvent>(OnPointerOver);
            Root.RegisterCallback<ClickEvent>(OnClick);
            Root.RegisterCallback<FocusInEvent>(OnFocusIn);
            Root.RegisterCallback<NavigationSubmitEvent>(OnSubmit);
        }

        private static Button ButtonOf(IEventHandler target)
        {
            for (var element = target as VisualElement; element != null; element = element.parent)
                if (element is Button button) return button.enabledInHierarchy ? button : null;
            return null;
        }

        private void OnPointerOver(PointerOverEvent e)
        {
            var button = ButtonOf(e.target);
            if (button == _hovered) return;
            _hovered = button;
            if (button != null) PlayKey(button);
        }

        // 键盘移动焦点也弹一下；鼠标点按钮带来的焦点变化不算（指到时已经弹过）
        private void OnFocusIn(FocusInEvent e)
        {
            if (!Root.ClassListContains(KeyboardClass)) return;
            var button = ButtonOf(e.target);
            if (button != null) PlayKey(button);
        }

        private void OnClick(ClickEvent e)
        {
            if (ButtonOf(e.target) != null) PlaySound(_click);
        }

        private void OnSubmit(NavigationSubmitEvent e)
        {
            if (ButtonOf(e.target) != null) PlaySound(_click);
        }

        private void PlayKey(Button button)
        {
            if (_keyNotes.Length == 0 || button.parent == null) return;
            PlaySound(_keyNotes[button.parent.IndexOf(button) % _keyNotes.Length]);
        }

        private void PlaySound(AudioClip clip)
        {
            if (clip && _sound) _sound.PlayOneShot(clip, _soundVolume * GameServices.Settings.Data.Sfx);
        }

        private void OnNavigate(NavigationMoveEvent _) => Root.AddToClassList(KeyboardClass);

        private void OnPointerMove(PointerMoveEvent _) => Root.RemoveFromClassList(KeyboardClass);

        protected virtual void OnDisable()
        {
            LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
            Root.UnregisterCallback<NavigationMoveEvent>(OnNavigate, TrickleDown.TrickleDown);
            Root.UnregisterCallback<PointerMoveEvent>(OnPointerMove, TrickleDown.TrickleDown);
            Root.UnregisterCallback<PointerOverEvent>(OnPointerOver);
            Root.UnregisterCallback<ClickEvent>(OnClick);
            Root.UnregisterCallback<FocusInEvent>(OnFocusIn);
            Root.UnregisterCallback<NavigationSubmitEvent>(OnSubmit);
        }

        private void OnLocaleChanged(Locale _)
        {
            UIText.Apply(Root);
            _settings?.Rebuild();
            LocaleChanged();
        }

        /// <summary>切换语言后（文字已刷新）。</summary>
        protected virtual void LocaleChanged() { }

        protected void OpenSettings()
        {
            var page = Router.Push(_settingsPage);
            _settings = new SettingsPage(page, CloseSettings);
        }

        protected void CloseSettings()
        {
            _settings = null;
            Router.Pop();
        }

        /// <summary>ESC 或返回：设置页走 CloseSettings，其余页 Pop。</summary>
        protected void Back()
        {
            if (_settings != null) CloseSettings();
            else Router.Pop();
        }
    }
}
