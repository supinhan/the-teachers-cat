using System;
using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 分层像素体积雾的场景参数：在玩法纵深内放若干与玩法平面平行的雾层（固定 z），每层按世界坐标的像素格（默认 32 px/m）计算雾，
    /// 浓度分档并以有序抖动过渡，流动按整格、低帧率推进，因此雾与场景像素同大且不随相机游动。
    /// 光束与贴地高度来自编辑器烘焙的雾层数据（单通道，编码与 StaticShadowBake 相同），随光源转动与地面影子同步扫过。
    /// 渲染由 Renderer 上的 VolumetricFogFeature 完成；场景中同时只应有一个启用的实例。
    /// </summary>
    [ExecuteAlways]
    public sealed class VolumetricFog : MonoBehaviour
    {
        public const int MaxSlices = 8;
        private const int MaxWindow = 2048;     // 单层雾图的最大边长（纹素）
        private const int MaxAtlasRows = 9000;
        private const int WindowMargin = 2;

        [Tooltip("提供光源方向与扫动进度的静态阴影；为空时雾中没有光束")]
        [SerializeField] private StaticShadowBake _shadowBake;
        [Tooltip("各雾层所在的世界 z（米），最多 8 层")]
        [SerializeField] private float[] _slices = { -2.5f, -1.5f, -.5f, .5f, 1.5f, 3f, 5.5f, 9f };
        [Tooltip("雾的像素密度")]
        [SerializeField, Range(8, 64)] private int _texelsPerMeter = 32;
        [Tooltip("光束与贴地高度的烘焙密度；交界处按雾像素抖动")]
        [SerializeField, Range(2, 16)] private int _shaftTexelsPerMeter = 8;

        [Header("浓度")]
        [Tooltip("表面在雾层后面多远（米）才吃满这层雾；0 为一过雾层就吃满，紧贴雾层的墙和凸出的构件会差一整层，显出线来")]
        [SerializeField, Min(0)] private float _depthFade;
        [Tooltip("单层雾的最大不透明度")]
        [SerializeField, Range(0, 1)] private float _opacity = .2f;
        [Tooltip("最远一层的不透明度，中间各层按顺序过渡，越往后越浓；小于 0 时各层相同")]
        [SerializeField, Range(-1, 1)] private float _farOpacity = -1;
        [Tooltip("浓度分档数")]
        [SerializeField, Range(2, 8)] private int _levels = 4;
        [Tooltip("离地面多高时雾完全消失（米）")]
        [SerializeField, Range(.25f, 8)] private float _heightFalloff = 3f;
        [Tooltip("雾团大小（米）")]
        [SerializeField, Min(.5f)] private float _noiseScale = 6f;
        [Tooltip("雾团起伏强度：0 为均匀，1 为成团")]
        [SerializeField, Range(0, 1)] private float _noiseStrength = .8f;

        [Header("流动")]
        [Tooltip("风速（米/秒）")]
        [SerializeField] private Vector2 _wind = new(.4f, 0);
        [Tooltip("流动的步进帧率；每步整格移动")]
        [SerializeField, Range(1, 30)] private float _frameRate = 10;

        [Header("颜色（由天空控制器每帧写入）")]
        [SerializeField] private Color _litColor = new(.85f, .78f, .72f, 1);
        [SerializeField] private Color _shadowColor = new(.42f, .42f, .5f, 1);
        [Tooltip("朝光源看时雾的增亮程度")]
        [SerializeField, Range(0, .9f)] private float _forwardScatter = .25f;

        [Header("不烘焙")]
        [Tooltip("大于 0 时不烘焙光束，雾的高度按世界 y 淡出，到这个高度（米）完全消失：用于远处整片街区的雾")]
        [SerializeField, Min(0)] private float _worldHeightFalloff;
        [Tooltip("最近一层下沿离地的高度（米），往后逐层降低，最远一层贴地；只在不烘焙时生效")]
        [SerializeField, Min(0)] private float _nearLift;
        [Tooltip("离地雾层下沿上下摆动的幅度（米）")]
        [SerializeField, Min(0)] private float _bottomSway = .5f;
        [Tooltip("下沿往上渐变到全浓的高度（米）")]
        [SerializeField, Min(.01f)] private float _bottomFade = 1.5f;

        [Header("烘焙结果（由编辑器写入）")]
        [SerializeField] private Texture2D _shaftAtlas;
        [SerializeField] private Vector2 _bakedOrigin;
        [SerializeField] private Vector2Int _bakedSize;
        [SerializeField] private int _bakedTexelsPerMeter;
        [SerializeField] private float[] _bakedSlices = Array.Empty<float>();
        [SerializeField] private string _bakedHash = "";

        internal static VolumetricFog Active { get; private set; }

        private readonly int[] _order = new int[MaxSlices];
        private readonly RectInt[] _windows = new RectInt[MaxSlices];

        public StaticShadowBake ShadowBake => _shadowBake;
        public int ShaftTexelsPerMeter => _shaftTexelsPerMeter;
        public Texture2D ShaftAtlas => _shaftAtlas;
        public string BakedHash => _bakedHash;
        public bool UsesBake => _worldHeightFalloff <= 0;
        /// <summary>按 z 升序、去掉多余项后的雾层位置（缓存，参数改变时更新）。</summary>
        public float[] Slices => _sorted ??= SortSlices();

        private float[] _sorted;

        private float[] SortSlices()
        {
            int count = Mathf.Min(_slices?.Length ?? 0, MaxSlices);
            var result = new float[count];
            if (count > 0) Array.Copy(_slices, result, count);
            Array.Sort(result);
            return result;
        }

        private Vector3 CurrentToLight
        {
            get
            {
                if (_shadowBake) return _shadowBake.CurrentToLight;
                Light sun = RenderSettings.sun;
                return sun ? -sun.transform.forward : Vector3.up;
            }
        }

        public void SetColors(Color lit, Color shadow)
        {
            _litColor = lit;
            _shadowColor = shadow;
            Shader.SetGlobalColor(ShaderIds.FogLitColor, _litColor);
            Shader.SetGlobalColor(ShaderIds.FogShadowColor, _shadowColor);
        }

        /// <summary>由编辑器烘焙器写入结果。</summary>
        public void SetBakeResult(Texture2D atlas, Vector2 origin, Vector2Int size, int texelsPerMeter, float[] slices, string hash)
        {
            _shaftAtlas = atlas;
            _bakedOrigin = origin;
            _bakedSize = size;
            _bakedTexelsPerMeter = texelsPerMeter;
            _bakedSlices = slices;
            _bakedHash = hash;
            Apply();
        }

        private void OnEnable()
        {
            Active = this;
            Apply();
        }

        private void OnDisable()
        {
            if (Active == this) Active = null;
        }

        private void OnValidate() => Apply();

        private bool BakeMatches(float[] slices)
        {
            if (!UsesBake || !_shaftAtlas || _bakedSlices == null || _bakedSlices.Length != slices.Length || _bakedSize.x <= 0) return false;
            for (int i = 0; i < slices.Length; i++)
                if (Mathf.Abs(_bakedSlices[i] - slices[i]) > 1e-4f) return false;
            return true;
        }

        private void Apply()
        {
            _sorted = SortSlices();
            float[] slices = _sorted;
            bool baked = BakeMatches(slices);
            Shader.SetGlobalVector(ShaderIds.FogParams, new Vector4(_opacity, _levels, _heightFalloff, _texelsPerMeter));
            Shader.SetGlobalVector(ShaderIds.FogNoise, new Vector4(1f / _noiseScale, _noiseStrength, _forwardScatter, _worldHeightFalloff));
            Shader.SetGlobalVector(ShaderIds.FogWind, new Vector4(_wind.x * _texelsPerMeter, _wind.y * _texelsPerMeter, _frameRate, _bottomSway));
            Shader.SetGlobalColor(ShaderIds.FogLitColor, _litColor);
            Shader.SetGlobalColor(ShaderIds.FogShadowColor, _shadowColor);
            Shader.SetGlobalTexture(ShaderIds.FogShaftAtlas, baked ? _shaftAtlas : Texture2D.blackTexture);
            Shader.SetGlobalVector(ShaderIds.FogShaftParams, new Vector4(_bakedOrigin.x, _bakedOrigin.y, _bakedTexelsPerMeter, baked ? 1 : 0));
            Shader.SetGlobalVector(ShaderIds.FogShaftSize, new Vector4(_bakedSize.x, _bakedSize.y, slices.Length, _bottomFade));
            Shader.SetGlobalFloat(ShaderIds.FogDepthFade, _depthFade);
        }

        /// <summary>
        /// 按相机计算本帧各雾层的雾图窗口：窗口为视锥与该层平面的交集，起点对齐世界像素格，各层上下堆叠在一张雾图里。
        /// slices[k] = (窗口起点纹素 x, y, 层 z, 在雾图中的起始行)，bands[k].x = 烘焙数据中的层序号（-1 为未烘焙）；按离相机由近到远排列。
        /// </summary>
        internal bool Layout(Camera camera, Vector4[] slices, Vector4[] bands, out Vector2Int atlasSize, out Vector4 layout, out Vector4 toLight)
        {
            atlasSize = default;
            layout = default;
            toLight = CurrentToLight;
            float[] sorted = Slices;
            bool baked = BakeMatches(sorted);
            float cameraZ = camera.transform.position.z;
            int total = sorted.Length;
            for (int i = 0; i < total; i++) _order[i] = i;
            for (int i = 1; i < total; i++)
                for (int j = i; j > 0 && Mathf.Abs(sorted[_order[j]] - cameraZ) < Mathf.Abs(sorted[_order[j - 1]] - cameraZ); j--)
                    (_order[j], _order[j - 1]) = (_order[j - 1], _order[j]);

            int count = 0, width = 0, rows = 0;
            for (int i = 0; i < total; i++)
            {
                if (!Window(camera, sorted[_order[i]], out RectInt window)) continue;
                int newRows = Mathf.Max(rows, window.height);
                if (newRows * (count + 1) > MaxAtlasRows) break;
                _windows[count] = window;
                _order[count] = _order[i];
                rows = newRows;
                width = Mathf.Max(width, window.width);
                count++;
            }
            for (int k = 0; k < MaxSlices; k++)
            {
                if (k < count)
                {
                    slices[k] = new Vector4(_windows[k].x, _windows[k].y, sorted[_order[k]], k * rows);
                    float depth = total > 1 ? _order[k] / (total - 1f) : 0;
                    bands[k] = new Vector4(baked ? _order[k] : -1, _farOpacity < 0 ? _opacity : Mathf.Lerp(_opacity, _farOpacity, depth), UsesBake ? 0 : _nearLift * (1 - depth), 0);
                }
                else
                {
                    slices[k] = Vector4.zero;
                    bands[k] = new Vector4(-1, 0, 0, 0);
                }
            }
            if (count == 0) return false;
            atlasSize = new Vector2Int((width + 15) / 16 * 16, (rows * count + 15) / 16 * 16);
            layout = new Vector4(count, rows, _texelsPerMeter, 0);
            return true;
        }

        // 视锥四角射线与平面 z 的交点范围，向外对齐到像素格并留出余量；平面不完整地位于相机前方时跳过该层
        private bool Window(Camera camera, float z, out RectInt window)
        {
            window = default;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                Ray ray = camera.ViewportPointToRay(new Vector3(i & 1, i >> 1, 0));
                if (Mathf.Abs(ray.direction.z) < 1e-4f) return false;
                float t = (z - ray.origin.z) / ray.direction.z;
                if (t <= camera.nearClipPlane || t >= camera.farClipPlane) return false;
                Vector3 p = ray.origin + ray.direction * t;
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y);
            }
            int x0 = Mathf.FloorToInt(minX * _texelsPerMeter) - WindowMargin, y0 = Mathf.FloorToInt(minY * _texelsPerMeter) - WindowMargin;
            int x1 = Mathf.CeilToInt(maxX * _texelsPerMeter) + WindowMargin, y1 = Mathf.CeilToInt(maxY * _texelsPerMeter) + WindowMargin;
            if (x1 - x0 > MaxWindow || y1 - y0 > MaxWindow) return false;
            window = new RectInt(x0, y0, x1 - x0, y1 - y0);
            return true;
        }
    }
}
