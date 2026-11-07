using UnityEngine;
using UnityEngine.UIElements;

namespace TeachersCat.UI
{
    /// <summary>
    /// 关卡里的音符进度：本局捡了多少（NoteStaffBar），由 Bootstrap 的 ChapterProgressBinder 接到 ChapterNoteField。
    /// 平时不挡画面：开局能动或数量变化后显示一会儿再淡出，鼠标移到它的位置时浮现。
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class NoteHud : MonoBehaviour
    {
        [SerializeField] private VisualTreeAsset _page;
        [SerializeField, Min(.01f), Tooltip("音符每次走到新位置用多久（秒），和走多远无关")] private float _moveSeconds = .6f;
        [SerializeField, Min(0), Tooltip("显示多久后开始淡出（秒）")] private float _holdSeconds = 2;
        [SerializeField, Min(.01f), Tooltip("淡入淡出用多久（秒）")] private float _fadeSeconds = .4f;

        private VisualElement _view;
        private NoteStaffBar _bar;
        private float _target;
        private float _moveFrom;
        private float _moveTime;
        private float _opacity = 1;
        private float _showUntil;
        private bool _hovering;
        private bool _visible = true;

        private void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            _view = _page.Instantiate();
            _view.pickingMode = PickingMode.Ignore;
            _view.style.position = Position.Absolute;
            _view.style.left = _view.style.top = _view.style.right = _view.style.bottom = 0;
            _bar = new NoteStaffBar();
            // 透明时也要接得到鼠标，所以淡出只改不透明度，不隐藏
            _bar.RegisterCallback<PointerEnterEvent>(_ => _hovering = true);
            _bar.RegisterCallback<PointerLeaveEvent>(_ => StopHover());
            _view.Q("staff").Add(_bar);
            _view.style.display = _visible ? DisplayStyle.Flex : DisplayStyle.None;
            root.Add(_view);
            _moveFrom = _moveTime = 0;
            Reveal();
        }

        private void OnDisable()
        {
            _view?.RemoveFromHierarchy();
            _view = null;
            _bar = null;
            _hovering = false;
        }

        public void SetProgress(int held, int total)
        {
            float target = total > 0 ? Mathf.Clamp01((float)held / total) : 0;
            if (Mathf.Approximately(target, _target)) return;
            _target = target;
            _moveFrom = _bar != null ? _bar.Progress : 0;
            _moveTime = 0;
            Reveal();
        }

        /// <summary>重开本章：音符全部归位，进度直接回到 0，不走动画。</summary>
        public void ResetProgress()
        {
            _target = _moveFrom = _moveTime = 0;
            if (_bar != null) _bar.Progress = 0;
        }

        public void SetVisible(bool visible)
        {
            if (visible == _visible) return;
            _visible = visible;
            if (_view != null) _view.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible) _hovering = false;
        }

        /// <summary>显示一会儿再淡出。</summary>
        public void Reveal() => _showUntil = Time.unscaledTime + _holdSeconds;

        private void StopHover()
        {
            _hovering = false;
            Reveal();
        }

        private void Update()
        {
            if (_bar == null) return;
            if (!Mathf.Approximately(_bar.Progress, _target))
            {
                // 等条完全亮起来再走，不然条还是透明的，看不到这段动画
                if (_visible && _opacity >= 1)
                {
                    _moveTime += Time.unscaledDeltaTime;
                    float t = Mathf.Clamp01(_moveTime / _moveSeconds);
                    _bar.Progress = Mathf.Lerp(_moveFrom, _target, 1 - (1 - t) * (1 - t));
                }
                // 没走完就一直续上，停稳后才开始算停留时间
                Reveal();
            }
            float opacity = Mathf.MoveTowards(_opacity, _hovering || Time.unscaledTime < _showUntil ? 1 : 0, Time.unscaledDeltaTime / _fadeSeconds);
            if (Mathf.Approximately(opacity, _opacity)) return;
            _opacity = opacity;
            _bar.style.opacity = opacity;
        }
    }
}
