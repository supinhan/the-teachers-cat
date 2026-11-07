using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

namespace TeachersCat.Gameplay
{
    /// <summary>
    /// 章节收尾：结尾演出播完后结算本章并进入下一章。结算（音符并进累计、写存档）由 ChapterProgressBinder 接 Completing。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ChapterCompletion : MonoBehaviour
    {
        [SerializeField] private PlayableDirector _ending;
        [SerializeField, Tooltip("下一章的场景名，须在 Build Settings 中")] private string _nextScene = "";

        private bool _finished;

        /// <summary>通关了，马上要离开这一章。</summary>
        public event Action Completing;

        private void Update()
        {
            if (_finished || !_ending || _ending.state != PlayState.Playing) return;
            if (_ending.time < _ending.duration - .02) return;
            Finish();
        }

        /// <summary>结算本章并进入下一章。开发者模式的“直接通关”也走这里。</summary>
        public void Finish()
        {
            if (_finished) return;
            _finished = true;
            Completing?.Invoke();
            if (!string.IsNullOrEmpty(_nextScene)) SceneManager.LoadScene(_nextScene);
        }
    }
}
