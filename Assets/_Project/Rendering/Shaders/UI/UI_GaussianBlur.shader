// 界面的毛玻璃背景：可分离的 9 点高斯模糊，Graphics.Blit 用。_Direction 是 (1,0) 或 (0,1)，乘纹素大小和 _Spread
Shader "Hidden/TeachersCat/UIGaussianBlur"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Direction ("Direction", Vector) = (1, 0, 0, 0)
        _Spread ("Spread", Float) = 1
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float4 _Direction;
            float _Spread;

            fixed4 frag (v2f_img i) : SV_Target
            {
                float2 step = _Direction.xy * _MainTex_TexelSize.xy * _Spread;
                // sigma 约 2 的高斯权重（双线性采样合并成 5 次）
                fixed4 color = tex2D(_MainTex, i.uv) * 0.2270270270;
                color += tex2D(_MainTex, i.uv + step * 1.3846153846) * 0.3162162162;
                color += tex2D(_MainTex, i.uv - step * 1.3846153846) * 0.3162162162;
                color += tex2D(_MainTex, i.uv + step * 3.2307692308) * 0.0702702703;
                color += tex2D(_MainTex, i.uv - step * 3.2307692308) * 0.0702702703;
                color.a = 1;
                return color;
            }
            ENDCG
        }
    }
}
