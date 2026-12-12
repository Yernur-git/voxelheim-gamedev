// Art Direction v1: voxel water. Vertex colour holds depth tint (shallow -> deep), alpha blended,
// sun glint, sky fresnel and a blocky sparkle snapped to the 0.25 m terrain grid.
Shader "Voxelheim/ArtDirection/VoxelWater"
{
    Properties
    {
        _Alpha ("Alpha", Range(0, 1)) = 0.78
        _SkyColor ("Fresnel Sky", Color) = (0.72, 0.86, 0.97, 1)
        _Glint ("Glint", Range(0, 2)) = 0.7
        _Sparkle ("Sparkle", Range(0, 1)) = 0.12
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "AD_VoxelCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Alpha;
                half4 _SkyColor;
                half _Glint;
                half _Sparkle;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 color : COLOR;
                half fogFactor : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = pos.positionCS;
                o.positionWS = pos.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.color = AD_VertexColour(input.color);
                o.fogFactor = ComputeFogFactor(pos.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS);
                half3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half ndl = saturate(dot(n, sun.direction));
                half3 lit = i.color.rgb * (sun.color * ndl * lerp(0.55h, 1.0h, sun.shadowAttenuation) + AD_Ambient(n));

                half fres = pow(1.0h - saturate(dot(n, v)), 4.0h);
                lit = lerp(lit, _SkyColor.rgb, fres * 0.6h);

                half3 h = normalize(sun.direction + v);
                lit += sun.color * pow(saturate(dot(n, h)), 120.0h) * _Glint * sun.shadowAttenuation;

                // blocky sparkle on the 0.25 m grid
                float2 cell = floor(i.positionWS.xz / 0.25);
                float s = sin(cell.x * 1.7 + _Time.y * 1.3) * sin(cell.y * 1.3 - _Time.y * 1.1);
                lit += step(0.82, s) * _Sparkle * n.y;

                lit = MixFog(lit, i.fogFactor);
                return half4(lit, lerp(_Alpha, 1.0h, fres * 0.5h));
            }
            ENDHLSL
        }
    }

    FallBack Off
}
