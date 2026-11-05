using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 第 1 章地面与小镇重建（见 Docs/chapter1/第1章房屋与路线规划.md）：Ground 沙盒按新路线（主街上，C、I 正面凸出）与扩大的进深重新烘焙地面，
    /// 写回 T_Ch01_GroundBake.png，第 1 章的 Ground_Ch01 网格按新进深拉长；沿街 11 栋以外的小镇房屋按新布局重建灰盒（Body，部分带 Roof），
    /// 游戏平面南侧的为前景（登记到 SeeThroughFocus 的遮挡物），北侧为后景。地平线地面按 Ground_Ch01 的远边自动接上。
    /// </summary>
    public static class Ch01GroundRebuild
    {
        public const int Depth = 150;
        private const string GroundScene = "Assets/_Project/Scenes/Sandbox/Ground/Ground.unity";
        private const string ChapterScene = "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity";
        private const string BakePath = "Assets/_Project/Art/Environment/Ch01_Funeral/Ground/T_Ch01_GroundBake.png";
        private const string SparklePath = "Assets/_Project/Art/Environment/Ch01_Funeral/Ground/T_Ch01_GroundSparkle.png";
        private const string GroundMaterialPath = "Assets/_Project/Art/Environment/Ch01_Funeral/Ground/M_Ch01_Ground.mat";
        private static readonly Vector3 GroundOrigin = new(-66, 0, -50.5f);   // 格 (0, 0) 的世界位置

        [MenuItem("Tools/TeachersCat/House Sandbox/Rebuild Ch01 Ground And Town")]
        public static void Run()
        {
            // 1. Ground 沙盒烘焙
            var ground = EditorSceneManager.OpenScene(GroundScene, OpenSceneMode.Single);
            var grid = Object.FindObjectsByType<GroundGrid>(FindObjectsSortMode.None).First();
            var gso = new SerializedObject(grid);
            int oldDepth = gso.FindProperty("_depth").intValue;
            gso.FindProperty("_depth").intValue = Depth;
            gso.ApplyModifiedPropertiesWithoutUndo();
            var painter = Object.FindObjectsByType<TownGround>(FindObjectsSortMode.None).First();
            painter.Bake();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var town = (TownLayout)typeof(TownGround).GetField("_town", flags).GetValue(painter);
            var heights = (float[])typeof(TownGround).GetField("_heights", flags).GetValue(painter);
            var texture = (Texture2D)typeof(TownGround).GetField("_texture", flags).GetValue(painter);
            // 烘焙出的贴图已不可读：经渲染纹理读回再存 PNG
            var rt = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(texture, rt);
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            var copy = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
            copy.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
            copy.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(BakePath, copy.EncodeToPNG());
            Object.DestroyImmediate(copy);

            // 闪点遮罩（地面辅助图的 G 通道）：单通道 PNG，地面材质勾选 Wet Sparkle 后在街灯照到处闪
            var aux = (Texture2D)typeof(TownGround).GetField("_aux", flags).GetValue(painter);
            rt = RenderTexture.GetTemporary(aux.width, aux.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(aux, rt);
            RenderTexture.active = rt;
            var auxCopy = new Texture2D(aux.width, aux.height, TextureFormat.RGBA32, false, true);
            auxCopy.ReadPixels(new Rect(0, 0, aux.width, aux.height), 0, 0);
            auxCopy.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            var rgba = auxCopy.GetPixels32();
            var mask = new byte[rgba.Length];
            for (int i = 0; i < rgba.Length; i++) mask[i] = rgba[i].g;
            var maskTex = new Texture2D(aux.width, aux.height, TextureFormat.R8, false, true);
            maskTex.SetPixelData(mask, 0);
            maskTex.Apply();
            File.WriteAllBytes(SparklePath, maskTex.EncodeToPNG());
            Object.DestroyImmediate(auxCopy);
            Object.DestroyImmediate(maskTex);
            AssetDatabase.ImportAsset(SparklePath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            var groundMaterial = AssetDatabase.LoadAssetAtPath<Material>(GroundMaterialPath);
            groundMaterial.SetTexture("_SparkleMap", AssetDatabase.LoadAssetAtPath<Texture2D>(SparklePath));
            groundMaterial.SetFloat("_Sparkle", 1);
            groundMaterial.SetFloat("_SparkleStrength", 6f);
            groundMaterial.EnableKeyword("_SPARKLE_ON");
            EditorUtility.SetDirty(groundMaterial);
            AssetDatabase.SaveAssetIfDirty(groundMaterial);
            EditorSceneManager.MarkSceneDirty(ground);
            EditorSceneManager.SaveScene(ground);
            AssetDatabase.ImportAsset(BakePath, ImportAssetOptions.ForceUpdate);
            int planeCount = ChapterPlane.Ch01.Length;

            // 2. 第 1 章
            var scene = EditorSceneManager.OpenScene(ChapterScene, OpenSceneMode.Single);
            GameObject Root(string n) => scene.GetRootGameObjects().First(g => g.name == n);
            var env = Root("[Environment]").transform;
            var groundGo = env.Find("Ground_Ch01");
            var mesh = groundGo.GetComponent<MeshFilter>().sharedMesh;
            var v = mesh.vertices;
            float minZ = v.Min(p => p.z), maxZ = v.Max(p => p.z), scale = (float)Depth / oldDepth;
            if (Mathf.Abs(maxZ - minZ - Depth) > .01f)
            {
                for (int i = 0; i < v.Length; i++) v[i].z = minZ + (v[i].z - minZ) * Depth / (maxZ - minZ);
                mesh.vertices = v;
                mesh.RecalculateBounds();
                EditorUtility.SetDirty(mesh);
            }

            // 3. 小镇房屋：删掉旧的（没有 FrontWall 的），按新布局重建
            var townRoot = env.Find("Town");
            var old = townRoot.Cast<Transform>().Where(h => !h.Find("FrontWall") && h.Find("Body")).ToList();
            var focus = Object.FindObjectsByType<SeeThroughFocus>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(f => f.gameObject.scene == scene);
            var fso = new SerializedObject(focus);
            var occluderList = fso.FindProperty("_occluders");
            var oldOccluders = new HashSet<Transform>();
            for (int i = 0; i < occluderList.arraySize; i++)
                if (occluderList.GetArrayElementAtIndex(i).objectReferenceValue is Transform t) oldOccluders.Add(t);
            Material Mat(bool front, string child) => old.Where(h => oldOccluders.Contains(h) == front && h.Find(child))
                .Select(h => h.Find(child).GetComponent<Renderer>().sharedMaterial).FirstOrDefault();
            var bodyFront = Mat(true, "Body"); var bodyBack = Mat(false, "Body");
            var roofFront = Mat(true, "Roof") ?? bodyFront; var roofBack = Mat(false, "Roof") ?? bodyBack;
            var roofTemplate = old.Select(h => h.Find("Roof")).FirstOrDefault(r => r && r.GetComponent<TexelBlock>());
            var roofShape = roofTemplate ? roofTemplate.GetComponent<TexelBlock>().BlockShape : TexelBlock.Shape.Prism;
            var roofEuler = roofTemplate ? roofTemplate.eulerAngles : Vector3.zero;
            foreach (var h in old) Object.DestroyImmediate(h.gameObject);

            float street = GroundOrigin.z + 44 - ChapterPlane.StreetInset;   // 主街上游戏平面的 z
            var random = new System.Random(3);
            var occluders = new List<Transform>();
            int index = planeCount, front = 0, back = 0;
            for (int k = planeCount; k < town.Houses.Count; k++)
            {
                var r = town.Houses[k].Rect;
                Vector3 min = GroundOrigin + new Vector3(r.xMin, 0, r.yMin), max = GroundOrigin + new Vector3(r.xMax, 0, r.yMax);
                if (max.x < -10) continue;   // 墓地与大道里不放
                float h = heights[k];
                bool isFront = max.z < street;
                var root = new GameObject($"House_{index++:00}").transform;
                root.SetParent(townRoot, false);
                var body = NewBlock("Body", root, TexelBlock.Shape.Box, new Vector3(max.x - min.x, h, max.z - min.z), new Vector3((min.x + max.x) / 2, h / 2, (min.z + max.z) / 2), isFront ? bodyFront : bodyBack);
                if (random.NextDouble() < .55)
                {
                    float rise = Mathf.Clamp((max.z - min.z) * .3f, 2, 4.5f);
                    var roof = NewBlock("Roof", root, roofShape, new Vector3(max.x - min.x, rise, max.z - min.z), new Vector3((min.x + max.x) / 2, h + rise / 2, (min.z + max.z) / 2), isFront ? roofFront : roofBack);
                    roof.transform.eulerAngles = roofEuler;
                }
                if (isFront) { occluders.Add(root); front++; } else back++;
            }
            // 遮挡物：沿街 11 栋以外原来登记的不再存在，换成新的前景
            var keep = Enumerable.Range(0, occluderList.arraySize).Select(i => occluderList.GetArrayElementAtIndex(i).objectReferenceValue as Transform).Where(t => t).ToList();
            occluderList.arraySize = 0;
            foreach (var t in keep.Concat(occluders))
            {
                occluderList.InsertArrayElementAtIndex(occluderList.arraySize);
                occluderList.GetArrayElementAtIndex(occluderList.arraySize - 1).objectReferenceValue = t;
            }
            fso.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[Ch01GroundRebuild] 地面 {town.Width}×{town.Depth} 米；小镇房屋 前景 {front} 栋、后景 {back} 栋");
        }

        private static TexelBlock NewBlock(string name, Transform parent, TexelBlock.Shape shape, Vector3 size, Vector3 center, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            var block = go.AddComponent<TexelBlock>();
            block.BlockShape = shape;
            block.Size = size;
            block.Rebuild();
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return block;
        }
    }
}
