Shader "DarkFantasy/Lit"
{
    Properties
    {
        [Header(Surface)]
        [MainTexture] _BaseMap ("Albedo (RGB) Alpha (A)", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1,1,1,1)
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Range(0,2)) = 1

        [Header(Lighting)]
        _Wrap ("Light Wrap", Range(0,1)) = 0.25
        _Steps ("Light Steps (0 = smooth)", Range(0,8)) = 0
        _AmbientTint ("Ambient Tint", Color) = (0.55,0.65,0.8,1)
        _AmbientBoost ("Ambient Strength", Range(0,3)) = 1

        [Header(Wetness and Rim)]
        [HDR] _SpecColor ("Specular Color", Color) = (0.25,0.3,0.35,1)
        _Gloss ("Gloss", Range(1,200)) = 40
        [HDR] _RimColor ("Rim Color", Color) = (0.08,0.14,0.2,1)
        _RimPower ("Rim Power", Range(0.5,8)) = 3

        [Header(Glow)]
        _EmissionMap ("Emission Mask", 2D) = "white" {}
        [HDR] _EmissionColor ("Emission Color", Color) = (0,0,0,1)
        _Pulse ("Pulse Amount", Range(0,1)) = 0
        _PulseSpeed ("Pulse Speed", Range(0,8)) = 1.5

        [Header(Foliage)]
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha Clip", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0.5
        [Enum(Both,0,Back,1,Front,2)] _Cull ("Visible Faces", Float) = 2
        _WindStrength ("Wind Strength (needs vertex color R)", Range(0,0.5)) = 0
        _WindSpeed ("Wind Speed", Range(0,5)) = 1.2

        [Header(Retro)]
        _SnapResolution ("Vertex Snap Resolution (0 = off)", Range(0,640)) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Cull [_Cull]

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _AmbientTint;
            half4 _SpecColor;
            half4 _RimColor;
            half4 _EmissionColor;
            half _BumpScale;
            half _Wrap;
            half _Steps;
            half _AmbientBoost;
            half _Gloss;
            half _RimPower;
            half _Pulse;
            half _PulseSpeed;
            half _Cutoff;
            half _AlphaClip;
            half _Cull;
            float _WindStrength;
            float _WindSpeed;
            float _SnapResolution;
        CBUFFER_END

        TEXTURE2D(_BaseMap);     SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap);     SAMPLER(sampler_BumpMap);
        TEXTURE2D(_EmissionMap); SAMPLER(sampler_EmissionMap);

        // Vertex color R = sway weight. Meshes without vertex colors are white, so keep strength 0 on them.
        float3 ApplyWind(float3 positionWS, float weight)
        {
            float phase = _Time.y * _WindSpeed + dot(positionWS.xz, float2(0.7, 0.5));
            float sway = sin(phase) + 0.4 * sin(phase * 2.3 + positionWS.y);
            positionWS.xz += float2(0.8, 0.6) * (sway * _WindStrength * weight);
            return positionWS;
        }

        float4 SnapClip(float4 positionCS)
        {
            if (_SnapResolution >= 1 && positionCS.w > 0)
            {
                float2 grid = float2(_SnapResolution * _ScreenParams.x / _ScreenParams.y, _SnapResolution) * 0.5;
                positionCS.xy = floor(positionCS.xy / positionCS.w * grid + 0.5) / grid * positionCS.w;
            }
            return positionCS;
        }

        half4 SampleBase(float2 uv)
        {
            half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv) * _BaseColor;
            #ifdef _ALPHATEST_ON
                clip(c.a - _Cutoff);
            #endif
            return c;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
                float2 lightmapUV : TEXCOORD1;
                float4 color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                float4 tangentWS  : TEXCOORD3;
                DECLARE_LIGHTMAP_OR_SH(lightmapUV, vertexSH, 4);
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float3 positionWS = ApplyWind(TransformObjectToWorld(IN.positionOS.xyz), IN.color.r);
                VertexNormalInputs n = GetVertexNormalInputs(IN.normalOS, IN.tangentOS);

                OUT.positionWS = positionWS;
                OUT.positionCS = SnapClip(TransformWorldToHClip(positionWS));
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.normalWS = n.normalWS;
                OUT.tangentWS = float4(n.tangentWS, IN.tangentOS.w * GetOddNegativeScale());
                OUTPUT_LIGHTMAP_UV(IN.lightmapUV, unity_LightmapST, OUT.lightmapUV);
                OUTPUT_SH(OUT.normalWS, OUT.vertexSH);
                return OUT;
            }

            void AddLight(Light light, float3 n, float3 v, inout half3 diffuse, inout half3 specular)
            {
                half atten = light.distanceAttenuation * light.shadowAttenuation;
                half ndl = saturate((dot(n, light.direction) + _Wrap) / (1.0 + _Wrap));
                half lit = ndl * atten;

                // Optional banding, done on brightness only so that light color is kept
                if (_Steps >= 1)
                {
                    half soft = lit / (1.0 + lit);
                    half band = floor(soft * _Steps + 0.5) / _Steps;
                    lit = band / max(1.0 - band, 0.05);
                }
                diffuse += light.color * lit;

                float3 h = SafeNormalize(light.direction + v);
                specular += light.color * (pow(saturate(dot(n, h)), _Gloss) * atten * step(0.0, dot(n, light.direction)));
            }

            half4 Frag(Varyings IN, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                half4 albedo = SampleBase(IN.uv);

                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, IN.uv), _BumpScale);
                float faceSign = IS_FRONT_VFACE(face, 1.0, -1.0);
                float3 bitangent = IN.tangentWS.w * cross(IN.normalWS, IN.tangentWS.xyz);
                float3 n = TransformTangentToWorld(normalTS, float3x3(IN.tangentWS.xyz, bitangent, IN.normalWS));
                n = SafeNormalize(n) * faceSign;
                float3 v = GetWorldSpaceNormalizeViewDir(IN.positionWS);

                half4 shadowMask = half4(1, 1, 1, 1);
                #ifdef LIGHTMAP_ON
                    shadowMask = SAMPLE_SHADOWMASK(IN.lightmapUV);
                #endif

                Light mainLight = GetMainLight(TransformWorldToShadowCoord(IN.positionWS), IN.positionWS, shadowMask);
                half3 gi = SAMPLE_GI(IN.lightmapUV, IN.vertexSH, n);
                MixRealtimeAndBakedGI(mainLight, n, gi);

                half3 diffuse = gi * _AmbientTint.rgb * _AmbientBoost;
                half3 specular = 0;
                AddLight(mainLight, n, v, diffuse, specular);

                #if defined(_ADDITIONAL_LIGHTS)
                    InputData inputData = (InputData)0;
                    inputData.positionWS = IN.positionWS;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);

                    uint lightCount = GetAdditionalLightsCount();
                    #if USE_FORWARD_PLUS || USE_CLUSTER_LIGHT_LOOP
                    for (uint i = 0; i < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); i++)
                    {
                        AddLight(GetAdditionalLight(i, IN.positionWS, shadowMask), n, v, diffuse, specular);
                    }
                    #endif
                    LIGHT_LOOP_BEGIN(lightCount)
                        AddLight(GetAdditionalLight(lightIndex, IN.positionWS, shadowMask), n, v, diffuse, specular);
                    LIGHT_LOOP_END
                #endif

                half rim = pow(1.0 - saturate(dot(n, v)), _RimPower);
                half pulse = 1.0 - _Pulse * (0.5 + 0.5 * sin(_Time.y * _PulseSpeed + dot(IN.positionWS, float3(1.3, 0.7, 1.1))));
                half3 emission = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, IN.uv).rgb * _EmissionColor.rgb * pulse;

                half3 color = albedo.rgb * diffuse
                            + specular * _SpecColor.rgb
                            + rim * _RimColor.rgb
                            + emission;
                return half4(color, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                float4 color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                float3 positionWS = ApplyWind(TransformObjectToWorld(IN.positionOS.xyz), IN.color.r);
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDir = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDir = _LightDirection;
                #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDir));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, positionCS.w * UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, positionCS.w * UNITY_NEAR_CLIP_VALUE);
                #endif
                OUT.positionCS = positionCS;
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                SampleBase(IN.uv);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                float4 color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                float3 positionWS = ApplyWind(TransformObjectToWorld(IN.positionOS.xyz), IN.color.r);
                OUT.positionCS = SnapClip(TransformWorldToHClip(positionWS));
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                SampleBase(IN.uv);
                return IN.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                float4 color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                float3 positionWS = ApplyWind(TransformObjectToWorld(IN.positionOS.xyz), IN.color.r);
                OUT.positionCS = SnapClip(TransformWorldToHClip(positionWS));
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                return OUT;
            }

            half4 Frag(Varyings IN, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                SampleBase(IN.uv);
                float3 n = NormalizeNormalPerPixel(IN.normalWS) * IS_FRONT_VFACE(face, 1.0, -1.0);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct = saturate(PackNormalOctQuadEncode(n) * 0.5 + 0.5);
                    return half4(PackFloat2To888(oct), 0);
                #else
                    return half4(n, 0);
                #endif
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
