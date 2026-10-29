namespace TeachersCat.Gameplay
{
    /// <summary>角色规则到三维引擎运动适配的端口。</summary>
    public interface IPlayerMotor
    {
        MotorResult Move(in PathMotionRequest request, float deltaTime);
    }
}
