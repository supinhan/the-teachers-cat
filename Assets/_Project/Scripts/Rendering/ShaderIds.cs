using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>着色器属性 ID 的集中定义；业务代码不得直接使用属性名字符串。</summary>
    public static class ShaderIds
    {
        public static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        public static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        public static readonly int Smoothness = Shader.PropertyToID("_Smoothness");
    }
}
