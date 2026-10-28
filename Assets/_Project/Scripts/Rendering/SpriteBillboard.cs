using UnityEngine;
using UnityEngine.Serialization;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 使精灵面片绕 Y 轴朝向相机平面（与相机 forward 对齐），不随俯角倾斜。
    /// 子物体使用 Unity 自带 Quad（正面朝 -Z）。
    /// </summary>
    [ExecuteAlways]
    public class SpriteBillboard : MonoBehaviour
    {
        [FormerlySerializedAs("cam")]
        [Tooltip("为空时使用 Camera.main")]
        [SerializeField] private Camera _camera;

        private void LateUpdate()
        {
            var cam = _camera ? _camera : Camera.main;
            if (!cam) return;

            // 对齐相机平面而非相机位置，避免画面边缘的精灵被斜向拉伸
            var forward = cam.transform.forward;
            forward.y = 0;
            if (forward.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.LookRotation(forward);
        }
    }
}
