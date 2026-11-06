using System;
using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 遮挡透视：挂在猫上，每帧把透视目标（猫与当前显示在画面内的老师、NPC）所在的房屋、镜头所在的房屋与挡住目标的房屋写入全局着色参数。
    /// 目标进入某栋可穿过的房屋后，该栋正面墙与屋顶（HD2D/Graybox 勾选 See Through）最下面一排以上逐渐变为半透明，离开后恢复：
    /// 屋顶以下的室内算进入；高于屋顶时，所在那一列屋顶不可踩才算（站在可踩的屋顶上不算）。
    /// 镜头进入某栋游戏平面前方的房屋（HD2D/GrayboxOccluder）时，该栋逐渐消失；
    /// 镜头到目标的视线穿过的前景房屋（最多 16 栋；视线取目标本身与周围 _veilRadius 米的四点，范围越大越多房子跟着透）离地若干米以上整面逐渐变为半透明。停用时关闭效果。
    /// 在镜头跟随（PathOrbitCamera，执行顺序 100）之后执行，取本帧的镜头位置。
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(110)]
    public class SeeThroughFocus : MonoBehaviour
    {
        /// <summary>可穿过房屋的范围，由场景生成工具写入。</summary>
        [Serializable]
        public struct HouseVolume
        {
            [Tooltip("室内范围（世界坐标）：正面墙到后墙、地面到屋顶下沿")] public Bounds Interior;
            [Tooltip("屋顶可踩的 x 区间（世界坐标，x 起点、y 终点）")] public Vector2[] WalkableRoof;
        }

        private const int MaxHouses = 4, MaxVeils = 16;

        [SerializeField, Tooltip("猫判断所在房屋与视线时取的点相对本物体的偏移（米），取猫身体中心")] private Vector3 _offset = new(0, .45f, 0);
        [SerializeField, Tooltip("同样参与透视的老师与 NPC（取其位置，只在显示时参与）")] private Transform[] _actors = new Transform[0];
        [SerializeField, Tooltip("猫可穿过的房屋")] private HouseVolume[] _houses = new HouseVolume[0];
        [SerializeField, Min(0f), Tooltip("正面墙最下面不透的一排的高度（米）")] private float _solidBase = 1f;
        [SerializeField, Range(0f, 1f), Tooltip("目标在房屋内时正面墙与屋顶的不透明度")] private float _opacity = .2f;
        [SerializeField, Tooltip("渲染画面的镜头")] private Camera _camera;
        [SerializeField, Tooltip("游戏平面前方的房屋，镜头进入时消失")] private Transform[] _occluders = new Transform[0];
        [SerializeField, Min(0f), Tooltip("镜头离房屋外表面多近（米）就算进入")] private float _cameraMargin = .5f;
        [SerializeField, Range(0f, 1f), Tooltip("挡住目标的前景房屋整面的不透明度")] private float _veilOpacity = .25f;
        [SerializeField, Min(0f), Tooltip("挡住目标的前景房屋离地多高（米）以下保持不透明")] private float _veilSolidBase = 1f;
        [SerializeField, Min(0f), Tooltip("透视范围：除了到目标本身，再到目标周围这么远（米，沿镜头的左右与上下）的四点各取一条视线，穿过的前景房屋都半透明；0 为只看目标本身")] private float _veilRadius;
        [SerializeField, Min(.01f), Tooltip("透明度渐变的时长（秒）")] private float _fadeTime = .2f;

        private readonly Region _hidden = new();
        private readonly Vector4[] _houseSlots = new Vector4[MaxHouses];
        private readonly Vector4[] _veilMin = new Vector4[MaxVeils], _veilMax = new Vector4[MaxVeils];
        private float[] _houseFade = new float[0], _veilFade = new float[0];
        private bool[] _houseHit = new bool[0], _veilHit = new bool[0];
        private Bounds[] _occluderBounds;

        private void OnEnable()
        {
            _occluderBounds = null;
            _hidden.Reset();
        }

        private void LateUpdate()
        {
            float step = Application.isPlaying ? Time.deltaTime / _fadeTime : 1;
            if (_occluderBounds == null || _occluderBounds.Length != _occluders.Length) _occluderBounds = Collect(_occluders);
            Resize(ref _houseFade, ref _houseHit, _houses.Length);
            Resize(ref _veilFade, ref _veilHit, _occluderBounds.Length);

            Vector3 eye = _camera ? _camera.transform.position : Vector3.positiveInfinity;
            _hidden.Update(_occluderBounds, eye, _cameraMargin, step);
            if (_hidden.Current < 0) Shader.SetGlobalVector(ShaderIds.SeeThroughHiddenMin, Vector4.zero);
            else
            {
                var b = _hidden.Bounds;
                Shader.SetGlobalVector(ShaderIds.SeeThroughHiddenMin, new Vector4(b.min.x, b.min.y, b.min.z, _hidden.Fade));
                Shader.SetGlobalVector(ShaderIds.SeeThroughHiddenMax, b.max);
            }

            Array.Clear(_houseHit, 0, _houseHit.Length);
            Array.Clear(_veilHit, 0, _veilHit.Length);
            Mark(transform.position + _offset, eye);
            foreach (var actor in _actors)
                if (actor && actor.gameObject.activeInHierarchy && OnScreen(actor.position)) Mark(actor.position, eye);

            bool any = WriteHouses(step);
            WriteVeils(step);
            Shader.SetGlobalFloat(ShaderIds.SeeThroughActive, any ? 1 : 0);
        }

        // 记下目标所在的可穿过房屋与视线穿过的前景房屋
        private void Mark(Vector3 point, Vector3 eye)
        {
            for (int i = 0; i < _houses.Length; i++)
                if (Inside(_houses[i], point)) _houseHit[i] = true;
            if (_camera == null) return;
            Vector3 right = _camera.transform.right * _veilRadius, up = _camera.transform.up * _veilRadius;
            Sight(eye, point);
            if (_veilRadius <= 0) return;
            Sight(eye, point + right);
            Sight(eye, point - right);
            Sight(eye, point + up);
            Sight(eye, point - up);
        }

        private void Sight(Vector3 eye, Vector3 point)
        {
            var ray = new Ray(eye, point - eye);
            float length = Vector3.Distance(eye, point);
            for (int i = 0; i < _occluderBounds.Length; i++)
                if (_occluderBounds[i].size != Vector3.zero && _occluderBounds[i].IntersectRay(ray, out float hit) && hit < length)
                    _veilHit[i] = true;
        }

        // 画面外的老师、NPC 不参与，以免视线穿过无关的房屋
        private bool OnScreen(Vector3 point)
        {
            if (!_camera) return false;
            var v = _camera.WorldToViewportPoint(point);
            return v.z > 0 && v.x >= 0 && v.x <= 1 && v.y >= 0 && v.y <= 1;
        }

        private static bool Inside(HouseVolume house, Vector3 point)
        {
            var b = house.Interior;
            if (b.size == Vector3.zero || point.x < b.min.x || point.x > b.max.x || point.z < b.min.z || point.z > b.max.z || point.y < b.min.y)
                return false;
            if (point.y <= b.max.y) return true;
            if (house.WalkableRoof != null)
                foreach (var span in house.WalkableRoof)
                    if (point.x >= span.x && point.x <= span.y) return false;
            return true;
        }

        // 半透明的可穿过房屋：按渐变程度取前 MaxHouses 栋写入（x 范围、不透的最下面一排顶部高度、透明程度）
        private bool WriteHouses(float step)
        {
            for (int i = 0; i < MaxHouses; i++) _houseSlots[i] = Vector4.zero;
            bool any = false;
            for (int i = 0; i < _houses.Length; i++)
            {
                _houseFade[i] = Mathf.MoveTowards(_houseFade[i], _houseHit[i] ? 1 : 0, step);
                if (_houseFade[i] <= 0) continue;
                var b = _houses[i].Interior;
                any |= Insert(_houseSlots, null, new Vector4(b.min.x, b.max.x, b.min.y + _solidBase, (1 - _opacity) * _houseFade[i]), default);
            }
            Shader.SetGlobalVectorArray(ShaderIds.SeeThroughHouses, _houseSlots);
            return any;
        }

        // 视线穿过的前景房屋：按渐变程度取前 MaxVeils 栋写入
        private void WriteVeils(float step)
        {
            for (int i = 0; i < MaxVeils; i++) _veilMin[i] = _veilMax[i] = Vector4.zero;
            for (int i = 0; i < _occluderBounds.Length; i++)
            {
                _veilFade[i] = Mathf.MoveTowards(_veilFade[i], _veilHit[i] ? 1 : 0, step);
                if (_veilFade[i] <= 0) continue;
                var b = _occluderBounds[i];
                Insert(_veilMin, _veilMax, new Vector4(b.min.x, b.min.y, b.min.z, _veilFade[i]), b.max);
            }
            Shader.SetGlobalVectorArray(ShaderIds.SeeThroughVeilMin, _veilMin);
            Shader.SetGlobalVectorArray(ShaderIds.SeeThroughVeilMax, _veilMax);
            Shader.SetGlobalVector(ShaderIds.SeeThroughVeilParams, new Vector4(_veilOpacity, _veilSolidBase, 0, 0));
        }

        // 按 w 从大到小插入；放不下时丢弃 w 最小的
        private static bool Insert(Vector4[] slots, Vector4[] pair, Vector4 value, Vector4 pairValue)
        {
            int slot = 0;
            while (slot < slots.Length && slots[slot].w >= value.w) slot++;
            if (slot == slots.Length) return false;
            for (int j = slots.Length - 1; j > slot; j--)
            {
                slots[j] = slots[j - 1];
                if (pair != null) pair[j] = pair[j - 1];
            }
            slots[slot] = value;
            if (pair != null) pair[slot] = pairValue;
            return true;
        }

        private static void Resize(ref float[] fade, ref bool[] hit, int length)
        {
            if (fade.Length == length) return;
            fade = new float[length];
            hit = new bool[length];
        }

        private void OnDisable()
        {
            for (int i = 0; i < MaxHouses; i++) _houseSlots[i] = Vector4.zero;
            for (int i = 0; i < MaxVeils; i++) _veilMin[i] = _veilMax[i] = Vector4.zero;
            Shader.SetGlobalVectorArray(ShaderIds.SeeThroughHouses, _houseSlots);
            Shader.SetGlobalVectorArray(ShaderIds.SeeThroughVeilMin, _veilMin);
            Shader.SetGlobalVectorArray(ShaderIds.SeeThroughVeilMax, _veilMax);
            Shader.SetGlobalVector(ShaderIds.SeeThroughHiddenMin, Vector4.zero);
            Shader.SetGlobalFloat(ShaderIds.SeeThroughActive, 0);
            Array.Clear(_houseFade, 0, _houseFade.Length);
            Array.Clear(_veilFade, 0, _veilFade.Length);
            _hidden.Reset();
        }

        // 各房屋其下全部渲染器的包围盒
        private static Bounds[] Collect(Transform[] roots)
        {
            var result = new Bounds[roots.Length];
            for (int i = 0; i < roots.Length; i++)
            {
                if (!roots[i]) continue;
                bool first = true;
                foreach (var r in roots[i].GetComponentsInChildren<Renderer>())
                {
                    if (first) result[i] = r.bounds;
                    else result[i].Encapsulate(r.bounds);
                    first = false;
                }
            }
            return result;
        }

        // 一组房屋中包含某点的那栋，及其渐入渐出程度；离开后保留原房屋直至完全淡出
        private sealed class Region
        {
            private Bounds[] _bounds;
            public int Current { get; private set; } = -1;
            public float Fade { get; private set; }
            public Bounds Bounds => _bounds[Current];

            public void Reset()
            {
                _bounds = null;
                Current = -1;
                Fade = 0;
            }

            public void Update(Bounds[] bounds, Vector3 point, float margin, float step)
            {
                _bounds = bounds;
                int inside = -1;
                for (int i = 0; i < _bounds.Length && inside < 0; i++)
                {
                    var b = _bounds[i];
                    b.Expand(margin * 2);
                    if (_bounds[i].size != Vector3.zero && b.Contains(point)) inside = i;
                }
                if (inside >= 0 && inside != Current)
                {
                    Current = inside;
                    Fade = 0;
                }
                Fade = Mathf.MoveTowards(Fade, inside >= 0 ? 1 : 0, step);
                if (Fade <= 0) Current = -1;
            }
        }
    }
}
