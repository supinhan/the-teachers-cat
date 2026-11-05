using System.Collections.Generic;
using UnityEngine;

namespace TeachersCat.Narrative
{
    /// <summary>
    /// 演出文字层：说话者上方的文字、字幕、画外音、标题与全屏黑场。由 Timeline 轨道每帧提交当帧要显示的内容，
    /// 未提交的内容不绘制，演出停止即自动消失。像素字体按原生字号的整数倍放大（1080p 下与场景同为 3 倍），坐标取整。
    /// 目前以 IMGUI 绘制；UI 模块建立后迁移至 UI Toolkit。
    /// </summary>
    public sealed class DialogueOverlay : MonoBehaviour
    {
        [SerializeField] private Font _font;
        [SerializeField, Min(1)] private int _nativeSize = 12;
        [Tooltip("每多少屏幕像素高度放大 1 倍：1080 / 360 = 3 倍，与场景像素一致")]
        [SerializeField, Min(1)] private int _referenceHeight = 360;
        [SerializeField] private Camera _camera;

        [Header("位置（距屏幕顶部的比例）")]
        [SerializeField, Range(.05f, .95f)] private float _subtitleHeight = .38f;
        [SerializeField, Range(.05f, .95f)] private float _voiceOverHeight = .15f;
        [SerializeField, Range(.05f, .95f)] private float _titleHeight = .45f;
        [SerializeField, Min(1)] private int _titleScale = 2;

        [Header("颜色")]
        [SerializeField] private Color _overheadText = new(.97f, .95f, .9f);
        [SerializeField] private Color _overheadOutline = new(.12f, .1f, .12f, .85f);
        [SerializeField] private Color _screenText = new(.97f, .95f, .9f);
        [SerializeField] private Color _screenShadow = new(0, 0, 0, .6f);
        [SerializeField] private Color _fadeColor = Color.black;

        private struct Line
        {
            public DialogueStyle Style;
            public string Text;
            public Transform Anchor;
            public Vector3 Offset;
            public float Alpha;
        }

        private readonly List<Line> _lines = new();
        private int _frame = -1;
        private float _fade;
        private Texture2D _image;
        private float _imageAlpha;
        private GUIStyle _style;
        private Texture2D _pixel;

        public Camera Camera => _camera;

        /// <summary>提交本帧显示的一行文字；anchor 与 offset 仅说话者上方文字使用。</summary>
        public void SubmitLine(DialogueStyle style, string text, Transform anchor, Vector3 offset, float alpha)
        {
            BeginFrame();
            if (string.IsNullOrEmpty(text) || alpha <= 0) return;
            _lines.Add(new Line { Style = style, Text = text, Anchor = anchor, Offset = offset, Alpha = Mathf.Clamp01(alpha) });
        }

        /// <summary>提交本帧黑场不透明度；同帧多次提交取最大值。</summary>
        public void SubmitFade(float alpha)
        {
            BeginFrame();
            _fade = Mathf.Max(_fade, Mathf.Clamp01(alpha));
        }

        /// <summary>提交本帧的全屏图片（CG），盖在黑场之上、字幕之下。</summary>
        public void SubmitImage(Texture2D image, float alpha)
        {
            BeginFrame();
            _image = image;
            _imageAlpha = Mathf.Clamp01(alpha);
        }

        private void BeginFrame()
        {
            if (_frame == Time.frameCount) return;
            _frame = Time.frameCount;
            _lines.Clear();
            _fade = 0;
            _image = null;
            _imageAlpha = 0;
        }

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

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || _frame != Time.frameCount) return;
            if (!_pixel)
            {
                _pixel = new Texture2D(1, 1) { filterMode = FilterMode.Point };
                _pixel.SetPixel(0, 0, Color.white);
                _pixel.Apply();
            }
            _style ??= new GUIStyle { font = _font, richText = false, wordWrap = false, alignment = TextAnchor.UpperLeft };
            GUI.depth = -100;
            int scale = Mathf.Max(1, Screen.height / _referenceHeight);

            // 说话者上方文字在黑场之下，字幕、画外音与标题在黑场之上
            foreach (var line in _lines)
                if (line.Style == DialogueStyle.Overhead && line.Anchor && _camera)
                    DrawOverhead(line, Mathf.Max(1, scale - 1));
            if (_fade > 0) Fill(0, 0, Screen.width, Screen.height, Fade(_fadeColor, _fade));
            if (_image && _imageAlpha > 0)
            {
                GUI.color = new Color(1, 1, 1, _imageAlpha);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), _image, ScaleMode.ScaleAndCrop);
            }
            foreach (var line in _lines)
            {
                switch (line.Style)
                {
                    case DialogueStyle.Subtitle: DrawCentered(line, scale, _subtitleHeight); break;
                    case DialogueStyle.VoiceOver: DrawCentered(line, scale, _voiceOverHeight); break;
                    case DialogueStyle.Title: DrawCentered(line, scale * _titleScale, _titleHeight); break;
                }
            }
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

        private void DrawCentered(Line line, int scale, float height)
        {
            Vector2 size = Measure(line.Text, scale);
            var rect = new Rect(Mathf.Round((Screen.width - size.x) / 2), Mathf.Round(Screen.height * height - size.y / 2), size.x, size.y);
            int shadow = Mathf.Max(1, scale / 2);
            DrawText(new Rect(rect.x + shadow, rect.y + shadow, size.x, size.y), line.Text, Fade(_screenShadow, line.Alpha), scale);
            DrawText(rect, line.Text, Fade(_screenText, line.Alpha), scale);
        }

        // 说话者上方文字：无边框，四向 1 像素深色描边保证在场景上可读；文字底边对齐锚点，坐标按放大像素取整
        private void DrawOverhead(Line line, int u)
        {
            Vector3 screen = _camera.WorldToScreenPoint(line.Anchor.position + line.Offset);
            if (screen.z <= 0) return;
            Vector2 size = Measure(line.Text, u);
            float x = Mathf.Round((screen.x - size.x / 2) / u) * u;
            float y = Mathf.Round((Screen.height - screen.y - size.y) / u) * u;
            Color outline = Fade(_overheadOutline, line.Alpha);
            foreach (var (dx, dy) in Outline)
                DrawText(new Rect(x + dx * u, y + dy * u, size.x, size.y), line.Text, outline, u);
            DrawText(new Rect(x, y, size.x, size.y), line.Text, Fade(_overheadText, line.Alpha), u);
        }

        private static readonly (int, int)[] Outline = { (-1, 0), (1, 0), (0, -1), (0, 1) };

        private void Fill(float x, float y, float w, float h, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(new Rect(x, y, w, h), _pixel);
        }

        private static Color Fade(Color color, float alpha) => new(color.r, color.g, color.b, color.a * alpha);
    }
}
