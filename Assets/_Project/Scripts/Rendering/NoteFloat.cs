using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>音符贴图上下浮动。只动贴图所在的物体，拾取判定用的父物体不动；相位按位置错开，不会一起起落。</summary>
    public sealed class NoteFloat : MonoBehaviour
    {
        [SerializeField, Min(0), Tooltip("上下浮动的幅度（米）")] private float _amplitude = .08f;
        [SerializeField, Min(0), Tooltip("每秒的周期数")] private float _rate = .5f;

        private Vector3 _origin;
        private float _phase;

        private void Awake()
        {
            _origin = transform.localPosition;
            var p = transform.position;
            _phase = (p.x * 1.7f + p.y * .9f) % (Mathf.PI * 2);
        }

        private void Update() =>
            transform.localPosition = _origin + Vector3.up * (Mathf.Sin(Time.time * _rate * Mathf.PI * 2 + _phase) * _amplitude);
    }
}
