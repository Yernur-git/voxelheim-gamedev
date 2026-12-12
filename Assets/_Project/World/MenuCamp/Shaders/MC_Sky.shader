// Main menu camp: the dusk sky on an inverted sphere around the camp camera (drawn behind everything).
// Gradient and sun glow come from MC_SkyColour (MenuCampAtmosphere globals), plus blocky pixel stars that
// fade in towards the zenith and two thin bands of sunset cloud. No textures.
Shader "Voxelheim/MenuCamp/Sky"
{
    Properties
    {
        _StarDensity ("Star Density", Range(0, 1)) = 0.35
        _StarCells ("Star Cells", Float) = 220
        _CloudColor ("Cloud Colour", Color) = (1, 0.62, 0.55, 1)
        _CloudShade ("Cloud Shade", Color) = (0.45, 0.32, 0.55, 1)
        _CloudAmount ("Cloud Amount", Range(0, 1)) = 0.6
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "RenderPipeline" = "UniversalPipeline" "PreviewType" = "Skybox" }
        Cull Front
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "MC_Common.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _StarDensity;
                float _StarCells;
                half4 _CloudColor;
                half4 _CloudShade;
                half _CloudAmount;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(ws);
            #if UNITY_REVERSED_Z
                o.positionCS.z = o.positionCS.w * 1e-5;
            #else
                o.positionCS.z = o.positionCS.w * (1.0 - 1e-5);
            #endif
                o.dir = ws - _WorldSpaceCameraPos;
                return o;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                half3 c = MC_SkyColour(d);

                // longitude / latitude cells (blocky, pixel-art)
                float lon = atan2(d.x, d.z);
                float lat = asin(clamp(d.y, -1.0, 1.0));

                // clouds: two soft bands above the horizon, lit from the sun side
                float2 cp = float2(lon * 3.2, lat * 14.0);
                float bandA = smoothstep(0.05, 0.12, lat) * (1.0 - smoothstep(0.14, 0.24, lat));
                float bandB = smoothstep(0.20, 0.27, lat) * (1.0 - smoothstep(0.30, 0.40, lat));
                float n = Noise(floor(cp * float2(6.0, 1.0)) / float2(6.0, 1.0) + float2(0.0, 0.0)) * 0.65
                        + Noise(floor(cp * float2(14.0, 2.0)) / float2(7.0, 1.0)) * 0.35;
                float cloud = saturate((n - (1.0 - _CloudAmount)) * 3.0) * max(bandA, bandB * 0.8);
                float sunSide = saturate(dot(normalize(float3(d.x, 0.0, d.z)), normalize(float3(_MC_SunDir.x, 0.0, _MC_SunDir.z))) * 0.5 + 0.5);
                half3 cloudCol = lerp(_CloudShade.rgb, _CloudColor.rgb, sunSide * sunSide);
                c = lerp(c, cloudCol, cloud * 0.85h);

                // stars: one in some cells, brighter towards the zenith, away from the sun
                float2 cell = floor(float2(lon, lat) * _StarCells / 3.14159);
                float h = Hash(cell);
                float2 inCell = frac(float2(lon, lat) * _StarCells / 3.14159);
                float dotStar = step(abs(inCell.x - 0.5), 0.22) * step(abs(inCell.y - 0.5), 0.22);
                float starMask = step(1.0 - _StarDensity * 0.08, h) * dotStar;
                float fade = smoothstep(0.32, 0.9, d.y) * (1.0 - cloud);
                float twinkle = 0.65 + 0.35 * sin(_Time.y * (1.5 + h * 4.0) + h * 40.0);
                c += starMask * fade * twinkle * half3(1.0, 0.95, 0.85) * 0.9h;
                return half4(c, 1.0h);
            }
            ENDHLSL
        }
    }
}
