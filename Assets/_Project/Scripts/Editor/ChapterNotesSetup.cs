using System.Linq;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 把章节里的占位音符方块（Gameplay/Fragments 下的 Fragment_*、第 1 章的 Note_T4）换成像素音符贴图，不受场景灯光影响，会上下浮动。
    /// 第 1 章还没有拾取逻辑，这里接上和第 2 章相同的 ChapterNoteField。贴图来自 CC0 的 Pixel notation，见 Art/Collectibles/Notes/SOURCE.txt。可重复运行。
    /// </summary>
    public static class ChapterNotesSetup
    {
        private const string Dir = "Assets/_Project/Art/Collectibles/Notes/";
        private const string FontPath = "Assets/_Project/Localization/Fonts/FusionPixel/FusionPixel12_zh_hans.ttf";
        private const float PixelsPerMeter = 32;
        private static readonly string[] Textures = { "T_Note_Quaver", "T_Note_Beamed", "T_Note_Semiquaver" };

        [MenuItem("Tools/TeachersCat/Setup Chapter Notes")]
        private static void FromMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var active = SceneManager.GetActiveScene().path;
            foreach (string path in new[] { "Assets/_Project/Scenes/Chapters/Ch02_Rain.unity", "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity" })
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                Apply(scene);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            AssetDatabase.SaveAssets();
            if (active != "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity" && !string.IsNullOrEmpty(active)) EditorSceneManager.OpenScene(active, OpenSceneMode.Single);
        }

        public static void Apply(Scene scene)
        {
            var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToList();
            var fragments = all.FirstOrDefault(t => t.name == "Fragments");
            int count = 0;
            if (fragments)
            {
                foreach (Transform note in fragments)
                {
                    Dress(note, VisualOf(note));
                    count++;
                }
                WireField(fragments, all);
            }
            // 第 1 章触发点 4 掉下来的音符：显示由演出控制，只换外观
            var special = all.FirstOrDefault(t => t.name == "Note_T4");
            if (special && special.Find("Visual") is { } visual)
            {
                Dress(special, visual);
                count++;
            }
            Debug.Log($"[ChapterNotesSetup] {scene.name}：音符 {count} 个");
        }

        private static Transform VisualOf(Transform note)
        {
            // 占位方块的渲染器在音符本身上：拾取判定的物体不动，贴图放到子物体上才能浮动
            if (note.TryGetComponent(out TexelBlock block)) Object.DestroyImmediate(block);
            if (note.TryGetComponent(out MeshRenderer renderer)) Object.DestroyImmediate(renderer);
            if (note.TryGetComponent(out MeshFilter filter)) Object.DestroyImmediate(filter);
            var visual = note.Find("Visual");
            if (visual) return visual;
            visual = new GameObject("Visual", typeof(MeshFilter), typeof(MeshRenderer)).transform;
            visual.SetParent(note, false);
            return visual;
        }

        private static void Dress(Transform note, Transform visual)
        {
            if (visual.TryGetComponent(out TexelBlock block)) Object.DestroyImmediate(block);
            // 按名字固定选一种，重新生成时不会变
            int hash = note.name.Aggregate(17, (h, c) => h * 31 + c);
            string name = Textures[Mathf.Abs(hash) % Textures.Length];
            var material = MaterialFor(name);
            var texture = (Texture2D)material.GetTexture("_BaseMap");
            if (!visual.TryGetComponent(out MeshFilter filter)) filter = visual.gameObject.AddComponent<MeshFilter>();
            if (!visual.TryGetComponent(out MeshRenderer renderer)) renderer = visual.gameObject.AddComponent<MeshRenderer>();
            filter.sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            visual.localPosition = Vector3.zero;
            visual.localRotation = Quaternion.identity;
            visual.localScale = new Vector3(texture.width / PixelsPerMeter, texture.height / PixelsPerMeter, 1);
            if (!visual.GetComponent<NoteFloat>()) visual.gameObject.AddComponent<NoteFloat>();
            EditorUtility.SetDirty(visual.gameObject);
        }

        private static Material MaterialFor(string textureName)
        {
            string texturePath = Dir + textureName + ".png";
            var importer = (TextureImporter)AssetImporter.GetAtPath(texturePath);
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();

            string path = Dir + "M_" + textureName.Substring(2) + ".mat";
            var shader = Shader.Find("HD2D/CutoutSprite");   // 和不透明物体一起画：前景房子不透明时盖住音符，半透明时才透出来
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
            material.SetColor("_BaseColor", new Color(1.5f, 1.5f, 1.5f, 1));   // 高于 1：黑暗里也看得见，并带一点光晕
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void WireField(Transform fragments, System.Collections.Generic.List<Transform> all)
        {
            var player = all.Select(t => t.GetComponent<PlayerController>()).FirstOrDefault(p => p);
            var chapter = all.Select(t => t.GetComponent<ChapterDirector>()).FirstOrDefault(c => c);
            if (!player)
            {
                Debug.LogError("[ChapterNotesSetup] 场景里没有 PlayerController");
                return;
            }
            if (!fragments.TryGetComponent(out ChapterNoteField field)) field = fragments.gameObject.AddComponent<ChapterNoteField>();
            var so = new SerializedObject(field);
            var list = so.FindProperty("_notes");
            list.arraySize = fragments.childCount;
            for (int i = 0; i < fragments.childCount; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = fragments.GetChild(i);
            so.FindProperty("_player").objectReferenceValue = player;
            so.FindProperty("_follower").objectReferenceValue = player.GetComponent<PathFollower>();
            so.FindProperty("_chapter").objectReferenceValue = chapter;
            so.FindProperty("_font").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
