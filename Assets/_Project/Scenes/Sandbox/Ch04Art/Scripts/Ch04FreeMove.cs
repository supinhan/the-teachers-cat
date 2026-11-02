using TeachersCat.Core;
using TeachersCat.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 第四章美术试验：让猫无视重力与碰撞，沿玩法路径左右、沿世界 Y 上下自由移动，便于检视高处的云层。
    /// 方向键或 WASD 移动，按住 Shift 加速，F 在自由移动与正常操作之间切换。仅用于 Sandbox，直接读取键盘属规范允许的例外。
    /// </summary>
    [DefaultExecutionOrder(100)]   // 在 PlayerController.Start 完成初始化之后接管
    [RequireComponent(typeof(PathFollower))]
    public sealed class Ch04FreeMove : MonoBehaviour
    {
        [SerializeField] private bool _freeOnStart = true;
        [SerializeField, Min(.1f)] private float _speed = 8f;
        [SerializeField, Min(1)] private float _fastMultiplier = 3f;

        private PathFollower _follower;
        private PlayerController _player;
        private CharacterController _controller;
        private PlayerVisual _visual;
        private bool _free;

        private void Awake()
        {
            _follower = GetComponent<PathFollower>();
            _player = GetComponent<PlayerController>();
            _controller = GetComponent<CharacterController>();
            _visual = GetComponentInChildren<PlayerVisual>();
        }

        private void Start()
        {
            if (_freeOnStart) SetFree(true);
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !_follower.HasPath) return;
            if (keyboard.fKey.wasPressedThisFrame) SetFree(!_free);
            if (!_free) return;

            float x = Axis(keyboard.rightArrowKey.isPressed || keyboard.dKey.isPressed,
                keyboard.leftArrowKey.isPressed || keyboard.aKey.isPressed);
            float y = Axis(keyboard.upArrowKey.isPressed || keyboard.wKey.isPressed,
                keyboard.downArrowKey.isPressed || keyboard.sKey.isPressed);
            float speed = _speed * (keyboard.shiftKey.isPressed ? _fastMultiplier : 1);
            float deltaS = x * speed * Time.deltaTime;

            if (_follower.TryTraverseLinks(deltaS / Mathf.Max(Time.deltaTime, 1e-5f), false, out float scale))
                deltaS *= scale;
            _follower.CommitPosition(_follower.S + deltaS);
            Vector3 onPath = _follower.Path.Evaluate(_follower.S);
            transform.position = new Vector3(onPath.x, transform.position.y + y * speed * Time.deltaTime, onPath.z);
            if (x != 0 && _visual) _visual.SetFacing(x > 0 ? 1 : -1);
        }

        private void SetFree(bool free)
        {
            _free = free;
            // 关闭 CharacterController 才能穿过平台；恢复时 PlayerController.OnEnable 会重新探测地面
            if (_controller) _controller.enabled = !free;
            if (_player) _player.enabled = !free;
            if (!free) _follower.Resync(1f);
        }

        private static float Axis(bool positive, bool negative) => (positive ? 1 : 0) - (negative ? 1 : 0);

        private void OnGUI()
        {
            GUI.Label(new Rect(10, Screen.height - 54, 520, 24),
                _free ? "自由移动：方向键 / WASD，Shift 加速，F 切回正常操作" : "F 切换自由移动");
        }
    }
}
