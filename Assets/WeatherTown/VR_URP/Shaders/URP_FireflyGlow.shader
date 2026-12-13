Shader "WeatherTown/URP_FireflyGlow"
{
    Properties
    {
        _CoreIntensity ("Core Glow Intensity", Range(0.5, 16.0)) = 4.2
        _HaloIntensity ("Soft Halo Intensity", Range(0.1, 6.0)) = 1.55
        _CoreTint ("Core Warm White Tint", Color) = (1.0, 0.96, 0.78, 1.0)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+25"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                float  _CoreIntensity;
                float  _HaloIntensity;
                float4 _CoreTint;
            CBUFFER_END

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.color = IN.color;
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float2 p = IN.uv * 2.0 - 1.0;
                float d2 = dot(p, p);
                if (d2 >= 1.0) discard;

                float edge = saturate(1.0 - smoothstep(0.56, 1.0, d2));
                float core = exp(-d2 * 13.5);
                float halo = exp(-d2 * 3.2) * 0.42;

                float3 rgb = lerp(IN.color.rgb, _CoreTint.rgb, saturate(core * 0.55));
                float glow = (core * _CoreIntensity + halo * _HaloIntensity) * edge;
                float3 finalCol = rgb * glow;

                return half4(finalCol, saturate(IN.color.a * edge));
            }
            ENDHLSL
        }
    }
}
