// Defense video recorder (GameplayVideoTests.cs): composites the world render with the UI rendered over black and over
// white. Over black = the UI's premultiplied colour, over white - over black = how much of the world still shows through.
Shader "Hidden/Voxelheim/VideoCompose"
{
    Properties
    {
        _MainTex ("World", 2D) = "black" {}
        _Black ("UI over black", 2D) = "black" {}
        _White ("UI over white", 2D) = "white" {}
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
            sampler2D _Black;
            sampler2D _White;

            fixed4 frag(v2f_img i) : SV_Target
            {
                float3 world = tex2D(_MainTex, i.uv).rgb;
                float3 overBlack = tex2D(_Black, i.uv).rgb;
                float3 overWhite = tex2D(_White, i.uv).rgb;
                return float4(saturate(overBlack + world * saturate(overWhite - overBlack)), 1.0);
            }
            ENDCG
        }
    }
}
