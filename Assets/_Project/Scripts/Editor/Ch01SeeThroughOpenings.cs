using System.Collections.Generic;
using System.Linq;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 第 1 章可穿过房屋侧墙上的窗口、门口写进猫身上的 SeeThroughFocus：猫进屋后镜头和洞口之间的墙透；
    /// 离地的窗口内外算门槛，猫站上窗口平台就算进了这栋屋，挡在镜头和平台之间的墙、这面侧墙外面挂的水管和隅石也透，平台后面的侧墙不透。洞口由侧墙分段（Side{L|R}Front / Mid_* / Back）之间的空当得出，算法同 OpeningPlanner。
    /// 只改 Ch01_Funeral，可重复运行；重新生成房屋不影响，侧墙改了要再跑一次（完整的 Build 会跑）。
    /// </summary>
    public static class Ch01SeeThroughOpenings
    {
        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity";
        private const float FrontMargin = 1.02f;    // 立面盖住侧墙厚度的那一段也要透：房屋里室内范围到外墙面的距离
        private const float MountedReach = .2f;     // 水管、隅石从侧墙外表面伸出多远
        private const float MinOpening = .8f;       // 与 OpeningPlanner 一致：矮于它的空当不是洞口
        private const float MinWidth = .5f;
        private const float MinLedgeHeight = .5f;   // 下沿高于它的才是窗口，再低是门
        private const float RoomReach = 1f;         // 透视的范围从洞口往屋里伸多少：镜头斜看时洞口只有一条缝，要连里面一段一起露出来
        private const float SillReach = .7f;        // 门槛从墙面往外多远：窗口平台伸出 0.45 米，猫的身体可以再出去一点
        private const float SillHeight = 1.3f;      // 门槛从洞口下沿往上多高：猫身体中心站着的高度
        private const float SillBelow = .1f;
        private const float SillSide = 1.5f;        // 门槛前后比洞口多多少：路线不一定正对洞口

        [MenuItem("Tools/TeachersCat/Setup Ch01 See Through Openings")]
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
            var town = roots.First(g => g.name == "[Environment]").transform.Find("Town");
            var focus = roots.SelectMany(g => g.GetComponentsInChildren<SeeThroughFocus>(true)).First();
            var so = new SerializedObject(focus);
            var houses = so.FindProperty("_houses");
            var openings = new List<SeeThroughFocus.Opening>();
            var log = new List<string>();

            foreach (Transform house in town)
            {
                if (!Sandbox.HouseFacadeGenerator.Entered.Contains(house.name[^1])) continue;
                float x = house.Find("FrontWall").position.x;   // 房屋根节点不一定在房子中间
                int index = -1;
                for (int i = 0; i < houses.arraySize && index < 0; i++)
                {
                    var b = houses.GetArrayElementAtIndex(i).FindPropertyRelative("Interior").boundsValue;
                    if (x > b.min.x && x < b.max.x) index = i;
                }
                if (index < 0)
                {
                    Debug.LogError($"[Ch01SeeThroughOpenings] {house.name} 不在 _houses 里");
                    continue;
                }
                foreach (bool right in new[] { false, true })
                    foreach (var opening in OpeningsOf(house, right, index))
                    {
                        openings.Add(opening);
                        log.Add($"{house.name[^1]}{(right ? "右" : "左")} {opening.Box.min.y:0.#}–{opening.Box.max.y:0.#}{(opening.Sill.size != Vector3.zero ? " 窗" : " 门")}");
                    }
            }

            so.FindProperty("_frontMargin").floatValue = FrontMargin;
            var list = so.FindProperty("_openings");
            list.arraySize = openings.Count;
            for (int i = 0; i < openings.Count; i++)
            {
                var item = list.GetArrayElementAtIndex(i);
                item.FindPropertyRelative("Box").boundsValue = openings[i].Box;
                item.FindPropertyRelative("Sill").boundsValue = openings[i].Sill;
                item.FindPropertyRelative("Stand").boundsValue = openings[i].Stand;
                item.FindPropertyRelative("House").intValue = openings[i].House;
                var mounted = item.FindPropertyRelative("Mounted");
                mounted.arraySize = openings[i].Mounted.Length;
                for (int j = 0; j < mounted.arraySize; j++) mounted.GetArrayElementAtIndex(j).boundsValue = openings[i].Mounted[j];
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log($"[Ch01SeeThroughOpenings] 洞口 {openings.Count} 个：{string.Join("，", log)}");
        }

        private static IEnumerable<SeeThroughFocus.Opening> OpeningsOf(Transform house, bool right, int index)
        {
            string prefix = right ? "SideR" : "SideL";
            var pieces = house.Cast<Transform>().Where(t => t.name.StartsWith(prefix)).Select(t => t.GetComponent<TexelBlock>()).Where(b => b).ToList();
            var front = pieces.FirstOrDefault(p => p.name == prefix + "Front");
            var back = pieces.FirstOrDefault(p => p.name == prefix + "Back");
            if (!front || !back) yield break;

            float sign = right ? 1 : -1;
            float outer = front.transform.position.x + sign * front.Size.x / 2, inner = front.transform.position.x - sign * front.Size.x / 2;
            float z0 = front.transform.position.z + front.Size.z / 2, z1 = back.transform.position.z - back.Size.z / 2;
            float top = front.transform.position.y + front.Size.y / 2;
            if (z1 - z0 < MinWidth) yield break;

            var gaps = new List<(float Y0, float Y1)>();
            float y = 0;
            foreach (var mid in pieces.Where(p => p.name.StartsWith(prefix + "Mid")).OrderBy(p => p.transform.position.y - p.Size.y / 2))
            {
                float a = mid.transform.position.y - mid.Size.y / 2, b = mid.transform.position.y + mid.Size.y / 2;
                if (a - y >= MinOpening) gaps.Add((y, a));
                y = Mathf.Max(y, b);
            }
            if (top - y >= MinOpening) gaps.Add((y, top));

            foreach (var (y0, y1) in gaps)
            {
                var box = new Bounds();
                float room = inner - sign * RoomReach;
                box.SetMinMax(new Vector3(Mathf.Min(outer, room), y0, z0), new Vector3(Mathf.Max(outer, room), y1, z1));
                var sill = new Bounds(Vector3.zero, Vector3.zero);
                var stand = new Bounds(Vector3.zero, Vector3.zero);
                var mounted = new Bounds[0];
                if (y0 >= MinLedgeHeight)
                {
                    float reach = outer + sign * SillReach, reachIn = inner - sign * SillReach;
                    sill.SetMinMax(new Vector3(Mathf.Min(reach, reachIn), y0 - SillBelow, z0 - SillSide), new Vector3(Mathf.Max(reach, reachIn), y0 + SillHeight, z1 + SillSide));
                    // 猫站的范围：平台到窗口、猫的身高，前后只占路那一段
                    // 墙外面挂的东西：窗口前面一段、后面一段、窗口上面（过梁）。窗口下面不算，猫脚下的平台在那里
                    float mountedA = Mathf.Min(outer, outer + sign * MountedReach), mountedB = Mathf.Max(outer, outer + sign * MountedReach);
                    float wallFront = front.transform.position.z - front.Size.z / 2, wallBack = back.transform.position.z + back.Size.z / 2;
                    Bounds Slab(float a, float b, float c, float d)
                    {
                        var slab = new Bounds();
                        slab.SetMinMax(new Vector3(mountedA, a, c), new Vector3(mountedB, b, d));
                        return slab;
                    }
                    mounted = new[] { Slab(0, top, wallFront - .1f, z0), Slab(0, top, z1, wallBack), Slab(y1, top, z0, z1) };
                    stand.SetMinMax(new Vector3(Mathf.Min(reach, reachIn), y0, z0), new Vector3(Mathf.Max(reach, reachIn), Mathf.Min(y0 + SillHeight, y1), z1));
                }
                yield return new SeeThroughFocus.Opening { Box = box, Sill = sill, Stand = stand, Mounted = mounted, House = index };
            }
        }
    }
}
