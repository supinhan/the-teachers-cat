using TeachersCat.Rendering;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 像素密度对比场景的角色：按 PPU 设置面片尺寸，WASD / 方向键相对相机移动，
    /// 左右翻转通过 UV 实现（负缩放会使法线反向、光照变暗），跳动按美术像素对齐。
    /// 层级：Cat（本组件 + CharacterController） / Visual（SpriteBillboard） / Sprite（Quad）。
    /// 仅用于 Sandbox，直接读取键盘属规范允许的例外；正式玩法须使用 PlayerController。
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class CatController : MonoBehaviour
    {
        [FormerlySerializedAs("ppu")]
        [SerializeField] private int _ppu = 32;
        [FormerlySerializedAs("speed")]
        [SerializeField] private float _speed = 3f;
        [FormerlySerializedAs("hopHeight")]
        [Tooltip("跳动高度（米）")]
        [SerializeField] private float _hopHeight = .12f;
        [FormerlySerializedAs("artFacesLeft")]
        [Tooltip("原图朝左时勾选")]
        [SerializeField] private bool _artFacesLeft = true;
        [FormerlySerializedAs("visual")]
        [SerializeField] private Transform _visual;
        [FormerlySerializedAs("spriteRenderer")]
        [SerializeField] private Renderer _spriteRenderer;
        [FormerlySerializedAs("cam")]
        [SerializeField] private Camera _camera;

        private CharacterController _controller;
        private Material _material;
        private float _hopTime;
        private float _verticalSpeed;
        private bool _faceRight;

        public int Ppu => _ppu;
        public Renderer SpriteRenderer => _spriteRenderer;
        public Vector2Int SpritePixels { get; private set; } = new(32, 32);

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (!_camera) _camera = Camera.main;
            _material = _spriteRenderer.material;
            var tex = _material.GetTexture(ShaderIds.BaseMap);
            if (tex)
            {
                SpritePixels = new Vector2Int(tex.width, tex.height);
                var size = new Vector3(tex.width / (float)_ppu, tex.height / (float)_ppu, 1);
                _spriteRenderer.transform.localScale = size;
                _spriteRenderer.transform.localPosition = new Vector3(0, size.y / 2, 0);
            }
            _faceRight = !_artFacesLeft;
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            float forwardInput = 0, rightInput = 0;
            if (keyboard != null)
            {
                if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) forwardInput += 1;
                if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) forwardInput -= 1;
                if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) rightInput += 1;
                if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) rightInput -= 1;
            }

            var forward = _camera.transform.forward; forward.y = 0; forward.Normalize();
            var right = _camera.transform.right; right.y = 0; right.Normalize();
            var move = forward * forwardInput + right * rightInput;

            _verticalSpeed = _controller.isGrounded ? -1f : _verticalSpeed - 20f * Time.deltaTime;
            if (move.sqrMagnitude > 0)
            {
                move.Normalize();
                if (rightInput != 0) _faceRight = rightInput > 0;
                _hopTime += Time.deltaTime;
            }
            else _hopTime = 0;
            _controller.Move((move * _speed + Vector3.up * _verticalSpeed) * Time.deltaTime);

            bool flip = _faceRight == _artFacesLeft;
            _material.SetTextureScale(ShaderIds.BaseMap, new Vector2(flip ? -1 : 1, 1));
            _material.SetTextureOffset(ShaderIds.BaseMap, new Vector2(flip ? 1 : 0, 0));

            float hop = Mathf.Abs(Mathf.Sin(_hopTime * 9f)) * _hopHeight;
            _visual.localPosition = new Vector3(0, Mathf.Round(hop * _ppu) / _ppu, 0);
        }

        public void Teleport(Vector3 position)
        {
            _controller.enabled = false;
            transform.position = position;
            _controller.enabled = true;
        }
    }
}
