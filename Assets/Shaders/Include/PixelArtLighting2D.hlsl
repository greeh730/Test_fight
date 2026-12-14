#ifndef PIXEL_ART_LIGHTING_2D_INCLUDED
#define PIXEL_ART_LIGHTING_2D_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/CombinedShapeLightShared.hlsl"

float _AbyssDisableDarkening;

// Computes screen-space UV snapped to a world-space pixel grid (1 / lightPPU units).
half2 ComputePixelSnappedLightingUV(float3 worldPos, float lightPPU)
{
    float ppu = max(lightPPU, 1.0);
    float2 snappedXY = (floor(worldPos.xy * ppu) + 0.5) / ppu;
    float4 snappedCS = TransformWorldToHClip(float3(snappedXY, worldPos.z));
    half2 uv = half2(ComputeScreenPos(snappedCS / snappedCS.w).xy);
    return saturate(uv);
}

// Quantizes a light RGB value into discrete brightness steps while preserving hue.
half3 QuantizePixelLightRGB(half3 lightRGB, float steps, float maxRange, float gammaVal, float thresholdShift, float minAmbientKeep)
{
    float luma = max(lightRGB.r, max(lightRGB.g, lightRGB.b));
    if (luma <= 1e-5)
        return lightRGB;

    float safeRange = max(maxRange, 0.05);
    float safeGamma = max(gammaVal, 0.05);
    float safeSteps = max(steps, 2.0);

    float norm = max(luma / safeRange, 0.0);
    float shaped = pow(norm, safeGamma) * safeSteps;
    float qBand = max(0.0, floor(shaped + thresholdShift));
    float qNorm = qBand / safeSteps;
    float qLuma = pow(qNorm, 1.0 / safeGamma) * safeRange;

    qLuma = max(qLuma, luma * saturate(minAmbientKeep));

    return lightRGB * (qLuma / luma);
}

// Samples URP 2D shape lights at the world-snapped UV and applies pixel-art band quantization.
half4 PixelArtCombinedShapeLight(
    in SurfaceData2D surfaceData,
    in InputData2D inputData,
    float3 worldPos,
    float lightPPU,
    float lightSteps,
    float lightMaxRange,
    float lightGamma,
    float thresholdShift,
    float minAmbientKeep,
    float pixelLightBlend)
{
#if defined(DEBUG_DISPLAY)
    half4 debugColor = 0;
    if (CanDebugOverrideOutputColor(surfaceData, inputData, debugColor))
    {
        return debugColor;
    }
#endif

    half alpha = surfaceData.alpha;
    if (alpha == 0.0)
        discard;

    half4 color = half4(surfaceData.albedo, alpha);
    if (_AbyssDisableDarkening > 0.5)
    {
        return color;
    }

    const half4 mask = surfaceData.mask;

    half2 snappedUV = ComputePixelSnappedLightingUV(worldPos, lightPPU);
    half2 lightingUV = lerp(inputData.lightingUV, snappedUV, saturate(pixelLightBlend));

#if USE_SHAPE_LIGHT_TYPE_0
    half4 shapeLight0 = SAMPLE_TEXTURE2D(_ShapeLightTexture0, sampler_ShapeLightTexture0, lightingUV);
    if (any(_ShapeLightMaskFilter0))
    {
        half4 processedMask = (1 - _ShapeLightInvertedFilter0) * mask + _ShapeLightInvertedFilter0 * (1 - mask);
        shapeLight0 *= dot(processedMask, _ShapeLightMaskFilter0);
    }
    half4 shapeLight0Modulate = shapeLight0 * _ShapeLightBlendFactors0.x;
    half4 shapeLight0Additive = shapeLight0 * _ShapeLightBlendFactors0.y;
#else
    half4 shapeLight0Modulate = 0;
    half4 shapeLight0Additive = 0;
#endif

#if USE_SHAPE_LIGHT_TYPE_1
    half4 shapeLight1 = SAMPLE_TEXTURE2D(_ShapeLightTexture1, sampler_ShapeLightTexture1, lightingUV);
    if (any(_ShapeLightMaskFilter1))
    {
        half4 processedMask = (1 - _ShapeLightInvertedFilter1) * mask + _ShapeLightInvertedFilter1 * (1 - mask);
        shapeLight1 *= dot(processedMask, _ShapeLightMaskFilter1);
    }
    half4 shapeLight1Modulate = shapeLight1 * _ShapeLightBlendFactors1.x;
    half4 shapeLight1Additive = shapeLight1 * _ShapeLightBlendFactors1.y;
#else
    half4 shapeLight1Modulate = 0;
    half4 shapeLight1Additive = 0;
#endif

#if USE_SHAPE_LIGHT_TYPE_2
    half4 shapeLight2 = SAMPLE_TEXTURE2D(_ShapeLightTexture2, sampler_ShapeLightTexture2, lightingUV);
    if (any(_ShapeLightMaskFilter2))
    {
        half4 processedMask = (1 - _ShapeLightInvertedFilter2) * mask + _ShapeLightInvertedFilter2 * (1 - mask);
        shapeLight2 *= dot(processedMask, _ShapeLightMaskFilter2);
    }
    half4 shapeLight2Modulate = shapeLight2 * _ShapeLightBlendFactors2.x;
    half4 shapeLight2Additive = shapeLight2 * _ShapeLightBlendFactors2.y;
#else
    half4 shapeLight2Modulate = 0;
    half4 shapeLight2Additive = 0;
#endif

#if USE_SHAPE_LIGHT_TYPE_3
    half4 shapeLight3 = SAMPLE_TEXTURE2D(_ShapeLightTexture3, sampler_ShapeLightTexture3, lightingUV);
    if (any(_ShapeLightMaskFilter3))
    {
        half4 processedMask = (1 - _ShapeLightInvertedFilter3) * mask + _ShapeLightInvertedFilter3 * (1 - mask);
        shapeLight3 *= dot(processedMask, _ShapeLightMaskFilter3);
    }
    half4 shapeLight3Modulate = shapeLight3 * _ShapeLightBlendFactors3.x;
    half4 shapeLight3Additive = shapeLight3 * _ShapeLightBlendFactors3.y;
#else
    half4 shapeLight3Modulate = 0;
    half4 shapeLight3Additive = 0;
#endif

    half4 finalOutput;
#if !USE_SHAPE_LIGHT_TYPE_0 && !USE_SHAPE_LIGHT_TYPE_1 && !USE_SHAPE_LIGHT_TYPE_2 && !USE_SHAPE_LIGHT_TYPE_3
    finalOutput = color;
#else
    half4 finalModulate = shapeLight0Modulate + shapeLight1Modulate + shapeLight2Modulate + shapeLight3Modulate;
    half4 finalAdditive = shapeLight0Additive + shapeLight1Additive + shapeLight2Additive + shapeLight3Additive;

    half3 quantModulate = QuantizePixelLightRGB(finalModulate.rgb, lightSteps, lightMaxRange, lightGamma, thresholdShift, minAmbientKeep);
    half3 quantAdditive = QuantizePixelLightRGB(finalAdditive.rgb, lightSteps, lightMaxRange, lightGamma, thresholdShift, minAmbientKeep);

    finalModulate.rgb = lerp(finalModulate.rgb, quantModulate, saturate(pixelLightBlend));
    finalAdditive.rgb = lerp(finalAdditive.rgb, quantAdditive, saturate(pixelLightBlend));

    finalOutput = _HDREmulationScale * (color * finalModulate + finalAdditive);
#endif

    finalOutput.a = alpha;
    return max(0, finalOutput);
}

#endif // PIXEL_ART_LIGHTING_2D_INCLUDED
