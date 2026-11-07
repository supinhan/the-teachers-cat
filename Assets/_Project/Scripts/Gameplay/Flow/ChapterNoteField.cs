using System.Collections.Generic;
using TeachersCat.Core;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>
    /// 一章的音符，也就是这一局的收集数：猫碰到即收集（按距离判断，不依赖物理回调），被雷劈中时掉落一部分并散落在猫左右，可捡回。
    /// 每局全部归位，不看存档；通关时手里的音符由 ChapterProgressBinder 并进累计。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ChapterNoteField : MonoBehaviour
    {
        [SerializeField] private Transform[] _notes = new Transform[0];
        [SerializeField, Tooltip("由演出放出来的音符（如第 1 章触发点 4），也算在本章里")] private FragmentPickup[] _pickups = new FragmentPickup[0];
        [SerializeField] private PlayerController _player;
        [SerializeField] private PathFollower _follower;
        [SerializeField] private ChapterDirector _chapter;
        [SerializeField, Min(.05f), Tooltip("拾取半径（米），以猫身体中心计")] private float _radius = .7f;
        [SerializeField, Tooltip("猫身体中心相对脚底的高度（米）")] private float _bodyHeight = .4f;
        [SerializeField, Min(0), Tooltip("掉落后多久才能捡回（秒），不短于眩晕时长")] private float _pickupDelay = 1f;
        [SerializeField, Min(0), Tooltip("掉落音符距墙的最小距离（米）")] private float _wallMargin = .4f;

        private readonly List<int> _held = new();
        private readonly List<FragmentPickup> _heldPickups = new();
        private readonly System.Random _random = new();
        private Vector3[] _origins;
        private float[] _pickableAt;

        /// <summary>本局手里的音符数变了。</summary>
        public event System.Action Changed;

        public int Held => _held.Count + _heldPickups.Count;
        public int Total => _notes.Length + _pickups.Length;

        private void Awake()
        {
            _origins = new Vector3[_notes.Length];
            _pickableAt = new float[_notes.Length];
            for (int i = 0; i < _notes.Length; i++)
                if (_notes[i]) _origins[i] = _notes[i].position;
        }

        private void OnEnable()
        {
            if (_chapter) _chapter.Restarted += ResetNotes;
            foreach (var pickup in _pickups)
                if (pickup) pickup.Collected += OnPickupCollected;
        }

        private void OnDisable()
        {
            if (_chapter) _chapter.Restarted -= ResetNotes;
            foreach (var pickup in _pickups)
                if (pickup) pickup.Collected -= OnPickupCollected;
        }

        private void OnPickupCollected(FragmentPickup pickup)
        {
            _heldPickups.Add(pickup);
            Changed?.Invoke();
        }

        private void ResetNotes()
        {
            _held.Clear();
            _heldPickups.Clear();
            for (int i = 0; i < _notes.Length; i++)
            {
                if (!_notes[i]) continue;
                _notes[i].position = _origins[i];
                _notes[i].gameObject.SetActive(true);
                _pickableAt[i] = 0;
            }
            Changed?.Invoke();
        }

        private void Update()
        {
            if (!_player) return;
            Vector3 body = _player.transform.position + Vector3.up * _bodyHeight;
            float radius2 = _radius * _radius;
            for (int i = 0; i < _notes.Length; i++)
            {
                var note = _notes[i];
                if (!note || !note.gameObject.activeSelf || Time.time < _pickableAt[i]) continue;
                if ((body - note.position).sqrMagnitude > radius2) continue;
                note.gameObject.SetActive(false);
                _held.Add(i);
                Changed?.Invoke();
            }
        }

        /// <summary>写入本局手里每个音符的存档标识（先清空 ids）。</summary>
        public void CopyHeldIds(List<string> ids)
        {
            ids.Clear();
            int chapter = _chapter ? _chapter.CurrentChapterId : 0;
            foreach (int index in _held)
                if (_notes[index]) ids.Add(NoteIds.Make(chapter, _notes[index].name));
            foreach (var pickup in _heldPickups) ids.Add(pickup.Id);
        }

        /// <summary>开发者模式：把本章还在场上的音符全部捡到手。</summary>
        public void CollectAll()
        {
            for (int i = 0; i < _notes.Length; i++)
            {
                var note = _notes[i];
                if (!note || !note.gameObject.activeSelf) continue;
                note.gameObject.SetActive(false);
                _held.Add(i);
            }
            foreach (var pickup in _pickups)
                if (pickup) pickup.ForceCollect();
            Changed?.Invoke();
        }

        /// <summary>掉落 1 到当前全部音符；没有音符时不掉落。roll 为 [0, 1) 的随机数。</summary>
        public void DropHeld(double roll)
        {
            int count = NoteDrop.Count(_held.Count, roll);
            for (int k = 0; k < count; k++)
            {
                int last = _held.Count - 1;
                int index = _held[last];
                _held.RemoveAt(last);
                var note = _notes[index];
                if (!note) continue;
                note.position = ScatterPosition(NoteDrop.Offset(_random.NextDouble()));
                note.gameObject.SetActive(true);
                _pickableAt[index] = Time.time + _pickupDelay;
            }
            if (count > 0) Changed?.Invoke();
        }

        // 沿路径偏移；中间有墙时停在墙前，保证音符捡得回来
        private Vector3 ScatterPosition(float offset)
        {
            Vector3 feet = _player.transform.position;
            Vector3 body = feet + Vector3.up * (_bodyHeight + .1f);
            float distance = Mathf.Abs(offset);
            if (!_follower || !_follower.HasPath) return body + Vector3.right * offset;
            var path = _follower.Path;
            Vector3 target = path.Evaluate(Mathf.Clamp(_follower.S + offset, 0, path.Length));
            target.y = body.y;
            Vector3 direction = target - body;
            if (direction.sqrMagnitude < .0001f) return target;
            distance = direction.magnitude;
            direction /= distance;
            if (Physics.Raycast(body, direction, out RaycastHit hit, distance + _wallMargin, ~0, QueryTriggerInteraction.Ignore))
                distance = Mathf.Max(0, hit.distance - _wallMargin);
            return body + direction * distance;
        }
    }
}
