using UnityEngine;

namespace TeachersCat.Core
{
    /// <summary>
    /// 关卡设计标注：在 Scene 视图（以及开启 Gizmos 的 Game 视图）中于物体上方显示一段文字，
    /// 用于标出触发点、演出内容与策划说明。仅编辑器绘制，不进入构建、不属于玩家可见文本，因此不走字符串表。
    /// </summary>
    public sealed class DesignNote : MonoBehaviour
    {
        [SerializeField] private string _title = "";
        [SerializeField, TextArea(3, 12)] private string _text = "";
        [SerializeField] private Color _color = new(1f, .85f, .3f);
        [Tooltip("文字相对物体的偏移（米）")]
        [SerializeField] private Vector3 _labelOffset = new(0, 2.5f, 0);

#if UNITY_EDITOR
        private static GUIStyle _style;

        // 文字换行由内容中的换行符决定，标签按最长一行自动定宽
        private void OnDrawGizmos()
        {
            Vector3 p = transform.position;
            Gizmos.color = _color;
            Gizmos.DrawWireSphere(p, .35f);
            Gizmos.DrawLine(p, p + _labelOffset);

            _style ??= new GUIStyle(UnityEditor.EditorStyles.helpBox) { fontSize = 11, richText = false, wordWrap = false };
            string body = string.IsNullOrEmpty(_text) ? _title : _title + "\n" + _text;
            UnityEditor.Handles.Label(p + _labelOffset, body, _style);
        }
#endif
    }
}
