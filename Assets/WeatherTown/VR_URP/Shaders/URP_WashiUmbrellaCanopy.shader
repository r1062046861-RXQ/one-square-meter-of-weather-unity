Shader "WeatherTown/URP_WashiUmbrellaCanopy"
{
    Properties
    {
        _BaseMap ("Washi Sun Texture", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _EmissionColor ("Warm Glow Color", Color) = (1.0, 0.80, 0.38, 1.0)
        _EmitIntensity ("Sun Glow Intensity", Range(0.0, 3.0)) = 0.88
        _WrapDiffuse ("Paper Wrap Translucency", Range(0.0, 1.0)) = 0.55
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
            "RenderType" = "Opaque"
        }

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 posOS      : TEXCOORD0;
                float3 posWS      : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                float  fogFactor  : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _BaseColor;
                float4 _EmissionColor;
                float  _EmitIntensity;
                float  _WrapDiffuse;
            CBUFFER_END

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.posOS = IN.positionOS.xyz;
                OUT.posWS = posWS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 Frag(Varyings IN, half facing : VFACE) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                // Object-Space Planar XZ UV projection (matches HDRP _UVBase=4, _ObjectSpaceUVMapping=1)
                float2 uvPlanar = IN.posOS.xz * _BaseMap_ST.xy + _BaseMap_ST.zw;
                half4 texCol = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvPlanar) * half4(_BaseColor);

                float3 nWS = normalize(IN.normalWS) * (facing >= 0.0h ? 1.0 : -1.0);
                Light mainLight = GetMainLight();
                float ndotl = dot(nWS, mainLight.direction);
                float wrap = saturate((ndotl + _WrapDiffuse) / (1.0 + _WrapDiffuse));
                float backTransmit = saturate((-ndotl + 0.35) / 1.35) * _WrapDiffuse * 0.65;

                half3 ambient = half3(SampleSH(nWS));
                half3 direct = half3(mainLight.color) * half(wrap + backTransmit) * 0.72h;
                half3 litCol = texCol.rgb * (ambient + direct);

                // Warm backlit oil-paper sun glow (controllable via _EmitIntensity from TheatreLightingDirector)
                half3 emitCol = texCol.rgb * half3(_EmissionColor.rgb) * half(_EmitIntensity);
                half3 finalCol = litCol + emitCol;
                finalCol = MixFog(finalCol, IN.fogFactor);

                return half4(finalCol, 1.0h);
            }
            ENDHLSL
        }
    }
}
