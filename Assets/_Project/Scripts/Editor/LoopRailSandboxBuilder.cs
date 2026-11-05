using System;
using System.IO;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

namespace TeachersCat.Editor
{
    /// <summary>独立圆环轨道试验场；不会覆盖已有场景与配置。</summary>
    public static class LoopRailSandboxBuilder
    {
        private const string Root = "Assets/_Project/Scenes/Sandbox/LoopRail";
        private const string ScenePath = Root + "/LoopRail.unity";
        public static void BuildBatch() => Build();
        [MenuItem("TeachersCat/Sandbox/Build Loop Rail sandbox")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("请退出运行模式后生成圆环试验场。");
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (Directory.Exists(Root)) throw new InvalidOperationException("圆环试验场已存在，不会覆盖：" + Root);
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader) throw new InvalidOperationException("缺少URP Unlit Shader。");
            Directory.CreateDirectory(Root); AssetDatabase.Refresh();
            var config = ScriptableObject.CreateInstance<GameConfig>();
            AssetDatabase.CreateAsset(config, Root + "/GameConfig_LoopRail.asset");
            var ground = MaterialAsset("M_Ground", shader, new Color(.25f, .4f, .5f));
            var railMaterial = MaterialAsset("M_Rail", shader, new Color(1, .6f, .2f));
            var catMaterial = MaterialAsset("M_Player", shader, new Color(1, .9f, .3f));
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, Application.isBatchMode ? NewSceneMode.Single : NewSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                var root = new GameObject("LoopRailSandbox").transform;
                var pathObject = Child(root, "StraightPath", Vector3.zero);
                var container = pathObject.AddComponent<SplineContainer>();
                var spline = new Spline();
                spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
                spline.Add(new BezierKnot(Vector3.right * 60), TangentMode.Linear);
                container.Spline = spline;
                var path = pathObject.AddComponent<GameplayPath>(); path.Rebuild();
                Box(root, "Approach", new Vector3(4.85f, -.5f, 0), new Vector3(9.7f, 1, 4), ground);
                Box(root, "Landing", new Vector3(31, -3.5f, 0), new Vector3(38, 1, 6), ground);
                Box(root, "SafetyFloor", new Vector3(25, -12.5f, 0), new Vector3(70, 1, 12), ground);
                var railObject = Child(root, "CircularLoop_R4", new Vector3(10, .03f, 0));
                var rail = railObject.AddComponent<CircularLoopRail>(); rail.Configure(4, 360, .5f, 2, 15);
                var line = railObject.AddComponent<LineRenderer>();
                line.sharedMaterial = railMaterial; line.useWorldSpace = true; line.widthMultiplier = .09f; line.positionCount = 129;
                for (int i = 0; i <= 128; i++)
                {
                    float angle = i * Mathf.PI * 2 / 128;
                    line.SetPosition(i, railObject.transform.position + Vector3.right * (4 * Mathf.Sin(angle)) + Vector3.up * (4 * (1 - Mathf.Cos(angle))));
                }
                var entrance = Child(root, "Acceleration_20mps", new Vector3(4, .7f, 0));
                entrance.AddComponent<BoxCollider>().size = new Vector3(.2f, 2, 3);
                entrance.AddComponent<AccelerationTrigger>().Configure(new AccelerationMotionConfig(20, 100, 15), 1);
                var capture = Child(root, "LoopRailEntry", new Vector3(9.9f, .6f, 0));
                capture.AddComponent<BoxCollider>().size = new Vector3(.3f, 2, 3);
                capture.AddComponent<LoopRailTrigger>().Configure(rail);
                var player = Child(root, "Player_MoveRightIntoLoop", new Vector3(2, .03f, 0)); player.SetActive(false);
                var cc = player.AddComponent<CharacterController>();
                cc.height = 1.5f; cc.radius = .25f; cc.center = Vector3.up * .75f;
                cc.skinWidth = .01f; cc.stepOffset = 0; cc.minMoveDistance = 0; cc.slopeLimit = 45;
                var follower = player.AddComponent<PathFollower>();
                var followerData = new SerializedObject(follower); followerData.FindProperty("_path").objectReferenceValue = path; followerData.ApplyModifiedPropertiesWithoutUndo();
                follower.Initialize(path, 2);
                var controller = player.AddComponent<PlayerController>();
                var visualRoot = Child(player.transform, "RailVisualRoot", Vector3.zero).transform;
                var visual = GameObject.CreatePrimitive(PrimitiveType.Capsule); visual.name = "PlayerVisual";
                visual.transform.SetParent(visualRoot, false); visual.transform.localPosition = Vector3.up * .75f; visual.transform.localScale = new Vector3(.5f, .75f, .5f);
                UnityEngine.Object.DestroyImmediate(visual.GetComponent<Collider>()); visual.GetComponent<Renderer>().sharedMaterial = catMaterial;
                controller.ConfigureRailVisual(visualRoot);
                var setup = player.AddComponent<PlayerRuntimeSetup>();
                var setupData = new SerializedObject(setup); setupData.FindProperty("_gameConfig").objectReferenceValue = config; setupData.ApplyModifiedPropertiesWithoutUndo();
                player.SetActive(true);
                var cameraObject = Child(root, "MainCamera", new Vector3(24, 7, -50)); cameraObject.tag = "MainCamera";
                var camera = cameraObject.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 18; camera.farClipPlane = 150;
                cameraObject.transform.LookAt(new Vector3(24, 1, 0)); cameraObject.AddComponent<AudioListener>();
                if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new InvalidOperationException("无法保存圆环试验场。");
                AssetDatabase.SaveAssets();
            }
            finally
            {
                if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            }
            EditorSceneManager.OpenScene(ScenePath);
            Debug.Log("圆环试验场已生成：按D向右行走，自动加速进入橙色圆环，绕圈后沿切线飞出并落地。轨道可视线不含实体碰撞。");
        }
        private static GameObject Child(Transform parent, string name, Vector3 position)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = position; return go;
        }
        private static void Box(Transform parent, string name, Vector3 center, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name; go.transform.SetParent(parent, false);
            go.transform.localPosition = center; go.transform.localScale = size; go.GetComponent<Renderer>().sharedMaterial = material;
        }
        private static Material MaterialAsset(string name, Shader shader, Color color)
        {
            var material = new Material(shader) { name = name }; material.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(material, Root + "/" + name + ".mat"); return material;
        }
    }
}
