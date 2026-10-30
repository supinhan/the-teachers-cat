using TeachersCat.Core;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>准备阶段发布的只读自身运动快照；不把净位移当作分段运动包络。</summary>
    public readonly struct PlatformCharacterStepContext
    {
        public readonly float StepTime;
        public readonly Vector3 StartPosition;
        public readonly float CurrentS;
        public readonly PathMotionRequest FirstMotion, SecondMotion;
        public readonly bool HasSplit;
        internal readonly GameplayPath Path;
        internal readonly ArcLengthTable Table;
        internal readonly Matrix4x4 Pose, PathPose;
        internal readonly Vector3 Center;
        internal readonly float Radius, Height, Skin;

        internal PlatformCharacterStepContext(float stepTime, Vector3 startPosition, float currentS,
            PathMotionRequest firstMotion, PathMotionRequest secondMotion, bool hasSplit,
            PathFollower follower, CharacterController controller)
        {
            StepTime = stepTime; StartPosition = startPosition; CurrentS = currentS;
            FirstMotion = firstMotion; SecondMotion = secondMotion; HasSplit = hasSplit;
            Path = follower.Path; Table = Path.Table;
            Pose = controller.transform.localToWorldMatrix; PathPose = Path.transform.localToWorldMatrix;
            Center = controller.center; Radius = controller.radius; Height = controller.height; Skin = controller.skinWidth;
        }
    }
}
