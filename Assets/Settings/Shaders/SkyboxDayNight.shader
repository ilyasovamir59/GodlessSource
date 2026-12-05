// Небо смены дня и ночи: плавно смешивает две панорамы (equirect HDR) — дневную и ночную.
// Управляется скриптом DayNightCycle (_Blend, _Tint, _Exposure, повороты).
Shader "Skybox/Day Night Blend"
{
    Properties
    {
        [NoScaleOffset] _DayTex ("Day (HDR panorama)", 2D) = "grey" {}
        [NoScaleOffset] _NightTex ("Night (HDR panorama)", 2D) = "black" {}
        _Blend ("Night amount", Range(0, 1)) = 0
        [Gamma] _DayExposure ("Day Exposure", Range(0, 8)) = 1
        [Gamma] _NightExposure ("Night Exposure", Range(0, 8)) = 0.7
        _Tint ("Tint", Color) = (0.5, 0.5, 0.5, 0.5)
        _DayRotation ("Day Rotation", Range(0, 360)) = 0
        _NightRotation ("Night Rotation", Range(0, 360)) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _DayTex;   half4 _DayTex_HDR;
            sampler2D _NightTex; half4 _NightTex_HDR;
            half _Blend, _DayExposure, _NightExposure;
            half4 _Tint;
            float _DayRotation, _NightRotation;

            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 dir : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            float3 RotateY(float3 d, float deg)
            {
                float a = deg * UNITY_PI / 180.0;
                float s = sin(a), c = cos(a);
                return float3(c * d.x - s * d.z, d.y, s * d.x + c * d.z);
            }

            // Как у встроенного Skybox/Panoramic
            float2 Radial(float3 d)
            {
                float3 n = normalize(d);
                float lat = acos(clamp(n.y, -1.0, 1.0));
                float lon = atan2(n.z, n.x);
                return float2(0.5, 1.0) - float2(lon, lat) * float2(0.5 / UNITY_PI, 1.0 / UNITY_PI);
            }

            half3 Sample(sampler2D tex, half4 hdr, float3 d, float rot)
            {
                // mip 0 — без шва на стыке панорамы
                half4 c = tex2Dlod(tex, float4(Radial(RotateY(d, rot)), 0, 0));
                return DecodeHDR(c, hdr);
            }

            half4 frag(v2f i) : SV_Target
            {
                half3 day = _Blend < 0.999 ? Sample(_DayTex, _DayTex_HDR, i.dir, _DayRotation) * _DayExposure : 0;
                half3 night = _Blend > 0.001 ? Sample(_NightTex, _NightTex_HDR, i.dir, _NightRotation) * _NightExposure : 0;
                half3 c = lerp(day, night, _Blend);
                c *= _Tint.rgb * unity_ColorSpaceDouble.rgb;
                return half4(c, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
