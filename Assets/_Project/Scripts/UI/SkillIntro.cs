using System.Collections.Generic;
using TeachersCat.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using UnityEngine.Video;

namespace TeachersCat.UI
{
    /// <summary>
    /// 进关前的技能页：每个技能一页，上面循环播放实机演示，下面是操作说明；
    /// 不自动翻页：左移键或鼠标右键回上一项，其他任意键下一项，翻过最后一项开始关卡。显示期间暂停（开场演出也停着）。
    /// 只在场景载入时显示一次，按 R 重开不再显示。
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class SkillIntro : MonoBehaviour
    {
        [SerializeField] private VisualTreeAsset _page;
        [SerializeField] private SkillIntroEntry[] _entries = new SkillIntroEntry[0];
        [SerializeField, Tooltip("刚翻页时不认按键，免得一下按穿几页")] private float _inputGuard = .25f;
        [SerializeField] private Vector2Int _videoSize = new(960, 540);

        private UIDocument _document;
        private VisualElement _root, _screen;
        private Label _hint, _nav, _pageLabel;
        private VideoPlayer _player;
        private RenderTexture _target;
        private int _index = -1;
        private float _shownAt;
        private bool _finishing;

        private void Start()
        {
            if (_entries.Length == 0 || !_page) { enabled = false; return; }
            _document = GetComponent<UIDocument>();
            _root = _page.Instantiate();
            _root.style.flexGrow = 1;
            _document.rootVisualElement.Add(_root);
            UIText.Apply(_root);
            _screen = _root.Q("screen");
            _hint = _root.Q<Label>("hint");
            _nav = _root.Q<Label>("nav");
            _pageLabel = _root.Q<Label>("page");
            _target = new RenderTexture(_videoSize.x, _videoSize.y, 0) { name = "SkillIntroVideo" };
            _player = gameObject.AddComponent<VideoPlayer>();
            _player.playOnAwake = false;
            _player.isLooping = true;
            _player.renderMode = VideoRenderMode.RenderTexture;
            _player.targetTexture = _target;
            _player.audioOutputMode = VideoAudioOutputMode.None;
            _player.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
            GameServices.Time.Pause();
            Show(0);
        }

        private void Update()
        {
            if (_index < 0 || _finishing) return;
            // 不自动翻页：左移键（或鼠标右键）回上一项，其他任意键下一项，翻过最后一项开始关卡
            if (Time.unscaledTime - _shownAt < _inputGuard) return;
            var input = GameServices.Input;
            if (input.PreviousPagePressed) { if (_index > 0) Show(_index - 1); }
            else if (input.AnyKeyPressed) Show(_index + 1);
        }

        // 最后一页翻过后等到本帧末尾才恢复：同一帧按下的 ESC 不会接着打开暂停菜单
        private void LateUpdate()
        {
            if (!_finishing) return;
            _finishing = false;
            enabled = false;
            GameServices.Time.Resume();
        }

        private void Show(int index)
        {
            _index = index;
            if (_index >= _entries.Length) { Finish(); return; }
            var entry = _entries[_index];
            _shownAt = Time.unscaledTime;
            _player.Stop();
            if (entry.Video)
            {
                _player.clip = entry.Video;
                _player.Play();
                _screen.style.backgroundImage = Background.FromRenderTexture(_target);
            }
            else _screen.style.backgroundImage = entry.Fallback ? Background.FromTexture2D(entry.Fallback) : new StyleBackground(StyleKeyword.None);
            _hint.text = string.Format(UIText.Get(entry.HintKey), KeyText(entry.Keys));
            string nav = _index == 0 ? "ui.skill.nav.first" : _index == _entries.Length - 1 ? "ui.skill.nav.last" : "ui.skill.nav";
            if (_entries.Length == 1) nav = "ui.skill.nav.only";
            if (_nav != null) _nav.text = string.Format(UIText.Get(nav), PreviousKeyText());
            if (_pageLabel != null) _pageLabel.text = $"{_index + 1} / {_entries.Length}";
        }

        private void Finish()
        {
            _player.Stop();
            _root.RemoveFromHierarchy();
            _finishing = true;
        }

        private void OnDestroy()
        {
            if (_target) Destroy(_target);
            if (_finishing) GameServices.Time.Resume();
        }

        // 按键文字都按玩家设置里当前的键（改键后的有效路径）读，一个操作绑了几个键就全列出来
        private static string PreviousKeyText() => PartKeys(GameServices.Input.Actions.Gameplay.Move, "negative");

        private static string KeyText(SkillIntroEntry.KeyKind kind)
        {
            var gameplay = GameServices.Input.Actions.Gameplay;
            switch (kind)
            {
                case SkillIntroEntry.KeyKind.Jump:
                    return PartKeys(gameplay.Jump, null);
                case SkillIntroEntry.KeyKind.Move:
                    return $"{PartKeys(gameplay.Move, "negative")}  {PartKeys(gameplay.Move, "positive")}";
                default:
                    return "";
            }
        }

        // part 为 null 时取不在组合里的键，否则取组合里这一部分（左移 negative、右移 positive）的全部键，用 / 隔开
        private static string PartKeys(InputAction action, string part)
        {
            var keys = new List<string>();
            for (int i = 0; i < action.bindings.Count; i++)
            {
                var binding = action.bindings[i];
                if (binding.isComposite || string.IsNullOrEmpty(binding.effectivePath)) continue;
                if (part == null ? binding.isPartOfComposite : !binding.isPartOfComposite || binding.name != part) continue;
                string text = action.GetBindingDisplayString(i);
                if (!string.IsNullOrEmpty(text) && !keys.Contains(text)) keys.Add(text);
            }
            return string.Join(" / ", keys);
        }
    }
}
