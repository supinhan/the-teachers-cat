using System;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>
    /// 首版强约束轨道：竖直单平面的解析圆，不是任意样条。
    /// Transform.position 是圆底入口，仅支持绕世界Y轴旋转；半径以世界米计，不随缩放改变。
    /// </summary>
    [DisallowMultipleComponent, AddComponentMenu("Teachers Cat/竖直圆环轨道")]
    public sealed class CircularLoopRail : MonoBehaviour
    {
        [SerializeField, Min(1f)] private float _radius = 4f;
        [SerializeField, Range(360f, 449f), Tooltip("至少完成一圈；405度表示一圈后继续爬升45度，再沿切线离轨。")]
        private float _exitDegrees = 360f;
        [SerializeField, Min(.001f), Tooltip("入口允许的最大接轨距离，米。")]
        private float _entryCaptureDistance = .5f;
        [SerializeField, Min(.001f), Tooltip("强约束轨道的电机最低速度；不足时补能，确保不会在顶部停住。")]
        private float _minimumSpeed = 2f;
        [SerializeField, Min(.001f), Tooltip("轨道运动安全时限，秒；超时由角色释放轨道。")]
        private float _maxDuration = 15f;

        public float Radius => _radius;
        public float ExitDegrees => _exitDegrees;
        public float EntryCaptureDistance => _entryCaptureDistance;
        public float MinimumSpeed => _minimumSpeed;
        public float MaxDuration => _maxDuration;
        public Vector3 EntryPosition => transform.position;
        public Vector3 Axis => transform.right.normalized;
        public bool IsValid => Valid(_radius, _exitDegrees, _entryCaptureDistance, _minimumSpeed, _maxDuration) &&
            Finite(transform.position) && Vector3.Dot(transform.up, Vector3.up) > .99999f && Mathf.Abs(Axis.y) < .00001f;

        public void Configure(float radius, float exitDegrees = 360f, float captureDistance = .5f,
            float minimumSpeed = 2f, float maxDuration = 15f)
        {
            if (!Valid(radius, exitDegrees, captureDistance, minimumSpeed, maxDuration))
                throw new ArgumentOutOfRangeException(nameof(radius), "圆环要求半径至少1米、出口360至449度、接轨距离/最低速度/时限均为有限正数。");
            _radius = radius; _exitDegrees = exitDegrees; _entryCaptureDistance = captureDistance;
            _minimumSpeed = minimumSpeed; _maxDuration = maxDuration;
        }

        public Vector3 Evaluate(float angleRadians)
        {
            CheckAngle(angleRadians);
            return EntryPosition + Axis * (_radius * Mathf.Sin(angleRadians)) + Vector3.up * (_radius * (1f - Mathf.Cos(angleRadians)));
        }
        public Vector3 Tangent(float angleRadians)
        {
            CheckAngle(angleRadians);
            return Axis * Mathf.Cos(angleRadians) + Vector3.up * Mathf.Sin(angleRadians);
        }
        public Vector3 Up(float angleRadians)
        {
            CheckAngle(angleRadians);
            return Vector3.up * Mathf.Cos(angleRadians) - Axis * Mathf.Sin(angleRadians);
        }
        private static void CheckAngle(float value)
        {
            if (!Finite(value)) throw new ArgumentOutOfRangeException(nameof(value), "轨道角度必须有限。");
        }
        private static bool Valid(float radius, float exit, float capture, float minimum, float duration) =>
            Finite(radius) && radius >= 1f && Finite(exit) && exit >= 360f && exit <= 449f &&
            Finite(capture) && capture > 0 && Finite(minimum) && minimum > 0 && Finite(duration) && duration > 0;
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);

        private void OnDrawGizmos()
        {
            if (!IsValid) return;
            Color old = Gizmos.color;
            Gizmos.color = new Color(.2f, .75f, 1f, .9f);
            Vector3 previous = EntryPosition;
            for (int i = 1; i <= 96; i++)
            {
                Vector3 next = Evaluate(i * 2f * Mathf.PI / 96);
                Gizmos.DrawLine(previous, next); previous = next;
            }
            float exit = ExitDegrees * Mathf.Deg2Rad;
            Gizmos.color = Color.yellow;
            Gizmos.DrawSphere(Evaluate(exit), .12f);
            Gizmos.DrawRay(Evaluate(exit), Tangent(exit) * 2f);
            Gizmos.color = old;
        }
    }
}
