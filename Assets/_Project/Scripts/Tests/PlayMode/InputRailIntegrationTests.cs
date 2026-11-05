using System.Collections;
using System.Reflection;
using NUnit.Framework;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.TestTools;

namespace TeachersCat.Tests
{
    public sealed class InputRailIntegrationTests
    {
        private GameObject _root;
        private PlayerController _player;
        private CharacterController _cc;
        private GameplayPath _path;
        private SplineInputRail _rail;
        private Transform _visual;
        private bool _inputEnabled;
        private float _timeScale;
        private static readonly WaitForFixedUpdate Fixed=new WaitForFixedUpdate();
        private Vector3 Point(float x,float y=.03f)=>_root.transform.position+new Vector3(x,y,0);
        private GameObject Child(string name,Vector3 p) { var go=new GameObject(name); go.transform.SetParent(_root.transform,false); go.transform.localPosition=p; return go; }
        private void Box(string name,Vector3 p,Vector3 size) { Child(name,p).AddComponent<BoxCollider>().size=size; }
        [SetUp] public void SetUp()
        {
            _timeScale=Time.timeScale; Time.timeScale=1; _inputEnabled=GameServices.Input.GameplayEnabled; GameServices.Input.SetGameplayEnabled(true); GameServices.Input.ClearGameplayState(); while(GameServices.Input.TryDequeue(out _)){}
            _root=new GameObject("InputRailIntegrationTests"); _root.SetActive(false); _root.transform.position=new Vector3(6100,200,6100);
            var pathContainer=Child("Path",Vector3.zero).AddComponent<SplineContainer>(); var pathSpline=new Spline(); pathSpline.Add(new BezierKnot(Vector3.zero),TangentMode.Linear); pathSpline.Add(new BezierKnot(Vector3.right*80),TangentMode.Linear); pathContainer.Spline=pathSpline; _path=pathContainer.gameObject.AddComponent<GameplayPath>(); _path.Rebuild();
            Box("Approach",new Vector3(4.85f,-.5f,0),new Vector3(9.7f,1,4)); Box("Landing",new Vector3(35,-6.5f,0),new Vector3(90,1,8));
            var railContainer=Child("Rail",new Vector3(10,.03f,0)).AddComponent<SplineContainer>(); var spline=new Spline();
            foreach(Vector3 p in new[]{Vector3.zero,new Vector3(5,-2,0),new Vector3(10,0,0),new Vector3(12,6,0),new Vector3(8,10,0),new Vector3(4,6,0),new Vector3(8,2,0),new Vector3(12,6,0)}) spline.Add(new BezierKnot(p),TangentMode.AutoSmooth);
            railContainer.Spline=spline; _rail=railContainer.gameObject.AddComponent<SplineInputRail>(); _rail.Configure(new[]{new RailInputSection(0,1,60,20,45),new RailInputSection(.45f,-1,60,20,45)},.5f,1.5f,20); _rail.Rebuild();
            var acceleration=Child("Acceleration",new Vector3(4,.6f,0)); acceleration.AddComponent<BoxCollider>().size=new Vector3(.2f,2,3); acceleration.AddComponent<AccelerationTrigger>().Configure(new AccelerationMotionConfig(20,100,20),1);
            var capture=Child("Capture",new Vector3(9.9f,.6f,0)); capture.AddComponent<BoxCollider>().size=new Vector3(.3f,2,3); capture.AddComponent<InputRailTrigger>().Configure(_rail);
            var player=Child("Player",new Vector3(2,.03f,0)); _cc=player.AddComponent<CharacterController>(); _cc.height=1.5f; _cc.radius=.25f; _cc.center=Vector3.up*.75f; _cc.skinWidth=.01f; _cc.stepOffset=0; _cc.minMoveDistance=0; _cc.slopeLimit=45; player.AddComponent<PathFollower>().Initialize(_path,2); _player=player.AddComponent<PlayerController>(); _visual=new GameObject("RailVisualRoot").transform; _visual.SetParent(player.transform,false); _player.ConfigureRailVisual(_visual);
        }
        private IEnumerator StartPlayer() { _root.SetActive(true); Physics.SyncTransforms(); Assert.That(_player.TryInitialize(new PlayerMotionConfig(),ChapterAbilitySet.Initial,_path,Point(2)),Is.True); for(int i=0;i<6;i++) yield return Fixed; Assert.That(_player.IsGrounded,Is.True); }
        private static void Move(int direction) { var f=typeof(InputReader).GetField("_queue",BindingFlags.Instance|BindingFlags.NonPublic); Assert.That(f,Is.Not.Null); ((InputCommandQueue)f.GetValue(GameServices.Input)).RecordMove(direction,GameServices.Input.CurrentTime); }
        [UnityTearDown] public IEnumerator TearDown() { if(_player)_player.Shutdown(); if(_root)Object.Destroy(_root); GameServices.Input.ClearGameplayState(); while(GameServices.Input.TryDequeue(out _)){} GameServices.Input.SetGameplayEnabled(_inputEnabled); Time.timeScale=_timeScale; yield return null; }
        [UnityTest] public IEnumerator RealEntranceSwitchesRequiredInputAndReleasesToLanding()
        {
            yield return StartPlayer(); Move(1); bool entered=false,second=false,exited=false,landed=false; float maxY=_player.transform.position.y;
            for(int frame=0;frame<800;frame++)
            {
                yield return Fixed;
                entered|=_player.RailMotionActive; maxY=Mathf.Max(maxY,_player.transform.position.y);
                if(_player.RailMotionActive)
                {
                    Assert.That(_cc.enabled,Is.False);
                    if(_player.RailRequiredInput==-1) { second=true; Move(-1); }
                }
                if(entered&&!_player.RailMotionActive)exited=true;
                if(exited&&_player.IsGrounded) { landed=true; break; }
            }
            Assert.That(entered,Is.True,"真实入口必须接轨。"); Assert.That(second,Is.True,"按右前进必须到达要求按左的第二段。"); Assert.That(maxY,Is.GreaterThan(Point(0,7).y)); Assert.That(exited&&landed,Is.True,"正确换向必须切线离轨并落地。"); Assert.That(_cc.enabled,Is.True); Assert.That(Vector3.Dot(_visual.up,Vector3.up),Is.GreaterThan(.99f));
        }
        [UnityTest] public IEnumerator WrongDirectionInSecondSectionLosesSpeedInsteadOfReversingParameter()
        {
            yield return StartPlayer(); Move(1);
            for(int i=0;i<600&&(! _player.RailMotionActive||_player.RailRequiredInput!=-1);i++)yield return Fixed;
            Assert.That(_player.RailMotionActive,Is.True); Assert.That(_player.RailRequiredInput,Is.EqualTo(-1));
            float startSpeed=_player.RailSpeed, startProgress=_player.RailNormalizedProgress;
            for(int i=0;i<12&&_player.RailMotionActive;i++)yield return Fixed;
            Assert.That(_player.RailMotionActive,Is.True); Assert.That(_player.RailSpeed,Is.LessThan(startSpeed-1),"仍按右必须在第二段减速，不能继续自动保速。"); Assert.That(_player.RailNormalizedProgress,Is.GreaterThanOrEqualTo(startProgress),"要求按左不等于把轨道参数倒转。");
            Move(-1); float slow=_player.RailSpeed; for(int i=0;i<10&&_player.RailMotionActive;i++)yield return Fixed;
            Assert.That(_player.RailSpeed,Is.GreaterThan(slow),"及时改按左应重新获得驱动。");
        }
        [UnityTest] public IEnumerator EntryIsBoundedAndRejectsNormalWalkingOrDistantCapture()
        {
            yield return StartPlayer(); Assert.That(_player.TryEnterInputRail(_rail),Is.False); Assert.That(_player.TryStartAcceleration(new AccelerationMotionConfig(20,100,20),1),Is.True); Assert.That(_player.TryEnterInputRail(_rail),Is.False); Assert.That(_cc.enabled,Is.True);
        }
        [UnityTest] public IEnumerator DisabledRailRestoresControllerAndUprightVisual()
        {
            yield return StartPlayer(); Move(1); for(int i=0;i<400&&!_player.RailMotionActive;i++)yield return Fixed;
            Assert.That(_player.RailMotionActive,Is.True); _rail.enabled=false; yield return Fixed; yield return Fixed;
            Assert.That(_player.RailMotionActive,Is.False); Assert.That(_cc.enabled,Is.True); Assert.That(Vector3.Dot(_visual.up,Vector3.up),Is.GreaterThan(.99f));
        }
    }
}
