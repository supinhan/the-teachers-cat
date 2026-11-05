using TeachersCat.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 猫动画试验：数字键 1–7 循环预览各组动画帧，8 触发一次真实眩晕（1 秒），9 暂无，0 恢复按动作自动切换。
    /// 左下角列出按键与当前动作。仅用于 Sandbox，直接读取键盘属规范允许的例外。
    /// </summary>
    public sealed class CatAnimPreview : MonoBehaviour
    {
        [SerializeField] private PlayerSpriteFlipbook _flipbook;
        [SerializeField] private PlayerController _player;
        [SerializeField, Min(.1f)] private float _stunDuration = 1f;

        private static readonly (Key key, PlayerSpriteFlipbook.Clip clip, string name)[] Clips =
        {
            (Key.Digit1, PlayerSpriteFlipbook.Clip.Idle, "静止"),
            (Key.Digit2, PlayerSpriteFlipbook.Clip.Run, "跑动"),
            (Key.Digit3, PlayerSpriteFlipbook.Clip.Jump, "跳跃"),
            (Key.Digit4, PlayerSpriteFlipbook.Clip.Dash, "短冲"),
            (Key.Digit5, PlayerSpriteFlipbook.Clip.Ball, "变球"),
            (Key.Digit6, PlayerSpriteFlipbook.Clip.Bristle, "炸毛"),
            (Key.Digit7, PlayerSpriteFlipbook.Clip.Shock, "被电"),
        };

        private GUIStyle _style;

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !_flipbook) return;
            foreach (var (key, clip, _) in Clips)
                if (keyboard[key].wasPressedThisFrame) _flipbook.SetPreview(clip);
            if (keyboard.digit8Key.wasPressedThisFrame && _player)
            {
                _flipbook.SetPreview(null);
                _player.Stun(_stunDuration);
            }
            if (keyboard.digit0Key.wasPressedThisFrame) _flipbook.SetPreview(null);
        }

        private void OnGUI()
        {
            if (!_flipbook) return;
            _style ??= new GUIStyle(GUI.skin.label) { fontSize = 15 };
            string lines = "";
            foreach (var (key, clip, name) in Clips)
                lines += $"{(int)key - (int)Key.Digit1 + 1} {name}{(_flipbook.HasFrames(clip) ? "" : "（无帧）")}    ";
            lines += "8 眩晕 1 秒    9 暂无    0 自动";
            string state = _flipbook.IsPreviewing ? "预览" : "自动";
            GUI.Label(new Rect(12, Screen.height - 52, 1400, 22), lines, _style);
            GUI.Label(new Rect(12, Screen.height - 28, 600, 22), $"当前：{state} · {_flipbook.Current}", _style);
        }
    }
}
