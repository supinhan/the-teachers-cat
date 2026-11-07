using System;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>
    /// 收集品（音符碎片）：显示部分 _visual 出现后，猫碰到即被吃掉并从画面消失。按距离判断，不依赖物理回调。
    /// 章节重开时恢复为未收集并隐藏，等待演出再次显示。计数由同一章的 ChapterNoteField 汇总。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FragmentPickup : MonoBehaviour
    {
        [SerializeField, Tooltip("碎片标识，如 ch01_frag_01")] private string _id = "";
        [SerializeField, Tooltip("显示部分；由演出激活后才可拾取")] private GameObject _visual;
        [SerializeField] private Transform _player;
        [SerializeField] private ChapterDirector _chapter;
        [SerializeField, Min(.05f), Tooltip("拾取半径（米），以猫身体中心计")] private float _radius = .7f;
        [SerializeField, Tooltip("猫身体中心相对脚底的高度（米）")] private float _bodyHeight = .4f;

        public string Id => _id;
        public bool IsCollected { get; private set; }
        public event Action<FragmentPickup> Collected;

        private void OnEnable()
        {
            if (_chapter) _chapter.Restarted += ResetPickup;
        }

        private void OnDisable()
        {
            if (_chapter) _chapter.Restarted -= ResetPickup;
        }

        private void Update()
        {
            if (IsCollected || !_player || !_visual || !_visual.activeInHierarchy) return;
            Vector3 body = _player.position + Vector3.up * _bodyHeight;
            if ((body - _visual.transform.position).sqrMagnitude > _radius * _radius) return;
            ForceCollect();
        }

        /// <summary>算作捡到（开发者模式捡满本局时，演出还没放出来的也算）。</summary>
        public void ForceCollect()
        {
            if (IsCollected) return;
            IsCollected = true;
            if (_visual) _visual.SetActive(false);
            Collected?.Invoke(this);
        }

        private void ResetPickup()
        {
            IsCollected = false;
            if (_visual) _visual.SetActive(false);
        }
    }
}
