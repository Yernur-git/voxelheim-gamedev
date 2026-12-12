// Main menu camp: campfire particles (flame cubes, sparks, embers, smoke, fireflies, lantern halos).
// Colour from the particle vertex colour; _Soft = 1 gives a round soft sprite, 0 a solid square (pixel look).
// Additive by default (_SrcBlend One, _DstBlend One); smoke uses alpha blending (SrcAlpha / OneMinusSrcAlpha).
Shader "Voxelheim/MenuCamp/FireParticle"
{
    Properties
    {
        [Toggle] _Soft ("Soft Round", Float) = 1
        _Intensity ("Intensity", Range(0, 8)) = 2
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 1
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }
        Blend [_SrcBlend] [_DstBlend]
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "MC_Common.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Soft;
                half _Intensity;
                half _SrcBlend;
                half _DstBlend;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half shape = 1.0h;
                if (_Soft > 0.5h)
                {
                    float2 d = i.uv * 2.0 - 1.0;
                    half r = saturate(1.0h - dot(d, d));
                    shape = r * r;
                }
                half4 c = i.color;
                if (_DstBlend < 1.5h)
                {
                    // additive: colour carries the energy, alpha scales it
                    return half4(c.rgb * _Intensity * c.a * shape, 1.0h);
                }
                // alpha blended (smoke): lit a little by the fire, hazed like the rest of the camp
                half3 col = c.rgb * (MC_Ambient(half3(0, 1, 0)) * 2.0h + _MC_FireColor.rgb * 0.08h);
                col = MC_ApplyFog(col, i.positionWS);
                return half4(col, c.a * shape);
            }
            ENDHLSL
        }
    }
}
