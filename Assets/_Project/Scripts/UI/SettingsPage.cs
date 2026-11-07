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

        private void BuildSound()
        {
            var view = _page.Q("view-sound");
            AddSlider(view, "ui.settings.master", _data.Master, v => { _data.Master = v; SettingsApplier.Sound(); });
            AddSlider(view, "ui.settings.music", _data.Music, v => _data.Music = v);
            AddSlider(view, "ui.settings.sfx", _data.Sfx, v => _data.Sfx = v);
            AddSlider(view, "ui.settings.ambience", _data.Ambience, v => _data.Ambience = v);
        }

        private static void AddSlider(VisualElement view, string key, float value, Action<float> changed)
        {
            var slider = new Slider(UIText.Get(key), 0, 1) { value = value };
            slider.RegisterValueChangedCallback(e => { changed(e.newValue); Save(); });
            view.Add(slider);
        }

        private void BuildDisplay()
        {
            var view = _page.Q("view-display");
            var modes = new List<string> { UIText.Get("ui.settings.fullscreen"), UIText.Get("ui.settings.borderless"), UIText.Get("ui.settings.windowed") };
            var mode = new DropdownField(UIText.Get("ui.settings.mode"), modes, Mathf.Clamp(_data.DisplayMode, 0, 2));
            mode.RegisterValueChangedCallback(_ => { _data.DisplayMode = mode.index; SettingsApplier.Display(); Save(); });
            view.Add(mode);

            var sizes = Screen.resolutions.Select(r => (r.width, r.height)).Distinct().ToList();
            var names = sizes.Select(s => $"{s.width} x {s.height}").ToList();
            int current = sizes.FindIndex(s => s.width == Screen.width && s.height == Screen.height);
            var resolution = new DropdownField(UIText.Get("ui.settings.resolution"), names, Mathf.Max(0, current));
            resolution.RegisterValueChangedCallback(_ =>
            {
                (_data.ResolutionWidth, _data.ResolutionHeight) = sizes[resolution.index];
                SettingsApplier.Display();
                Save();
            });
            view.Add(resolution);

            var vsync = new Toggle(UIText.Get("ui.settings.vsync")) { value = _data.VSync };
            vsync.RegisterValueChangedCallback(e => { _data.VSync = e.newValue; SettingsApplier.FrameRate(); Save(); });
            view.Add(vsync);

            var rates = SettingsApplier.FrameRates.Select(r => r == 0 ? UIText.Get("ui.settings.unlimited") : r.ToString()).ToList();
            var rate = new DropdownField(UIText.Get("ui.settings.framerate"), rates, Mathf.Max(0, Array.IndexOf(SettingsApplier.FrameRates, _data.FrameRateLimit)));
            rate.RegisterValueChangedCallback(_ => { _data.FrameRateLimit = SettingsApplier.FrameRates[rate.index]; SettingsApplier.FrameRate(); Save(); });
            view.Add(rate);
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
            _page.Q("view-display").Clear();
            _page.Q("view-language").Clear();
            BuildSound();
            BuildDisplay();
            BuildKeys();
            BuildLanguage();
        }
    }
}
