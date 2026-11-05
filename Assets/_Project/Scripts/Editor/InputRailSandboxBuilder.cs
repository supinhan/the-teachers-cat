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
    /// <summary>两段方向输入驱动曲线轨道的独立试验场，不包含第四章破云。</summary>
    public static class InputRailSandboxBuilder
    {
        private const string Root = "Assets/_Project/Scenes/Sandbox/InputRail";
        private const string ScenePath = Root + "/InputRail.unity";
        public static void BuildBatch() => Build();
        [MenuItem("TeachersCat/Sandbox/Build Input Rail sandbox")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("请退出运行模式后生成输入轨道试验场。");
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (Directory.Exists(Root)) throw new InvalidOperationException("试验场已存在，不会覆盖：" + Root);
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader) throw new InvalidOperationException("缺少URP Unlit Shader。");
            Directory.CreateDirectory(Root); AssetDatabase.Refresh();
            var config = ScriptableObject.CreateInstance<GameConfig>(); AssetDatabase.CreateAsset(config, Root + "/GameConfig_InputRail.asset");
            var ground = MaterialAsset("M_Ground", shader, new Color(.25f, .4f, .5f));
            var green = MaterialAsset("M_Right", shader, new Color(.2f, 1, .4f));
            var yellow = MaterialAsset("M_Left", shader, new Color(1, .75f, .15f));
            var cat = MaterialAsset("M_Player", shader, new Color(1, .9f, .3f));
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, Application.isBatchMode ? NewSceneMode.Single : NewSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                var root = new GameObject("InputRailSandbox").transform;
                var pathObject = Child(root, "GameplayPath", Vector3.zero);
                var pathContainer = pathObject.AddComponent<SplineContainer>();
                var pathSpline = new Spline(); pathSpline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear); pathSpline.Add(new BezierKnot(Vector3.right * 80), TangentMode.Linear);
                pathContainer.Spline = pathSpline; var path = pathObject.AddComponent<GameplayPath>(); path.Rebuild();
                Box(root, "Approach", new Vector3(4.85f, -.5f, 0), new Vector3(9.7f, 1, 4), ground);
                Box(root, "Landing", new Vector3(40, -6.5f, 0), new Vector3(80, 1, 8), ground);
                var railObject = Child(root, "InputSpline_RightThenLeft", new Vector3(10, .03f, 0));
                var railContainer = railObject.AddComponent<SplineContainer>();
                var spline = new Spline();
                foreach (Vector3 p in new[] { Vector3.zero, new Vector3(5,-2,0), new Vector3(10,0,0), new Vector3(12,6,0), new Vector3(8,10,0), new Vector3(4,6,0), new Vector3(8,2,0), new Vector3(12,6,0) })
                    spline.Add(new BezierKnot(p), TangentMode.AutoSmooth);
                railContainer.Spline = spline;
                var rail = railObject.AddComponent<SplineInputRail>();
                rail.Configure(new[] { new RailInputSection(0,1,60,20,45), new RailInputSection(.45f,-1,60,20,45) }, .5f, 1.5f, 20); rail.Rebuild();
                var line = railObject.AddComponent<LineRenderer>(); line.sharedMaterial = green; line.useWorldSpace = true; line.widthMultiplier = .08f; line.positionCount = 257;
                for (int i=0;i<=256;i++) line.SetPosition(i, railObject.transform.TransformPoint((Vector3)SplineUtility.EvaluatePosition(spline, i/256f)));
                var switchPoint = rail.EvaluateDistance(rail.Length * .45f);
                var marker = Child(root, "SwitchToLeft_YellowMarker", switchPoint); marker.transform.position = switchPoint;
                var markerBox = GameObject.CreatePrimitive(PrimitiveType.Cube); markerBox.name = "SwitchPlatform_VisualOnly"; markerBox.transform.SetParent(marker.transform,false); markerBox.transform.localPosition = Vector3.down * .15f; markerBox.transform.localScale = new Vector3(2,.1f,2);
                UnityEngine.Object.DestroyImmediate(markerBox.GetComponent<Collider>()); markerBox.GetComponent<Renderer>().sharedMaterial = yellow;
                Label(root, "第一段：按住 D / →", new Vector3(6,2,0), new Color(.2f,1,.4f));
                Label(root, "黄色标记后：切换 A / ←", switchPoint + Vector3.up * 2, Color.yellow, true);
                var acceleration = Child(root, "AccelerationEntry", new Vector3(4,.6f,0)); acceleration.AddComponent<BoxCollider>().size = new Vector3(.2f,2,3); acceleration.AddComponent<AccelerationTrigger>().Configure(new AccelerationMotionConfig(20,100,20),1);
                var capture = Child(root, "InputRailCapture", new Vector3(9.9f,.6f,0)); capture.AddComponent<BoxCollider>().size = new Vector3(.3f,2,3); capture.AddComponent<InputRailTrigger>().Configure(rail);
                var player = Child(root, "Player", new Vector3(2,.03f,0)); player.SetActive(false);
                var cc = player.AddComponent<CharacterController>(); cc.height=1.5f; cc.radius=.25f; cc.center=Vector3.up*.75f; cc.skinWidth=.01f; cc.stepOffset=0; cc.minMoveDistance=0; cc.slopeLimit=45;
                var follower=player.AddComponent<PathFollower>(); var followerData=new SerializedObject(follower); followerData.FindProperty("_path").objectReferenceValue=path; followerData.ApplyModifiedPropertiesWithoutUndo(); follower.Initialize(path,2);
                var controller=player.AddComponent<PlayerController>(); var visualRoot=Child(player.transform,"RailVisualRoot",Vector3.zero).transform;
                var visual=GameObject.CreatePrimitive(PrimitiveType.Capsule); visual.transform.SetParent(visualRoot,false); visual.transform.localPosition=Vector3.up*.75f; visual.transform.localScale=new Vector3(.5f,.75f,.5f); UnityEngine.Object.DestroyImmediate(visual.GetComponent<Collider>()); visual.GetComponent<Renderer>().sharedMaterial=cat; controller.ConfigureRailVisual(visualRoot);
                var setup=player.AddComponent<PlayerRuntimeSetup>(); var data=new SerializedObject(setup); data.FindProperty("_gameConfig").objectReferenceValue=config; data.ApplyModifiedPropertiesWithoutUndo(); player.SetActive(true);
                var cameraObject=Child(root,"MainCamera",new Vector3(27,7,-55)); cameraObject.tag="MainCamera"; var camera=cameraObject.AddComponent<Camera>(); camera.orthographic=true; camera.orthographicSize=22; camera.farClipPlane=150; cameraObject.transform.LookAt(new Vector3(27,2,0)); cameraObject.AddComponent<AudioListener>();
                if(!EditorSceneManager.SaveScene(scene,ScenePath)) throw new InvalidOperationException("无法保存输入轨道试验场。"); AssetDatabase.SaveAssets();
            }
            finally { if(scene.IsValid()&&scene.isLoaded) EditorSceneManager.CloseScene(scene,true); if(previous.IsValid()&&previous.isLoaded) SceneManager.SetActiveScene(previous); }
            EditorSceneManager.OpenScene(ScenePath); Debug.Log("输入轨道试验场已生成：第一段按右，黄色标记后改按左；错误方向减速。显示线无碰撞，不含破云。");
        }
        private static GameObject Child(Transform parent,string name,Vector3 p) { var go=new GameObject(name); go.transform.SetParent(parent,false); go.transform.localPosition=p; return go; }
        private static void Box(Transform parent,string name,Vector3 p,Vector3 size,Material material) { var go=GameObject.CreatePrimitive(PrimitiveType.Cube); go.name=name; go.transform.SetParent(parent,false); go.transform.localPosition=p; go.transform.localScale=size; go.GetComponent<Renderer>().sharedMaterial=material; }
        private static Material MaterialAsset(string name,Shader shader,Color color) { var m=new Material(shader){name=name}; m.SetColor("_BaseColor",color); AssetDatabase.CreateAsset(m,Root+"/"+name+".mat"); return m; }
        private static void Label(Transform root,string text,Vector3 p,Color color,bool world=false) { var go=Child(root,text,p); if(world)go.transform.position=p; var mesh=go.AddComponent<TextMesh>(); mesh.text=text; mesh.fontSize=32; mesh.characterSize=.12f; mesh.color=color; mesh.anchor=TextAnchor.MiddleCenter; }
    }
}
