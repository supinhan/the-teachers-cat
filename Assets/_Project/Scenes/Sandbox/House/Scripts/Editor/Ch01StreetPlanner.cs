using System.Collections.Generic;
using System.Linq;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;
using Unity.Mathematics;
using Object = UnityEngine.Object;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 第 1 章沿街路线重排（见 Docs/chapter1/第1章房屋与路线规划.md）：猫的平台大多在房屋外立面上，游戏平面移到主街上、紧贴沿街房屋正面。
    /// - 路线：墓地段 z = 1 不动，在大道上斜接到主街，此后一条直线 z = StreetZ；第 1 章改 P1 的节点，沙盒改比例猫的 _route。
    /// - 碰撞：地形、平台、竖平台、山墙三角形按新路线重定 z（看得见的平台只占猫走的那条路，墙块从路前沿挑到立面），地板跟着路线；洞口小平台删掉由生成器重建。
    /// - 碎片、触发点、美术标注、背景块按路线的位移平移。
    /// - 进入的房屋（HouseFacadeGenerator.Entered）正面前移到 EnteredFront，侧墙按新路线重开洞口（洞口高度沿用原来的分段），屋顶跟着加长；
    ///   其余沿街房屋侧墙封实。SeeThroughFocus 的可穿过房屋只留进入的那几栋。
    /// 按当前路线算位移：重复运行时位移为 0，结果不变。
    /// </summary>
    public static class Ch01StreetPlanner
    {
        public const float StreetZ = -7.15f, Lane = 1.2f, EnteredFront = -8.5f;
        private const string ChapterScenePath = "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity";
        private const string SandboxScenePath = "Assets/_Project/Scenes/Sandbox/House/House.unity";

        // 新路线（x, z）：墓地 z = 1，大道上 x 2…22 斜接到主街
        public static readonly Vector2[] Route =
        {
            new(-59.5f, 1), new(2, 1), new(6, .4f), new(18, StreetZ + .6f), new(22, StreetZ), new(219.5f, StreetZ),
        };

        public static float RouteZ(float x) => ZAt(Route.Select(p => new Vector3(p.x, 0, p.y)).ToArray(), x);

        [MenuItem("Tools/TeachersCat/House Sandbox/Rebuild Ch01 Street Route")]
        public static void RebuildBoth()
        {
            foreach (string path in new[] { ChapterScenePath, SandboxScenePath })
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                Apply(scene, path == ChapterScenePath);
                EditorSceneManager.SaveScene(scene);
            }
        }

        public static void Apply(Scene scene, bool chapter)
        {
            GameObject Root(string n) => scene.GetRootGameObjects().FirstOrDefault(g => g.name == n);
            var old = OldRoute(scene);
            if (old.Length < 2) { Debug.LogError("[Ch01StreetPlanner] 找不到原路线"); return; }
            float Shift(float x) => RouteZ(x) - ZAt(old, x);

            // 路线
            if (chapter)
            {
                var path = Object.FindObjectsByType<TeachersCat.Core.GameplayPath>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(g => g.gameObject.scene == scene && g.name == "P1");
                var container = path.GetComponent<SplineContainer>();
                var spline = container.Splines[0];
                spline.Clear();
                foreach (var p in Route)
                    spline.Add(new BezierKnot(new float3(path.transform.InverseTransformPoint(new Vector3(p.x, 0, p.y)))), TangentMode.Linear);
                EditorUtility.SetDirty(container);
                EditorUtility.SetDirty(path);
            }
            var walker = Object.FindObjectsByType<HouseStreetWalker>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(w => w.gameObject.scene == scene);
            if (walker)
            {
                var so = new SerializedObject(walker);
                var array = so.FindProperty("_route");
                float y = array.arraySize > 0 ? array.GetArrayElementAtIndex(0).vector3Value.y : 0;
                array.arraySize = Route.Length;
                for (int i = 0; i < Route.Length; i++) array.GetArrayElementAtIndex(i).vector3Value = new Vector3(Route[i].x, y, Route[i].y);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // 碰撞
            var collision = Root("[Collision]");
            int moved = 0;
            if (collision)
            {
                var ledges = collision.transform.Find("Ledges");
                if (ledges) Object.DestroyImmediate(ledges.gameObject);
                foreach (var b in collision.GetComponentsInChildren<TexelBlock>(true))
                {
                    if (b.name.StartsWith("Graveyard")) continue;
                    var p = b.transform.position;
                    float x0 = p.x - b.Size.x / 2, x1 = p.x + b.Size.x / 2;
                    Vector3 size = b.Size, center = p;
                    if (p.y < -.5f)
                    {
                        // 地板：盖住整段 x 上路线占到的范围，再往前后各放宽 5 米（路线斜着走时整段都有地板）
                        var lane = LaneOf(x0, x1);
                        float za = lane.x - 5, zb = lane.y + 5;
                        center.z = (za + zb) / 2;
                        size.z = zb - za;
                    }
                    else
                    {
                        var lane = LaneOf(x0, x1);
                        bool wall = b.TryGetComponent(out Renderer r) && r.sharedMaterial && r.sharedMaterial.name == "M_Graybox_Wall";
                        // 看得见的平台只占路宽；墙块与三角形从路的前沿挑到路后沿再往里 0.06 米（贴住立面）
                        float za = wall ? lane.x - .1f : lane.x, zb = wall ? lane.y + .06f : lane.y;
                        center.z = (za + zb) / 2;
                        size.z = zb - za;
                    }
                    if ((center - p).sqrMagnitude < 1e-6f && (size - b.Size).sqrMagnitude < 1e-6f) continue;
                    b.transform.position = center;
                    b.Size = size;
                    b.Rebuild();
                    if (b.TryGetComponent(out BoxCollider box)) { box.size = b.Size; box.center = Vector3.zero; }
                    if (b.TryGetComponent(out MeshCollider mesh)) mesh.sharedMesh = b.BuiltMesh;
                    EditorUtility.SetDirty(b);
                    moved++;
                }
            }

            // 跟着路线平移的标记
            int markers = 0;
            void ShiftChildren(Transform parent)
            {
                if (!parent) return;
                foreach (Transform t in parent)
                {
                    float d = Shift(t.position.x);
                    if (Mathf.Abs(d) < 1e-4f) continue;
                    t.position += new Vector3(0, 0, d);
                    EditorUtility.SetDirty(t);
                    markers++;
                }
            }
            var gameplay = Root("[Gameplay]");
            if (gameplay) { ShiftChildren(gameplay.transform.Find("Fragments")); ShiftChildren(gameplay.transform.Find("Triggers")); }
            var env = Root("[Environment]");
            if (env) { ShiftChildren(env.transform.Find("ArtNotes")); ShiftChildren(env.transform.Find("Background")); }

            // 沿街房屋的外壳
            var log = new List<string>();
            var town = env ? env.transform.Find("Town") : null;
            var interiors = new Dictionary<char, Bounds>();
            if (town)
                foreach (Transform house in town.Cast<Transform>().Where(h => h.Find("FrontWall") && h.Find("BackWall")).ToList())
                {
                    bool entered = HouseFacadeGenerator.Entered.Contains(house.name[^1]);
                    var front = house.Find("FrontWall").GetComponent<TexelBlock>();
                    var back = house.Find("BackWall").GetComponent<TexelBlock>();
                    float faceOld = front.transform.position.z - front.Size.z / 2, backFace = back.transform.position.z - back.Size.z / 2;
                    if (entered)
                    {
                        float x0 = front.transform.position.x - front.Size.x / 2, x1 = front.transform.position.x + front.Size.x / 2;
                        var lane = LaneOf(x0, x1);
                        float d = EnteredFront - faceOld;
                        if (Mathf.Abs(d) > 1e-3f)
                        {
                            front.transform.position += new Vector3(0, 0, d);
                            Touch(front);
                            foreach (Transform roof in house.Cast<Transform>().Where(t => t.name.StartsWith("Roof") && t.GetComponent<TexelBlock>()))
                            {
                                var rb = roof.GetComponent<TexelBlock>();
                                float zMax = roof.position.z + rb.Size.z / 2;
                                rb.Size = new Vector3(rb.Size.x, rb.Size.y, zMax - EnteredFront);
                                roof.position = new Vector3(roof.position.x, roof.position.y, (zMax + EnteredFront) / 2);
                                Touch(rb);
                            }
                        }
                        float inner = EnteredFront + front.Size.z;   // 正面墙背面
                        foreach (string prefix in new[] { "SideL", "SideR" }) CutSide(house, prefix, inner, lane.x - .05f, lane.y + .05f, backFace);
                        interiors[house.name[^1]] = new Bounds(new Vector3((x0 + x1) / 2, front.Size.y / 2, (inner + backFace) / 2),
                            new Vector3(x1 - x0 - 2, front.Size.y, backFace - inner));
                        log.Add($"{house.name} 进入，正面前移 {-d:0.##} 米");
                    }
                    else
                        foreach (string prefix in new[] { "SideL", "SideR" }) SealSide(house, prefix, faceOld, backFace);
                }

            // 透视：只留进入的房屋
            var focus = Object.FindObjectsByType<SeeThroughFocus>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(f => f.gameObject.scene == scene);
            if (focus)
            {
                var so = new SerializedObject(focus);
                var list = so.FindProperty("_houses");
                for (int i = list.arraySize - 1; i >= 0; i--)
                {
                    var e = list.GetArrayElementAtIndex(i);
                    var interior = e.FindPropertyRelative("Interior");
                    float x = interior.boundsValue.center.x;
                    var hit = interiors.FirstOrDefault(kv => Mathf.Abs(kv.Value.center.x - x) < kv.Value.extents.x + 1.5f);
                    if (hit.Key == default) list.DeleteArrayElementAtIndex(i);
                    else interior.boundsValue = hit.Value;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[Ch01StreetPlanner] {(chapter ? "第 1 章" : "沙盒")}：碰撞重定 {moved} 块，标记平移 {markers} 个；{string.Join("，", log)}");
        }

        private static void Touch(TexelBlock b)
        {
            b.Rebuild();
            EditorUtility.SetDirty(b);
            EditorUtility.SetDirty(b.transform);
        }

        // 进入的房屋一侧：Front 段从正面墙背面到路前沿，Mid 段（沿用原来的高度）占路，Back 段从路后沿到后墙
        private static void CutSide(Transform house, string prefix, float inner, float laneFront, float laneBack, float backFace)
        {
            var f = house.Find(prefix + "Front");
            var b = house.Find(prefix + "Back");
            if (!f || !b) return;
            void Span(Transform t, float z0, float z1)
            {
                var tb = t.GetComponent<TexelBlock>();
                tb.Size = new Vector3(tb.Size.x, tb.Size.y, z1 - z0);
                t.position = new Vector3(t.position.x, t.position.y, (z0 + z1) / 2);
                Touch(tb);
            }
            Span(f, inner, laneFront);
            Span(b, laneBack, backFace);
            foreach (Transform m in house.Cast<Transform>().Where(t => t.name.StartsWith(prefix + "Mid")).ToList()) Span(m, laneFront, laneBack);
        }

        // 不进入的房屋一侧：Front 段拉到后墙，Mid 与 Back 段删掉（侧墙不开洞）
        private static void SealSide(Transform house, string prefix, float face, float backFace)
        {
            var f = house.Find(prefix + "Front");
            if (!f) return;
            var tb = f.GetComponent<TexelBlock>();
            var bb = house.Find(prefix + "Back");
            float z1 = bb ? bb.position.z + bb.GetComponent<TexelBlock>().Size.z / 2 : backFace;
            float z0 = f.position.z - tb.Size.z / 2;
            if (Mathf.Abs(tb.Size.z - (z1 - z0)) > 1e-3f)
            {
                tb.Size = new Vector3(tb.Size.x, tb.Size.y, z1 - z0);
                f.position = new Vector3(f.position.x, f.position.y, (z0 + z1) / 2);
                Touch(tb);
            }
            foreach (Transform t in house.Cast<Transform>().Where(t => t.name.StartsWith(prefix + "Mid") || t.name == prefix + "Back").ToList())
                Object.DestroyImmediate(t.gameObject);
        }

        // x0..x1 这一段上猫走的那条路（z 范围）
        public static Vector2 LaneOf(float x0, float x1)
        {
            var zs = Route.Where(p => p.x > x0 && p.x < x1).Select(p => p.y).Append(RouteZ(x0)).Append(RouteZ(x1)).ToList();
            return new Vector2(zs.Min() - Lane / 2, zs.Max() + Lane / 2);
        }

        private static float ZAt(Vector3[] route, float x)
        {
            if (x <= route[0].x) return route[0].z;
            for (int i = 1; i < route.Length; i++)
            {
                if (x > route[i].x) continue;
                float span = route[i].x - route[i - 1].x;
                return Mathf.Lerp(route[i - 1].z, route[i].z, span > 1e-4f ? (x - route[i - 1].x) / span : 1);
            }
            return route[^1].z;
        }

        // 原路线：第 1 章取 P1 的节点，沙盒取比例猫的 _route
        private static Vector3[] OldRoute(Scene scene)
        {
            var walker = Object.FindObjectsByType<HouseStreetWalker>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(w => w.gameObject.scene == scene);
            if (walker)
            {
                var array = new SerializedObject(walker).FindProperty("_route");
                return Enumerable.Range(0, array.arraySize).Select(i => array.GetArrayElementAtIndex(i).vector3Value).OrderBy(p => p.x).ToArray();
            }
            var path = Object.FindObjectsByType<TeachersCat.Core.GameplayPath>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(g => g.gameObject.scene == scene && g.name == "P1");
            if (!path) return System.Array.Empty<Vector3>();
            var spline = path.GetComponent<SplineContainer>().Splines[0];
            return spline.Knots.Select(k => path.transform.TransformPoint((Vector3)k.Position)).OrderBy(p => p.x).ToArray();
        }
    }
}
