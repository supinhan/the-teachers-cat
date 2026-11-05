using TeachersCat.Rendering;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>
    /// 玩家精灵逐帧动画：按 PlayerVisual 的快照在静止与跑动两组贴图间切换，换帧时替换精灵材质的 _BaseMap。
    /// 着地且地面速度超过阈值时播放跑动，空中停在跑动的一帧，其余播放静止。
    /// 贴图画布底部到脚底有空白，按 _feetInset 下移面片，使脚踩在地面上。
    /// 材质使用 PlayerVisual 创建的材质实例（不参与 SRP Batcher），翻转（_BaseMap 的缩放与偏移）仍由 PlayerVisual 负责。
    /// 待动作的美术帧齐全后，由完整的动画状态机取代。
    /// </summary>
    [DefaultExecutionOrder(200)]   // 在 PlayerController 写入快照之后
    [RequireComponent(typeof(PlayerVisual))]
    public sealed class PlayerSpriteFlipbook : MonoBehaviour
    {
        [SerializeField] private Renderer _renderer;
        [SerializeField] private Texture2D[] _idle = System.Array.Empty<Texture2D>();
        [SerializeField] private Texture2D[] _run = System.Array.Empty<Texture2D>();
        [SerializeField, Tooltip("眩晕（被雷劈中）循环的帧；为空时不切换")] private Texture2D[] _shock = System.Array.Empty<Texture2D>();

        [Header("播放")]
        [SerializeField, Min(.1f)] private float _idleFps = 6f;
        [SerializeField, Min(.1f)] private float _runFps = 12f;
        [Tooltip("跑动帧率按地面速度缩放时的参考速度（米/秒）；为 0 时使用固定帧率")]
        [SerializeField, Min(0)] private float _runReferenceSpeed = 4.5f;
        [Tooltip("地面速度超过此值时播放跑动（米/秒）")]
        [SerializeField, Min(0)] private float _runThreshold = .1f;
        [Tooltip("空中显示的跑动帧（从 0 开始）")]
        [SerializeField, Min(0)] private int _airFrame = 3;

        [Header("摆放")]
        [Tooltip("画布底边到脚底的距离（米）。当前贴图底部空 16 个美术像素，即 0.5 米")]
        [SerializeField, Min(0)] private float _feetInset = .5f;

        private enum Clip { Idle, Run, Air, Shock }

        private PlayerVisual _visual;
        private Material _material;
        private Clip _clip;
        private float _time;
        private Texture2D _shown;

        private void Awake() => _visual = GetComponent<PlayerVisual>();

        private void Start()
        {
            if (!_renderer) { enabled = false; return; }
            _material = _renderer.material;    // PlayerVisual.Awake 已创建实例，这里取到的是同一个
            Transform sprite = _renderer.transform;
            sprite.localPosition = new Vector3(0, sprite.localScale.y / 2 - _feetInset, 0);
            Show(Pick(_idle, 0));
        }

        private void LateUpdate()
        {
            Clip clip = Clip.Idle;
            float speed = 0;
            if (_visual.HasSnapshot)
            {
                PlayerRenderSnapshot snapshot = _visual.CurrentSnapshot;
                speed = Mathf.Abs(snapshot.GroundSpeed);
                if (snapshot.Stunned && _shock.Length > 0) clip = Clip.Shock;
                else if (!snapshot.Grounded) clip = Clip.Air;
                else if (speed > _runThreshold) clip = Clip.Run;
            }
            if (clip != _clip)
            {
                _clip = clip;
                _time = 0;
            }

            switch (_clip)
            {
                case Clip.Shock:
                    _time += Time.deltaTime * _runFps;
                    Show(Pick(_shock, (int)_time));
                    break;
                case Clip.Air:
                    Show(Pick(_run, _airFrame));
                    break;
                case Clip.Run:
                    float scale = _runReferenceSpeed > 0 ? Mathf.Clamp(speed / _runReferenceSpeed, .5f, 1.5f) : 1f;
                    _time += Time.deltaTime * _runFps * scale;
                    Show(Pick(_run, (int)_time));
                    break;
                default:
                    _time += Time.deltaTime * _idleFps;
                    Show(Pick(_idle, (int)_time));
                    break;
            }
        }

        private static Texture2D Pick(Texture2D[] frames, int index) =>
            frames.Length == 0 ? null : frames[index % frames.Length];

        private void Show(Texture2D frame)
        {
            if (!frame || frame == _shown || !_material) return;
            _shown = frame;
            _material.SetTexture(ShaderIds.BaseMap, frame);
        }
    }
}
