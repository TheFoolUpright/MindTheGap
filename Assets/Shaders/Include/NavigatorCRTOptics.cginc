#ifndef MIND_THE_GAP_NAVIGATOR_CRT_OPTICS
#define MIND_THE_GAP_NAVIGATOR_CRT_OPTICS

// CRT barrel mapping adapted from @ENDESGA's CC0 example:
// https://www.shadertoy.com/view/ms2fDV
// Rationalized so it also works at the centre and at zero curvature.
float2 NavigatorCRTDeflect(float2 uv, float curvature)
{
    float2 centred = uv * 2.0 - 1.0;
    float radicand = max(0.0, 1.0 - curvature * dot(centred, centred));
    return 0.5 + centred / (1.0 + sqrt(radicand));
}

float NavigatorCRTGlassMask(float2 uv)
{
    float2 edge = min(uv, 1.0 - uv);
    float distance = min(edge.x, edge.y);
    float feather = max(0.001, fwidth(distance));
    return smoothstep(-feather, feather, distance);
}

#endif
