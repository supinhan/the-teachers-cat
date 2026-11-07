using System.Linq;
using TeachersCat.Gameplay;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 第 2 章的暴雨和雷电（可重复运行）：Renderer 上加 StormRainFeature，[Lighting]/Storm 放 StormController，
    /// 落雷的占位方块换成分叉闪电 LightningBoltView。Build Ch02 Scene 或 Ch02FlowBuilder 重建落雷后要再跑。
    /// </summary>
    public static class Ch02StormSetup
    {
        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch02_Rain.unity";
        private const string RendererPath = "Assets/Settings/PC_Renderer.asset";
        private const string BoltMaterialPath = "Assets/_Project/Rendering/Materials/M_LightningBolt.mat";
        private const string WarningMaterialPath = "Assets/_Project/Rendering/Materials/M_LightningWarning.mat";
        private const float BoltTime = .42f;

        [MenuItem("Tools/TeachersCat/Setup Ch02 Storm")]
        private static void FromMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            AddFeature();
            AddNoteFeature();
            var storm = Controller(scene);
            Bolt(scene, storm);
            Warning(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[Ch02StormSetup] 完成");
        }

        // 音符画在后处理之后（第 1、2 章共用这个 Renderer）
        private static void AddNoteFeature()
        {
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            var existing = data.rendererFeatures.OfType<NoteOverlayFeature>().FirstOrDefault();
            if (existing)
            {
                existing.SetActive(true);
                return;
            }
            var feature = ScriptableObject.CreateInstance<NoteOverlayFeature>();
            feature.name = nameof(NoteOverlayFeature);
            feature.SetActive(true);
            AssetDatabase.AddObjectToAsset(feature, data);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long id);
            var so = new SerializedObject(data);
            var list = so.FindProperty("m_RendererFeatures");
            var map = so.FindProperty("m_RendererFeatureMap");
            list.arraySize++;
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = feature;
            map.arraySize++;
            map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
            so.ApplyModifiedPropertiesWithoutUndo();
            feature.Create();
            EditorUtility.SetDirty(data);
        }

        private static void AddFeature()
        {
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            var feature = data.rendererFeatures.OfType<StormRainFeature>().FirstOrDefault();
            if (!feature)
            {
                feature = ScriptableObject.CreateInstance<StormRainFeature>();
                feature.name = nameof(StormRainFeature);
                AssetDatabase.AddObjectToAsset(feature, data);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long id);
                var so = new SerializedObject(data);
                var list = so.FindProperty("m_RendererFeatures");
                var map = so.FindProperty("m_RendererFeatureMap");
                list.arraySize++;
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = feature;
                map.arraySize++;
                map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            var settings = new SerializedObject(feature);
            settings.FindProperty("_shader").objectReferenceValue = Shader.Find("HD2D/StormRain");
            settings.ApplyModifiedPropertiesWithoutUndo();
            feature.Create();
            EditorUtility.SetDirty(feature);
            EditorUtility.SetDirty(data);
        }

        private static StormController Controller(Scene scene)
        {
            var lighting = scene.GetRootGameObjects().First(g => g.name == "[Lighting]").transform;
            var holder = lighting.Find("Storm") ?? new GameObject("Storm").transform;
            holder.SetParent(lighting, false);
            return holder.GetComponent<StormController>() ?? holder.gameObject.AddComponent<StormController>();
        }

        // 预警：占位方块换成一张面片，HD2D/WarningColumn 画成半透明的像素圆柱。宽 1 米（一列）、高 44 米
        private static void Warning(Scene scene)
        {
            var strikes = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<LightningStrikes>(true)).First();
            var warning = (GameObject)new SerializedObject(strikes).FindProperty("_warning").objectReferenceValue;
            if (warning.TryGetComponent<BoxCollider>(out var box)) Object.DestroyImmediate(box);
            if (warning.TryGetComponent<TexelBlock>(out var block)) Object.DestroyImmediate(block);
            warning.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            warning.transform.localScale = new Vector3(1, 44, 1);
            var material = AssetDatabase.LoadAssetAtPath<Material>(WarningMaterialPath);
            if (!material)
            {
                material = new Material(Shader.Find("HD2D/WarningColumn"));
                AssetDatabase.CreateAsset(material, WarningMaterialPath);
            }
            var renderer = warning.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.enabled = true;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            EditorUtility.SetDirty(warning);
        }

        private static void Bolt(Scene scene, StormController storm)
        {
            var strikes = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<LightningStrikes>(true)).First();
            var so = new SerializedObject(strikes);
            so.FindProperty("_storm").objectReferenceValue = storm;
            so.FindProperty("_boltTime").floatValue = BoltTime;
            var bolt = (GameObject)so.FindProperty("_bolt").objectReferenceValue;
            so.ApplyModifiedPropertiesWithoutUndo();

            if (bolt.TryGetComponent<BoxCollider>(out var box)) Object.DestroyImmediate(box);
            // 占位方块的 TexelBlock 会改写网格，换成闪电自己的网格
            if (bolt.TryGetComponent<TexelBlock>(out var block)) Object.DestroyImmediate(block);
            bolt.GetComponent<MeshFilter>().sharedMesh = null;
            if (!bolt.GetComponent<LightningBoltView>()) bolt.AddComponent<LightningBoltView>();
            var renderer = bolt.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = BoltMaterial();
            renderer.enabled = true;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            EditorUtility.SetDirty(bolt);
        }

        private static Material BoltMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(BoltMaterialPath);
            if (material) return material;
            material = new Material(Shader.Find("HD2D/LightningBolt"));
            AssetDatabase.CreateAsset(material, BoltMaterialPath);
            return material;
        }
    }
}
