#ifndef AD_VOXEL_COMMON_INCLUDED
#define AD_VOXEL_COMMON_INCLUDED

// Hemisphere ambient, set globally by ArtPreviewEnvironment (linear colours, intensity applied).
half4 _AD_AmbientSky;
half4 _AD_AmbientEquator;
half4 _AD_AmbientGround;

// Vertex colours are authored in sRGB (Blender BYTE_COLOR, FBX colors_type=SRGB) and Unity passes
// them through unchanged, so convert to linear when the project renders in linear space.
half4 AD_VertexColour(half4 c)
{
#if UNITY_COLORSPACE_GAMMA
    return c;
#else
    return half4(SRGBToLinear(c.rgb), c.a);
#endif
}

half3 AD_Ambient(half3 n)
{
    half up = n.y;
    half3 a = up >= 0.0h
        ? lerp(_AD_AmbientEquator.rgb, _AD_AmbientSky.rgb, up)
        : lerp(_AD_AmbientEquator.rgb, _AD_AmbientGround.rgb, -up);
    return a;
}

#endif
