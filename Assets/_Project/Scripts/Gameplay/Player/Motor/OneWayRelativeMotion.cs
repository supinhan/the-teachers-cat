using System;

namespace TeachersCat.Gameplay
{
    /// <summary>相对子步单向顶面判定。不执行碰撞查询，不修改任何碰撞对；XZ支撑范围由调用方验证。</summary>
    public static class OneWayRelativeMotion
    {
        public enum Decision { Ignore, Block }

        /// <summary>
        /// 以本子步开始的间隙及相对位移判定，而非平台移动后的当前top。
        /// 从下方开始的子步始终穿过，安全越顶后的下一相对下降子步才恢复阻挡。
        /// 原本被外部忽略的碰撞对不应调用此函数夺取所有权。
        /// </summary>
        public static Decision Evaluate(float footBefore, float footAfter,
            float topBefore, float topAfter, float tolerance)
        {
            Check(footBefore, nameof(footBefore)); Check(footAfter, nameof(footAfter));
            Check(topBefore, nameof(topBefore)); Check(topAfter, nameof(topAfter));
            Check(tolerance, nameof(tolerance));
            if (tolerance < 0)
                throw new ArgumentOutOfRangeException(nameof(tolerance), "[OneWayRelativeMotion] 容差不得小于零。");
            double gapBefore = (double)footBefore - topBefore;
            double relativeDelta = ((double)footAfter - footBefore) - ((double)topAfter - topBefore);
            return gapBefore >= -tolerance && relativeDelta <= 0.000001
                ? Decision.Block : Decision.Ignore;
        }

        private static void Check(float value, string name)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                throw new ArgumentOutOfRangeException(name, "[OneWayRelativeMotion] 输入必须为有限数值。");
        }
    }
}
