// Art Direction v1: stylised gradient sky with a soft sun, used as the skybox material.
Shader "Voxelheim/ArtDirection/SkyGradient"
{
    Properties
    {
        _Top ("Zenith", Color) = (0.20, 0.47, 0.86, 1)
        _Horizon ("Horizon", Color) = (0.70, 0.84, 0.95, 1)
        _Bottom ("Below Horizon", Color) = (0.62, 0.74, 0.82, 1)
        _Exponent ("Gradient Exponent", Range(0.1, 3)) = 0.55
        [HDR] _SunColor ("Sun", Color) = (1.6, 1.45, 1.15, 1)
        _SunSize ("Sun Size", Range(0.0005, 0.05)) = 0.006
        _SunGlow ("Sun Glow", Range(0, 1)) = 0.25
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Top;
                half4 _Horizon;
                half4 _Bottom;
                half _Exponent;
                half4 _SunColor;
                half _SunSize;
                half _SunGlow;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.dir = input.positionOS.xyz;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                half3 c = d.y >= 0
                    ? lerp(_Horizon.rgb, _Top.rgb, pow(saturate(d.y), _Exponent))
                    : lerp(_Horizon.rgb, _Bottom.rgb, saturate(-d.y * 4.0));
                float s = dot(d, _MainLightPosition.xyz);
                c += _SunColor.rgb * smoothstep(1.0 - _SunSize, 1.0 - _SunSize * 0.6, s);
                c += _SunColor.rgb * _SunGlow * pow(saturate(s), 12.0);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
