using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TeachersCat.Narrative
{
    /// <summary>位移：片段内把绑定物体从 From 移到 To（世界坐标），可选缓入缓出。用于人物行走与镜头横摇的注视点。</summary>
    [Serializable]
    public sealed class TransformMoveClip : PlayableAsset, ITimelineClipAsset
    {
        public Vector3 From;
        public Vector3 To;
        public bool Ease = true;
        [Tooltip("按物理步移动：镜头跟着猫走时打开。镜头和猫都按物理步前进，这个物体每帧移动的话，相对画面会一顿一顿、看起来有重影")]
        public bool PhysicsStep;

        public ClipCaps clipCaps => ClipCaps.None;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            var playable = ScriptPlayable<TransformMoveBehaviour>.Create(graph);
            var behaviour = playable.GetBehaviour();
            behaviour.From = From;
            behaviour.To = To;
            behaviour.Ease = Ease;
            behaviour.PhysicsStep = PhysicsStep;
            return playable;
        }
    }

    [Serializable]
    public sealed class TransformMoveBehaviour : PlayableBehaviour
    {
        public Vector3 From;
        public Vector3 To;
        public bool Ease;
        public bool PhysicsStep;
        private double _fixedStart;
        private bool _started;

        /// <summary>片段时间换成跟物理步走的时间：只在物理步时前进；时间被跳过（跳过对白）时重新对齐。</summary>
        public double StepTime(double time)
        {
            if (!PhysicsStep) return time;
            double stepped = Time.fixedTimeAsDouble - _fixedStart;
            if (_started && System.Math.Abs(stepped - time) <= .1) return stepped;
            _started = true;
            _fixedStart = Time.fixedTimeAsDouble - time;
            return time;
        }

        public Vector3 Evaluate(double time, double duration)
        {
            float t = duration > 0 ? Mathf.Clamp01((float)(time / duration)) : 1;
            return Vector3.Lerp(From, To, Ease ? Mathf.SmoothStep(0, 1, t) : t);
        }
    }
}
