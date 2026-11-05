using UnityEngine;
using UnityEngine.InputSystem;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 第一章文字效果试验（缝合像素字体 12px）：J 在小猫头顶弹出像素气泡说话，K 在屏幕中间偏上浮现字幕，L 在屏幕上方浮现画外音。
    /// 两者均为中文淡入 → 停留 → 淡出 → 英文淡入 → 停留 → 淡出；再按一次从头播放。
    /// 字号按原生 12px 的整数倍放大（1080p 下与场景同为 3 倍），坐标取整以保持像素清晰。
    /// 仅用于 Sandbox：直接读取键盘、以 IMGUI 绘制属规范允许的例外；文案在场景中填写。
    /// </summary>
    public sealed class Ch01TextDemo : MonoBehaviour
    {
        [SerializeField] private Font _font;
        [SerializeField, Min(1)] private int _nativeSize = 12;
        [Tooltip("每多少屏幕像素高度放大 1 倍：1080 / 360 = 3 倍，与场景像素一致")]
        [SerializeField, Min(1)] private int _referenceHeight = 360;
        [SerializeField] private Camera _camera;

        [Header("气泡（J）")]
        [SerializeField] private Transform _speaker;
        [SerializeField] private Vector3 _bubbleOffset = new(0, 1.4f, 0);
        [SerializeField] private string _bubbleChinese = "";
        [SerializeField] private string _bubbleEnglish = "";
        [SerializeField] private Color _bubbleFill = new(.98f, .96f, .92f);
        [SerializeField] private Color _bubbleBorder = new(.16f, .13f, .15f);
        [SerializeField] private Color _bubbleText = new(.16f, .13f, .15f);

        [Header("字幕（K）")]
        [SerializeField] private string _captionChinese = "";
        [SerializeField] private string _captionEnglish = "";
        [SerializeField] private Color _captionText = new(.97f, .95f, .9f);
        [SerializeField] private Color _captionShadow = new(0, 0, 0, .6f);
        [Tooltip("字幕中心距屏幕顶部的比例：0.5 为正中，常见的叙事字幕在约 0.38（中间偏上）")]
        [SerializeField, Range(.1f, .9f)] private float _captionHeight = .38f;

        [Header("画外音（L），样式同字幕")]
        [SerializeField] private string _voiceChinese = "";
        [SerializeField] private string _voiceEnglish = "";
        [Tooltip("画外音中心距屏幕顶部的比例，类似顶部字幕")]
        [SerializeField, Range(.05f, .9f)] private float _voiceHeight = .15f;

        [Header("节奏（秒）")]
        [SerializeField, Min(0)] private float _fadeIn = .5f;
        [SerializeField, Min(0)] private float _hold = 1.8f;
        [SerializeField, Min(0)] private float _fadeOut = .5f;
        [SerializeField, Min(0)] private float _gap = .2f;

        private float _bubbleStart = float.NegativeInfinity;
        private float _captionStart = float.NegativeInfinity;
        private float _voiceStart = float.NegativeInfinity;
        private GUIStyle _style;
        private Texture2D _pixel;

        private void OnEnable()
        {
            Font.textureRebuilt += OnFontTextureRebuilt;
            if (_font) OnFontTextureRebuilt(_font);
        }

        private void OnDisable() => Font.textureRebuilt -= OnFontTextureRebuilt;

        private void OnDestroy()
        {
            if (_pixel) Destroy(_pixel);
        }

        // 动态字体图集会随新字符重建，每次都改回点过滤以免像素字模糊
        private void OnFontTextureRebuilt(Font font)
        {
            if (font == _font && font.material && font.material.mainTexture)
                font.material.mainTexture.filterMode = FilterMode.Point;
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.jKey.wasPressedThisFrame) _bubbleStart = Time.time;
            if (keyboard.kKey.wasPressedThisFrame) _captionStart = Time.time;
            if (keyboard.lKey.wasPressedThisFrame) _voiceStart = Time.time;
        }

        /// <summary>按开始时间求当前显示的文案与透明度；整段结束返回 false。</summary>
        private bool TryGetLine(float start, string chinese, string english, out string line, out float alpha)
        {
            float duration = _fadeIn + _hold + _fadeOut;
            float t = Time.time - start;
            int index = Mathf.FloorToInt(t / (duration + _gap));
            float local = t - index * (duration + _gap);
            line = index == 0 ? chinese : english;
            alpha = local < _fadeIn ? local / Mathf.Max(_fadeIn, 1e-4f)
                : local < _fadeIn + _hold ? 1
                : local < duration ? 1 - (local - _fadeIn - _hold) / Mathf.Max(_fadeOut, 1e-4f) : 0;
            return t >= 0 && index < 2 && !string.IsNullOrEmpty(line);
        }

        private void OnGUI()
        {
            if (!_font || Event.current.type != EventType.Repaint) return;
            if (!_pixel)
            {
                _pixel = new Texture2D(1, 1) { filterMode = FilterMode.Point };
                _pixel.SetPixel(0, 0, Color.white);
                _pixel.Apply();
            }
            _style ??= new GUIStyle { font = _font, richText = false, wordWrap = false, alignment = TextAnchor.UpperLeft };
            int scale = Mathf.Max(1, Screen.height / _referenceHeight);

            if (TryGetLine(_captionStart, _captionChinese, _captionEnglish, out string caption, out float captionAlpha))
                DrawCaption(caption, captionAlpha, scale, _captionHeight);
            if (TryGetLine(_voiceStart, _voiceChinese, _voiceEnglish, out string voice, out float voiceAlpha))
                DrawCaption(voice, voiceAlpha, scale, _voiceHeight);
            if (_speaker && _camera && TryGetLine(_bubbleStart, _bubbleChinese, _bubbleEnglish, out string bubble, out float bubbleAlpha))
                DrawBubble(bubble, bubbleAlpha, Mathf.Max(1, scale - 1));
            GUI.color = Color.white;
        }

        private Vector2 Measure(string text, int scale)
        {
            _style.fontSize = _nativeSize * scale;
            return _style.CalcSize(new GUIContent(text));
        }

        private void DrawText(Rect rect, string text, Color color, int scale)
        {
            _style.fontSize = _nativeSize * scale;
            _style.normal.textColor = color;
            GUI.color = Color.white;
            GUI.Label(rect, text, _style);
        }

        private void DrawCaption(string text, float alpha, int scale, float height)
        {
            Vector2 size = Measure(text, scale);
            var rect = new Rect(Mathf.Round((Screen.width - size.x) / 2), Mathf.Round(Screen.height * height - size.y / 2), size.x, size.y);
            DrawText(new Rect(rect.x + scale, rect.y + scale, size.x, size.y), text, Fade(_captionShadow, alpha), scale);
            DrawText(rect, text, Fade(_captionText, alpha), scale);
        }

        // 像素气泡：边框与填充都按 u（1 个放大后的像素）对齐，四角切去 1 像素，底部中央 3 行小尾巴指向小猫
        private void DrawBubble(string text, float alpha, int u)
        {
            Vector3 screen = _camera.WorldToScreenPoint(_speaker.position + _bubbleOffset);
            if (screen.z <= 0) return;
            Vector2 size = Measure(text, u);
            float w = size.x + 8 * u, h = size.y + 4 * u;
            float cx = Mathf.Round(screen.x / u) * u;
            float bottom = Mathf.Round((Screen.height - screen.y) / u) * u - 3 * u;
            float x = cx - Mathf.Round(w / 2 / u) * u, y = bottom - h;
            Color border = Fade(_bubbleBorder, alpha), fill = Fade(_bubbleFill, alpha);

            Fill(x + u, y, w - 2 * u, h, border);
            Fill(x, y + u, w, h - 2 * u, border);
            Fill(x + 2 * u, y + u, w - 4 * u, h - 2 * u, fill);
            Fill(x + u, y + 2 * u, w - 2 * u, h - 4 * u, fill);
            for (int row = 0; row < 3; row++)
            {
                float half = (3 - row) * u;
                Fill(cx - half, bottom - u + row * u, 2 * half, u, border);
                if (row < 2) Fill(cx - half + u, bottom - u + row * u, 2 * half - 2 * u, u, fill);
            }
            DrawText(new Rect(x + 4 * u, y + 2 * u, size.x, size.y), text, Fade(_bubbleText, alpha), u);
        }

        private void Fill(float x, float y, float w, float h, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(new Rect(x, y, w, h), _pixel);
        }

        private static Color Fade(Color color, float alpha) => new(color.r, color.g, color.b, color.a * alpha);
    }
}
