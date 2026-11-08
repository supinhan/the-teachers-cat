using TeachersCat.Audio;
using TeachersCat.Gameplay;
using TeachersCat.Rendering;
using UnityEngine;

namespace TeachersCat.Bootstrap
{
    /// <summary>
    /// 把猫的动作、落雷和雨接到音效与环境音：Audio、Gameplay、Rendering 互不引用，由这里连接。
    /// 猫走路不出声、预警光柱不出声（策划 11-07）。
    /// </summary>
    public sealed class ChapterSfxBinder : MonoBehaviour
    {
        [SerializeField] private PlayerController _player;
        [SerializeField] private LightningStrikes _lightning;
        [SerializeField] private StormController _storm;
        [SerializeField] private CatWetness _wetness;
        [SerializeField] private SfxPlayer _sfx;
        [SerializeField] private AmbiencePlayer _ambience;

        [Header("猫")]
        [SerializeField, Tooltip("落在湿地面时加的水声")] private AudioClip[] _stepWet = new AudioClip[0];
        [SerializeField, Tooltip("从高处落下（落差超过 _bigFall）落地时轻轻叫一声")] private AudioClip[] _meow = new AudioClip[0];
        [SerializeField, Tooltip("从最高点到落地的落差（米），超过才叫；11-07 改为约 6 次跳跃的高度（跳高 3 米）")] private float _bigFall = 18;
        [SerializeField] private AudioClip[] _doubleJump = new AudioClip[0];
        [SerializeField] private AudioClip[] _land = new AudioClip[0];
        [SerializeField] private AudioClip[] _wallKick = new AudioClip[0];
        [SerializeField] private AudioClip[] _dash = new AudioClip[0];
        [SerializeField] private AudioClip[] _shock = new AudioClip[0];
        [Header("雷电")]
        [SerializeField] private AudioClip[] _strike = new AudioClip[0];
        [SerializeField] private AudioClip[] _farThunder = new AudioClip[0];
        [SerializeField, Tooltip("远处打闪后过多久才听到雷（秒）")] private Vector2 _thunderDelay = new(1, 2.5f);

        private bool _airborneJump;
        private float _peakY = float.NegativeInfinity;
        private bool _stunned;
        private float _thunderAt = -1;

        private void OnEnable()
        {
            if (_player)
            {
                _player.JumpStarted += OnJump;
                _player.WallJumpStarted += OnWallJump;
                _player.Landed += OnLanded;
                _player.DashStarted += OnDash;
            }
            if (_lightning) _lightning.Struck += OnStruck;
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
            }
            if (_lightning) _lightning.Struck -= OnStruck;
            if (_storm) _storm.FarFlashed -= OnFarFlash;
        }

        // 策划 11-07：普通起跳不出声；还在空中又起跳就是二段跳，保留声音。从平台边走下去再跳（土狼时间）算普通起跳
        private void OnJump(long _)
        {
            if (_airborneJump) _sfx.Play(_doubleJump, .7f);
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
            // 策划 11-07：落差够大时轻轻叫一声
            if (_player && _peakY - _player.transform.position.y >= _bigFall) _sfx.Play(_meow, .35f);
            _peakY = float.NegativeInfinity;
            if (OnWet) _sfx.Play(_stepWet, .5f);
        }

        private void OnDash(long _) => _sfx.Play(_dash, .6f);


        private void OnStruck(Vector3 _, bool hit) => _sfx.Play(_strike, hit ? .75f : .65f);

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
            if (!_player.IsGrounded) _peakY = Mathf.Max(_peakY, _player.transform.position.y);

            bool stunned = _player.IsStunned;
            if (stunned && !_stunned) _sfx.Play(_shock, .8f);
            _stunned = stunned;
        }
    }
}
