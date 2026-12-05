// OchreRuin/FullScreen  —  полноэкранный шейдер для URP (Unity 6 / 2022.3+)
// Подключается через Renderer Feature "Full Screen Pass".
// Делает: пикселизацию, туман по глубине (с тёплым свечением к солнцу),
// цветокоррекцию, привязку к палитре Ochre Ruin с дизерингом, виньетку и зерно.
Shader "OchreRuin/FullScreen"
{
    Properties
    {
        [Header(Pixelation)]
        _PixelSize ("Размер пикселя (1 = выкл)", Range(1, 8)) = 3

        [Header(Grade)]
        _Exposure ("Экспозиция", Range(0.2, 4)) = 1.3
        _Contrast ("Контраст", Range(0.5, 2)) = 1.1
        _Saturation ("Насыщенность", Range(0, 1.5)) = 0.85

        [Header(Palette)]
        _PaletteStrength ("Привязка к палитре", Range(0, 1)) = 1
        _DitherStrength ("Сила дизеринга", Range(0, 1)) = 0.8

        [Header(Fog)]
        _FogColor ("Цвет тумана", Color) = (0.28, 0.38, 0.37, 1)
        _FogSunColor ("Цвет тумана к солнцу", Color) = (0.72, 0.65, 0.57, 1)
        _FogDensity ("Плотность тумана", Range(0, 0.05)) = 0.012
        _FogBaseHeight ("Базовая высота тумана", Float) = 0
        _FogHeightFalloff ("Спад тумана с высотой", Range(0, 0.2)) = 0.01
        _SunGlowPower ("Резкость свечения солнца", Range(1, 32)) = 6
        _SkyHaze ("Дымка на небе у горизонта", Range(0, 1)) = 0.6
        _SkyHazeFalloff ("Спад дымки по высоте неба", Range(0.5, 12)) = 3

        [Header(Vignette and Grain)]
        _Vignette ("Виньетка", Range(0, 1)) = 0.45
        _Grain ("Зерно", Range(0, 0.15)) = 0.04
        _GrainFPS ("Частота зерна (кадр/с)", Range(1, 60)) = 12
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off
        Blend Off

        Pass
        {
            Name "OchreRuinFullScreen"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _PixelSize;
                float _Exposure;
                float _Contrast;
                float _Saturation;
                float _PaletteStrength;
                float _DitherStrength;
                float4 _FogColor;
                float4 _FogSunColor;
                float _FogDensity;
                float _FogBaseHeight;
                float _FogHeightFalloff;
                float _SunGlowPower;
                float _SkyHaze;
                float _SkyHazeFalloff;
                float _Vignette;
                float _Grain;
                float _GrainFPS;
            CBUFFER_END

            // ---------------- палитра Ochre Ruin (sRGB) ----------------
            static const float3 kPal[12] =
            {
                float3(0x0a, 0x15, 0x1f) / 255.0,
                float3(0x1b, 0x18, 0x1c) / 255.0,
                float3(0x19, 0x1d, 0x29) / 255.0,
                float3(0x1d, 0x27, 0x2f) / 255.0,
                float3(0x30, 0x32, 0x2d) / 255.0,
                float3(0x54, 0x40, 0x3f) / 255.0,
                float3(0x51, 0x56, 0x50) / 255.0,
                float3(0x7e, 0x66, 0x68) / 255.0,
                float3(0x5e, 0x7b, 0x75) / 255.0,
                float3(0x9b, 0xa2, 0x8c) / 255.0,
                float3(0xb7, 0xa6, 0x91) / 255.0,
                float3(0xe7, 0xda, 0xba) / 255.0
            };

            static const float kBayer[16] =
            { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

            float Bayer4(uint2 p)
            {
                return (kBayer[(p.y & 3) * 4 + (p.x & 3)] + 0.5) / 16.0;
            }

            float Hash12(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            float3 ToGamma(float3 c)
            {
            #ifdef UNITY_COLORSPACE_GAMMA
                return c;
            #else
                return LinearToSRGB(c);
            #endif
            }

            float3 FromGamma(float3 c)
            {
            #ifdef UNITY_COLORSPACE_GAMMA
                return c;
            #else
                return SRGBToLinear(c);
            #endif
            }

            float3 PaletteSnap(float3 c, float threshold, float strength)
            {
                float d1 = 1e9, d2 = 1e9;
                int i1 = 0, i2 = 0;
                [unroll]
                for (int i = 0; i < 12; i++)
                {
                    float3 df = c - kPal[i];
                    float d = dot(df, df);
                    if (d < d1) { d2 = d1; i2 = i1; d1 = d; i1 = i; }
                    else if (d < d2) { d2 = d; i2 = i; }
                }
                float s1 = sqrt(d1), s2 = sqrt(d2);
                float t = s1 / (s1 + s2 + 1e-5);
                float th = lerp(1.0, threshold, strength);
                return (t * 2.0 > th) ? kPal[i2] : kPal[i1];
            }

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // --- пикселизация: привязываем uv к крупной сетке ---
                float2 uv = input.texcoord;
                float2 res = _ScreenParams.xy / max(_PixelSize, 1.0);
                float2 cell = floor(uv * res);
                float2 puv = (_PixelSize > 1.001) ? (cell + 0.5) / res : uv;

                float3 col = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, puv, 0).rgb;

                // --- восстановление мировой позиции по глубине ---
                float rawD = SampleSceneDepth(puv);
            #if UNITY_REVERSED_Z
                bool isSky = rawD < 1e-5;
            #else
                bool isSky = rawD > 1.0 - 1e-5;
            #endif
                float useD = isSky ? UNITY_RAW_FAR_CLIP_VALUE : rawD;
                float3 posWS = ComputeWorldSpacePosition(puv, useD, UNITY_MATRIX_I_VP);
                float3 toPix = posWS - _WorldSpaceCameraPos;
                float dist = length(toPix);
                float3 vd = toPix / max(dist, 1e-3);

                // --- туман ---
                float f;
                if (isSky)
                {
                    f = _SkyHaze * exp(-abs(vd.y) * _SkyHazeFalloff);
                }
                else
                {
                    f = 1.0 - exp(-pow(dist * _FogDensity, 2.0));
                    f *= exp(-max(0.0, posWS.y - _FogBaseHeight) * _FogHeightFalloff);
                }
                float sun = pow(saturate(dot(vd, _MainLightPosition.xyz)), _SunGlowPower);
                float3 fogCol = lerp(_FogColor.rgb, _FogSunColor.rgb, sun);
                col = lerp(col, fogCol, saturate(f));

                // --- цветокоррекция (в гамма-пространстве) ---
                col *= _Exposure;
                float3 g = ToGamma(saturate(col));
                float luma = dot(g, float3(0.299, 0.587, 0.114));
                g = lerp(luma.xxx, g, _Saturation);
                g = saturate((g - 0.5) * _Contrast + 0.5);

                // --- виньетка (до палитры, чтобы края тоже стали палитровыми) ---
                float2 q = uv - 0.5;
                float vig = 1.0 - smoothstep(0.25, 0.85, length(q * float2(1.0, 0.9))) * _Vignette;
                g *= vig;

                // --- палитра с дизерингом по крупной сетке ---
                float3 snapped = PaletteSnap(g, Bayer4((uint2)cell), _DitherStrength);
                g = lerp(g, snapped, _PaletteStrength);

                // --- зерно ---
                float t = floor(_Time.y * _GrainFPS);
                float n = Hash12(cell + t * 17.13) - 0.5;
                g = saturate(g + n * _Grain);

                return float4(FromGamma(g), 1.0);
            }
            ENDHLSL
        }
    }
}
