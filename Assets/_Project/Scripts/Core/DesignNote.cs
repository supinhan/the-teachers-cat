using System.Collections.Generic;
using UnityEngine;

namespace TeachersCat.Core
{
    /// <summary>
    /// 关卡设计标注：在 Scene 视图（以及开启 Gizmos 的 Game 视图）中于物体上方显示一段文字，
    /// 用于标出触发点、演出内容与策划说明。仅编辑器绘制，不进入构建、不属于玩家可见文本，因此不走字符串表。
    /// </summary>
    [ExecuteAlways]   // 编辑模式下也登记，供标签排版
    public sealed class DesignNote : MonoBehaviour
    {
        [SerializeField] private string _title = "";
        [SerializeField, TextArea(3, 12)] private string _text = "";
        [SerializeField] private Color _color = new(1f, .85f, .3f);
        [Tooltip("文字相对物体的偏移（米）")]
        [SerializeField] private Vector3 _labelOffset = new(0, 2.5f, 0);

#if UNITY_EDITOR
        private const float Gap = 4f;
        private static readonly List<DesignNote> Notes = new();
        private static readonly List<(DesignNote note, Rect rect)> Layout = new();
        private static GUIStyle _style;

        private string Body => string.IsNullOrEmpty(_text) ? _title : _title + "\n" + _text;

        private void OnEnable() => Notes.Add(this);

        private void OnDisable() => Notes.Remove(this);

        // 文字换行由内容中的换行符决定，标签按最长一行自动定宽。
        // 标签在屏幕空间排版：按锚点从左到右放置，与已放置的标签重叠时向上堆叠，并画竖线连回锚点。
        private void OnDrawGizmos()
        {
            Vector3 p = transform.position;
            Gizmos.color = _color;
            Gizmos.DrawWireSphere(p, .35f);
            Gizmos.DrawLine(p, p + _labelOffset);

            Camera camera = Camera.current;
            if (!camera || !TryGetAnchor(this, camera, out Vector2 anchor)) return;
            _style ??= new GUIStyle(UnityEditor.EditorStyles.helpBox) { fontSize = 11, richText = false, wordWrap = false };
            Rect rect = PlaceLabel(camera);

            UnityEditor.Handles.BeginGUI();
            if (rect.yMax < anchor.y) UnityEditor.EditorGUI.DrawRect(new Rect(anchor.x, rect.yMax, 1, anchor.y - rect.yMax), _color);
            GUI.Label(rect, Body, _style);
            UnityEditor.Handles.EndGUI();
        }

        private static bool TryGetAnchor(DesignNote note, Camera camera, out Vector2 anchor)
        {
            Vector3 world = note.transform.position + note._labelOffset;
            anchor = default;
            if (camera.WorldToViewportPoint(world).z <= 0) return false;
            anchor = UnityEditor.HandleUtility.WorldToGUIPoint(world);
            return true;
        }

        // 每个注释各自绘制，故每次都对全部注释重排；排序与堆叠规则确定，各注释得到一致的结果。
        private Rect PlaceLabel(Camera camera)
        {
            Layout.Clear();
            foreach (DesignNote note in Notes)
            {
                if (!note || !note.isActiveAndEnabled || !TryGetAnchor(note, camera, out Vector2 anchor)) continue;
                Vector2 size = _style.CalcSize(new GUIContent(note.Body));
                Layout.Add((note, new Rect(anchor.x, anchor.y - size.y, size.x, size.y)));
            }
            Layout.Sort((a, b) => a.rect.x != b.rect.x ? a.rect.x.CompareTo(b.rect.x) : a.note.GetInstanceID().CompareTo(b.note.GetInstanceID()));

            Rect own = default;
            for (int i = 0; i < Layout.Count; i++)
            {
                Rect rect = Layout[i].rect;
                // 只向上移动且每次至少上移 1 像素，最多扫描 i 轮，保证必然结束（浮点贴边不会反复判定重叠）
                for (int pass = 0; pass <= i; pass++)
                {
                    bool moved = false;
                    for (int j = 0; j < i; j++)
                    {
                        Rect placed = Layout[j].rect;
                        if (rect.xMax <= placed.xMin - Gap || rect.xMin >= placed.xMax + Gap ||
                            rect.yMax <= placed.yMin - Gap + .5f || rect.yMin >= placed.yMax + Gap - .5f) continue;
                        float top = Mathf.Floor(placed.yMin - Gap - rect.height);
                        if (top >= rect.y - .5f) continue;
                        rect.y = top;
                        moved = true;
                    }
                    if (!moved) break;
                }
                Layout[i] = (Layout[i].note, rect);
                if (Layout[i].note == this) own = rect;
            }
            return own;
        }
#endif
    }
}
