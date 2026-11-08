using UnityEngine;
using UnityEngine.UIElements;

namespace TeachersCat.UI
{
    /// <summary>
    /// 音符进度条（UI 原型的关卡主界面）：一条弯的五线谱，黑色是还没捡到的（11-07，原来是灰色），线收在内容框里，音符从左往右走，走过的部分变色。
    /// 线按整格画，和放大 2 倍的音符贴图同样的像素大小，不用抗锯齿的线。
    /// 章节选择页的总进度用同一条曲线，简化成一条线加圆圈音符（UI 原型）。
    /// </summary>
    public sealed class NoteStaffBar : VisualElement
    {
        private const float Pixel = 2;
        private const int LineGap = 6;
        private static readonly Color32 RestColor = new(28, 22, 18, 255), DoneColor = new(199, 117, 66, 255);
        // 原型的曲线：三次贝塞尔，x 0–1000、y 0–100；x 单调，可以按 x 反查 y
        private static readonly Vector2 P0 = new(28, 52), P1 = new(245, -15), P2 = new(725, 122), P3 = new(972, 48);

        private readonly VisualElement _note = new() { pickingMode = PickingMode.Ignore };
        private float[] _centers = new float[0];
        private readonly int _lineCount, _lineThickness;
        private readonly float _noteHeadX, _noteHeadY;
        private float _progress;

        // 10、50 是贴图（放大 2 倍后）里符头的位置，符头落在中线上
        public NoteStaffBar() : this(5, 1, "note-staff", "note-staff-note", 10, 50) { }

        /// <param name="noteHeadX">音符元素里对准曲线的那一点。</param>
        public NoteStaffBar(int lineCount, int lineThickness, string barClass, string noteClass, float noteHeadX, float noteHeadY)
        {
            _lineCount = lineCount;
            _lineThickness = lineThickness;
            _noteHeadX = noteHeadX;
            _noteHeadY = noteHeadY;
            AddToClassList(barClass);
            _note.AddToClassList(noteClass);
            Add(_note);
            generateVisualContent += Draw;
            RegisterCallback<GeometryChangedEvent>(_ => Rebuild());
        }

        /// <summary>走在曲线上的音符元素。</summary>
        public VisualElement Note => _note;

        /// <summary>进度，0 到 1。</summary>
        public float Progress
        {
            get => _progress;
            set
            {
                float clamped = Mathf.Clamp01(value);
                if (Mathf.Approximately(clamped, _progress)) return;
                _progress = clamped;
                PlaceNote();
                MarkDirtyRepaint();
            }
        }

        private void Rebuild()
        {
            int columns = Mathf.FloorToInt(contentRect.width / Pixel);
            if (columns != _centers.Length) _centers = new float[columns];
            // 11-07：五条线整体收在内容框里（USS 的 padding 把内容框留在木板以内），曲线的高低按框的高度缩放
            for (int i = 0; i < columns; i++) _centers[i] = CurveY(P0.x + (P3.x - P0.x) * (i + .5f) / columns);
            float low = float.MaxValue, high = float.MinValue;
            foreach (float y in _centers) { low = Mathf.Min(low, y); high = Mathf.Max(high, y); }
            float half = (_lineCount / 2 * LineGap + _lineThickness) * Pixel;
            float room = Mathf.Max(0, contentRect.height - 2 * half);
            for (int i = 0; i < columns; i++)
                _centers[i] = contentRect.y + half + (high > low ? (_centers[i] - low) / (high - low) * room : room / 2);
            PlaceNote();
            MarkDirtyRepaint();
        }

        private void PlaceNote()
        {
            if (_centers.Length == 0) return;
            int column = Mathf.Clamp(Mathf.RoundToInt(_progress * _centers.Length), 0, _centers.Length - 1);
            _note.style.left = contentRect.x + column * Pixel - _noteHeadX;
            _note.style.top = Mathf.Round(_centers[column] / Pixel) * Pixel - _noteHeadY;
        }

        private void Draw(MeshGenerationContext context)
        {
            int columns = _centers.Length;
            if (columns == 0) return;
            var mesh = context.Allocate(columns * _lineCount * 4, columns * _lineCount * 6);
            int done = Mathf.RoundToInt(_progress * columns);
            int start = 0;
            for (int i = 0; i < columns; i++)
            {
                Color32 color = i < done ? DoneColor : RestColor;
                float x0 = contentRect.x + i * Pixel, x1 = x0 + Pixel;
                for (int line = -(_lineCount / 2); line <= _lineCount / 2; line++)
                {
                    float y0 = (Mathf.Round(_centers[i] / Pixel) + line * LineGap) * Pixel, y1 = y0 + Pixel * _lineThickness;
                    mesh.SetNextVertex(Corner(x0, y0, color));
                    mesh.SetNextVertex(Corner(x1, y0, color));
                    mesh.SetNextVertex(Corner(x1, y1, color));
                    mesh.SetNextVertex(Corner(x0, y1, color));
                    mesh.SetNextIndex((ushort)start);
                    mesh.SetNextIndex((ushort)(start + 1));
                    mesh.SetNextIndex((ushort)(start + 2));
                    mesh.SetNextIndex((ushort)(start + 2));
                    mesh.SetNextIndex((ushort)(start + 3));
                    mesh.SetNextIndex((ushort)start);
                    start += 4;
                }
            }
        }

        private static Vertex Corner(float x, float y, Color32 color) =>
            new() { position = new Vector3(x, y, Vertex.nearZ), tint = color };

        private static float CurveY(float x)
        {
            float low = 0, high = 1;
            for (int k = 0; k < 14; k++)
            {
                float middle = (low + high) / 2;
                if (Bezier(P0.x, P1.x, P2.x, P3.x, middle) < x) low = middle;
                else high = middle;
            }
            return Bezier(P0.y, P1.y, P2.y, P3.y, (low + high) / 2);
        }

        private static float Bezier(float a, float b, float c, float d, float t)
        {
            float u = 1 - t;
            return u * u * u * a + 3 * u * u * t * b + 3 * u * t * t * c + t * t * t * d;
        }
    }
}
