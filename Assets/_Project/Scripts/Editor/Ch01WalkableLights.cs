using System;
using System.Collections.Generic;
using System.Linq;
using TeachersCat.Core;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 保证第 1 章猫能踩的面整面有光，墙和平台朝镜头的面、蹬墙跳的侧面也整面有光：每个能踩的方块（路线那一段）配一个贴合它的盒状面光
    /// （AreaLightField），伸出来的墙盒子盖到它看得见的前沿；地面沿路线配长条的盒子，触发点 5 的巷子（D、E 之间）地面和尽头的院墙也有。普通灯只能照出圆形，要铺满需要一千多盏，超过同屏上限。
    /// 面光放在 [Lighting]/WalkableLights。只改 Ch01_Funeral，可重复运行；房屋或碰撞变了要再跑一次（完整的 Build 会跑）。
    /// </summary>
    public static class Ch01WalkableLights
    {
        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity";
        private const string RootName = "WalkableLights";

        // 亮度：叠加在现有灯光上；平台提示光的中心约 2
        private const float TopLevel = .8f, WallLevel = .5f, GroundLevel = .5f;   // 只打底，原有的锥形灯在上面照出明暗
        private const float Margin = .05f;                     // 盒子比方块多出多少，表面一定落在盒子里；再往外还有 0.08 米淡出
        // 看得见的进深：路中线往前、往后多远。后面加上淡出正好停在立面（路中线后 0.66 米）前，立面不被照到
        private const float LaneFront = .34f, LaneBack = .58f;
        private const float Thin = .4f;                        // 与 FacadeLedgePlanner 一致：薄于它的是平台或竖平台，都厚的才是砌出来的墙
        private const float SolidPad = .15f;                   // 墙的线脚、压顶比碰撞宽，盒子要多盖这么多
        private const float CorbelDrop = .5f;                  // 悬空的厚块下面还有石托
        private const float PlatformDrop = .15f;               // 第 2 章的木平台比碰撞厚这么多（前沿檐板）
        // 落地的墙外观从立面往街上伸 3 米（FacadeLedgePlanner.BlockingDepth）。前面是空的，盒子多盖一点也不会照到别的东西
        private const float BlockingFront = 3.2f;
        private const float GroundClear = .09f;                // 落地的墙，盒子底抬高到地面淡出之外，墙前的路面不被照到
        private const float YardWallTop = 2.7f;                // AlleyPlanner 的院墙连压顶的高度
        private const float YardFront = 3f;                    // 院墙的盒子从这里（人影身后，z 2.5）盖起，墙面一定在里面；前面只有贴墙的杂物
        private const float YardDepth = .5f;                   // 院墙连压顶的厚度，盒子往后盖这么多
        private const float YardSideInset = .08f;              // 院墙的盒子两边收进这么多，巷子两侧的墙不被照到
        private const float GroundStartX = 24;                 // 小镇开始；树林和大道是室外，不打
        private const float GroundSpan = 20;                   // 地面一个盒子多长，路线弯的地方也贴得住
        private const float RoofLift = .6f;
        // 第 2 章：环境不受锥形灯，只靠盒子，亮度取第 1 章量出来的：顶面是锥形灯中心加打底，竖直的面顶上是提示光加打底（往下由 AreaLightField 的 wallFade 渐暗）
        private const float WholeTop = 1.4f, WholeWall = .8f;
        private const float WholeBackInset = 1.4f;             // 立面在碰撞后沿前 0.55 米，楼上挑出的立面还要再靠前 0.7 米；盒子停在它们前面，加上淡出也照不到立面

        [MenuItem("Tools/TeachersCat/Setup Ch01 Walkable Lights")]
        private static void FromMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Apply(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        public static void Apply(Scene scene)
        {
            var roots = scene.GetRootGameObjects();
            var lighting = roots.First(g => g.name == "[Lighting]").transform;
            var collision = roots.First(g => g.name == "[Collision]").transform;
            var path = roots.SelectMany(g => g.GetComponentsInChildren<GameplayPath>(true)).First(p => p.name == "P1");
            var camera = roots.SelectMany(g => g.GetComponentsInChildren<Camera>(true)).First(c => c.name == "Main Camera");
            var old = lighting.Find(RootName);
            if (old) Object.DestroyImmediate(old.gameObject);
            var go = new GameObject(RootName);
            go.transform.SetParent(lighting, false);

            float RouteZ(float x) => path.Evaluate(path.Project(new Vector3(x, 0, -7))).z;

            var blocks = collision.GetComponentsInChildren<TexelBlock>(true)
                .Where(b => b.GetComponent<Collider>() && b.name != "Start_Wall" && b.name != "Graveyard_Ground").ToList();
            static IEnumerable<TexelBlock> SideBlocks(Transform house, string prefix) =>
                house.Cast<Transform>().Where(t => t.name.StartsWith(prefix)).Select(t => t.GetComponent<TexelBlock>()).Where(b => b);
            static float BackOf(Transform house)
            {
                var wall = house.Find("BackWall").GetComponent<TexelBlock>();
                return wall.transform.position.z + wall.Size.z / 2;
            }
            // 进入的房屋：路线在立面墙后面，往前伸的盒子会照到立面墙
            var town = roots.First(g => g.name == "[Environment]").transform.Find("Town");
            var entered = new List<(float X0, float X1)>();
            var sideWalls = new List<(float X0, float X1)>();   // 进入的房屋的侧墙：埋在里面的方块只打顶面，朝外的面在侧墙上会亮出一条细线
            foreach (Transform house in town)
            {
                if (!Sandbox.HouseFacadeGenerator.Entered.Contains(house.name[^1])) continue;
                if (house.Find("FrontWall") is { } wall && wall.TryGetComponent(out TexelBlock front))
                    entered.Add((wall.position.x - front.Size.x / 2, wall.position.x + front.Size.x / 2));
                foreach (string side in new[] { "SideLFront", "SideRFront" })
                    if (house.Find(side) is { } piece && piece.TryGetComponent(out TexelBlock sideBlock))
                        sideWalls.Add((piece.position.x - sideBlock.Size.x / 2, piece.position.x + sideBlock.Size.x / 2));
            }
            var boxes = RouteBoxes(blocks, RouteZ, entered, sideWalls, GroundStartX, false, out int deep);

            // 触发点 5 的巷子（D、E 之间）：地面从街边铺到院墙，院墙正面和压顶整面打光。院墙的位置算法同 AlleyPlanner 的 _yard
            Transform houseD = town.Cast<Transform>().First(h => h.name[^1] == 'D'), houseE = town.Cast<Transform>().First(h => h.name[^1] == 'E');
            float alleyX0 = SideBlocks(houseD, "SideR").Max(b => b.transform.position.x + b.Size.x / 2);
            float alleyX1 = SideBlocks(houseE, "SideL").Min(b => b.transform.position.x - b.Size.x / 2);
            float alleyLane = RouteZ((alleyX0 + alleyX1) / 2);
            float yard = Mathf.Min(BackOf(houseD), BackOf(houseE));
            boxes.Add(new AreaLightField.Box
            {
                Min = new Vector3(alleyX0, -Margin, alleyLane),
                Max = new Vector3(alleyX1, Margin, yard + YardDepth),
                Top = GroundLevel,
                Wall = 0,
            });
            boxes.Add(new AreaLightField.Box
            {
                Min = new Vector3(alleyX0 + YardSideInset, GroundClear, YardFront),
                Max = new Vector3(alleyX1 - YardSideInset, YardWallTop + Margin, yard + YardDepth),
                Top = TopLevel,
                Wall = WallLevel,
            });

            int most = Write(go, camera, boxes);
            Debug.Log($"[Ch01WalkableLights] 面光 {boxes.Count} 个，其中 {deep} 堵落地的墙盖到前沿；镜头 40 米内最多 {most} 个，上限 {AreaLightField.MaxActive}；T5 巷子 x {alleyX0:0.##}…{alleyX1:0.##}，院墙 z {yard:0.##}");
        }

        /// <summary>路线上每个能踩的方块配一个盒状面光，地面沿路线配长条（第 2 章也用）。entered：进入的房屋的正面墙 x 范围；sideWalls：它们的侧墙 x 范围；wholeFront：第 2 章的平台和墙比碰撞更靠前、后面贴着立面，盒子从看得见的前沿盖到立面前，亮度取最亮（平台顶面靠 AreaLightField 的 topReach 照到立面），否则只盖路宽、只打底。</summary>
        public static List<AreaLightField.Box> RouteBoxes(IEnumerable<TexelBlock> blocks, Func<float, float> RouteZ, List<(float X0, float X1)> entered, List<(float X0, float X1)> sideWalls, float groundStart, bool wholeFront, out int deep)
        {
            var boxes = new List<AreaLightField.Box>();
            float groundEnd = float.MinValue;
            deep = 0;
            foreach (var block in blocks)
            {
                Vector3 c = block.transform.position, s = block.Size;
                float x0 = c.x - s.x / 2, x1 = c.x + s.x / 2, top = c.y + s.y / 2;
                float lane = RouteZ(c.x);
                if (lane <= c.z - s.z / 2 || lane >= c.z + s.z / 2) continue;   // 不在路线上
                if (top < .5f)
                {
                    groundEnd = Mathf.Max(groundEnd, x1);
                    continue;
                }
                bool roof = block.BlockShape != TexelBlock.Shape.Box;
                // 砌出来的墙（FacadeLedgePlanner 的厚块）：整面打光，盒子盖到看得见的前沿。坡屋顶的山墙不打
                float bottom = c.y - s.y / 2;
                bool solid = !roof && s.x > Thin && s.y > Thin;
                bool embedded = solid && sideWalls.Any(w => x0 >= w.X0 - .05f && x1 <= w.X1 + .05f);
                if (embedded) solid = false;
                bool blocking = solid && bottom <= .1f && !entered.Any(e => c.x > e.X0 && c.x < e.X1);
                if (blocking) deep++;
                float pad = solid ? SolidPad : Margin;
                float front = wholeFront ? lane - BlockingFront : lane - LaneFront;
                boxes.Add(new AreaLightField.Box
                {
                    Min = new Vector3(x0 - pad, embedded ? top - Margin : blocking ? GroundClear : solid ? bottom - CorbelDrop : bottom - (wholeFront ? PlatformDrop : Margin), blocking ? lane - BlockingFront : front - pad),
                    Max = new Vector3(x1 + pad, top + (roof ? RoofLift : wholeFront ? .06f : pad), wholeFront ? c.z + s.z / 2 - WholeBackInset : lane + LaneBack),
                    Top = wholeFront ? WholeTop : TopLevel,
                    Wall = roof || embedded ? 0 : wholeFront ? WholeWall : WallLevel,
                });
            }

            // 地面：沿路线一段段的长条，只盖路面
            for (float x = groundStart; x < groundEnd; x += GroundSpan)
            {
                float x1 = Mathf.Min(x + GroundSpan, groundEnd);
                float z0 = Mathf.Min(RouteZ(x), RouteZ(x1)), z1 = Mathf.Max(RouteZ(x), RouteZ(x1));
                boxes.Add(new AreaLightField.Box
                {
                    Min = new Vector3(x, -Margin, z0 - LaneFront - Margin),
                    Max = new Vector3(x1, Margin, z1 + LaneBack),
                    Top = GroundLevel,
                    Wall = 0,
                });
            }
            return boxes;
        }

        /// <summary>把盒子写进 go 上新加的 AreaLightField，返回镜头左右 40 米内（AreaLightField 的范围）最多同时用到多少个。</summary>
        public static int Write(GameObject go, Camera camera, List<AreaLightField.Box> boxes, float topReach = 0, float halo = 0, bool lightsSpritesOnly = false, float wallFade = 0, float pool = 0)
        {
            var field = go.AddComponent<AreaLightField>();
            var so = new SerializedObject(field);
            so.FindProperty("_camera").objectReferenceValue = camera;
            so.FindProperty("_topReach").floatValue = topReach;
            so.FindProperty("_halo").floatValue = halo;
            so.FindProperty("_wallFade").floatValue = wallFade;
            so.FindProperty("_pool").floatValue = pool;
            so.FindProperty("_lightsSpritesOnly").boolValue = lightsSpritesOnly;
            var list = so.FindProperty("_boxes");
            list.arraySize = boxes.Count;
            for (int i = 0; i < boxes.Count; i++)
            {
                var item = list.GetArrayElementAtIndex(i);
                item.FindPropertyRelative("Min").vector3Value = boxes[i].Min;
                item.FindPropertyRelative("Max").vector3Value = boxes[i].Max;
                item.FindPropertyRelative("Top").floatValue = boxes[i].Top;
                item.FindPropertyRelative("Wall").floatValue = boxes[i].Wall;
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            int most = 0;
            var active = new List<int>();
            var array = boxes.ToArray();
            for (float x = -60; x < 300; x += 2)
            {
                AreaLightField.Select(array, x, 40, int.MaxValue, active);
                most = Mathf.Max(most, active.Count);
            }
            return most;
        }
    }
}
