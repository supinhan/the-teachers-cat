using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using Debug = UnityEngine.Debug;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 第 2 章城镇俯视图：按 Ch02TownLayout 生成地面（Ch02GroundPainter）和占位建筑，并画出猫的路线。
    /// 占位建筑：石屋为灰色方块配低坡屋顶；维多利亚为红褐砖墙、浅色线脚、陡坡石板屋顶、凸窗、门廊，部分有角楼；教堂为米色尖顶。
    /// 猫走在街上、贴着关卡建筑的外立面，只有教堂进入室内。
    /// 路线：红线为猫走的路，每 20 列一个箭头；方块为节点（绿起点、橙触发点、浅蓝为位置推断、白终点）；青色虚线为老师走来的路。
    /// 进入运行时自动生成；编辑模式下可在组件菜单中选 Bake、Export Plan PNG。
    /// 运行时：R 换种子（关卡建筑不变，其余街区重排），G 网格线，H 建筑，L 门灯，P 路线。仅用于 Sandbox，直接读取键盘属规范允许的例外。
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class Ch02TownGround : MonoBehaviour
    {
        [SerializeField] private GroundGrid _grid;
        [SerializeField] private Camera _camera;
        [SerializeField, Tooltip("美术完好地砖 03 / 04（5 倍放大的原图）；第 2 章贴图未交付，先用第 1 章")] private Texture2D _tile03;
        [SerializeField] private Texture2D _tile04;
        [SerializeField, Tooltip("关卡建筑地块铺的单块砖（32 px/m 原尺寸）")] private Texture2D _floorBrick;
        [SerializeField] private int _seed = 3;
        [SerializeField] private GroundStyle _style = GroundStyle.Default;
        [SerializeField, Tooltip("随机石屋的墙高范围（米）")] private Vector2 _stoneHeight = new(6f, 13f);
        [SerializeField, Tooltip("随机维多利亚建筑的墙高范围（米）")] private Vector2 _victorianHeight = new(9f, 18f);

        [Header("路线")]
        [SerializeField, Tooltip("关卡第 0 列的世界 x")] private int _offset = 40;
        [SerializeField, Tooltip("路线的基准 z（格），实际在 ±2 格内浮动")] private int _planeZ = 56;
        [SerializeField] private Color _routeColor = new(.95f, .2f, .15f);
        [SerializeField] private Color _teacherColor = new(.16f, .75f, .86f);

        [Header("门灯")]
        [SerializeField, Range(0, 1)] private float _lampChance = .3f;
        [SerializeField] private Color _lampColor = new(1f, .72f, .42f);
        [SerializeField, Min(0)] private float _lampIntensity = 2f;
        [SerializeField, Min(.5f)] private float _lampRange = 5f;
        [SerializeField, Min(0)] private float _lampHeight = 2.1f;

        [Header("阴影")]
        [SerializeField] private Light _sun;
        [SerializeField] private Color _shadowTint = new(.52f, .56f, .7f);

        private const float Lift = .001f;
        private const int Upscale = 5;
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int AuxMap = Shader.PropertyToID("_AuxMap");

        private Mesh _quad;
        private Texture2D _texture;
        private Texture2D _aux;
        private float[] _heights;
        private bool[] _hasLamp;
        private GameObject _houses;
        private GameObject _lamps;
        private GameObject _route;
        private readonly List<Object> _owned = new();
        private Ch02TownLayout _town;
        private float _roadLoss;
        private long _bakeMs;
        private int _stones, _victorians;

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
            if (keyboard.pKey.wasPressedThisFrame && _route) _route.SetActive(!_route.activeSelf);
        }

        [ContextMenu("Bake")]
        public void Bake()
        {
            if (!_grid || !_tile03 || !_tile04) return;
            Release();
            var watch = Stopwatch.StartNew();
            _town = Ch02TownLayout.Generate(_grid.Width, _grid.Depth, _seed, _offset, _planeZ);
            var random = new System.Random(_seed);
            int count = _town.Houses.Count;
            _heights = new float[count];
            _hasLamp = new bool[count];
            _stones = _victorians = 0;
            for (int k = 0; k < count; k++)
            {
                var house = _town.Houses[k];
                if (house.Style == Ch02Style.Victorian) _victorians++;
                else if (house.Style == Ch02Style.Stone) _stones++;
                _hasLamp[k] = random.NextDouble() < _lampChance;
                var range = house.Style == Ch02Style.Victorian ? _victorianHeight : _stoneHeight;
                float height = Mathf.Lerp(range.x, range.y, (float)random.NextDouble());
                _heights[k] = house.Height > 0 ? house.Height : height;
            }

            var sun = _sun ? _sun : RenderSettings.sun;
            Vector3 toSun = -(sun ? sun.transform.forward : Quaternion.Euler(50, -35, 0) * Vector3.forward);
            Color32[] floor = _floorBrick ? ReadTile(_floorBrick, 1) : null;
            var image = Ch02GroundPainter.Paint(_town, ReadTile(_tile03), ReadTile(_tile04), _seed, _style, _heights, toSun, floor, _floorBrick ? _floorBrick.width : 0);
            _roadLoss = image.RoadLoss;

            var albedo = image.Albedo;
            var aux = new byte[albedo.Length * 2];
            Color32 tint = _shadowTint;
            for (int i = 0; i < albedo.Length; i++)
            {
                aux[i * 2] = image.Shadow[i];
                aux[i * 2 + 1] = image.Sparkle[i];
                if (image.Shadow[i] == 0)
                    albedo[i] = new Color32((byte)(albedo[i].r * tint.r / 255), (byte)(albedo[i].g * tint.g / 255), (byte)(albedo[i].b * tint.b / 255), 255);
            }
            _texture = Own(NewTexture("Ch02TownGround", image.Width, image.Height, TextureFormat.RGBA32));
            _texture.SetPixels32(albedo);
            _texture.Apply(false, true);
            _aux = Own(NewTexture("Ch02TownGroundAux", image.Width, image.Height, TextureFormat.RG16));
            _aux.SetPixelData(aux, 0);
            _aux.Apply(false, true);

            BuildQuad(_town.Width * _grid.CellSize, _town.Depth * _grid.CellSize);
            var renderer = GetComponent<MeshRenderer>();
            renderer.receiveShadows = false;
            var block = new MaterialPropertyBlock();
            block.SetTexture(BaseMap, _texture);
            block.SetTexture(AuxMap, _aux);
            renderer.SetPropertyBlock(block);
            BuildHouses(random);
            BuildRoute();
            _bakeMs = watch.ElapsedMilliseconds;
            Debug.Log($"Ch02TownGround seed {_seed}: 石屋 {_stones}，维多利亚 {_victorians}，砖路缺失 {_roadLoss:P0}，{_bakeMs} ms");
        }

        /// <summary>把平面规划图写到 Ground2 目录（每米 4 像素，北在上）。</summary>
        [ContextMenu("Export Plan PNG")]
        public void ExportPlan()
        {
            if (!_grid) return;
            var town = _town ?? Ch02TownLayout.Generate(_grid.Width, _grid.Depth, _seed, _offset, _planeZ);
            var pixels = Ch02TownPlan.Render(town, 4, out int w, out int h);
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply(false);
            string path = Path.Combine(Application.dataPath, "_Project/Scenes/Sandbox/Ground2/Ground2_Plan.png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            DestroyImmediate(texture);
            Debug.Log($"平面规划图已写入 {path}");
        }

        private static Texture2D NewTexture(string name, int w, int h, TextureFormat format) =>
            new(w, h, format, false, format != TextureFormat.RGBA32)
            {
                name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
            };

        // 读取原图每个美术像素的中心，得到自下而上的颜色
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
            _quad = Own(new Mesh { name = "Ch02TownGround", hideFlags = HideFlags.DontSave });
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

        // ---------- 占位建筑：所有部件合成一个 Mesh，每种材质一个子网格 ----------
        private enum Part { Stone, Brick, Slate, Trim, Church, Door, Lantern, Count }

        private sealed class Builder
        {
            public readonly List<Vector3> Vertices = new();
            public readonly List<int>[] Sub = new List<int>[(int)Part.Count];

            public Builder()
            {
                for (int i = 0; i < Sub.Length; i++) Sub[i] = new List<int>();
            }

            public void Box(Part part, Vector3 min, Vector3 max) => AddBox(Vertices, Sub[(int)part], min, max);

            // 坡屋顶：底面 min–max（xz），屋脊沿长边方向
            public void Gable(Part part, float x0, float x1, float z0, float z1, float y, float ridge, bool ridgeAlongX)
            {
                var t = Sub[(int)part];
                void Face(params Vector3[] p)
                {
                    int i = Vertices.Count;
                    Vertices.AddRange(p);
                    for (int k = 1; k + 1 < p.Length; k++)
                    {
                        t.Add(i);
                        t.Add(i + k);
                        t.Add(i + k + 1);
                    }
                }
                if (ridgeAlongX)
                {
                    float m = (z0 + z1) / 2;
                    Vector3 a = new(x0, y, z0), b = new(x1, y, z0), c = new(x1, y, z1), d = new(x0, y, z1), e = new(x0, ridge, m), f = new(x1, ridge, m);
                    Face(a, e, f, b);
                    Face(c, f, e, d);
                    Face(d, e, a);
                    Face(b, f, c);
                }
                else
                {
                    float m = (x0 + x1) / 2;
                    Vector3 a = new(x0, y, z0), b = new(x1, y, z0), c = new(x1, y, z1), d = new(x0, y, z1), e = new(m, ridge, z0), f = new(m, ridge, z1);
                    Face(d, f, e, a);
                    Face(b, e, f, c);
                    Face(a, e, b);
                    Face(c, f, d);
                }
            }
        }

        private void BuildHouses(System.Random random)
        {
            float c = _grid.CellSize;
            var b = new Builder();
            var lampPositions = new List<Vector3>();
            for (int k = 0; k < _town.Houses.Count; k++)
            {
                var house = _town.Houses[k];
                var r = house.Rect;
                float height = _heights[k];
                float x0 = r.x * c, x1 = r.xMax * c, z0 = r.y * c, z1 = r.yMax * c;
                const bool flat = false;   // 猫的落脚点在立面上，房子都可以做坡顶
                bool alongX = r.width >= r.height;
                switch (house.Style)
                {
                    case Ch02Style.Church:
                        b.Box(Part.Church, new Vector3(x0, 0, z0), new Vector3(x1, height, z1));
                        b.Gable(Part.Slate, x0 - .4f, x1 + .4f, z0 - .4f, z1 + .4f, height, house.Ridge, false);   // 山墙朝镜头，屋脊南北向，与侧视地图一致
                        break;
                    case Ch02Style.Victorian:
                        b.Box(Part.Brick, new Vector3(x0, 0, z0), new Vector3(x1, height, z1));
                        b.Box(Part.Trim, new Vector3(x0 - .15f, height - .35f, z0 - .15f), new Vector3(x1 + .15f, height, z1 + .15f));   // 檐口线脚
                        if (flat)
                        {
                            // 孟莎式檐边：一圈石板，中间留出可行走的平顶
                            b.Box(Part.Slate, new Vector3(x0, height, z0), new Vector3(x1, height + .25f, z0 + 1));
                            b.Box(Part.Slate, new Vector3(x0, height, z1 - 1), new Vector3(x1, height + .25f, z1));
                            b.Box(Part.Slate, new Vector3(x0, height, z0 + 1), new Vector3(x0 + 1, height + .25f, z1 - 1));
                            b.Box(Part.Slate, new Vector3(x1 - 1, height, z0 + 1), new Vector3(x1, height + .25f, z1 - 1));
                        }
                        else
                        {
                            float pitch = Mathf.Lerp(3f, 5f, (float)random.NextDouble());
                            b.Gable(Part.Slate, x0 - .3f, x1 + .3f, z0 - .3f, z1 + .3f, height, height + pitch, alongX);
                            // 烟囱
                            float cx = Mathf.Lerp(x0 + 1.5f, x1 - 1.5f, (float)random.NextDouble()), cz = Mathf.Lerp(z0 + 1.5f, z1 - 1.5f, (float)random.NextDouble());
                            b.Box(Part.Brick, new Vector3(cx - .4f, height, cz - .4f), new Vector3(cx + .4f, height + pitch + 1, cz + .4f));
                            // 角楼：较大的房子四成有，放在门一侧的墙角
                            if (Mathf.Min(r.width, r.height) >= 9 && random.NextDouble() < .4)
                            {
                                float tx = house.Facing == Facing.West ? x0 : x1 - 3, tz = house.Facing == Facing.South ? z0 : z1 - 3;
                                b.Box(Part.Brick, new Vector3(tx, 0, tz), new Vector3(tx + 3, height + 1, tz + 3));
                                b.Gable(Part.Slate, tx - .15f, tx + 3.15f, tz - .15f, tz + 3.15f, height + 1, height + 4.5f, true);
                            }
                        }
                        AddFront(b, house, height);
                        break;
                    default:
                        b.Box(Part.Stone, new Vector3(x0, 0, z0), new Vector3(x1, height, z1));
                        if (!flat) b.Gable(Part.Slate, x0 - .2f, x1 + .2f, z0 - .2f, z1 + .2f, height, height + Mathf.Lerp(1.2f, 2.2f, (float)random.NextDouble()), alongX);
                        break;
                }

                Vector3 center = new((house.Door.x + .5f) * c, 0, (house.Door.y + .5f) * c);
                Vector3 outward = Outward(house.Facing);
                Vector3 wall = WallPoint(r, house.Facing, center, c);
                AddDoor(b, wall, outward);
                if (_hasLamp[k])
                {
                    Vector3 along = new(outward.z, 0, -outward.x);
                    Vector3 lampPos = wall + along * .6f + outward * .25f + Vector3.up * _lampHeight;
                    b.Box(Part.Lantern, lampPos - Vector3.one * .1f, lampPos + Vector3.one * .1f);
                    lampPositions.Add(lampPos);
                }
            }
            // 教堂西门：在路线上但打不开，涂成木色
            foreach (var (cell, facing) in _town.ExtraDoors)
            {
                Vector3 center = new((cell.x + .5f) * c, 0, (cell.y + .5f) * c);
                Vector3 outward = Outward(facing);
                Vector3 wall = center - outward * (.5f * c);
                AddDoor(b, wall, outward);
            }

            var mesh = Own(new Mesh { name = "Ch02Houses", hideFlags = HideFlags.DontSave, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 });
            mesh.SetVertices(b.Vertices);
            mesh.subMeshCount = (int)Part.Count;
            for (int i = 0; i < b.Sub.Length; i++) mesh.SetTriangles(b.Sub[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            _houses = Own(new GameObject("Houses (generated)") { hideFlags = HideFlags.DontSave });
            _houses.transform.SetParent(transform, false);
            _houses.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = _houses.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.sharedMaterials = new[]
            {
                Lit(new Color(.33f, .33f, .35f)), Lit(new Color(.42f, .19f, .15f)), Lit(new Color(.17f, .2f, .26f)),
                Lit(new Color(.8f, .76f, .62f)), Lit(new Color(.6f, .57f, .49f)), Lit(new Color(.85f, .72f, .35f)), Glow(_lampColor),
            };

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
        }

        // 维多利亚临路一面：门廊 + 凸窗；不临路时不凸出，避免挤进窄缝
        private void AddFront(Builder b, Ch02House house, float height)
        {
            float c = _grid.CellSize;
            var d = house.Door;
            if (d.x < 0 || d.y < 0 || d.x >= _town.Width || d.y >= _town.Depth || _town[d.x, d.y] != TownCell.Road) return;
            Vector3 center = new((d.x + .5f) * c, 0, (d.y + .5f) * c);
            Vector3 outward = Outward(house.Facing);
            Vector3 along = new(outward.z, 0, -outward.x);
            Vector3 wall = WallPoint(house.Rect, house.Facing, center, c);
            Pair(b, Part.Trim, wall - along * 1.5f, wall + along * 1.5f + outward * 1.2f, 0, 3f);
            int length = house.Facing is Facing.South or Facing.North ? house.Rect.width : house.Rect.height;
            if (length >= 9)
            {
                Vector3 bay = wall + along * 3.5f;
                Pair(b, Part.Brick, bay - along, bay + along + outward * .9f, 0, height * .7f);
            }
        }

        private static void Pair(Builder b, Part part, Vector3 p, Vector3 q, float y0, float y1) =>
            b.Box(part, new Vector3(Mathf.Min(p.x, q.x), y0, Mathf.Min(p.z, q.z)), new Vector3(Mathf.Max(p.x, q.x), y1, Mathf.Max(p.z, q.z)));

        private static void AddDoor(Builder b, Vector3 wall, Vector3 outward)
        {
            Vector3 along = new(outward.z, 0, -outward.x);
            Pair(b, Part.Door, wall - along * .4f, wall + along * .4f + outward * .06f, 0, 1.9f);
        }

        private static Vector3 Outward(Facing facing) => facing switch
        {
            Facing.South => Vector3.back, Facing.North => Vector3.forward, Facing.West => Vector3.left, _ => Vector3.right,
        };

        private static Vector3 WallPoint(RectInt r, Facing facing, Vector3 center, float c) => facing switch
        {
            Facing.South => new Vector3(center.x, 0, r.y * c), Facing.North => new Vector3(center.x, 0, r.yMax * c),
            Facing.West => new Vector3(r.x * c, 0, center.z), _ => new Vector3(r.xMax * c, 0, center.z),
        };

        // ---------- 路线：画在最高屋顶之上，俯视时穿过房子也看得见 ----------
        private void BuildRoute()
        {
            float c = _grid.CellSize, lift = 24f;
            foreach (float height in _heights) lift = Mathf.Max(lift, height + 6f);
            var vertices = new List<Vector3>();
            var red = new List<int>();
            var teacher = new List<int>();
            var start = new List<int>();
            var trigger = new List<int>();
            var guess = new List<int>();
            var end = new List<int>();

            void Quad(List<int> t, Vector3 a, Vector3 b, Vector3 d, Vector3 e)
            {
                int i = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(d); vertices.Add(e);
                t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            void Square(List<int> t, float x, float z, float half) =>
                Quad(t, new Vector3(x - half, lift, z - half), new Vector3(x - half, lift, z + half), new Vector3(x + half, lift, z + half), new Vector3(x + half, lift, z - half));

            const float half = .25f;
            for (int x = 0; x + 1 < _town.Width; x++)
            {
                float z0 = _town.PathZ[x];
                if (float.IsNaN(z0)) continue;
                float z1 = float.IsNaN(_town.PathZ[x + 1]) ? z0 : _town.PathZ[x + 1];
                Quad(red, new Vector3(x * c, lift, (z0 - half) * c), new Vector3(x * c, lift, (z0 + half) * c), new Vector3((x + 1) * c, lift, (z1 + half) * c), new Vector3((x + 1) * c, lift, (z1 - half) * c));
                // 箭头：每 20 列一个，朝东
                if ((x - _town.Offset - Ch02Plane.RouteStart) % 20 == 10)
                {
                    float px = x * c, pz = z0 * c;
                    int i = vertices.Count;
                    vertices.Add(new Vector3(px - 1.6f, lift, pz - 1f));
                    vertices.Add(new Vector3(px - 1.6f, lift, pz + 1f));
                    vertices.Add(new Vector3(px + .4f, lift, pz));
                    red.AddRange(new[] { i, i + 1, i + 2 });
                }
            }
            float tz = _town.RouteZ(Ch02Plane.RouteEnd) * c;
            for (int x = _town.Offset + Ch02Plane.RouteEnd + 1; x + 2 < _town.Width; x += 3)
                Quad(teacher, new Vector3(x * c, lift, tz - half), new Vector3(x * c, lift, tz + half), new Vector3((x + 2) * c, lift, tz + half), new Vector3((x + 2) * c, lift, tz - half));
            foreach (var node in Ch02Plane.Nodes)
            {
                float x = (node.Column + _town.Offset + .5f) * c, z = _town.RouteZ(node.Column) * c;
                Square(node.Kind switch { Ch02NodeKind.Start => start, Ch02NodeKind.Trigger => trigger, Ch02NodeKind.Inferred => guess, _ => end }, x, z, 1.2f);
            }

            var mesh = Own(new Mesh { name = "Ch02Route", hideFlags = HideFlags.DontSave });
            mesh.SetVertices(vertices);
            mesh.subMeshCount = 6;
            mesh.SetTriangles(red, 0);
            mesh.SetTriangles(teacher, 1);
            mesh.SetTriangles(start, 2);
            mesh.SetTriangles(trigger, 3);
            mesh.SetTriangles(guess, 4);
            mesh.SetTriangles(end, 5);
            mesh.RecalculateBounds();
            _route = Own(new GameObject("Cat Route (generated)") { hideFlags = HideFlags.DontSave });
            _route.transform.SetParent(transform, false);
            _route.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = _route.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.sharedMaterials = new[]
            {
                Glow(_routeColor), Glow(_teacherColor), Glow(new Color(.27f, .82f, .43f)),
                Glow(new Color(.96f, .69f, .24f)), Glow(new Color(.71f, .82f, .9f)), Glow(Color.white),
            };
        }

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
            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
            }
            Vector3 p000 = min, p111 = max;
            Vector3 p100 = new(max.x, min.y, min.z), p010 = new(min.x, max.y, min.z), p001 = new(min.x, min.y, max.z);
            Vector3 p110 = new(max.x, max.y, min.z), p101 = new(max.x, min.y, max.z), p011 = new(min.x, max.y, max.z);
            Face(p010, p011, p111, p110);
            Face(p000, p010, p110, p100);
            Face(p101, p111, p011, p001);
            Face(p001, p011, p010, p000);
            Face(p100, p110, p111, p101);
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
            _route = null;
            var filter = GetComponent<MeshFilter>();
            if (filter) filter.sharedMesh = null;
        }

        private void OnGUI()
        {
            if (_town == null) return;
            GUI.Label(new Rect(10, 10, 1100, 24),
                $"种子 {_seed}    石屋 {_stones}    维多利亚 {_victorians}    砖路缺失 {_roadLoss:P0}    生成 {_bakeMs} ms    R 换种子  G 网格线  H 建筑  L 门灯  P 路线");
            if (!_camera || !_route || !_route.activeSelf) return;
            foreach (var node in Ch02Plane.Nodes)
            {
                Vector3 world = transform.TransformPoint(new Vector3((node.Column + _town.Offset + .5f) * _grid.CellSize, 0, _town.RouteZ(node.Column) * _grid.CellSize));
                Vector3 screen = _camera.WorldToScreenPoint(world);
                if (screen.z < 0) continue;
                GUI.Label(new Rect(screen.x + 8, Screen.height - screen.y - 22, 160, 22), node.Label);
            }
        }
    }
}
