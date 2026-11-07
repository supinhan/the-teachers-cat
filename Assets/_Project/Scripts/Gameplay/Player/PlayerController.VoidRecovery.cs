using System;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    // 容错：关卡或碰撞的漏洞让猫掉进虚空时，把它放回路径上最下面的可踩平面。
    public partial class PlayerController
    {
        private const float MinWalkableNormalY = .5f, ScanHeight = 1000f;
        private readonly VoidRecovery _voidRecovery = new();
        private readonly Collider[] _overlaps = new Collider[8];

        private void StepVoidRecovery()
        {
            if (_cutscene)
            {
                _voidRecovery.Reset();
                return;
            }
            bool inVoid = !_rules.IsGrounded && !Physics.Raycast(transform.TransformPoint(_controller.center), Vector3.down,
                Mathf.Infinity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            switch (_voidRecovery.Tick(Time.fixedDeltaTime, inVoid))
            {
                case VoidRecovery.Action.RestoreHere: RestoreFromVoid(_follower.S); break;
                case VoidRecovery.Action.RestoreRight: RestoreFromVoid(_follower.S + VoidRecovery.RightCells); break;
            }
        }

        private void RestoreFromVoid(float s)
        {
            var path = _follower.Path;
            s = Mathf.Clamp(s, 0, path.Length);
            if (!TryFindLowestSurface(path.Evaluate(s), out float surface))
            {
                Debug.LogWarning($"[PlayerController] 掉进虚空，路径位置 {s:F2} 没有可踩的平面", this);
                return;
            }
            float y = surface + _controller.height / 2 - _controller.center.y + _controller.skinWidth;
            Debug.LogWarning($"[PlayerController] 掉进虚空，复原到路径位置 {s:F2}、高度 {surface:F2}", this);
            PlaceOnPath(path, s, y);
        }

        // 从上往下看这一列，最低的朝上的面；猫放上去会卡进别的碰撞体（比如地面上的墙）就看上面一层
        private bool TryFindLowestSurface(Vector3 column, out float surface)
        {
            var origin = new Vector3(column.x, ScanHeight, column.z);
            var hits = Physics.RaycastAll(origin, Vector3.down, ScanHeight * 2, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.point.y.CompareTo(b.point.y));
            foreach (var hit in hits)
            {
                if (hit.collider == _controller || hit.normal.y < MinWalkableNormalY || hit.collider.GetComponent<MovingPlatform>()) continue;
                if (HasRoomAt(new Vector3(column.x, hit.point.y, column.z)))
                {
                    surface = hit.point.y;
                    return true;
                }
            }
            surface = 0;
            return false;
        }

        private bool HasRoomAt(Vector3 feet)
        {
            float radius = _controller.radius - .01f;
            float lift = _controller.skinWidth + .02f;
            Vector3 bottom = feet + Vector3.up * (lift + radius);
            Vector3 top = feet + Vector3.up * (lift + Mathf.Max(radius, _controller.height - radius));
            int count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius, _overlaps, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (_overlaps[i] != _controller) return false;
            return true;
        }
    }
}
