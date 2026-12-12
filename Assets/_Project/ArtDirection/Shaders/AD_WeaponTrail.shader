// Animation & Combat Polish: weapon swoosh ribbon and soft particle glow.
// Vertex colour carries tint and fade; uv.x = age (0 new .. 1 old), uv.y = across the ribbon (0 base .. 1 tip).
// Brightest near the blade tip and at the leading edge, transparent toward the hilt and the tail.
Shader "Voxelheim/ArtDirection/WeaponTrail"
{
    Properties
    {
        _Intensity ("Intensity", Range(0, 4)) = 1.4
        _EdgePower ("Tip Bias", Range(0.2, 4)) = 1.6
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha One

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Intensity;
                half _EdgePower;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half across = pow(saturate(i.uv.y), _EdgePower);           // fade toward the hilt
                half lead = 1.0h - saturate(i.uv.x);                        // fade toward the tail
                half core = smoothstep(0.55h, 1.0h, i.uv.y) * lead * lead;  // hot line along the tip path
                half a = saturate(i.color.a * across * lead);
                half3 c = i.color.rgb * _Intensity + core * 0.6h;
                return half4(c, a);
            }
            ENDHLSL
        }
    }
}
