Shader "WeatherTown/URP/WorldUiOverlay"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _FrostStrength ("Frosted Blur Strength", Range(0, 1)) = 0.24
    }

    SubShader
    {
        Tags
        {
            "Queue"="Overlay+10"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "RenderPipeline"="UniversalPipeline"
            "CanUseSpriteAtlas"="True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "WorldUiOverlay"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                half _FrostStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                OUT.color = IN.color * _Color;
                return OUT;
            }

            // Ultra-cheap mobile-VR frosted glass micro-grain & soft atmospheric blur tint (0 extra render passes!)
            half FrostedNoise(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return half(frac((p3.x + p3.y) * p3.z));
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
                half4 texC = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv);
                half4 tex = texC;
                if (_FrostStrength > 0.001h)
                {
                    // 5-tap soft frosted blur kernel on sprite alpha & subtle specular frosting
                    float2 px = float2(0.008, 0.008);
                    half4 tex1 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv + float2(px.x, px.y));
                    half4 tex2 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv + float2(-px.x, px.y));
                    half4 tex3 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv + float2(px.x, -px.y));
                    half4 tex4 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv + float2(-px.x, -px.y));
                    tex = texC * 0.44h + (tex1 + tex2 + tex3 + tex4) * 0.14h;
                }

                half4 col = tex * IN.color;
                clip(col.a - 0.005h);

                if (_FrostStrength > 0.001h)
                {
                    // Subtle frosted-glass micro-diffusion & soft top sheen (completely borderless!)
                    half grain = (FrostedNoise(floor(IN.positionCS.xy * 0.5)) - 0.5h) * 0.045h * _FrostStrength;
                    half topMist = saturate(IN.uv.y) * 0.075h * _FrostStrength;
                    col.rgb = saturate(col.rgb + half3(0.045h, 0.052h, 0.078h) * _FrostStrength + topMist + grain);
                }
                return col;
            }
            ENDHLSL
        }
    }
    Fallback "UI/Default"
}
