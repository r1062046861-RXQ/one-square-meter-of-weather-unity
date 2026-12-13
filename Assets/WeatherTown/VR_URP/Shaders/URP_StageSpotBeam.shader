Shader "WeatherTown/URP_StageSpotBeam"
{
    Properties
    {
        _BaseColor ("Beam Color", Color) = (1.0, 0.86, 0.58, 0.14)
        _CoreColor ("Inner Core Tint", Color) = (1.0, 0.94, 0.76, 1.0)
        _Intensity ("Intensity", Range(0.0, 3.0)) = 0.65
        _EdgePower ("Silhouette Softness Power", Range(1.2, 6.0)) = 2.45
        _EdgeClip ("Silhouette Edge Threshold", Range(0.0, 0.45)) = 0.14
        _TopFadeStart ("Top Fade Start V", Range(0.0, 0.4)) = 0.04
        _TopFadeEnd ("Top Fade End V", Range(0.05, 0.6)) = 0.24
        _AxialFalloff ("Axial Inverse Falloff", Range(0.5, 4.0)) = 1.75
        _NoiseStrength ("3D Dust Haze Strength", Range(0.0, 0.8)) = 0.34
        _NoiseScale ("3D Dust Haze Scale", Range(0.1, 4.0)) = 0.58
        _DustMotes ("Floating Dust Motes", Range(0.0, 0.6)) = 0.16
        _DepthFadeDist ("Soft Depth Fade (m)", Range(0.05, 4.0)) = 0.90
        _NearCamFade ("Near Camera Fade (m)", Range(0.05, 2.5)) = 0.38
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+15"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha One
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 posWS      : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                float3 posStage   : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float  _WeatherStageScale;
            float4 _WeatherStageCenterWS;

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _CoreColor;
                float  _Intensity;
                float  _EdgePower;
                float  _EdgeClip;
                float  _TopFadeStart;
                float  _TopFadeEnd;
                float  _AxialFalloff;
                float  _NoiseStrength;
                float  _NoiseScale;
                float  _DustMotes;
                float  _DepthFadeDist;
                float  _NearCamFade;
            CBUFFER_END

            float Hash31(float3 p)
            {
                p = frac(p * float3(0.1031, 0.1030, 0.0973));
                p += dot(p, p.yxz + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float Noise3D(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                float3 u = f * f * (3.0 - 2.0 * f);

                float n000 = Hash31(i + float3(0.0, 0.0, 0.0));
                float n100 = Hash31(i + float3(1.0, 0.0, 0.0));
                float n010 = Hash31(i + float3(0.0, 1.0, 0.0));
                float n110 = Hash31(i + float3(1.0, 1.0, 0.0));
                float n001 = Hash31(i + float3(0.0, 0.0, 1.0));
                float n101 = Hash31(i + float3(1.0, 0.0, 1.0));
                float n011 = Hash31(i + float3(0.0, 1.0, 1.0));
                float n111 = Hash31(i + float3(1.0, 1.0, 1.0));

                float nx00 = lerp(n000, n100, u.x);
                float nx10 = lerp(n010, n110, u.x);
                float nx01 = lerp(n001, n101, u.x);
                float nx11 = lerp(n011, n111, u.x);

                float nxy0 = lerp(nx00, nx10, u.y);
                float nxy1 = lerp(nx01, nx11, u.y);
                return lerp(nxy0, nxy1, u.z);
            }

            float FbmDust3D(float3 p)
            {
                float n = Noise3D(p) * 0.62;
                n += Noise3D(p * 2.07 + float3(1.7, 3.1, 2.3)) * 0.28;
                n += Noise3D(p * 4.19 + float3(5.2, 1.4, 4.8)) * 0.10;
                return n;
            }

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.posWS = posWS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv = IN.uv;

                float stScale = _WeatherStageScale > 0.01 ? _WeatherStageScale : (_WeatherStageCenterWS.w > 0.01 ? _WeatherStageCenterWS.w : 0.085);
                float3 stageOrigin = _WeatherStageCenterWS.w > 0.01 ? _WeatherStageCenterWS.xyz : float3(0.0, 0.0, 0.0);
                OUT.posStage = (posWS - stageOrigin) / stScale;
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float3 viewVec = GetCameraPositionWS() - IN.posWS;
                float eyeDist = length(viewVec);
                float3 viewDirWS = viewVec / max(eyeDist, 1e-4);

                float3 nWS = normalize(IN.normalWS);

                // Smooth Fresnel silhouette melt (zero hard cone edges)
                float ndotv = saturate(dot(nWS, viewDirWS));
                float edge = pow(saturate((ndotv - _EdgeClip) / max(1e-3, 1.0 - _EdgeClip)), _EdgePower);

                // Axial fade: soft emergence at lamp mouth, smooth dissipation before floor
                float v = saturate(IN.uv.y);
                float topFade = smoothstep(_TopFadeStart, _TopFadeEnd, v);
                float bottomFade = pow(saturate(1.0 - v), _AxialFalloff);

                // Subtle 3D theatre air haze & micro-dust shimmer
                float3 sampleP = IN.posStage * _NoiseScale + float3(0.0, -_Time.y * 0.12, _Time.y * 0.04);
#if defined(SHADER_API_MOBILE)
                // Mobile VR fast path: 1-octave haze & zero stereo depth-texture resolve pass (preserves soft edge/axial fade)
                float haze = Noise3D(sampleP);
                float dustMod = lerp(1.0, 0.78 + 0.44 * haze, _NoiseStrength);
                float depthFade = 1.0;
#else
                float haze = FbmDust3D(sampleP);
                float moteN = Noise3D(IN.posStage * (_NoiseScale * 3.8) + float3(0.0, -_Time.y * 0.22, 0.0));
                float motes = smoothstep(0.76, 0.96, moteN) * _DustMotes;
                float dustMod = lerp(1.0, 0.72 + 0.56 * haze, _NoiseStrength) + motes;

                // Soft scene depth intersection fade (Single-Pass Instanced stereo safe via SampleSceneDepth)
                float stScale = _WeatherStageScale > 0.01 ? _WeatherStageScale : 0.085;
                float2 screenUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                float rawSceneDepth = SampleSceneDepth(screenUV);
                float sceneEyeZ = LinearEyeDepth(rawSceneDepth, _ZBufferParams);
                float fragEyeZ = LinearEyeDepth(IN.positionCS.z, _ZBufferParams);
                float depthFade = saturate((sceneEyeZ - fragEyeZ) / max(0.05, _DepthFadeDist * stScale * 4.0));
#endif

                // Near-camera fade so interior 3P / VR close-up camera never gets blocked
                float nearFade = smoothstep(_NearCamFade * 0.35, _NearCamFade, eyeDist);

                float alpha = saturate(_BaseColor.a * edge * topFade * bottomFade * dustMod * depthFade * nearFade * _Intensity * 0.86);
                if (alpha < 0.001) discard;

                float3 col = lerp(_BaseColor.rgb, _CoreColor.rgb, saturate(edge * 0.65)) * 1.08;
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
