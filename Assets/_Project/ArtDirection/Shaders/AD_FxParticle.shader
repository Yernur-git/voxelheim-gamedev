// Animation & Combat Polish: particles for hits and spells.
// _Soft = 1: additive soft round glow (flashes, sparks, motes); _Soft = 0: opaque voxel chips (debris,
// smoke cubes) with simple main-light shading so they read as solid blocks. Colour comes from the
// particle vertex colour.
Shader "Voxelheim/ArtDirection/FxParticle"
{
    Properties
    {
        [Toggle] _Soft ("Soft Additive Glow", Float) = 1
        _Intensity ("Intensity", Range(0, 4)) = 1.5
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 1
        [Enum(Off, 0, On, 1)] _ZWrite ("ZWrite", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }
        Blend [_SrcBlend] [_DstBlend]
        ZWrite [_ZWrite]
        Cull Back

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Soft;
                half _Intensity;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; half3 normalWS : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                if (_Soft > 0.5h)
                {
                    float2 d = i.uv * 2.0 - 1.0;
                    half r = saturate(1.0h - dot(d, d));
                    half a = r * r * i.color.a;
                    return half4(i.color.rgb * _Intensity * (0.6h + 0.4h * r), a);
                }

                Light light = GetMainLight();
                half ndl = saturate(dot(normalize(i.normalWS), light.direction));
                half3 c = i.color.rgb * (0.55h + 0.45h * ndl * light.color);
                return half4(c, 1.0h);
            }
            ENDHLSL
        }
    }
}
