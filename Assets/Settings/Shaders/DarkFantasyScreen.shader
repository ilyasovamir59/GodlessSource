Shader "Hidden/DarkFantasy/Screen"
{
    // For Full Screen Pass Renderer Feature. Put a material with this shader into "Pass Material".
    Properties
    {
        _Intensity ("Overall Intensity", Range(0,1)) = 1

        [Header(Fog)]
        _FogColorNear ("Fog Color Near", Color) = (0.204,0.286,0.353,1)
        _FogColorFar ("Fog Color Far", Color) = (0.549,0.655,0.737,1)
        _FogStart ("Fog Start (m)", Float) = 4
        _FogDensity ("Fog Density", Range(0,0.2)) = 0.035
        _FogHeight ("Ground Fog Level (world Y)", Float) = 0
        _FogHeightFalloff ("Ground Fog Falloff", Range(0.01,2)) = 0.25
        _GroundFog ("Ground Fog Amount", Range(0,1)) = 0.35
        _SkyFog ("Fog On Sky", Range(0,1)) = 0.85

        [Header(Grading)]
        _Exposure ("Exposure", Range(0.25,3)) = 1
        _Contrast ("Contrast", Range(0.5,1.8)) = 1.12
        _Saturation ("Saturation", Range(0,1.5)) = 0.7
        _ShadowTint ("Shadow Tint", Color) = (0.424,0.502,0.596,1)
        _HighlightTint ("Highlight Tint", Color) = (0.482,0.518,0.549,1)
        _AccentColor ("Accent Color (stays saturated)", Color) = (0.310,0.435,0.878,1)
        _AccentAmount ("Accent Amount", Range(0,1)) = 0.6

        [Header(Bloom)]
        _BloomThreshold ("Bloom Threshold", Range(0,1.5)) = 0.55
        _BloomAmount ("Bloom Amount", Range(0,2)) = 0.6
        _BloomRadius ("Bloom Radius", Range(1,30)) = 10

        [Header(PS2 PS3 Look)]
        _VirtualHeight ("Render Height (0 = native)", Range(0,1080)) = 600
        _ColorLevels ("Color Levels Per Channel", Range(8,256)) = 48
        _Dither ("Dither Amount", Range(0,1)) = 0.8
        _Grain ("Film Grain", Range(0,0.2)) = 0.035
        _Vignette ("Vignette", Range(0,1)) = 0.45
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            Name "DarkFantasyScreen"

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _FogColorNear, _FogColorFar, _ShadowTint, _HighlightTint, _AccentColor;
                float _Intensity, _FogStart, _FogDensity, _FogHeight, _FogHeightFalloff, _GroundFog, _SkyFog;
                float _Exposure, _Contrast, _Saturation, _AccentAmount;
                float _BloomThreshold, _BloomAmount, _BloomRadius;
                float _VirtualHeight, _ColorLevels, _Dither, _Grain, _Vignette;
            CBUFFER_END

            float3 Scene(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb;
            }

            float Hash(float2 p)
            {
                float3 q = frac(float3(p.xyx) * 0.1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float Bayer4(float2 p)
            {
                const float m[16] = { 0, 8, 2, 10,  12, 4, 14, 6,  3, 11, 1, 9,  15, 7, 13, 5 };
                uint2 i = uint2(p) % 4;
                return (m[i.y * 4 + i.x] + 0.5) / 16.0 - 0.5;
            }

            // Soft glow around lanterns and flowers: 16 samples on a spiral
            float3 Bloom(float2 uv)
            {
                float2 radius = float2(_ScreenParams.y / _ScreenParams.x, 1.0) * (_BloomRadius / 540.0);
                float3 sum = 0;
                float total = 0;
                for (int i = 0; i < 16; i++)
                {
                    float r = sqrt((i + 0.5) / 16.0);
                    float a = i * 2.399963;
                    float w = 1.0 - r * 0.7;
                    float3 c = Scene(uv + float2(cos(a), sin(a)) * r * radius);
                    float luma = Luminance(c);
                    sum += c * (max(luma - _BloomThreshold, 0) / max(luma, 1e-4)) * w;
                    total += w;
                }
                return sum / total;
            }

            float4 Frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
                float2 uv = IN.texcoord;

                // Low internal resolution
                float2 res = _ScreenParams.xy;
                if (_VirtualHeight >= 1)
                    res = floor(float2(_VirtualHeight * _ScreenParams.x / _ScreenParams.y, _VirtualHeight));
                float2 pixel = floor(uv * res);
                float2 puv = (pixel + 0.5) / res;

                float3 original = Scene(uv);
                float3 color = Scene(puv);

                // Fog: distance + ground layer
                float depth = SampleSceneDepth(puv);
                #if UNITY_REVERSED_Z
                    bool isSky = depth <= 0.000001;
                    float ndcDepth = depth;
                #else
                    bool isSky = depth >= 0.999999;
                    float ndcDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);
                #endif

                float3 positionWS = ComputeWorldSpacePosition(puv, ndcDepth, UNITY_MATRIX_I_VP);
                float dist = distance(positionWS, _WorldSpaceCameraPos);
                float travelled = max(dist - _FogStart, 0);
                float fog = 1.0 - exp(-travelled * _FogDensity);
                float low = exp(-max(positionWS.y - _FogHeight, 0) * _FogHeightFalloff);
                fog = saturate(fog + _GroundFog * low * saturate(travelled / 15.0) * (1.0 - fog));
                float3 fogColor = lerp(_FogColorNear.rgb, _FogColorFar.rgb, saturate(fog * fog));
                if (isSky)
                {
                    fog = _SkyFog;
                    fogColor = _FogColorFar.rgb;
                }
                color = lerp(color, fogColor, fog);

                color += Bloom(puv) * _BloomAmount;
                color *= _Exposure;

                // Grading is done in gamma space, so that sliders behave evenly in the dark range
                float3 g = LinearToSRGB(saturate(color));
                float luma = dot(g, float3(0.2126, 0.7152, 0.0722));

                float3 accent = LinearToSRGB(_AccentColor.rgb);
                float3 chroma = g - dot(g, 1.0 / 3.0);
                float3 accentChroma = accent - dot(accent, 1.0 / 3.0);
                float match = dot(chroma, accentChroma) / max(length(chroma) * length(accentChroma), 1e-4);
                float keep = smoothstep(0.65, 0.95, match) * smoothstep(0.02, 0.12, length(chroma)) * _AccentAmount;

                float3 graded = lerp(luma.xxx, g, lerp(_Saturation, 1.15, keep));
                // Split toning. A tint of mid grey (sRGB 0.5) changes nothing.
                float3 tint = lerp(LinearToSRGB(_ShadowTint.rgb), LinearToSRGB(_HighlightTint.rgb), smoothstep(0.05, 0.75, luma));
                tint /= max(dot(tint, float3(0.2126, 0.7152, 0.0722)), 1e-4);
                graded *= lerp(tint, 1.0, keep);
                graded = (graded - 0.35) * _Contrast + 0.35;

                // Vignette, grain, dithered color depth
                float2 d = uv - 0.5;
                graded *= 1.0 - _Vignette * smoothstep(0.15, 0.75, length(d));
                float frame = floor(_Time.y * 24.0);
                graded += (Hash(pixel + frame * 17.13) - 0.5) * _Grain;
                float levels = max(floor(_ColorLevels) - 1.0, 1.0);
                graded = floor(saturate(graded) * levels + 0.5 + Bayer4(pixel) * _Dither) / levels;

                float3 result = SRGBToLinear(saturate(graded));
                return float4(lerp(original, result, _Intensity), 1);
            }
            ENDHLSL
        }
    }
}
