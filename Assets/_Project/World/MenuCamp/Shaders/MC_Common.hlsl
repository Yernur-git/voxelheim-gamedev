#ifndef MC_COMMON_INCLUDED
#define MC_COMMON_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

// Main menu camp: globals set by MenuCampAtmosphere while the camp is shown (linear colours, intensity applied).
// Own names (_MC_*), so the game world's _AD_* globals and URP fog are never touched.
half4 _MC_AmbSky;
half4 _MC_AmbEquator;
half4 _MC_AmbGround;
half4 _MC_SkyTop;
half4 _MC_SkyMid;
half4 _MC_SkyHorizon;
half4 _MC_SkyBottom;
half4 _MC_SunColor;       // rgb glow colour around the sun, a = glow strength
float4 _MC_SunDir;        // xyz towards the sun (normalised)
half4 _MC_FireColor;      // rgb * intensity of the campfire light
float4 _MC_FirePos;       // xyz world position, w = range (m)
half4 _MC_FogParams;      // x start (m), y end (m), z max amount, w height fade (1/m)
half4 _MC_FogColor;       // rgb dusk haze tint, a = share of the tint against the sky colour behind
half _MC_GlowStrength;    // emissive voxels (vertex alpha 0)
half _MC_FireFlicker;     // 0..2, 1 = steady (glows and the ground light)

half4 MC_VertexColour(half4 c)
{
#if UNITY_COLORSPACE_GAMMA
    return c;
#else
    return half4(SRGBToLinear(c.rgb), c.a);
#endif
}

half3 MC_Ambient(half3 n)
{
    half up = n.y;
    return up >= 0.0h
        ? lerp(_MC_AmbEquator.rgb, _MC_AmbSky.rgb, up)
        : lerp(_MC_AmbEquator.rgb, _MC_AmbGround.rgb, -up);
}

// Dusk sky: purple zenith, pink/orange horizon, a warm glow around the low sun.
half3 MC_SkyColour(float3 d)
{
    float h = d.y;
    half3 c = lerp(_MC_SkyHorizon.rgb, _MC_SkyMid.rgb, smoothstep(0.02, 0.28, h));
    c = lerp(c, _MC_SkyTop.rgb, smoothstep(0.22, 0.85, h));
    float s = saturate(dot(normalize(float3(d.x, max(d.y, 0.0) * 0.6, d.z)), _MC_SunDir.xyz));
    half low = 1.0h - smoothstep(0.0, 0.45, h);
    c += _MC_SunColor.rgb * _MC_SunColor.a * (pow(s, 6.0) * 0.75h + pow(s, 40.0) * 0.9h) * low;
    c = h < 0.0 ? lerp(c, _MC_SkyBottom.rgb, saturate(-h * 6.0)) : c;
    return c;
}

// Distance haze towards the sky colour in the view direction (aerial perspective); thinner higher up.
half3 MC_ApplyFog(half3 colour, float3 positionWS)
{
    float3 v = positionWS - _WorldSpaceCameraPos;
    float dist = length(v);
    half f = saturate((dist - _MC_FogParams.x) / max(_MC_FogParams.y - _MC_FogParams.x, 0.01));
    f = f * f * (3.0h - 2.0h * f) * _MC_FogParams.z;
    f *= saturate(1.0h - max(positionWS.y - _MC_FirePos.y, 0.0) * _MC_FogParams.w);
    half3 haze = lerp(MC_SkyColour(v / max(dist, 0.001)), _MC_FogColor.rgb, _MC_FogColor.a);
    return lerp(colour, haze, f);
}

// The campfire: one warm point light from globals (no URP additional light needed on any quality tier).
half3 MC_FireLight(float3 positionWS, half3 n)
{
    float3 l = _MC_FirePos.xyz - positionWS;
    float d = length(l);
    half atten = saturate(1.0h - d / max(_MC_FirePos.w, 0.01));
    atten = atten * atten * (0.75h + 0.25h * atten);
    half ndl = saturate(dot(n, l / max(d, 0.001)) * 0.75h + 0.25h);
    return _MC_FireColor.rgb * atten * ndl;
}

#endif
