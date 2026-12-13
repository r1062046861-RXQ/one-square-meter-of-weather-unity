Shader "WeatherTown/URP/VRComfortVignette"
{
    Properties
    {
        _Color ("Vignette Color", Color) = (0.006, 0.008, 0.014, 1.0)
        _InnerRadius ("Inner Clear Radius", Range(0.10, 1.2)) = 0.85
        _OuterRadius ("Outer Dark Radius", Range(0.25, 1.5)) = 1.15
        _Intensity ("Intensity", Range(0.0, 1.0)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Overlay+65"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Cull Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "VRComfortVignette"
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half  _InnerRadius;
                half  _OuterRadius;
                half  _Intensity;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 centeredUv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.centeredUv = IN.uv * 2.0 - 1.0;
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
                half dist = half(length(IN.centeredUv));
                half edge = smoothstep(_InnerRadius, max(_InnerRadius + 0.05h, _OuterRadius), dist);
                half alpha = saturate(edge * _Intensity);
                clip(alpha - 0.004h);
                return half4(_Color.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
