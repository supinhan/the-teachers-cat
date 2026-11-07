using System;
using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 遮挡透视：挂在猫上，每帧把透视目标（猫与当前显示在画面内的老师、NPC）所在的房屋、镜头所在的房屋与挡住目标的房屋写入全局着色参数。
    /// 目标进入某栋可穿过的房屋后，该栋正面墙与屋顶（HD2D/Graybox 勾选 See Through）最下面一排以上逐渐变为半透明，离开后恢复：
    /// 屋顶以下的室内算进入；高于屋顶时，所在那一列屋顶不可踩才算（站在可踩的屋顶上不算）。
    /// 镜头进入某栋游戏平面前方的房屋（HD2D/GrayboxOccluder）时，该栋逐渐消失；
    /// 镜头到目标的视线穿过的前景房屋（最多 128 栋；视线取目标本身与周围 _veilRadius 米的四点，范围越大越多房子跟着透）离地若干米以上整面逐渐变为半透明。
    /// 设了 _veilScreenMargin 时（第 2 章），前景房屋只要有一部分在画面左右各留出这个比例之内的范围里就半透明，只露在画面两边那一条里才不透明。
    /// 可穿过的窗口、门口（_openings）：目标进了这栋屋后，镜头和洞口之间的墙也半透明；站上窗口的平台（门槛）也算进屋，挡在镜头和平台之间的墙和这面侧墙外面挂的水管、隅石同时半透明。停用时关闭效果。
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
            [Tooltip("目标在这个范围里才算进屋（世界坐标）；大小为 0 时用室内范围")] public Bounds Enter;
            [Tooltip("屋顶可踩的 x 区间（世界坐标，x 起点、y 终点）")] public Vector2[] WalkableRoof;
        }

        /// <summary>房屋侧墙上可穿过的洞口，由场景生成工具写入。</summary>
        [Serializable]
        public struct Opening
        {
            [Tooltip("透视范围（世界坐标）：洞口连同里面一段，目标进屋后镜头和它之间的墙透")] public Bounds Box;
            [Tooltip("门槛（世界坐标）：窗口内外的平台一带，目标在这里算进了屋；门口没有，大小为 0")] public Bounds Sill;
            [Tooltip("窗口平台上目标站的范围（世界坐标）：目标在门槛上时，镜头和它之间的墙透")] public Bounds Stand;
            [Tooltip("这面侧墙外面挂的东西（水管、隅石）占的范围（世界坐标）：目标在门槛上时范围里的片元透")] public Bounds[] Mounted;
            [Tooltip("所属房屋在 _houses 里的序号；负数表示不属于任何房屋（只让 Mounted 透）")] public int House;
        }

        private const int MaxHouses = 4, MaxVeils = 128, MaxOpenings = 8;   // MaxVeils、MaxOpenings 与 HD2D_SeeThrough.hlsl 一致；第 2 章画面里同时透明的前景房屋可上百栋（_veilScreenMargin），16 栋时多出的被丢掉、保持不透明

        [SerializeField, Tooltip("猫判断所在房屋与视线时取的点相对本物体的偏移（米），取猫身体中心")] private Vector3 _offset = new(0, .45f, 0);
        [SerializeField, Tooltip("同样参与透视的老师与 NPC（取其位置，只在显示时参与）")] private Transform[] _actors = new Transform[0];

        /// <summary>老师与 NPC（LocalLightBake 只点亮它们和猫附近的实时光源）。</summary>
        public System.Collections.Generic.IReadOnlyList<Transform> Actors => _actors;
        [SerializeField, Tooltip("猫可穿过的房屋")] private HouseVolume[] _houses = new HouseVolume[0];
        [SerializeField, Tooltip("可穿过的窗口、门口")] private Opening[] _openings = new Opening[0];
        [SerializeField, Min(0f), Tooltip("正面墙最下面不透的一排的高度（米）")] private float _solidBase = 1f;
        [SerializeField, Range(0f, 1f), Tooltip("目标在房屋内时正面墙与屋顶的不透明度")] private float _opacity = .2f;
        [SerializeField, Min(0f), Tooltip("正面墙透的范围比室内左右各宽多少（米）：立面盖住侧墙的那一段也透")] private float _frontMargin;
        [SerializeField, Tooltip("渲染画面的镜头")] private Camera _camera;
        [SerializeField, Tooltip("游戏平面前方的房屋，镜头进入时消失")] private Transform[] _occluders = new Transform[0];
        [SerializeField, Min(0f), Tooltip("镜头离房屋外表面多近（米）就算进入")] private float _cameraMargin = .5f;
        [SerializeField, Range(0f, 1f), Tooltip("挡住目标的前景房屋整面的不透明度")] private float _veilOpacity = .25f;
        [SerializeField, Min(0f), Tooltip("挡住目标的前景房屋离地多高（米）以下保持不透明")] private float _veilSolidBase = 1f;
        [SerializeField, Min(0f), Tooltip("透视范围：除了到目标本身，再到目标周围这么远（米，沿镜头的左右与上下）的四点各取一条视线，穿过的前景房屋都半透明；0 为只看目标本身")] private float _veilRadius;
        [SerializeField, Range(0f, .5f), Tooltip("前景房屋离画面左右边缘只剩这个比例（画面宽度）以内才不透明，比这更靠里的一律半透明；0 为只看视线")] private float _veilScreenMargin;
        [SerializeField, Min(.01f), Tooltip("透明度渐变的时长（秒）")] private float _fadeTime = .2f;

        private readonly Region _hidden = new();
        private readonly Vector4[] _houseSlots = new Vector4[MaxHouses];
        private readonly Vector4[] _veilMin = new Vector4[MaxVeils], _veilMax = new Vector4[MaxVeils];
        private readonly Vector4[] _openingMin = new Vector4[MaxOpenings], _openingMax = new Vector4[MaxOpenings];
        private float[] _houseFade = new float[0], _veilFade = new float[0];
        private bool[] _houseHit = new bool[0], _veilHit = new bool[0];
        private float[] _sillFade = new float[0];
        private bool[] _sillHit = new bool[0];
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
            Resize(ref _sillFade, ref _sillHit, _openings.Length);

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
            Array.Clear(_sillHit, 0, _sillHit.Length);
            Mark(transform.position + _offset, eye);
            foreach (var actor in _actors)
                if (actor && actor.gameObject.activeInHierarchy && OnScreen(actor.position)) Mark(actor.position, eye);
            if (_veilScreenMargin > 0 && _camera)
                for (int i = 0; i < _occluderBounds.Length; i++)
                    if (_occluderBounds[i].size != Vector3.zero && InScreenBand(_camera, _occluderBounds[i], _veilScreenMargin)) _veilHit[i] = true;

            bool any = WriteHouses(step);
            WriteOpenings(step);
            WriteVeils(step);
            Shader.SetGlobalFloat(ShaderIds.SeeThroughActive, any ? 1 : 0);
        }

        // 记下目标所在的可穿过房屋与视线穿过的前景房屋
        private void Mark(Vector3 point, Vector3 eye)
        {
            for (int i = 0; i < _houses.Length; i++)
                if (Inside(_houses[i], point)) _houseHit[i] = true;
            for (int i = 0; i < _openings.Length; i++)
            {
                if (_openings[i].Sill.size == Vector3.zero || !_openings[i].Sill.Contains(point)) continue;
                _sillHit[i] = true;
                if (_openings[i].House >= 0 && _openings[i].House < _houseHit.Length) _houseHit[_openings[i].House] = true;
            }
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

        private bool OnScreen(Bounds box)
        {
            if (!_camera) return false;
            float left = float.MaxValue, right = float.MinValue, bottom = float.MaxValue, up = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3(i % 2 == 0 ? box.min.x : box.max.x, i / 2 % 2 == 0 ? box.min.y : box.max.y, i / 4 == 0 ? box.min.z : box.max.z);
                var v = _camera.WorldToViewportPoint(corner);
                if (v.z <= 0) return false;
                left = Mathf.Min(left, v.x);
                right = Mathf.Max(right, v.x);
                bottom = Mathf.Min(bottom, v.y);
                up = Mathf.Max(up, v.y);
            }
            return right >= 0 && left <= 1 && up >= 0 && bottom <= 1;
        }

        /// <summary>范围有一部分落在画面上、并且伸进了左右各留出 margin 之内的那一段。镜头身后的角按它在左边还是右边算到无穷远，跨过镜头的房子也算得对。</summary>
        public static bool InScreenBand(Camera camera, Bounds box, float margin)
        {
            float tanY = Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad), tanX = tanY * camera.aspect;
            float left = float.MaxValue, right = float.MinValue, bottom = float.MaxValue, top = float.MinValue;
            bool ahead = false;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3(i % 2 == 0 ? box.min.x : box.max.x, i / 2 % 2 == 0 ? box.min.y : box.max.y, i / 4 == 0 ? box.min.z : box.max.z);
                var p = camera.transform.InverseTransformPoint(corner);
                bool front = p.z > .1f;
                ahead |= front;
                float x = front ? .5f + .5f * p.x / (p.z * tanX) : p.x < 0 ? float.NegativeInfinity : float.PositiveInfinity;
                float y = front ? .5f + .5f * p.y / (p.z * tanY) : p.y < 0 ? float.NegativeInfinity : float.PositiveInfinity;
                left = Mathf.Min(left, x);
                right = Mathf.Max(right, x);
                bottom = Mathf.Min(bottom, y);
                top = Mathf.Max(top, y);
            }
            return ahead && right >= margin && left <= 1 - margin && top >= 0 && bottom <= 1;
        }

        private static bool Inside(HouseVolume house, Vector3 point)
        {
            var b = house.Enter.size != Vector3.zero ? house.Enter : house.Interior;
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
                any |= Insert(_houseSlots, null, new Vector4(b.min.x - _frontMargin, b.max.x + _frontMargin, b.min.y + _solidBase, (1 - _opacity) * _houseFade[i]), default);
            }
            Shader.SetGlobalVectorArray(ShaderIds.SeeThroughHouses, _houseSlots);
            return any;
        }

        // 目标所在房屋的洞口和目标脚下的窗口平台：挡在镜头和它们之间的片元透，淡入淡出跟着房屋和门槛。在 WriteHouses 之后调用，它们透的时候房屋一定也在透
        private void WriteOpenings(float step)
        {
            int count = 0;
            void Add(Bounds box, float fade, float inside)
            {
                if (count == MaxOpenings) return;
                _openingMin[count] = new Vector4(box.min.x, box.min.y, box.min.z, (1 - _opacity) * fade);
                _openingMax[count] = new Vector4(box.max.x, box.max.y, box.max.z, inside);
                count++;
            }
            for (int i = 0; i < _openings.Length; i++)
            {
                _sillFade[i] = Mathf.MoveTowards(_sillFade[i], _sillHit[i] ? 1 : 0, step);
                if (_sillFade[i] <= 0) continue;
                if (_openings[i].Stand.size != Vector3.zero) Add(_openings[i].Stand, _sillFade[i], 0);
                if (_openings[i].Mounted == null) continue;
                foreach (var mounted in _openings[i].Mounted) Add(mounted, _sillFade[i], 1);
            }
            foreach (var opening in _openings)
                if (opening.House >= 0 && opening.House < _houseFade.Length && _houseFade[opening.House] > 0 && OnScreen(opening.Box))
                    Add(opening.Box, _houseFade[opening.House], 0);
            Shader.SetGlobalFloat(ShaderIds.SeeThroughOpeningCount, count);
            if (count == 0) return;
            Shader.SetGlobalVectorArray(ShaderIds.SeeThroughOpeningMin, _openingMin);
            Shader.SetGlobalVectorArray(ShaderIds.SeeThroughOpeningMax, _openingMax);
        }

        // 视线穿过的前景房屋：按渐变程度取前 MaxVeils 栋写入
        private void WriteVeils(float step)
        {
            for (int i = 0; i < MaxVeils; i++) _veilMin[i] = _veilMax[i] = Vector4.zero;
            bool any = _hidden.Current >= 0;
            for (int i = 0; i < _occluderBounds.Length; i++)
            {
                _veilFade[i] = Mathf.MoveTowards(_veilFade[i], _veilHit[i] ? 1 : 0, step);
                if (_veilFade[i] <= 0) continue;
                any = true;
                var b = _occluderBounds[i];
                Insert(_veilMin, _veilMax, new Vector4(b.min.x, b.min.y, b.min.z, _veilFade[i]), b.max);
            }
            Shader.SetGlobalVectorArray(ShaderIds.SeeThroughVeilMin, _veilMin);
            Shader.SetGlobalVectorArray(ShaderIds.SeeThroughVeilMax, _veilMax);
            Shader.SetGlobalVector(ShaderIds.SeeThroughVeilParams, new Vector4(_veilOpacity, _veilSolidBase, 0, 0));
            Shader.SetGlobalFloat(ShaderIds.SeeThroughVeilActive, any ? 1 : 0);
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
            Shader.SetGlobalFloat(ShaderIds.SeeThroughOpeningCount, 0);
            Shader.SetGlobalFloat(ShaderIds.SeeThroughActive, 0);
            Shader.SetGlobalFloat(ShaderIds.SeeThroughVeilActive, 0);
            Array.Clear(_houseFade, 0, _houseFade.Length);
            Array.Clear(_veilFade, 0, _veilFade.Length);
            Array.Clear(_sillFade, 0, _sillFade.Length);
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
