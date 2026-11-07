using UnityEngine;

namespace TeachersCat.Audio
{
    /// <summary>
    /// 一章的音符旋律：本局捡到第 i 个音符弹第 i 段，全部捡齐正好是这一章完整的乐句。
    /// 由菜单 Setup Audio 按主题曲翻奏的音符表生成，不手填。
    /// </summary>
    [CreateAssetMenu(menuName = "TeachersCat/Chapter Melody")]
    public sealed class ChapterMelody : ScriptableObject
    {
        [SerializeField] private AudioClip[] _steps = new AudioClip[0];
        [SerializeField, Tooltip("这一章的完整乐句，捡齐时连弹一遍")] private AudioClip _phrase;

        public int StepCount => _steps.Length;
        public AudioClip Phrase => _phrase;

        public AudioClip Step(int index) => _steps.Length == 0 ? null : _steps[Mathf.Clamp(index, 0, _steps.Length - 1)];
    }
}
