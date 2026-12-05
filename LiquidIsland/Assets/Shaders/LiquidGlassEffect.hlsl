// LiquidGlassEffect.hlsl (ps_3_0 for WPF ShaderEffect)
// Artistic real-time liquid-glass optical approximation:
// - Edge-weighted curved lens UV displacement (simulated refraction, not physically raytraced)
// - Subtle chromatic rim dispersion
// - Cursor-tracking specular caustic highlight + traveling morph sheen
// - Directional Fresnel rim glow + soft inner depth bevel
//
// Compile with Windows SDK fxc.exe:
//   fxc /T ps_3_0 /E main /Fo Assets\Shaders\LiquidGlassEffect.ps Assets\Shaders\LiquidGlassEffect.hlsl

sampler2D inputSampler : register(s0);

// Normalized cursor position (0..1, 0..1) relative to island surface
float2 MousePos : register(c0);
// Aspect ratio (width / height) for isotropic rounded-box SDF
float AspectRatio : register(c1);
// Normalized corner radius relative to half-height (0..1)
float CornerRadius : register(c2);
// Simulated refraction strength (0..0.04)
float RefractionStrength : register(c3);
// Specular reflection intensity (0..1)
float ReflectionIntensity : register(c4);
// Morph sheen travel phase (-0.5..1.5)
float SheenPhase : register(c5);
// Theme luminance bias (0 = dark glass, 1 = light glass)
float LightTheme : register(c6);
// Tint RGBA accent hint
float4 AccentTint : register(c7);

// Signed distance to a centered rounded rectangle in aspect-corrected coordinates
float sdRoundedBox(float2 p, float2 b, float r)
{
    float2 q = abs(p) - b + float2(r, r);
    return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - r;
}

float4 main(float2 uv : TEXCOORD) : COLOR
{
    // Map UV [0..1] to aspect-corrected [-Aspect..Aspect, -1..1]
    float2 centered = (uv - 0.5) * 2.0;
    float2 p = float2(centered.x * AspectRatio, centered.y);
    float2 halfBox = float2(AspectRatio, 1.0);
    float radius = clamp(CornerRadius, 0.02, min(AspectRatio, 1.0));

    float dist = sdRoundedBox(p, halfBox, radius);

    // Distance inward from border (0 at edge, positive inside)
    float inset = max(-dist, 0.0);

    // Compute approximate inward surface normal near the curved bevel
    float2 eps = float2(0.015, 0.0);
    float gx = sdRoundedBox(p + eps.xy, halfBox, radius) - sdRoundedBox(p - eps.xy, halfBox, radius);
    float gy = sdRoundedBox(p + eps.yx, halfBox, radius) - sdRoundedBox(p - eps.yx, halfBox, radius);
    float2 normal2D = normalize(float2(gx, gy) + float2(1e-5, 1e-5));

    // Curved lens rim falloff: strongest displacement near the rounded glass lip
    float rimMask = exp(-inset * 5.5);
    float2 refractedOffset = -normal2D * rimMask * RefractionStrength;
    refractedOffset.x /= max(AspectRatio, 0.001);

    // Subtle RGB dispersion on the glass bevel
    float2 uvR = saturate(uv + refractedOffset * 1.15);
    float2 uvG = saturate(uv + refractedOffset);
    float2 uvB = saturate(uv + refractedOffset * 0.85);

    float4 baseSample = tex2D(inputSampler, uv);
    float r = tex2D(inputSampler, uvR).r;
    float g = tex2D(inputSampler, uvG).g;
    float b = tex2D(inputSampler, uvB).b;
    float4 color = float4(r, g, b, baseSample.a);

    // Cursor-reactive liquid specular caustic
    float2 deltaMouse = (uv - MousePos) * float2(AspectRatio, 1.0);
    float mouseDist = length(deltaMouse);
    float cursorSpecular = exp(-mouseDist * 3.2) * 0.24 * ReflectionIntensity;

    // Traveling sheen band during pill <-> panel morph transitions
    float diagCoord = uv.x * 0.85 + uv.y * 0.25;
    float sheenBand = exp(-pow((diagCoord - SheenPhase) * 5.2, 2.0)) * 0.30 * ReflectionIntensity;

    // Directional Fresnel rim glow (cool blue-white top-left highlight, subtle bottom bounce)
    float topLeftLight = saturate(dot(-normal2D, normalize(float2(0.55, 0.83))));
    float bottomBounce = saturate(dot(-normal2D, normalize(float2(-0.4, -0.9))));
    float edgeStroke = smoothstep(0.14, 0.0, inset);
    float rimLuminance = (topLeftLight * 0.42 + bottomBounce * 0.16) * edgeStroke * ReflectionIntensity;

    // Subtle inner depth shadow just inside the bright bevel
    float innerShadow = exp(-pow((inset - 0.11) * 14.0, 2.0)) * lerp(0.16, 0.07, LightTheme);

    float3 highlightTint = lerp(float3(0.86, 0.93, 1.0), float3(1.0, 1.0, 1.0), LightTheme);
    highlightTint = lerp(highlightTint, AccentTint.rgb, 0.18);

    color.rgb += highlightTint * (cursorSpecular + sheenBand + rimLuminance) * baseSample.a;
    color.rgb -= innerShadow * baseSample.a;

    return saturate(color);
}
