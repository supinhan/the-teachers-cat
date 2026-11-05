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
    /// <summary>隔离的加速、45度下坡、出口弹射与落地试验场；不覆盖已有内容。</summary>
    public static class AccelerationSandboxBuilder
    {
        private const string Root = "Assets/_Project/Scenes/Sandbox/Acceleration";
        private const string ScenePath = Root + "/AccelerationTriggers.unity";

        public static void BuildBatch() => Build();

        [MenuItem("TeachersCat/Sandbox/Build Acceleration Trigger sandbox")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("请退出运行模式后生成加速试验场。");
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (Directory.Exists(Root))
                throw new InvalidOperationException("加速试验场目录已存在；请先保留或迁移，不会覆盖：" + Root);
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader) throw new InvalidOperationException("缺少URP Unlit Shader。");
            Directory.CreateDirectory(Root);
            AssetDatabase.Refresh();
            var config = ScriptableObject.CreateInstance<GameConfig>();
            AssetDatabase.CreateAsset(config, Root + "/GameConfig_Acceleration.asset");
            Material ground = MaterialAsset("M_Ground", shader, new Color(.25f, .4f, .5f));
            Material boost = MaterialAsset("M_Acceleration", shader, new Color(.2f, .9f, .4f));
            Material launch = MaterialAsset("M_Launch", shader, new Color(1f, .6f, .1f));
            Material playerMaterial = MaterialAsset("M_Player", shader, new Color(1f, .9f, .3f));
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
                Application.isBatchMode ? NewSceneMode.Single : NewSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                var root = new GameObject("AccelerationSandbox").transform;
                var pathObject = Child(root, "StraightPath", Vector3.zero);
                var splineContainer = pathObject.AddComponent<SplineContainer>();
                var spline = new Spline();
                spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
                spline.Add(new BezierKnot(new Vector3(75, 0, 0)), TangentMode.Linear);
                splineContainer.Spline = spline;
                var path = pathObject.AddComponent<GameplayPath>();
                path.Rebuild();
                Box(root, "Runway_Top4", new Vector3(5, 3.5f, 0), new Vector3(10, 1, 4), ground);
                Ramp(root, "Downhill45", new Vector2(10, 4), new Vector2(14, 0), ground);
                Box(root, "ValleyRunway", new Vector3(19, -.5f, 0), new Vector3(10, 1, 4), ground);
                Ramp(root, "LaunchUphill45", new Vector2(24, 0), new Vector2(28, 4), ground);
                Box(root, "Landing_Runout", new Vector3(56.5f, -.5f, 0), new Vector3(37, 1, 6), ground);
                Box(root, "SafetyFloor", new Vector3(37.5f, -12.5f, 0), new Vector3(90, 1, 12), ground);

                var entrance = Child(root, "Acceleration_20mps", new Vector3(5, 5, 0));
                entrance.AddComponent<BoxCollider>().size = new Vector3(.3f, 2, 3);
                entrance.AddComponent<AccelerationTrigger>().Configure(new AccelerationMotionConfig(20, 30, 5), 1);
                Box(root, "AccelerationMarker", new Vector3(5, 4.03f, 0), new Vector3(.3f, .04f, 3), boost).GetComponent<Collider>().enabled = false;
                var outlet = Child(root, "LaunchOutlet_45degrees", new Vector3(27.85f, 4.6f, 0));
                outlet.AddComponent<BoxCollider>().size = new Vector3(.25f, 2, 3);
                outlet.AddComponent<LaunchRampTrigger>().Configure(45);
                Box(root, "LaunchMarker", new Vector3(27.85f, 4.05f, 0), new Vector3(.25f, .05f, 3), launch).GetComponent<Collider>().enabled = false;

                var player = Child(root, "Player_MoveRightToEnterGreenTrigger", new Vector3(2, 4.03f, 0));
                player.SetActive(false);
                var cc = player.AddComponent<CharacterController>();
                cc.height = 1.5f; cc.radius = .25f; cc.center = Vector3.up * .75f;
                cc.skinWidth = .01f; cc.stepOffset = 0; cc.minMoveDistance = 0; cc.slopeLimit = 45;
                var follower = player.AddComponent<PathFollower>();
                var followerData = new SerializedObject(follower);
                followerData.FindProperty("_path").objectReferenceValue = path;
                followerData.ApplyModifiedPropertiesWithoutUndo();
                follower.Initialize(path, 2);
                player.AddComponent<PlayerController>();
                var setup = player.AddComponent<PlayerRuntimeSetup>();
                var setupData = new SerializedObject(setup);
                setupData.FindProperty("_gameConfig").objectReferenceValue = config;
                setupData.ApplyModifiedPropertiesWithoutUndo();
                var visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                visual.name = "PlayerVisual";
                visual.transform.SetParent(player.transform, false);
                visual.transform.localPosition = Vector3.up * .75f;
                visual.transform.localScale = new Vector3(.5f, .75f, .5f);
                UnityEngine.Object.DestroyImmediate(visual.GetComponent<Collider>());
                visual.GetComponent<Renderer>().sharedMaterial = playerMaterial;
                player.SetActive(true);
                var cameraObject = Child(root, "MainCamera", new Vector3(35, 13, -55));
                cameraObject.tag = "MainCamera";
                var camera = cameraObject.AddComponent<Camera>();
                camera.orthographic = true; camera.orthographicSize = 24;
                camera.farClipPlane = 200;
                cameraObject.transform.LookAt(new Vector3(35, 3, 0));
                cameraObject.AddComponent<AudioListener>();
                var light = Child(root, "DirectionalLight", Vector3.zero).AddComponent<Light>();
                light.type = LightType.Directional; light.intensity = 1;
                light.transform.rotation = Quaternion.Euler(45, -30, 0);
                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                    throw new InvalidOperationException("无法保存加速试验场。");
                AssetDatabase.SaveAssets();
            }
            finally
            {
                if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            }
            EditorSceneManager.OpenScene(ScenePath);
            Debug.Log("加速试验场已生成。向右进入绿色标记，经过45度下坡，再沿上坡到橙色出口弹射；落地退出加速。重新播放可重试。");
        }

        private static GameObject Child(Transform parent, string name, Vector3 position)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.transform.localPosition = position; return go;
        }
        private static GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name;
            go.transform.SetParent(parent, false); go.transform.localPosition = center;
            go.transform.localScale = size; go.GetComponent<Renderer>().sharedMaterial = material;
            return go;
        }
        private static void Ramp(Transform root, string name, Vector2 start, Vector2 end, Material material)
        {
            Vector2 tangent = (end - start).normalized;
            Vector2 normal = new Vector2(-tangent.y, tangent.x);
            Vector2 center = (start + end) * .5f - normal * .1f;
            var go = Box(root, name, new Vector3(center.x, center.y, 0),
                new Vector3(Vector2.Distance(start, end), .2f, 4), material);
            go.transform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg);
        }
        private static Material MaterialAsset(string name, Shader shader, Color color)
        {
            var material = new Material(shader) { name = name };
            material.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(material, Root + "/" + name + ".mat");
            return material;
        }
    }
}
