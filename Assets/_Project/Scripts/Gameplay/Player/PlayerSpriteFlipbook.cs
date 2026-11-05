using TeachersCat.Rendering;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>
    /// 玩家精灵逐帧动画：按 PlayerVisual 的快照选择动作，换帧时替换精灵材质的 _BaseMap。
    /// 优先级：眩晕 → 变球（加速与轨道）→ 短冲 → 空中 → 落地缓冲 → 跑动 → 静止；缺帧的动作退回下一级。
    /// - 跳跃按竖直速度选帧，不按时间播放：起跳一瞬 → 上升 → 最高点舒展 → 下落；二段跳重新从起跳帧开始；落地后播一小段缓冲。
    ///   起跳前的蓄力帧不播（物理在按键当步就离地）。
    /// - 变球：进入加速先蜷起再循环滚动；加速与轨道中一直保持球形，只在空中下落、离地面不到 _uncurlHeight 时舒展；
    ///   加速在地面上结束时补播舒展。
    /// - 炸毛暂无对应的动作规则，只能通过 SetPreview 预览。
    /// 贴图画布底部到脚底有空白，按 _feetInset 下移面片，使脚踩在地面上。
    /// 材质使用 PlayerVisual 创建的材质实例（不参与 SRP Batcher），翻转（_BaseMap 的缩放与偏移）仍由 PlayerVisual 负责。
    /// 待动作的美术帧齐全后，由完整的动画状态机取代。
    /// </summary>
    [DefaultExecutionOrder(200)]   // 在 PlayerController 写入快照之后
    [RequireComponent(typeof(PlayerVisual))]
    public sealed class PlayerSpriteFlipbook : MonoBehaviour
    {
        public enum Clip { Idle, Run, Jump, Dash, Ball, Bristle, Shock }

        [SerializeField] private Renderer _renderer;
        [SerializeField] private Texture2D[] _idle = System.Array.Empty<Texture2D>();
        [SerializeField] private Texture2D[] _run = System.Array.Empty<Texture2D>();
        [SerializeField, Tooltip("跳跃：蓄力、起跳、上升、最高点、下落、落地缓冲；为空时空中停在跑动的一帧")] private Texture2D[] _jump = System.Array.Empty<Texture2D>();
        [SerializeField, Tooltip("短冲（地面与空中）")] private Texture2D[] _dash = System.Array.Empty<Texture2D>();
        [SerializeField, Tooltip("变球：过渡、蜷起、滚动循环、舒展")] private Texture2D[] _ball = System.Array.Empty<Texture2D>();
        [SerializeField, Tooltip("炸毛：暂无对应动作，仅供预览")] private Texture2D[] _bristle = System.Array.Empty<Texture2D>();
        [SerializeField, Tooltip("眩晕（被雷劈中）循环的帧；为空时不切换")] private Texture2D[] _shock = System.Array.Empty<Texture2D>();

        [Header("播放")]
        [SerializeField, Min(.1f)] private float _idleFps = 6f;
        [SerializeField, Min(.1f)] private float _runFps = 12f;
        [SerializeField, Min(.1f), Tooltip("短冲、变球、炸毛、眩晕与预览")] private float _actionFps = 14f;
        [Tooltip("跑动帧率按地面速度缩放时的参考速度（米/秒）；为 0 时使用固定帧率")]
        [SerializeField, Min(0)] private float _runReferenceSpeed = 4.5f;
        [Tooltip("地面速度超过此值时播放跑动（米/秒）")]
        [SerializeField, Min(0)] private float _runThreshold = .1f;
        [Tooltip("没有跳跃帧时，空中显示的跑动帧（从 0 开始）")]
        [SerializeField, Min(0)] private int _airFrame = 3;

        [Header("跳跃帧（从 0 开始）")]
        [SerializeField, Min(0)] private int _jumpTakeoff = 2;
        [SerializeField, Min(0)] private int _jumpRise = 3;
        [SerializeField, Min(0)] private int _jumpApex = 4;
        [SerializeField, Min(0)] private int _jumpFall = 5;
        [SerializeField, Tooltip("落地缓冲的首末帧")] private Vector2Int _jumpLand = new(6, 7);
        [SerializeField, Min(0), Tooltip("起跳帧显示的时长（秒），二段跳同样")] private float _takeoffTime = .08f;
        [SerializeField, Min(0), Tooltip("竖直速度绝对值低于此值时显示最高点帧（米/秒）")] private float _apexSpeed = 2f;
        [SerializeField, Min(0), Tooltip("落地缓冲时长（秒）")] private float _landTime = .14f;

        [Header("变球帧（从 0 开始）")]
        [SerializeField, Tooltip("蜷起的首末帧，进入加速时播一次")] private Vector2Int _ballIntro = new(1, 2);
        [SerializeField, Tooltip("滚动循环的首末帧")] private Vector2Int _ballLoop = new(3, 6);
        [SerializeField, Tooltip("舒展的首末帧")] private Vector2Int _ballOutro = new(7, 8);
        [SerializeField, Min(0), Tooltip("空中下落时离地面多近开始舒展（米）")] private float _uncurlHeight = 1.2f;

        [Header("摆放")]
        [Tooltip("画布底边到脚底的距离（米）。当前贴图底部空 16 个美术像素，即 0.5 米")]
        [SerializeField, Min(0)] private float _feetInset = .5f;

        private PlayerVisual _visual;
        private Transform _body;
        private Material _material;
        private Clip _clip;
        private float _time;
        private Texture2D _shown;
        private Clip? _preview;
        private bool _wasGrounded = true;
        private float _landRemaining;
        private float _outroRemaining;
        private bool _wasAccelerating;
        private bool _uncurledInAir;

        /// <summary>当前显示的动作（含预览）。</summary>
        public Clip Current => _preview ?? _clip;
        public bool IsPreviewing => _preview.HasValue;

        /// <summary>强制循环播放某个动作，不再跟随快照；传 null 恢复自动。没有帧的动作不切换。</summary>
        public void SetPreview(Clip? clip)
        {
            if (clip.HasValue && Frames(clip.Value).Length == 0) return;
            _preview = clip;
            _time = 0;
        }

        public bool HasFrames(Clip clip) => Frames(clip).Length > 0;

        private void Awake()
        {
            _visual = GetComponent<PlayerVisual>();
            var controller = GetComponentInParent<PlayerController>();
            _body = controller ? controller.transform : transform;
        }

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
            float dt = Time.deltaTime;
            if (_preview.HasValue)
            {
                _time += dt * Fps(_preview.Value);
                Show(Pick(Frames(_preview.Value), (int)_time));
                return;
            }
            if (!_visual.HasSnapshot)
            {
                _time += dt * _idleFps;
                Show(Pick(_idle, (int)_time));
                return;
            }

            PlayerRenderSnapshot s = _visual.CurrentSnapshot;
            float speed = Mathf.Abs(s.GroundSpeed);
            bool landed = s.Grounded && !_wasGrounded;
            _wasGrounded = s.Grounded;
            _landRemaining = landed && !s.Accelerating ? _landTime : Mathf.Max(0, _landRemaining - dt);
            _outroRemaining = Mathf.Max(0, _outroRemaining - dt);

            Clip clip;
            if (s.Stunned && _shock.Length > 0) clip = Clip.Shock;
            else if ((s.Accelerating || _outroRemaining > 0) && _ball.Length > 0) clip = Clip.Ball;
            else if (s.DashActive && _dash.Length > 0) clip = Clip.Dash;
            else if (!s.Grounded || _landRemaining > 0) clip = Clip.Jump;
            else clip = speed > _runThreshold ? Clip.Run : Clip.Idle;

            // 加速在地面上结束：补播一次舒展（空中已经舒展过的不再重播）
            bool accelerationEnded = _wasAccelerating && !s.Accelerating;
            _wasAccelerating = s.Accelerating;
            if (accelerationEnded && s.Grounded && !_uncurledInAir && _ball.Length > 0 && !s.Stunned)
            {
                _outroRemaining = (_ballOutro.y - _ballOutro.x + 1) / _actionFps;
                clip = Clip.Ball;
            }
            if (!s.Accelerating) _uncurledInAir = false;
            if (clip != _clip)
            {
                _clip = clip;
                _time = 0;
            }

            switch (_clip)
            {
                case Clip.Jump: ShowJump(s); break;
                case Clip.Ball: ShowBall(s, dt); break;
                case Clip.Run:
                    float scale = _runReferenceSpeed > 0 ? Mathf.Clamp(speed / _runReferenceSpeed, .5f, 1.5f) : 1f;
                    _time += dt * _runFps * scale;
                    Show(Pick(_run, (int)_time));
                    break;
                default:
                    _time += dt * Fps(_clip);
                    Show(Pick(Frames(_clip), (int)_time));
                    break;
            }
        }

        private void ShowJump(in PlayerRenderSnapshot s)
        {
            if (_jump.Length == 0)
            {
                Show(Pick(_run, _airFrame));
                return;
            }
            int frame;
            if (s.Grounded)   // 落地缓冲
            {
                float t = 1 - _landRemaining / Mathf.Max(.0001f, _landTime);
                frame = Range(_jumpLand, t);
            }
            else if (s.Jumping && s.JumpElapsed < _takeoffTime) frame = _jumpTakeoff;
            else if (s.VerticalSpeed > _apexSpeed) frame = _jumpRise;
            else if (s.VerticalSpeed >= -_apexSpeed && s.Jumping) frame = _jumpApex;
            else frame = _jumpFall;
            Show(_jump[Mathf.Clamp(frame, 0, _jump.Length - 1)]);
        }

        private void ShowBall(in PlayerRenderSnapshot s, float dt)
        {
            _time += dt * _actionFps;
            int frame;
            int intro = _ballIntro.y - _ballIntro.x + 1;
            if (!s.Accelerating)   // 地面上结束后的舒展
            {
                float t = 1 - _outroRemaining * _actionFps / (_ballOutro.y - _ballOutro.x + 1);
                frame = Range(_ballOutro, t);
            }
            else if (!s.Grounded && !s.OnRail && s.VerticalSpeed < 0 && GroundDistance(out float d) && d < _uncurlHeight)
            {
                frame = Range(_ballOutro, 1 - d / Mathf.Max(.0001f, _uncurlHeight));   // 越接近地面越舒展
                _uncurledInAir = true;
            }
            else if (_time < intro) frame = _ballIntro.x + (int)_time;
            else
            {
                int loop = _ballLoop.y - _ballLoop.x + 1;
                frame = _ballLoop.x + ((int)_time - intro) % loop;
            }
            Show(_ball[Mathf.Clamp(frame, 0, _ball.Length - 1)]);
        }

        private bool GroundDistance(out float distance)
        {
            distance = float.MaxValue;
            if (!Physics.Raycast(_body.position + Vector3.up * .05f, Vector3.down, out var hit, _uncurlHeight + .05f, ~0, QueryTriggerInteraction.Ignore))
                return false;
            distance = hit.distance - .05f;
            return true;
        }

        private static int Range(Vector2Int range, float t) =>
            range.x + Mathf.Min(range.y - range.x, (int)(Mathf.Clamp01(t) * (range.y - range.x + 1)));

        private Texture2D[] Frames(Clip clip) => clip switch
        {
            Clip.Run => _run,
            Clip.Jump => _jump,
            Clip.Dash => _dash,
            Clip.Ball => _ball,
            Clip.Bristle => _bristle,
            Clip.Shock => _shock,
            _ => _idle,
        };

        private float Fps(Clip clip) => clip switch
        {
            Clip.Idle => _idleFps,
            Clip.Run => _runFps,
            _ => _actionFps,
        };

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
