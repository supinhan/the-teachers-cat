using System;
using System.Collections.Generic;
using System.Linq;
using TeachersCat.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace TeachersCat.UI
{
    /// <summary>设置页（主菜单和 ESC 菜单共用）：声音、画面、键位、语言四个视图，改动即时生效并写入 settings.json。</summary>
    public sealed class SettingsPage
    {
        private static readonly string[] Views = { "sound", "display", "keys", "language" };

        private readonly VisualElement _page;
        private readonly SettingsData _data = GameServices.Settings.Data;
        private readonly Label _hint;
        private InputActionRebindingExtensions.RebindingOperation _rebinding;
        private int _rebindEndFrame = -1;

        /// <summary>正在等待按键：这时 ESC 是取消改键，不是返回。取消的那一帧也算，同一次按键不能既取消又关页面。</summary>
        public bool IsRebinding => _rebinding != null || Time.frameCount == _rebindEndFrame;

        public SettingsPage(VisualElement page, Action back)
        {
            _page = page;
            _hint = page.Q<Label>("key-hint");
            page.Q<Button>("back").clicked += back;
            foreach (string view in Views)
                page.Q<Button>("tab-" + view).clicked += () => Show(view);
            BuildSound();
            BuildDisplay();
            BuildKeys();
            BuildLanguage();
            Show(Views[0]);
        }

        private void Show(string view)
        {
            _hint.text = "";
            foreach (string other in Views)
            {
                _page.Q("view-" + other).style.display = other == view ? DisplayStyle.Flex : DisplayStyle.None;
                _page.Q<Button>("tab-" + other).EnableInClassList("selected", other == view);
            }
            _page.Q<Button>("tab-" + view).Focus();
        }

        private static void Save() => GameServices.Settings.Save();

        // 11-07：声音和画面都用美术的选项条（设置-选项.png：◀ 胶囊 ▶），左右箭头或键盘左右直接改，不弹下拉菜单
        private void BuildSound()
        {
            var view = _page.Q("view-sound");
            AddVolume(view, "ui.settings.master", _data.Master, v => { _data.Master = v; SettingsApplier.Sound(); });
            AddVolume(view, "ui.settings.music", _data.Music, v => _data.Music = v);
            AddVolume(view, "ui.settings.sfx", _data.Sfx, v => _data.Sfx = v);
            AddVolume(view, "ui.settings.ambience", _data.Ambience, v => _data.Ambience = v);
        }

        // 音量 0–100，每格 10
        private static void AddVolume(VisualElement view, string key, float value, Action<float> changed)
        {
            var options = Enumerable.Range(0, 11).Select(i => (i * 10).ToString()).ToArray();
            new Stepper(view, key, options, Mathf.RoundToInt(Mathf.Clamp01(value) * 10), i => { changed(i / 10f); Save(); });
        }

        // 画面：先改选项条（还没生效），按“应用”才生效，并问是否保留；“否”或 5 秒没选就还原
        private const float KeepSeconds = 5;
        private int _mode, _width, _height, _rate;
        private bool _vsync;
        private Button _apply, _cancel;
        private VisualElement _dialog;
        private (int Mode, int Width, int Height, bool VSync, int Rate) _before;

        private int CurrentWidth => _data.ResolutionWidth > 0 ? _data.ResolutionWidth : Screen.width;
        private int CurrentHeight => _data.ResolutionHeight > 0 ? _data.ResolutionHeight : Screen.height;
        private bool DisplayDirty => _mode != _data.DisplayMode || _width != CurrentWidth || _height != CurrentHeight || _vsync != _data.VSync || _rate != _data.FrameRateLimit;

        private void BuildDisplay()
        {
            var view = _page.Q("view-display");
            view.Clear();
            _mode = Mathf.Clamp(_data.DisplayMode, 0, 2);
            _width = CurrentWidth;
            _height = CurrentHeight;
            _vsync = _data.VSync;
            _rate = _data.FrameRateLimit;

            var modes = new[] { UIText.Get("ui.settings.fullscreen"), UIText.Get("ui.settings.borderless"), UIText.Get("ui.settings.windowed") };
            new Stepper(view, "ui.settings.mode", modes, _mode, i => { _mode = i; Changed(); });

            var sizes = Screen.resolutions.Select(r => (r.width, r.height)).Distinct().ToList();
            if (!sizes.Contains((_width, _height))) sizes.Add((_width, _height));
            sizes.Sort((a, b) => a.width != b.width ? a.width.CompareTo(b.width) : a.height.CompareTo(b.height));
            var names = sizes.Select(r => $"{r.width} x {r.height}").ToArray();
            new Stepper(view, "ui.settings.resolution", names, sizes.IndexOf((_width, _height)), i => { (_width, _height) = sizes[i]; Changed(); });

            var onOff = new[] { UIText.Get("ui.settings.off"), UIText.Get("ui.settings.on") };
            new Stepper(view, "ui.settings.vsync", onOff, _vsync ? 1 : 0, i => { _vsync = i == 1; Changed(); });

            var rates = SettingsApplier.FrameRates.Select(r => r == 0 ? UIText.Get("ui.settings.unlimited") : r.ToString()).ToArray();
            new Stepper(view, "ui.settings.framerate", rates, Mathf.Max(0, Array.IndexOf(SettingsApplier.FrameRates, _rate)), i => { _rate = SettingsApplier.FrameRates[i]; Changed(); });

            var actions = new VisualElement();
            actions.AddToClassList("settings-actions");
            _apply = new Button(ApplyDisplay) { text = UIText.Get("ui.settings.apply") };
            _cancel = new Button(BuildDisplay) { text = UIText.Get("ui.settings.cancel") };
            actions.Add(_apply);
            actions.Add(_cancel);
            view.Add(actions);
            Changed();
        }

        private void Changed()
        {
            bool dirty = DisplayDirty;
            _apply?.SetEnabled(dirty);
            _cancel?.SetEnabled(dirty);
        }

        private void ApplyDisplay()
        {
            if (!DisplayDirty) return;
            _before = (_data.DisplayMode, _data.ResolutionWidth, _data.ResolutionHeight, _data.VSync, _data.FrameRateLimit);
            (_data.DisplayMode, _data.ResolutionWidth, _data.ResolutionHeight, _data.VSync, _data.FrameRateLimit) = (_mode, _width, _height, _vsync, _rate);
            SettingsApplier.Display();
            SettingsApplier.FrameRate();
            ShowKeepDialog();
        }

        private void ShowKeepDialog()
        {
            var host = _page.Q(className: "settings-page") ?? _page;
            _dialog = new VisualElement();
            _dialog.AddToClassList("settings-dialog");
            var card = new VisualElement();
            card.AddToClassList("settings-dialog-card");
            card.Add(new Label(UIText.Get("ui.settings.keep")));
            var buttons = new VisualElement();
            buttons.AddToClassList("settings-dialog-buttons");
            var yes = new Button(() => CloseKeepDialog(true)) { text = UIText.Get("ui.settings.keep.yes") };
            var no = new Button(() => CloseKeepDialog(false));
            buttons.Add(yes);
            buttons.Add(no);
            card.Add(buttons);
            _dialog.Add(card);
            host.Add(_dialog);
            // 弹窗开着时键盘只在“是 / 否”之间左右切换，不跑到下面的设置项
            var dialog = _dialog;
            dialog.RegisterCallback<NavigationMoveEvent>(e =>
            {
                if (e.direction == NavigationMoveEvent.Direction.Left) yes.Focus();
                else if (e.direction == NavigationMoveEvent.Direction.Right) no.Focus();
                e.StopPropagation();
                dialog.focusController?.IgnoreEvent(e);
            }, TrickleDown.TrickleDown);
            float shownAt = Time.realtimeSinceStartup;
            void Tick()
            {
                if (_dialog != dialog) return;
                float left = KeepSeconds - (Time.realtimeSinceStartup - shownAt);
                if (left <= 0) { CloseKeepDialog(false); return; }
                no.text = string.Format(UIText.Get("ui.settings.keep.no"), Mathf.CeilToInt(left));
            }
            Tick();
            dialog.schedule.Execute(Tick).Every(100).Until(() => _dialog != dialog);
            yes.Focus();
        }

        private void CloseKeepDialog(bool keep)
        {
            if (_dialog == null) return;
            _dialog.RemoveFromHierarchy();
            _dialog = null;
            if (keep) Save();
            else
            {
                (_data.DisplayMode, _data.ResolutionWidth, _data.ResolutionHeight, _data.VSync, _data.FrameRateLimit) = _before;
                SettingsApplier.Display();
                SettingsApplier.FrameRate();
            }
            BuildDisplay();
            _page.Q<Button>("tab-display")?.Focus();
        }

        /// <summary>离开设置页：保留画面改动的弹窗还开着就当作“否”。</summary>
        public void Close() => CloseKeepDialog(false);

        /// <summary>美术的选项条：标签、◀ 胶囊 ▶。整条能拿键盘焦点，左右键改值；两个箭头是透明按钮，盖在图上的箭头上。</summary>
        private sealed class Stepper
        {
            private readonly string[] _options;
            private readonly Action<int> _changed;
            private readonly Label _value;
            private int _index;

            public Stepper(VisualElement view, string labelKey, string[] options, int index, Action<int> changed)
            {
                _options = options;
                _changed = changed;
                var row = new VisualElement();
                row.AddToClassList("stepper-row");
                row.Add(new Label(UIText.Get(labelKey)));
                var box = new VisualElement { focusable = true, tabIndex = 0 };
                box.AddToClassList("stepper");
                var prev = new Button(() => Step(-1)) { focusable = false };
                prev.AddToClassList("stepper-prev");
                _value = new Label { pickingMode = PickingMode.Ignore };
                _value.AddToClassList("stepper-value");
                var next = new Button(() => Step(1)) { focusable = false };
                next.AddToClassList("stepper-next");
                box.Add(prev);
                box.Add(_value);
                box.Add(next);
                box.RegisterCallback<NavigationMoveEvent>(e =>
                {
                    if (e.direction != NavigationMoveEvent.Direction.Left && e.direction != NavigationMoveEvent.Direction.Right) return;
                    Step(e.direction == NavigationMoveEvent.Direction.Left ? -1 : 1);
                    e.StopPropagation();
                    box.focusController?.IgnoreEvent(e);
                });
                row.Add(box);
                view.Add(row);
                Set(index);
            }

            private void Set(int index)
            {
                _index = Mathf.Clamp(index, 0, _options.Length - 1);
                _value.text = _options.Length > 0 ? _options[_index] : "";
            }

            private void Step(int delta)
            {
                int index = Mathf.Clamp(_index + delta, 0, _options.Length - 1);
                if (index == _index) return;
                Set(index);
                _changed(index);
            }
        }

        private void BuildKeys()
        {
            var view = _page.Q("view-keys");
            view.Clear();
            var input = GameServices.Input.Actions.Gameplay;
            var gameplay = input.Get();
            foreach (var action in gameplay.actions)
            {
                // ESC 是取消改键的键，暂停不能改
                if (action == input.Pause) continue;
                bool dash = action == input.Dash;
                if (dash) AddDashMode(view);
                VisualElement keys = null;
                string lastPart = null;
                for (int i = 0; i < action.bindings.Count; i++)
                {
                    var binding = action.bindings[i];
                    if (binding.isComposite || !binding.effectivePath.StartsWith("<Keyboard>")) continue;
                    // 同一个操作的几个键（左移的 ← 和 A）放在一行
                    string part = binding.isPartOfComposite ? binding.name : "";
                    if (keys == null || part != lastPart) keys = AddKeyRow(view, KeyLabel(action, binding));
                    lastPart = part;
                    int index = i;
                    var button = new Button { text = action.GetBindingDisplayString(i) };
                    button.clicked += () => Rebind(action, index, button);
                    if (dash) button.SetEnabled(_data.DashWithKey);
                    keys.Add(button);
                }
            }
            var reset = new Button(() =>
            {
                _hint.text = "";
                GameServices.Input.Actions.RemoveAllBindingOverrides();
                GameServices.Input.SyncDirectionBindings();
                _data.Bindings = "";
                Save();
                BuildKeys();
            }) { text = UIText.Get("ui.settings.reset") };
            view.Add(reset);
        }

        private static string KeyLabel(InputAction action, in InputBinding binding)
        {
            string part = binding.isPartOfComposite ? "." + binding.name.ToLowerInvariant() : "";
            return $"ui.key.{action.name.ToLowerInvariant()}{part}";
        }

        private static VisualElement AddKeyRow(VisualElement view, string labelKey)
        {
            var row = new VisualElement();
            row.AddToClassList("row");
            row.Add(new Label(UIText.Get(labelKey)));
            var keys = new VisualElement();
            keys.AddToClassList("row-keys");
            row.Add(keys);
            view.Add(row);
            return keys;
        }

        private void AddDashMode(VisualElement view)
        {
            var keys = AddKeyRow(view, "ui.settings.dashmode");
            keys.Add(new Button(() =>
            {
                _data.DashWithKey = !_data.DashWithKey;
                GameServices.Input.DashUsesKey = _data.DashWithKey;
                Save();
                BuildKeys();
            }) { text = UIText.Get(_data.DashWithKey ? "ui.settings.dashmode.key" : "ui.settings.dashmode.doubletap") });
        }

        private void Rebind(InputAction action, int index, Button button)
        {
            if (IsRebinding) return;
            _hint.text = "";
            button.text = UIText.Get("ui.settings.presskey");
            action.Disable();
            _rebinding = action.PerformInteractiveRebinding(index)
                .WithControlsExcluding("<Mouse>")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnApplyBinding((_, path) =>
                {
                    string conflict = ConflictWith(action, index, path);
                    if (conflict == null) action.ApplyBindingOverride(index, path);
                    else _hint.text = string.Format(UIText.Get("ui.settings.conflict"), conflict);
                })
                .OnComplete(_ => FinishRebind(action, index, button))
                .OnCancel(_ => FinishRebind(action, index, button))
                .Start();
        }

        // 返回占用这个键的操作名，没有冲突返回 null
        private static string ConflictWith(InputAction action, int index, string path)
        {
            foreach (string reserved in InputReader.ReservedKeys)
                if (SamePath(reserved, path)) return UIText.Get("ui.settings.reservedkey");
            var input = GameServices.Input.Actions.Gameplay;
            // 推进对白只在演出时有用，演出时别的按键都不起作用，和谁同键都不冲突（默认就和跳跃同是空格）
            if (action == input.Advance) return null;
            foreach (var other in input.Get().actions)
            {
                if (other == input.Advance || other == input.Pause) continue;
                for (int i = 0; i < other.bindings.Count; i++)
                {
                    var binding = other.bindings[i];
                    if (binding.isComposite || (other == action && i == index)) continue;
                    if (SamePath(binding.effectivePath, path)) return UIText.Get(KeyLabel(other, binding));
                }
            }
            return null;
        }

        private static bool SamePath(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private void FinishRebind(InputAction action, int index, Button button)
        {
            _rebinding?.Dispose();
            _rebinding = null;
            _rebindEndFrame = Time.frameCount;
            action.Enable();
            button.text = action.GetBindingDisplayString(index);
            GameServices.Input.SyncDirectionBindings();
            _data.Bindings = GameServices.Input.Actions.SaveBindingOverridesAsJson();
            Save();
        }

        private void BuildLanguage()
        {
            var view = _page.Q("view-language");
            AddLanguage(view, "ui.language.zh", "zh-Hans");
            AddLanguage(view, "ui.language.en", "en");
        }

        private void AddLanguage(VisualElement view, string key, string code)
        {
            view.Add(new Button(() =>
            {
                _data.Language = code;
                SettingsApplier.Language();
                Save();
            }) { text = UIText.Get(key) });
        }

        /// <summary>切换语言后，代码里生成的文字重新生成一次。</summary>
        public void Rebuild()
        {
            _page.Q("view-sound").Clear();
            _page.Q("view-language").Clear();
            Close();
            BuildSound();
            BuildDisplay();
            BuildKeys();
            BuildLanguage();
        }
    }
}
