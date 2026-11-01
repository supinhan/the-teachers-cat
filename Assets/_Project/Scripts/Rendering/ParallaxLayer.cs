using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 景深分层：挂在分层根节点上，按比例跟随相机相对参考位置的位移，越远的层跟随得越多。
    /// 0 为固定在世界中（玩法层、中景），1 为完全跟随（与地平线地面一样）；远景约 0.8，始终贴在地平线附近。
    /// 编辑模式下不偏移，场景中摆放的位置即参考相机看到的画面；仅运行时生效。
    /// </summary>
    [DefaultExecutionOrder(900)]   // 在相机之后、天空控制器之前
    public sealed class ParallaxLayer : MonoBehaviour
    {
        [SerializeField] private Transform _camera;
        [Tooltip("相机位于此处时，本层位于场景中摆放的位置（默认为关卡中段贴地时的相机）")]
        [SerializeField] private Vector3 _referenceCamera = new(130f, 11.14f, -23.87f);
        [Tooltip("竖直方向跟随相机的比例")]
        [SerializeField, Range(0, 1)] private float _followY = .8f;
        [Tooltip("水平方向跟随相机的比例；大于 0 时本层横移比关卡慢，显得更远")]
        [SerializeField, Range(0, 1)] private float _followX;

        private Vector3 _designPosition;

        private void Awake() => _designPosition = transform.position;

        private void LateUpdate()
        {
            if (!_camera) return;
            Vector3 delta = _camera.position - _referenceCamera;
            transform.position = _designPosition + new Vector3(delta.x * _followX, delta.y * _followY, 0);
        }
    }
}
