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
    /// 不自动翻页：左移键或鼠标右键回上一项，右移键或鼠标左键点空白处下一项；开始关卡只能点木牌按钮（教程-跳过.png，最后一页写“开始”，前面几页写“跳过”），
    /// 不再是任意键（11-07）。显示期间暂停（开场演出也停着）。
    /// 只在场景载入时显示一次，按 R 重开不再显示。
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class SkillIntro : MonoBehaviour
    {
        [SerializeField] private VisualTreeAsset _page;
        [SerializeField] private SkillIntroEntry[] _entries = new SkillIntroEntry[0];
        [SerializeField, Tooltip("刚翻页时不认按键，免得一下按穿几页")] private float _inputGuard = .25f;
        [SerializeField] private Vector2Int _videoSize = new(960, 540);
        [SerializeField, Tooltip("毛玻璃背景的高斯模糊（UI_GaussianBlur）")] private Shader _blurShader;

        private UIDocument _document;
        private VisualElement _root, _screen;
        private Label _hint, _nav, _pageLabel;
        private VideoPlayer[] _players;
        private RenderTexture[] _targets;
        private VideoPlayer _player;
        private Button _start;
        private int _index = -1;
        private float _shownAt;
        private bool _finishing;
        private BlurBackdrop _blur;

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
            _start = _root.Q<Button>("start");
            if (_start != null) _start.clicked += Finish;
            // 鼠标左键点按钮以外的地方也是下一项（不写在提示里）；最后一页点空白处不开始关卡
            _root.RegisterCallback<PointerDownEvent>(OnPointerDown);
            // 11-07：每页一个播放器，进关就全部预先解码（Prepare），翻到哪页直接播；原来翻页时才换片子再解码，开头会卡一下
            // 每页的播放器画到自己的 RenderTexture：共用一张时翻回上一项，暂停着的片子会把画面盖回去，播出来是错的
            _players = new VideoPlayer[_entries.Length];
            _targets = new RenderTexture[_entries.Length];
            for (int i = 0; i < _entries.Length; i++)
            {
                if (!_entries[i].Video) continue;
                _targets[i] = new RenderTexture(_videoSize.x, _videoSize.y, 0) { name = "SkillIntroVideo_" + i };
                var player = gameObject.AddComponent<VideoPlayer>();
                player.playOnAwake = false;
                player.isLooping = true;
                player.skipOnDrop = true;
                player.renderMode = VideoRenderMode.RenderTexture;
                player.targetTexture = _targets[i];
                player.audioOutputMode = VideoAudioOutputMode.None;
                player.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
                player.clip = _entries[i].Video;
                player.started += OnVideoStarted;
                player.Prepare();
                _players[i] = player;
            }
            GameServices.Time.Pause();
            Show(0);
            StartCoroutine(BlurGame());
        }

        // 11-07：背后的游戏画面做成毛玻璃。等第一帧画完（相机已经跟到猫）再单独渲染一张模糊，演出开头的黑场遮罩不进去
        private System.Collections.IEnumerator BlurGame()
        {
            yield return new WaitForEndOfFrame();
            if (_finishing || _index < 0 || _index >= _entries.Length) yield break;
            _blur = new BlurBackdrop(_blurShader);
            _blur.Apply(_root.Q(className: "skill-page"));
        }

        private void OnPointerDown(PointerDownEvent e)
        {
            if (e.button != 0 || _finishing || _index < 0 || _index >= _entries.Length - 1) return;
            if (Time.unscaledTime - _shownAt < _inputGuard) return;
            for (var element = e.target as VisualElement; element != null; element = element.parent)
                if (element == _start) return;
            Show(_index + 1);
        }

        private void Update()
        {
            if (_index < 0 || _finishing) return;
            // 不自动翻页：左移键（或鼠标右键）回上一项，右移键下一项；开始关卡要点按钮
            if (Time.unscaledTime - _shownAt < _inputGuard) return;
            var input = GameServices.Input;
            if (input.PreviousPagePressed) { if (_index > 0) Show(_index - 1); }
            else if (input.NextPagePressed && _index < _entries.Length - 1) Show(_index + 1);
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
            // 翻走的那页只暂停（Stop 会把解码好的资源扔掉，翻回来又要重新准备）
            if (_player) _player.Pause();
            _player = _players[_index];
            // 片子真的开始出画面前先显示猫的那一帧，免得露出上一页留在 RenderTexture 里的画面
            _screen.style.backgroundImage = entry.Fallback ? Background.FromTexture2D(entry.Fallback) : new StyleBackground(StyleKeyword.None);
            if (_player)
            {
                if (_player.isPrepared && _player.frame > 0) _screen.style.backgroundImage = Background.FromRenderTexture(_player.targetTexture);
                _player.time = 0;
                _player.Play();
            }
            _hint.text = string.Format(UIText.Get(entry.HintKey), KeyText(entry.Keys));
            string nav = _index == 0 ? "ui.skill.nav.first" : _index == _entries.Length - 1 ? "ui.skill.nav.last" : "ui.skill.nav";
            if (_entries.Length == 1) nav = "ui.skill.nav.only";
            if (_nav != null) _nav.text = string.Format(UIText.Get(nav), PreviousKeyText(), NextKeyText());
            if (_start != null)
            {
                _start.text = UIText.Get(_index == _entries.Length - 1 ? "ui.skill.start" : "ui.skill.skip");
                _start.Focus();
            }
            if (_pageLabel != null) _pageLabel.text = $"{_index + 1} / {_entries.Length}";
        }

        private void OnVideoStarted(VideoPlayer player)
        {
            if (player == _player && !_finishing) _screen.style.backgroundImage = Background.FromRenderTexture(player.targetTexture);
        }

        private void Finish()
        {
            if (_player) _player.Stop();
            _root.RemoveFromHierarchy();
            _blur?.Release();
            _finishing = true;
        }

        private void OnDestroy()
        {
            if (_targets != null)
                foreach (var target in _targets)
                    if (target) Destroy(target);
            _blur?.Dispose();
            if (_finishing) GameServices.Time.Resume();
        }

        // 按键文字都按玩家设置里当前的键（改键后的有效路径）读，一个操作绑了几个键就全列出来
        private static string PreviousKeyText() => PartKeys(GameServices.Input.Actions.Gameplay.Move, "negative");
        private static string NextKeyText() => PartKeys(GameServices.Input.Actions.Gameplay.Move, "positive");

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
