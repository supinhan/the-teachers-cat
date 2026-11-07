using TeachersCat.Audio;
using TeachersCat.Gameplay;
using TeachersCat.Rendering;
using UnityEngine;

namespace TeachersCat.Bootstrap
{
    /// <summary>把猫的动作、落雷和雨接到音效与环境音：Audio、Gameplay、Rendering 互不引用，由这里连接。</summary>
    public sealed class ChapterSfxBinder : MonoBehaviour
    {
        private const float StepStride = .55f;

        [SerializeField] private PlayerController _player;
        [SerializeField] private LightningStrikes _lightning;
        [SerializeField] private StormController _storm;
        [SerializeField] private CatWetness _wetness;
        [SerializeField] private SfxPlayer _sfx;
        [SerializeField] private AmbiencePlayer _ambience;

        [Header("猫")]
        [SerializeField] private AudioClip[] _stepStone = new AudioClip[0];
        [SerializeField] private AudioClip[] _stepWood = new AudioClip[0];
        [SerializeField] private AudioClip[] _stepWet = new AudioClip[0];
        [SerializeField] private AudioClip[] _jump = new AudioClip[0];
        [SerializeField] private AudioClip[] _doubleJump = new AudioClip[0];
        [SerializeField] private AudioClip[] _land = new AudioClip[0];
        [SerializeField] private AudioClip[] _wallKick = new AudioClip[0];
        [SerializeField] private AudioClip[] _dash = new AudioClip[0];
        [SerializeField] private AudioClip[] _shock = new AudioClip[0];
        [SerializeField] private AudioClip[] _meow = new AudioClip[0];
        [Header("雷电")]
        [SerializeField] private AudioClip _warning;
        [SerializeField] private AudioClip[] _strike = new AudioClip[0];
        [SerializeField] private AudioClip[] _farThunder = new AudioClip[0];
        [SerializeField, Tooltip("远处打闪后过多久才听到雷（秒）")] private Vector2 _thunderDelay = new(1, 2.5f);

        private bool _airborneJump;
        private bool _stunned;
        private float _stride;
        private float _thunderAt = -1;

        private void OnEnable()
        {
            if (_player)
            {
                _player.JumpStarted += OnJump;
                _player.WallJumpStarted += OnWallJump;
                _player.Landed += OnLanded;
                _player.DashStarted += OnDash;
                _player.IdleStretchStarted += OnStretch;
            }
            if (_lightning)
            {
                _lightning.Warned += OnWarned;
                _lightning.Struck += OnStruck;
            }
            if (_storm) _storm.FarFlashed += OnFarFlash;
        }

        private void OnDisable()
        {
            if (_player)
            {
                _player.JumpStarted -= OnJump;
                _player.WallJumpStarted -= OnWallJump;
                _player.Landed -= OnLanded;
                _player.DashStarted -= OnDash;
                _player.IdleStretchStarted -= OnStretch;
            }
            if (_lightning)
            {
                _lightning.Warned -= OnWarned;
                _lightning.Struck -= OnStruck;
            }
            if (_storm) _storm.FarFlashed -= OnFarFlash;
        }

        // 还在空中又起跳就是二段跳；从平台边走下去再跳（土狼时间）算普通起跳
        private void OnJump(long _)
        {
            if (_airborneJump) _sfx.Play(_doubleJump, .7f);
            else _sfx.Play(_jump, .55f);
            _airborneJump = true;
        }

        private void OnWallJump(long _)
        {
            _sfx.Play(_wallKick, .6f);
            _airborneJump = true;
        }

        private void OnLanded()
        {
            _airborneJump = false;
            _sfx.Play(_land, .6f);
            if (OnWet) _sfx.Play(_stepWet, .5f);
        }

        private void OnDash(long _) => _sfx.Play(_dash, .6f);

        private void OnStretch(long _) => _sfx.Play(_meow, .5f);

        private void OnWarned(Vector3 _) => _sfx.Play(_warning, .55f);

        private void OnStruck(Vector3 _, bool hit) => _sfx.Play(_strike, hit ? 1 : .85f);

        private void OnFarFlash() => _thunderAt = Time.time + Random.Range(_thunderDelay.x, _thunderDelay.y);

        private bool OnWet => _player && _player.Snapshot.SurfaceType == SurfaceType.Wet;

        private void Update()
        {
            if (_thunderAt >= 0 && Time.time >= _thunderAt)
            {
                _thunderAt = -1;
                _sfx.Play(_farThunder, .5f);
            }
            if (_ambience)
            {
                if (_storm) _ambience.Level = .55f + .45f * _storm.Rain;
                if (_wetness) _ambience.Sheltered = !_wetness.Exposed;
            }
            if (!_player || !_sfx) return;

            bool stunned = _player.IsStunned;
            if (stunned && !_stunned) _sfx.Play(_shock, .8f);
            _stunned = stunned;

            var snapshot = _player.Snapshot;
            float speed = Mathf.Abs(snapshot.GroundSpeed);
            if (!snapshot.Grounded || stunned || snapshot.DashActive || speed < .6f)
            {
                // 停下后再走，第一步来得快一点
                _stride = StepStride * .6f;
                return;
            }
            _stride += speed * Time.deltaTime;
            if (_stride < StepStride) return;
            _stride = 0;
            Step(snapshot.SurfaceType);
        }

        // 平台（木板）和地面（石板）分开：脚下的碰撞名字带 Platform、Ledge、Shed 的是木头
        private void Step(SurfaceType surface)
        {
            var origin = _player.transform.position + Vector3.up * .2f;
            bool wood = Physics.Raycast(origin, Vector3.down, out var hit, .6f, ~0, QueryTriggerInteraction.Ignore) && IsWood(hit.collider.name);
            if (surface == SurfaceType.Wet && !wood && Random.value < .5f) _sfx.Play(_stepWet, .35f);
            else _sfx.Play(wood ? _stepWood : _stepStone, wood ? .45f : .4f);
        }

        private static bool IsWood(string name) =>
            name.StartsWith("Platform") || name.StartsWith("Ledge") || name.StartsWith("Shed") || name.StartsWith("Banner");
    }
}
