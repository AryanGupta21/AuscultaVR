#ifndef AUSCULTAVR_REVEAL_COMMON
#define AUSCULTAVR_REVEAL_COMMON

// Set by AnatomyRevealController. xyz: world position, w: radius in metres.
float4 _RevealSphere;
// 0 leaves the surface whole; 1 opens it fully.
float _RevealAmount;
// Share of the radius used for the soft edge.
float _RevealSoftness;
// How far the surface opens at the centre.
float _RevealOpacity;
// How far bone thins inside the reveal, so the lungs behind the ribs can be seen.
float _RevealBoneFade;
// Half the chest's width from the patient's centre line. Skin beyond it stays whole, so the arms do.
float _RevealHalfWidth;

// 1 at the centre of the reveal, 0 outside it.
float RevealMask(float3 positionWS)
{
    if (_RevealAmount <= 0.0) return 0.0;
    float radius = max(_RevealSphere.w, 0.0001);
    float distanceToCentre = distance(positionWS, _RevealSphere.xyz);
    float mask = smoothstep(radius, radius * (1.0 - _RevealSoftness), distanceToCentre) * _RevealAmount * _RevealOpacity;
#if defined(_REVEAL_BONE)
    mask *= _RevealBoneFade;
#else
    mask *= 1.0 - smoothstep(_RevealHalfWidth * 0.95, _RevealHalfWidth * 1.15, abs(positionWS.x));
#endif
    return mask;
}

// Dithered cut: stays opaque, so there is no transparency sorting. Skin opens only on the side facing
// the viewer: its inner face stays as a dark chest cavity, so the room never shows through the body.
void RevealClip(float3 positionWS, float2 screenPosition, bool isFrontFace)
{
#if defined(_REVEAL_BONE)
    // Bones show only inside the reveal, so a shoulder blade close under the skin cannot poke out.
    clip(max(_RevealSphere.w, 0.0001) - distance(positionWS, _RevealSphere.xyz));
#else
    if (!isFrontFace) return;
#endif
    float mask = RevealMask(positionWS);
    float noise = frac(52.9829189 * frac(dot(screenPosition, float2(0.06711056, 0.00583715))));
    clip(noise + 0.0001 - mask);
}

#endif
