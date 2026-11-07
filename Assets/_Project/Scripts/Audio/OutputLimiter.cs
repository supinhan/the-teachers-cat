using UnityEngine;

namespace TeachersCat.Audio
{
    /// <summary>
    /// 总输出限幅：挂在 AudioListener 所在的物体上，处理最终混音。几种声音叠在一起超过阈值时立刻压低、再慢慢放回，
    /// 免得削波爆音（还没有混音器，没法在混音器里加限幅）。
    /// </summary>
    [RequireComponent(typeof(AudioListener))]
    public sealed class OutputLimiter : MonoBehaviour
    {
        [SerializeField, Range(.3f, 1), Tooltip("超过这个峰值就压")] private float _threshold = .8f;
        [SerializeField, Min(.01f), Tooltip("压下去后多久放回原音量（秒）")] private float _releaseSeconds = .25f;

        private float _gain = 1;
        private float _release;

        private void Awake() => _release = 1 - Mathf.Exp(-1f / (_releaseSeconds * AudioSettings.outputSampleRate));

        // 音频线程调用：逐帧取各声道的最大值算增益，压得快、放得慢
        private void OnAudioFilterRead(float[] data, int channels)
        {
            float threshold = _threshold, release = _release, gain = _gain;
            for (int i = 0; i < data.Length; i += channels)
            {
                float peak = 0;
                for (int c = 0; c < channels; c++) peak = Mathf.Max(peak, Mathf.Abs(data[i + c]));
                float target = peak * gain > threshold ? threshold / peak : 1;
                gain = target < gain ? target : gain + (target - gain) * release;
                for (int c = 0; c < channels; c++) data[i + c] *= gain;
            }
            _gain = gain;
        }
    }
}
