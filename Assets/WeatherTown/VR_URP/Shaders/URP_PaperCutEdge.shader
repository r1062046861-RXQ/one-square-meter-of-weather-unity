Shader "WeatherTown/URP_PaperCutEdge"
{
    Properties
    {
        _LitColor ("Lit Cut-Edge Cream Kraft", Color) = (0.86, 0.74, 0.56, 1.0)
        _CutDarkColor ("Shaded Cut-Edge Kraft Brown", Color) = (0.16, 0.095, 0.055, 1.0)
        _CreaseColor ("Scored Fold Crease Brown", Color) = (0.12, 0.072, 0.042, 1.0)
        _KeyLightDir ("Key Light Dir WS", Vector) = (-0.52, 0.68, -0.51, 0.0)
        _CutPxWidth ("Boundary Cut Pixel Width", Range(0.5, 4.0)) = 2.05
        _CreasePxWidth ("Crease Edge Pixel Width", Range(0.5, 3.0)) = 1.30
        _AlphaScale ("Edge Opacity", Range(0.0, 1.0)) = 0.84
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent-5"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT; // xyz = edge dir, w = -1 / +1 side expand sign
                float2 uv         : TEXCOORD0; // x = isCut (1 boundary, 0 crease), y = jitter seed
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float3 faceNrmWS   : TEXCOORD0;
                float  isCut       : TEXCOORD1;
                float  seed        : TEXCOORD2;
                float  eyeDistStg  : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float _WeatherStageScale;

            CBUFFER_START(UnityPerMaterial)
                float4 _LitColor;
                float4 _CutDarkColor;
                float4 _CreaseColor;
                float4 _KeyLightDir;
                float  _CutPxWidth;
                float  _CreasePxWidth;
                float  _AlphaScale;
            CBUFFER_END

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float stScale = _WeatherStageScale > 0.01 ? _WeatherStageScale : 0.085;

                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 faceNrmWS = normalize(TransformObjectToWorldNormal(IN.normalOS));
                float3 edgeDirWS = normalize(TransformObjectToWorldDir(IN.tangentOS.xyz));

                float3 toCam = GetCameraPositionWS() - posWS;
                float eyeDist = length(toCam);
                float3 viewDir = toCam / max(eyeDist, 1e-4);

                // Subtle outward bias in StageLocal scale to prevent coplanar Z-fighting
                posWS += (faceNrmWS * 0.008 + viewDir * 0.007) * stScale;

                float4 clipA = TransformWorldToHClip(posWS);
                if (clipA.w > 1e-4)
                {
                    float4 clipB = TransformWorldToHClip(posWS + edgeDirWS * (0.04 * stScale));
                    float2 ndcA = clipA.xy / clipA.w;
                    float2 ndcB = clipB.xy / max(abs(clipB.w), 1e-4);
                    float2 dirSS = (ndcB - ndcA) * _ScreenParams.xy;
                    float lenSS = length(dirSS);
                    float2 perpSS = lenSS > 1e-4 ? float2(-dirSS.y, dirSS.x) / lenSS : float2(1.0, 0.0);

                    float pxW = lerp(_CreasePxWidth, _CutPxWidth, saturate(IN.uv.x));
                    float2 offsetClip = perpSS * (pxW / max(_ScreenParams.xy, float2(1.0, 1.0))) * clipA.w * IN.tangentOS.w;
                    clipA.xy += offsetClip;
                }

                OUT.positionCS = clipA;
                OUT.faceNrmWS = faceNrmWS;
                OUT.isCut = saturate(IN.uv.x);
                OUT.seed = IN.uv.y;
                OUT.eyeDistStg = eyeDist / stScale;
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float3 keyDir = normalize(_KeyLightDir.xyz);
                float ndotl = dot(normalize(IN.faceNrmWS), keyDir);
                float litFrac = saturate((ndotl + 0.18) / 1.18);

                float isCut = IN.isCut;
                float hiMix = smoothstep(0.45, 0.90, litFrac);
                float3 cutCol = lerp(_CutDarkColor.rgb, _LitColor.rgb, hiMix);
                float3 edgeCol = lerp(_CreaseColor.rgb, cutCol, isCut);

                float jitter = 0.86 + 0.14 * frac(sin(IN.seed * 127.1) * 43758.5453);
                float distFade = 1.0 - smoothstep(24.0, 48.0, IN.eyeDistStg);

                float cutAlpha = lerp(0.74, 0.62, hiMix);
                float creaseAlpha = lerp(0.54, 0.36, litFrac);
                float baseA = lerp(creaseAlpha, cutAlpha, isCut);
                float alpha = clamp(baseA * jitter * distFade * _AlphaScale, 0.0, 0.86);
                if (alpha < 0.02) discard;

                return half4(edgeCol, alpha);
            }
            ENDHLSL
        }
    }
}
