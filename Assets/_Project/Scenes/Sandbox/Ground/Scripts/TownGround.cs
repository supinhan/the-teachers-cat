using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;
using Debug = UnityEngine.Debug;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 地面试验：在 GroundGrid 范围内生成小镇布局（TownLayout），按像素画出地面贴图（GroundPainter），
    /// 铺在一块与网格同大的面片上；房子用方块占位（门为黄色窄条），部分门旁挂灯笼并放点光源。地面与房子为受光材质，主光源为场景中的 [Lighting]/Sun。
    /// 房子投在地面上的影子按 Bake 时的太阳方向逐像素烘焙（地面不接收实时阴影），门灯实时计算；烘焙阴影与闪点遮罩以 _AuxMap 传给地面材质。
    /// 勾选按章节生成时，第 1 章的建筑沿游戏平面排成一排（墙高取自关卡），游戏平面画成一条红线。
    /// 进入运行时自动生成；编辑模式下可在组件菜单中选 Bake。
    /// 运行时：R 换种子，G 网格线，H 显示 / 隐藏房子，L 开关门灯，P 显示 / 隐藏游戏平面。仅用于 Sandbox，直接读取键盘属规范允许的例外。
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class TownGround : MonoBehaviour
    {
        [SerializeField] private GroundGrid _grid;
        [SerializeField, Tooltip("美术完好地砖 03 / 04（5 倍放大的原图）")] private Texture2D _tile03;
        [SerializeField] private Texture2D _tile04;
        [SerializeField, Tooltip("房子地块铺的单块砖（32 px/m 原尺寸）；为空时画暗泥土")] private Texture2D _floorBrick;
        [SerializeField] private int _seed = 3;
        [SerializeField] private GroundStyle _style = GroundStyle.Default;
        [SerializeField, Tooltip("随机房子的墙高范围（米），与第 1 章建筑一致")] private Vector2 _houseHeight = new(6f, 20f);

        [Header("游戏平面")]
        [SerializeField, Tooltip("按第 1 章建筑生成游戏平面上的那一排房子")] private bool _followChapter = true;
        [SerializeField, Tooltip("游戏平面的基准 z（格），实际在 ±2 格内浮动")] private int _planeZ = 50;
        [SerializeField] private Color _planeColor = new(.95f, .2f, .15f);

        [Header("门灯")]
        [SerializeField, Range(0, 1), Tooltip("挂门灯的房子比例")] private float _lampChance = .3f;
        [SerializeField] private Color _lampColor = new(1f, .72f, .42f);
        [SerializeField, Min(0)] private float _lampIntensity = 2f;
        [SerializeField, Min(.5f)] private float _lampRange = 5f;
        [SerializeField, Min(0)] private float _lampHeight = 2.1f;

        [Header("阴影与闪点")]
        [SerializeField, Tooltip("主光源；为空时用 RenderSettings.sun。地面阴影按 Bake 时的方向烘焙")] private Light _sun;
        [SerializeField, Tooltip("地面着色器完成前，把烘焙阴影直接乘进地面颜色")] private bool _shadowInAlbedo = true;
        [SerializeField] private Color _shadowTint = new(.52f, .56f, .7f);
        [SerializeField, Tooltip("把闪点占位画成白点，便于检查分布")] private bool _previewSparkles;

        private const float Lift = .001f;
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int AuxMap = Shader.PropertyToID("_AuxMap");   // R 烘焙阴影（1 受光），G 闪点遮罩，供地面着色器使用

        private Mesh _quad;
        private Texture2D _texture;
        private Texture2D _aux;
        private float[] _heights;
        private bool[] _hasLamp;
        private GameObject _houses;
        private GameObject _lamps;
        private GameObject _plane;
        private readonly List<Object> _owned = new();
        private TownLayout _town;
        private float _roadLoss;
        private long _bakeMs;
        private int _lampCount;

        private void Start()
        {
            if (Application.isPlaying) Bake();
        }

        private void OnDestroy() => Release();

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.rKey.wasPressedThisFrame)
            {
                _seed = Random.Range(1, 100000);
                Bake();
            }
            if (keyboard.gKey.wasPressedThisFrame && _grid) _grid.ShowLines = !_grid.ShowLines;
            if (keyboard.hKey.wasPressedThisFrame && _houses) _houses.SetActive(!_houses.activeSelf);
            if (keyboard.lKey.wasPressedThisFrame && _lamps) _lamps.SetActive(!_lamps.activeSelf);
            if (keyboard.pKey.wasPressedThisFrame && _plane) _plane.SetActive(!_plane.activeSelf);
        }

        [ContextMenu("Bake")]
        public void Bake()
        {
            if (!_grid || !_tile03 || !_tile04) return;
            Release();
            var watch = Stopwatch.StartNew();
            _town = TownLayout.Generate(_grid.Width, _grid.Depth, _seed, _followChapter ? ChapterPlane.Ch01 : null, _planeZ);
            var random = new System.Random(_seed);
            _heights = new float[_town.Houses.Count];
            _hasLamp = new bool[_town.Houses.Count];
            for (int k = 0; k < _heights.Length; k++)
            {
                _hasLamp[k] = random.NextDouble() < _lampChance;
                float height = Mathf.Lerp(_houseHeight.x, _houseHeight.y, (float)random.NextDouble());
                _heights[k] = _town.Houses[k].Height > 0 ? _town.Houses[k].Height : height;
            }
            var sun = _sun ? _sun : RenderSettings.sun;
            Vector3 toSun = -(sun ? sun.transform.forward : Quaternion.Euler(50, -35, 0) * Vector3.forward);
            Color32[] floor = _floorBrick ? ReadTile(_floorBrick, 1) : null;
            var image = GroundPainter.Paint(_town, ReadTile(_tile03), ReadTile(_tile04), _seed, _style, _heights, toSun,
                floor, _floorBrick ? _floorBrick.width : 0);
            _roadLoss = image.RoadLoss;

            var albedo = image.Albedo;
            var aux = new byte[albedo.Length * 2];
            Color32 tint = _shadowTint;
            for (int i = 0; i < albedo.Length; i++)
            {
                aux[i * 2] = image.Shadow[i];
                aux[i * 2 + 1] = image.Sparkle[i];
                if (_shadowInAlbedo && image.Shadow[i] == 0)
                    albedo[i] = new Color32((byte)(albedo[i].r * tint.r / 255), (byte)(albedo[i].g * tint.g / 255), (byte)(albedo[i].b * tint.b / 255), 255);
                if (_previewSparkles && image.Sparkle[i] != 0) albedo[i] = new Color32(255, 255, 255, 255);
            }
            _texture = Own(NewTexture("TownGround", image.Width, image.Height, TextureFormat.RGBA32));
            _texture.SetPixels32(albedo);
            _texture.Apply(false, true);
            _aux = Own(NewTexture("TownGroundAux", image.Width, image.Height, TextureFormat.RG16));
            _aux.SetPixelData(aux, 0);
            _aux.Apply(false, true);

            BuildQuad(_town.Width * _grid.CellSize, _town.Depth * _grid.CellSize);
            var renderer = GetComponent<MeshRenderer>();
            renderer.receiveShadows = false;   // 房子的影子已烘焙进地面；点光源仍实时计算
            var block = new MaterialPropertyBlock();
            block.SetTexture(BaseMap, _texture);
            block.SetTexture(AuxMap, _aux);
            renderer.SetPropertyBlock(block);
            BuildHouses();
            BuildPlane();
            _bakeMs = watch.ElapsedMilliseconds;
            Debug.Log($"TownGround seed {_seed}: {_town.Houses.Count} houses, road loss {_roadLoss:P0}, {_bakeMs} ms");
        }

        private static Texture2D NewTexture(string name, int w, int h, TextureFormat format) =>
            new(w, h, format, false, format != TextureFormat.RGBA32)
            {
                name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
            };

        private const int Upscale = 5;

        // 读取原图每个美术像素的中心，得到自下而上的颜色：地砖为 5 倍放大的原图（160×160 得到 32×32），建筑贴图已是 32 px/m 原尺寸（upscale 为 1）
        private Color32[] ReadTile(Texture2D source, int upscale = Upscale)
        {
            var rt = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(source, rt);
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            var copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            copy.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            var all = copy.GetPixels32();
            DestroyImmediate(copy);

            int w = source.width / upscale, h = source.height / upscale, offset = upscale / 2;
            var result = new Color32[w * h];
            for (int v = 0; v < h; v++)
            for (int u = 0; u < w; u++)
                result[v * w + u] = all[(v * upscale + offset) * source.width + u * upscale + offset];
            return result;
        }

        private void BuildQuad(float width, float depth)
        {
            _quad = Own(new Mesh { name = "TownGround", hideFlags = HideFlags.DontSave });
            _quad.vertices = new[]
            {
                new Vector3(0, Lift, 0), new Vector3(0, Lift, depth), new Vector3(width, Lift, depth), new Vector3(width, Lift, 0),
            };
            _quad.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            _quad.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            _quad.tangents = new[] { new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1) };
            _quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            _quad.RecalculateBounds();
            GetComponent<MeshFilter>().sharedMesh = _quad;
        }

        // 房子：所有方块合成一个 Mesh；子网格 0 为房体，1 为门
        private void BuildHouses()
        {
            float c = _grid.CellSize;
            var vertices = new List<Vector3>();
            var walls = new List<int>();
            var doors = new List<int>();
            var lanterns = new List<int>();
            var lampPositions = new List<Vector3>();
            for (int k = 0; k < _town.Houses.Count; k++)
            {
                var house = _town.Houses[k];
                bool lamp = _hasLamp[k];
                float height = _heights[k];
                var r = house.Rect;
                AddBox(vertices, walls, new Vector3(r.x * c, 0, r.y * c), new Vector3(r.xMax * c, height, r.yMax * c));
                // 门：贴在门所在的墙面外侧，宽 0.8 米、高 1.9 米、厚 0.06 米
                Vector3 center = new((house.Door.x + .5f) * c, 0, (house.Door.y + .5f) * c);
                const float half = .4f, thick = .06f, tall = 1.9f;
                switch (house.Facing)
                {
                    case Facing.South: AddBox(vertices, doors, new Vector3(center.x - half, 0, r.y * c - thick), new Vector3(center.x + half, tall, r.y * c)); break;
                    case Facing.North: AddBox(vertices, doors, new Vector3(center.x - half, 0, r.yMax * c), new Vector3(center.x + half, tall, r.yMax * c + thick)); break;
                    case Facing.West: AddBox(vertices, doors, new Vector3(r.x * c - thick, 0, center.z - half), new Vector3(r.x * c, tall, center.z + half)); break;
                    default: AddBox(vertices, doors, new Vector3(r.xMax * c, 0, center.z - half), new Vector3(r.xMax * c + thick, tall, center.z + half)); break;
                }
                if (!lamp) continue;
                // 门灯：门旁 0.6 米、离墙 0.25 米的小灯笼（0.2 米见方），点光源放在灯笼处
                Vector3 outward = house.Facing switch
                {
                    Facing.South => Vector3.back, Facing.North => Vector3.forward, Facing.West => Vector3.left, _ => Vector3.right,
                };
                Vector3 along = new(outward.z, 0, -outward.x);
                Vector3 wall = house.Facing switch
                {
                    Facing.South => new Vector3(center.x, 0, r.y * c), Facing.North => new Vector3(center.x, 0, r.yMax * c),
                    Facing.West => new Vector3(r.x * c, 0, center.z), _ => new Vector3(r.xMax * c, 0, center.z),
                };
                Vector3 lampPos = wall + along * .6f + outward * .25f + Vector3.up * _lampHeight;
                AddBox(vertices, lanterns, lampPos - Vector3.one * .1f, lampPos + Vector3.one * .1f);
                lampPositions.Add(lampPos);
            }

            var mesh = Own(new Mesh { name = "TownHouses", hideFlags = HideFlags.DontSave, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 });
            mesh.SetVertices(vertices);
            mesh.subMeshCount = 3;
            mesh.SetTriangles(walls, 0);
            mesh.SetTriangles(doors, 1);
            mesh.SetTriangles(lanterns, 2);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            _houses = Own(new GameObject("Houses (generated)") { hideFlags = HideFlags.DontSave });
            _houses.transform.SetParent(transform, false);
            _houses.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = _houses.AddComponent<MeshRenderer>();
            // 太阳的影子已按像素烘焙进地面，房子不再投实时阴影（否则会叠出一层模糊的影子）
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.sharedMaterials = new[] { Lit(new Color(.36f, .23f, .2f)), Lit(new Color(.85f, .72f, .35f)), Glow(_lampColor) };

            // 点光源：不投影，避免几十盏灯的阴影开销
            _lamps = Own(new GameObject("Lamps (generated)") { hideFlags = HideFlags.DontSave });
            _lamps.transform.SetParent(transform, false);
            foreach (var position in lampPositions)
            {
                var go = new GameObject("Lamp") { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(_lamps.transform, false);
                go.transform.position = transform.TransformPoint(position);
                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = _lampColor;
                light.intensity = _lampIntensity;
                light.range = _lampRange;
                light.shadows = LightShadows.None;
            }
            _lampCount = lampPositions.Count;
        }

        // 游戏平面：沿路径每列一段 0.2 米宽的红线，画在最高的屋顶之上，俯视时穿过房子也看得见
        private void BuildPlane()
        {
            float c = _grid.CellSize;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            const float half = .1f;
            float lift = .05f;
            foreach (float height in _heights) lift = Mathf.Max(lift, height + .1f);
            for (int x = 0; x < _town.Width; x++)
            {
                float z0 = _town.PathZ[x];
                if (float.IsNaN(z0)) continue;
                float z1 = x + 1 < _town.Width && !float.IsNaN(_town.PathZ[x + 1]) ? _town.PathZ[x + 1] : z0;
                int i = vertices.Count;
                // 本列中心到下一列中心；z 变化处为斜线
                vertices.Add(new Vector3(x * c, lift, (z0 - half) * c));
                vertices.Add(new Vector3(x * c, lift, (z0 + half) * c));
                vertices.Add(new Vector3((x + 1) * c, lift, (z1 + half) * c));
                vertices.Add(new Vector3((x + 1) * c, lift, (z1 - half) * c));
                triangles.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            if (vertices.Count == 0) return;
            var mesh = Own(new Mesh { name = "GameplayPlane", hideFlags = HideFlags.DontSave });
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            _plane = Own(new GameObject("Gameplay Plane (generated)") { hideFlags = HideFlags.DontSave });
            _plane.transform.SetParent(transform, false);
            _plane.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = _plane.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.sharedMaterial = Glow(_planeColor);
        }

        // 受光的占位材质：不反光、无高光，便于看清光照本身
        private Material Lit(Color color)
        {
            var material = Own(new Material(Shader.Find("Universal Render Pipeline/Lit")) { hideFlags = HideFlags.DontSave });
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0);
            material.SetFloat("_SpecularHighlights", 0);
            material.SetFloat("_EnvironmentReflections", 0);
            material.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            return material;
        }

        private Material Glow(Color color)
        {
            var material = Own(new Material(Shader.Find("Universal Render Pipeline/Unlit")) { hideFlags = HideFlags.DontSave });
            material.SetColor("_BaseColor", color);
            return material;
        }

        private static void AddBox(List<Vector3> v, List<int> t, Vector3 min, Vector3 max)
        {
            // 每面独立 4 个顶点，法线朝外
            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
            }
            Vector3 p000 = min, p111 = max;
            Vector3 p100 = new(max.x, min.y, min.z), p010 = new(min.x, max.y, min.z), p001 = new(min.x, min.y, max.z);
            Vector3 p110 = new(max.x, max.y, min.z), p101 = new(max.x, min.y, max.z), p011 = new(min.x, max.y, max.z);
            Face(p010, p011, p111, p110);   // 顶
            Face(p000, p010, p110, p100);   // −Z
            Face(p101, p111, p011, p001);   // +Z
            Face(p001, p011, p010, p000);   // −X
            Face(p100, p110, p111, p101);   // +X
        }

        private T Own<T>(T obj) where T : Object
        {
            _owned.Add(obj);
            return obj;
        }

        private void Release()
        {
            foreach (var obj in _owned)
                if (obj) DestroyImmediate(obj);
            _owned.Clear();
            _houses = null;
            _lamps = null;
            _plane = null;
            var filter = GetComponent<MeshFilter>();
            if (filter) filter.sharedMesh = null;
        }

        private void OnGUI()
        {
            if (_town == null) return;
            GUI.Label(new Rect(10, 10, 1000, 24),
                $"种子 {_seed}    房子 {_town.Houses.Count}    砖路缺失 {_roadLoss:P0}    门灯 {_lampCount}    生成 {_bakeMs} ms    R 换种子  G 网格线  H 房子  L 门灯  P 游戏平面");
        }
    }
}
