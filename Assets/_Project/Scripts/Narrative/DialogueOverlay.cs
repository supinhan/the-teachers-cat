using System.Collections.Generic;
using UnityEngine;

namespace TeachersCat.Narrative
{
    /// <summary>
    /// 演出文字层：底部黑色渐变上的对话（左边是说话者贴图）、字幕、画外音、标题、全屏黑场与 CG。由 Timeline 轨道每帧提交当帧要显示的内容，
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

        [Header("对话")]
        [Tooltip("黑色渐变从屏幕这个高度开始，往下越来越黑")]
        [SerializeField, Range(.3f, .95f)] private float _barTop = .78f;
        [SerializeField, Range(.5f, .98f)] private float _barTextHeight = .895f;
        [Tooltip("文字左边的位置（屏幕宽度的比例）；贴图在它左边")]
        [SerializeField, Range(0, .8f)] private float _barTextLeft = .3f;
        [Tooltip("对话文字每多少屏幕像素高度放大 1 倍：1080 / 540 = 2 倍，比字幕（3 倍）小一档")]
        [SerializeField, Min(1)] private int _dialogueReferenceHeight = 540;
        [Tooltip("说话者半身像右边到文字的距离（CG 画布像素，1080p 下 1 像素放大 2 倍）")]
        [SerializeField, Min(0)] private float _portraitGap = 24;
        [Tooltip("说话者半身像的最大高度（CG 画布像素，1080p 下 1 像素放大 2 倍）：不超过的按原图大小，超过的等比缩小；底边贴着屏幕底边")]
        [SerializeField, Min(1)] private float _portraitMaxHeight = 200;
        [Tooltip("渐变出现和消失的时间（秒）；两句之间的空隙不会闪")]
        [SerializeField, Min(.01f)] private float _barFadeIn = .25f;
        [SerializeField, Min(.01f)] private float _barFadeOut = .5f;

        [Header("颜色")]
        [SerializeField] private Color _screenText = new(.97f, .95f, .9f);
        [SerializeField] private Color _screenShadow = new(0, 0, 0, .6f);
        [SerializeField] private Color _floatingOutline = new(.12f, .1f, .12f, .85f);
        [SerializeField] private Color _fadeColor = Color.black;

        private struct Line
        {
            public DialogueStyle Style;
            public string Text;
            public Texture2D Portrait;
            public Transform Anchor;
            public Vector3 Offset;
            public float Alpha;
        }

        private struct Layer
        {
            public Texture2D Image;
            public Vector2 Position;
            public float Alpha;
            public float Scale;
            public int Order;
            public LayerDust Dust;
        }

        /// <summary>CG 画布的大小（原图像素）；屏幕比例不同时等比放大并居中裁切。</summary>
        public const int CanvasWidth = 960, CanvasHeight = 540;

        private readonly List<Line> _lines = new();
        private int _frame = -1;
        private float _fade;
        private Texture2D _image;
        private float _imageAlpha;
        private readonly List<Layer> _layers = new();
        private float _barAlpha;
        private GUIStyle _style;
        private Texture2D _pixel;
        private Texture2D _gradient;

        public Camera Camera => _camera;

        /// <summary>本帧在显示 CG（图层或全屏图片）。Timeline 在 Update 之后提交，要在 LateUpdate 里读。</summary>
        public bool ShowsCg => _frame == Time.frameCount && (_layers.Count > 0 || (_image && _imageAlpha > 0));

        /// <summary>本帧提交的 CG 图层数。</summary>
        public int LayerCount => _frame == Time.frameCount ? _layers.Count : 0;

        /// <summary>提交本帧显示的一行文字；portrait 只有对话使用，没有就只显示文字；anchor 和 offset 只有浮现的文字使用。</summary>
        public void SubmitLine(DialogueStyle style, string text, float alpha, Texture2D portrait = null, Transform anchor = null, Vector3 offset = default)
        {
            BeginFrame();
            if (string.IsNullOrEmpty(text) || alpha <= 0) return;
            _lines.Add(new Line { Style = style, Text = text, Portrait = portrait, Anchor = anchor, Offset = offset, Alpha = Mathf.Clamp01(alpha) });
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

        /// <summary>提交本帧的一层 CG 图片（position 为左上角在画布上的位置，scale 为 1 张图片像素占多少画布像素），盖在黑场之上、字幕之下，order 大的在上。</summary>
        public void SubmitLayer(Texture2D image, Vector2 position, float alpha, int order, float scale = 1, LayerDust dust = default)
        {
            BeginFrame();
            if (!image || alpha <= 0) return;
            _layers.Add(new Layer { Image = image, Position = position, Alpha = Mathf.Clamp01(alpha), Order = order, Scale = scale, Dust = dust });
        }

        private void BeginFrame()
        {
            if (_frame == Time.frameCount) return;
            _frame = Time.frameCount;
            _lines.Clear();
            _fade = 0;
            _image = null;
            _imageAlpha = 0;
            _layers.Clear();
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
            if (_gradient) Destroy(_gradient);
        }

        // 动态字体图集会随新字符重建，每次都改回点过滤以免像素字模糊
        private void OnFontTextureRebuilt(Font font)
        {
            if (font == _font && font.material && font.material.mainTexture)
                font.material.mainTexture.filterMode = FilterMode.Point;
        }

        private void OnGUI()
        {
            if (TeachersCat.Core.GameServices.Time.IsPaused) return;   // ESC 菜单打开时不画，IMGUI 会盖在菜单上
            if (Event.current.type != EventType.Repaint) return;
            bool live = _frame == Time.frameCount;
            bool speaking = false;
            if (live)
                foreach (var line in _lines)
                    if (line.Style == DialogueStyle.Overhead) speaking = true;
            _barAlpha = Mathf.MoveTowards(_barAlpha, speaking ? 1 : 0, Time.unscaledDeltaTime / (speaking ? _barFadeIn : _barFadeOut));
            if (!live && _barAlpha <= 0) return;

            EnsureTextures();
            _style ??= new GUIStyle { font = _font, richText = false, wordWrap = false, alignment = TextAnchor.UpperLeft };
            GUI.depth = -100;
            int scale = Mathf.Max(1, Screen.height / _referenceHeight);

            if (live)
            {
                // 浮现的文字在黑场之下
                foreach (var line in _lines)
                    if (line.Style == DialogueStyle.Floating && line.Anchor && _camera)
                        DrawFloating(line, Mathf.Max(1, scale - 1));
                if (_fade > 0) Fill(0, 0, Screen.width, Screen.height, Fade(_fadeColor, _fade));
                if (_image && _imageAlpha > 0)
                {
                    GUI.color = new Color(1, 1, 1, _imageAlpha);
                    GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), _image, ScaleMode.ScaleAndCrop);
                }
                DrawLayers();
            }
            if (_barAlpha > 0)
            {
                float top = Mathf.Round(Screen.height * _barTop);
                GUI.color = new Color(1, 1, 1, _barAlpha);
                GUI.DrawTexture(new Rect(0, top, Screen.width, Screen.height - top), _gradient, ScaleMode.StretchToFill);
            }
            if (live)
            {
                foreach (var line in _lines)
                {
                    switch (line.Style)
                    {
                        case DialogueStyle.Overhead: DrawDialogue(line); break;
                        case DialogueStyle.Subtitle: DrawCentered(line, scale, _subtitleHeight); break;
                        case DialogueStyle.VoiceOver: DrawCentered(line, scale, _voiceOverHeight); break;
                        case DialogueStyle.Title: DrawCentered(line, scale * _titleScale, _titleHeight); break;
                        // CG 里人物头顶的话：在 CG 图层之上
                        case DialogueStyle.CanvasFloating: DrawFloatingAt(CanvasToScreen(new Vector2(line.Offset.x, line.Offset.y)), line, Mathf.Max(1, scale - 1)); break;
                    }
                }
            }
            GUI.color = Color.white;
        }

        private void EnsureTextures()
        {
            if (!_pixel)
            {
                _pixel = new Texture2D(1, 1) { filterMode = FilterMode.Point };
                _pixel.SetPixel(0, 0, Color.white);
                _pixel.Apply();
            }
            if (_gradient) return;
            // 第 0 行是底边：底部全黑，往上渐渐透明
            const int rows = 128;
            _gradient = new Texture2D(1, rows, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            for (int i = 0; i < rows; i++)
            {
                float t = i / (rows - 1f);
                _gradient.SetPixel(0, i, new Color(0, 0, 0, 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.2f, 1, t))));
            }
            _gradient.Apply();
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

        private void DrawShadowed(Line line, Rect rect, int scale)
        {
            int shadow = Mathf.Max(1, scale / 2);
            DrawText(new Rect(rect.x + shadow, rect.y + shadow, rect.width, rect.height), line.Text, Fade(_screenShadow, line.Alpha), scale);
            DrawText(rect, line.Text, Fade(_screenText, line.Alpha), scale);
        }

        private void DrawCentered(Line line, int scale, float height)
        {
            Vector2 size = Measure(line.Text, scale);
            DrawShadowed(line, new Rect(Mathf.Round((Screen.width - size.x) / 2), Mathf.Round(Screen.height * height - size.y / 2), size.x, size.y), scale);
        }

        // 对话：文字左对齐在渐变上，说话者贴图在文字左边，底边贴着屏幕底边
        private void DrawDialogue(Line line)
        {
            int scale = Mathf.Max(1, Screen.height / _dialogueReferenceHeight);
            Vector2 size = Measure(line.Text, scale);
            float x = Mathf.Round(Screen.width * _barTextLeft);
            if (line.Portrait)
            {
                float h = Mathf.Round(Mathf.Min(line.Portrait.height, _portraitMaxHeight) * CanvasScale);
                float w = Mathf.Round(h * line.Portrait.width / line.Portrait.height);
                GUI.color = new Color(1, 1, 1, line.Alpha);
                GUI.DrawTexture(new Rect(x - w - Mathf.Round(_portraitGap * CanvasScale), Screen.height - h, w, h), line.Portrait, ScaleMode.StretchToFill);
            }
            DrawShadowed(line, new Rect(x, Mathf.Round(Screen.height * _barTextHeight - size.y / 2), size.x, size.y), scale);
        }

        // 浮现在说话者上方的文字：无边框，四向 1 像素深色描边保证在场景上可读；文字底边对齐锚点，坐标按放大像素取整
        private void DrawFloating(Line line, int u)
        {
            Vector3 screen = _camera.WorldToScreenPoint(line.Anchor.position + line.Offset);
            if (screen.z <= 0) return;
            DrawFloatingAt(new Vector2(screen.x, Screen.height - screen.y), line, u);
        }

        // 文字底边中点对齐 point（GUI 坐标，y 向下），坐标按放大像素取整
        private void DrawFloatingAt(Vector2 point, Line line, int u)
        {
            Vector2 size = Measure(line.Text, u);
            float x = Mathf.Round((point.x - size.x / 2) / u) * u;
            float y = Mathf.Round((point.y - size.y) / u) * u;
            Color outline = Fade(_floatingOutline, line.Alpha);
            foreach (var (dx, dy) in Outline)
                DrawText(new Rect(x + dx * u, y + dy * u, size.x, size.y), line.Text, outline, u);
            DrawText(new Rect(x, y, size.x, size.y), line.Text, Fade(_screenText, line.Alpha), u);
        }

        private static readonly (int, int)[] Outline = { (-1, 0), (1, 0), (0, -1), (0, 1) };

        // 画布等比放大盖满屏幕并居中：16:9 时正好铺满，其他比例裁掉多出的部分
        private static float CanvasScale => Mathf.Max(Screen.width / (float)CanvasWidth, Screen.height / (float)CanvasHeight);

        private static Vector2 CanvasToScreen(Vector2 p)
        {
            float s = CanvasScale;
            return new Vector2((Screen.width - CanvasWidth * s) / 2 + p.x * s, (Screen.height - CanvasHeight * s) / 2 + p.y * s);
        }

        private void DrawLayers()
        {
            if (_layers.Count == 0) return;
            _layers.Sort((a, b) => a.Order.CompareTo(b.Order));
            foreach (var layer in _layers)
            {
                Vector2 min = CanvasToScreen(layer.Position);
                Vector2 max = CanvasToScreen(layer.Position + new Vector2(layer.Image.width, layer.Image.height) * layer.Scale);
                float x = Mathf.Round(min.x), y = Mathf.Round(min.y);
                GUI.color = new Color(1, 1, 1, layer.Alpha);
                GUI.DrawTexture(new Rect(x, y, Mathf.Round(max.x) - x, Mathf.Round(max.y) - y), layer.Image, ScaleMode.StretchToFill);
                if (layer.Dust.Count > 0) DrawDust(layer);
            }
            GUI.color = Color.white;
        }

        private static readonly Color DustColor = new(1, .93f, .78f);

        // 浮尘：每颗的位置、大小、飘法由序号算出（不存状态），在光带里慢慢飘、忽明忽暗，越靠光带中间越亮；整颗按屏幕像素画成方点
        private void DrawDust(Layer layer)
        {
            var dust = layer.Dust;
            Vector2 along = dust.To - dust.From;
            Vector2 across = new Vector2(-along.y, along.x).normalized * dust.Width;
            float pixel = CanvasScale * layer.Scale;
            float time = Time.time;
            for (int i = 0; i < dust.Count; i++)
            {
                float h1 = Hash(i, 1), h2 = Hash(i, 2), h3 = Hash(i, 3), h4 = Hash(i, 4), h5 = Hash(i, 5);
                float side = h2 - .5f;
                Vector2 p = dust.From + along * h1 + across * side;
                p.x += Mathf.Sin(time * (.15f + .25f * h3) + h4 * 6.283f) * 14;
                p.y += Mathf.Repeat(time * (4 + 7 * h5) + h1 * 60, 60) - 30;
                float glow = .35f + .65f * (.5f + .5f * Mathf.Sin(time * (.8f + 1.6f * h4) + h1 * 20));
                float alpha = glow * Mathf.Pow(1 - Mathf.Abs(side) * 2, .7f) * layer.Alpha * .85f;
                if (alpha <= .02f) continue;
                Vector2 screen = CanvasToScreen(layer.Position + p * layer.Scale);
                float size = Mathf.Max(1, Mathf.Round((1.5f + 2.5f * h3) * pixel));
                Fill(Mathf.Round(screen.x), Mathf.Round(screen.y), size, size, Fade(DustColor, alpha));
            }
        }

        private static float Hash(int i, int k)
        {
            float v = Mathf.Sin(i * 12.9898f + k * 78.233f) * 43758.5453f;
            return v - Mathf.Floor(v);
        }

        private void Fill(float x, float y, float w, float h, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(new Rect(x, y, w, h), _pixel);
        }

        private static Color Fade(Color color, float alpha) => new(color.r, color.g, color.b, color.a * alpha);
    }
}
