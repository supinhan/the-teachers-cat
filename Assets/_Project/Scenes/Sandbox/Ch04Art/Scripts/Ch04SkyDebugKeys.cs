using TeachersCat.Rendering;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 第四章美术试验：运行时按 T 让 SkyController 在傍晚与夜晚之间过渡，并在左下角显示当前时段。
    /// 仅用于 Sandbox，直接读取键盘属规范允许的例外。
    /// </summary>
    [RequireComponent(typeof(SkyController))]
    public sealed class Ch04SkyDebugKeys : MonoBehaviour
    {
        private SkyController _sky;

        private void Awake() => _sky = GetComponent<SkyController>();

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.tKey.wasPressedThisFrame) _sky.ToggleTimeOfDay();
        }

        private void OnGUI() =>
            GUI.Label(new Rect(10, Screen.height - 30, 400, 24), $"T 切换傍晚 / 夜晚    时间 {_sky.TimeOfDay:F2}");
    }
}
