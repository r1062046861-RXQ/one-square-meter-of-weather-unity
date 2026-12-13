Shader "WeatherTown/URP_TheatreGradientSky"
{
    Properties
    {
        _TopColor ("Zenith Prussian Midnight", Color) = (0.016, 0.044, 0.122, 1.0)
        _MiddleColor ("Mid Twilight Cerulean", Color) = (0.040, 0.095, 0.198, 1.0)
        _HorizonGlowColor ("Horizon Indigo Moonlit Mist", Color) = (0.105, 0.148, 0.232, 1.0)
        _BottomColor ("Nadir Deep Indigo Slate", Color) = (0.012, 0.028, 0.064, 1.0)
        _Exposure ("Exposure", Range(0.1, 4.0)) = 1.18
        _CloudCover ("Night Cloud Cover", Range(0.0, 1.0)) = 0.34
        _CloudDrift ("Night Cloud Drift", Float) = 0.0
        _OuterMoonDir ("Outer Moon Direction", Vector) = (-0.58, 0.42, 0.69, 1.0)
        _OuterMoonVis ("Outer Moon Visibility", Range(0.0, 1.0)) = 0.85
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Background"
            "RenderType" = "Background"
            "PreviewType" = "Skybox"
        }

        Pass
        {
            Cull Off
            ZWrite Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dirOS      : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _TopColor;
                float4 _MiddleColor;
                float4 _HorizonGlowColor;
                float4 _BottomColor;
                float  _Exposure;
                float  _CloudCover;
                float  _CloudDrift;
                float4 _OuterMoonDir;
                float  _OuterMoonVis;
            CBUFFER_END

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.dirOS = IN.positionOS.xyz;
                return OUT;
            }

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            half CloudFbm2(float2 p)
            {
                half v = (half)ValueNoise(p) * 0.66h;
                v += (half)ValueNoise(p * 2.08 + float2(11.3, 7.7)) * 0.34h;
                return v;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
                float3 d = normalize(IN.dirOS);
                float y = d.y;
                float az = atan2(d.x, d.z);

                // 1. Silky storybook watercolor Prussian-midnight -> twilight-cerulean -> deep oceanic-indigo gradient
                float3 baseCol = y >= 0.0
                    ? lerp(_MiddleColor.rgb, _TopColor.rgb, pow(saturate(y), 0.65))
                    : lerp(_MiddleColor.rgb, _BottomColor.rgb, pow(saturate(-y), 0.52));

                // 2. Gentle smooth watercolor Prussian-indigo horizon ribbon with delicate warm candlelight whisper behind stage
                float waveY = 0.022 + 0.026 * sin(az * 2.0 + 0.6) + 0.015 * cos(az * 3.0 - 0.9);
                float horizonBand = exp(-pow((y - waveY) * 3.8, 2.0));
                float theatreAura = saturate(dot(d, normalize(float3(0.0, 0.05, 1.0))) * 0.5 + 0.5);
                float3 warmMist = lerp(_HorizonGlowColor.rgb, float3(0.165, 0.155, 0.195), theatreAura * 0.42);
                float3 col = lerp(baseCol, warmMist, horizonBand * (0.34 + 0.22 * theatreAura));

                // Delicate moonlight silk veil higher in the dome
                float upperVeil = exp(-pow((y - (0.30 + 0.035 * sin(az * 1.5 - 0.4))) * 4.8, 2.0));
                col += float3(0.018, 0.045, 0.085) * upperVeil;

                // 3. Drifting nocturnal watercolor cloud ribbons (occlude stars & soften moonlight organically!)
                half cloudMask = 0.0h;
                if (y > 0.02)
                {
                    float2 skyUv = d.xz / (y + 0.28);
                    float2 driftA = skyUv * 0.85 + float2(_CloudDrift * 0.032, _CloudDrift * 0.011);
                    float2 driftB = skyUv * 1.65 + float2(-_CloudDrift * 0.018, _CloudDrift * 0.024);
                    half n = CloudFbm2(driftA) * 0.72h + (half)ValueNoise(driftB) * 0.28h;
                    half thresh = (half)lerp(0.76, 0.34, saturate(_CloudCover));
                    cloudMask = (half)(smoothstep(thresh, thresh + 0.24h, n) * smoothstep(0.02, 0.18, y));
                }

                // 4. Crisp storybook pinpoint starlight (gracefully dimmed when passing clouds veil the sky!)
                float starClear = 1.0 - cloudMask * 0.86;
                if (y > 0.06)
                {
                    float2 starGrid = float2(az * 18.0, asin(saturate(y)) * 34.0);
                    float2 cell = floor(starGrid);
                    float2 local = frac(starGrid) - 0.5;
                    float rnd = Hash21(cell);
                    if (rnd > 0.956)
                    {
                        float2 jitter = float2(Hash21(cell + 13.7) - 0.5, Hash21(cell + 31.1) - 0.5) * 0.58;
                        float dist = length(local - jitter);
                        float starDot = smoothstep(0.075, 0.012, dist);
                        float twinkle = 0.70 + 0.30 * sin(_Time.y * (1.1 + rnd * 2.4) + rnd * 62.8);
                        float skyFade = smoothstep(0.06, 0.24, y);
                        float3 starTint = lerp(float3(1.0, 0.94, 0.80), float3(0.82, 0.93, 1.0), frac(rnd * 19.3));
                        col += starTint * starDot * twinkle * skyFade * starClear * 0.82;
                    }
                }

                // 5. Rising outer nocturnal silver-pearl moon & atmospheric halo (slowly rises & hides behind clouds!)
                if (y > -0.02 && _OuterMoonVis > 0.01)
                {
                    float3 mDir = normalize(_OuterMoonDir.xyz);
                    float mDot = dot(d, mDir);
                    float moonHalo = pow(saturate(mDot), 28.0) * 0.26 + pow(saturate(mDot), 180.0) * 0.45;
                    float moonDisk = smoothstep(0.9983, 0.9989, mDot);
                    // Subtle crescent shadow offset for storybook nocturnal moon look
                    float3 cresOffset = normalize(mDir + float3(0.026, 0.018, 0.0));
                    float cresCut = smoothstep(0.9985, 0.9990, dot(d, cresOffset));
                    float crescent = saturate(moonDisk - cresCut * 0.82);
                    float horizonVis = smoothstep(-0.02, 0.14, mDir.y) * _OuterMoonVis;
                    float3 moonCol = float3(0.96, 0.93, 0.82) * crescent * (1.0 - cloudMask * 0.72) * 1.25
                                   + float3(0.32, 0.44, 0.62) * moonHalo * (1.0 - cloudMask * 0.35);
                    col += moonCol * horizonVis;
                }

                // 6. Occasional poetic shooting stars arcing swiftly across upper night dome (every ~9s cycle)
                if (y > 0.14)
                {
                    float cycleSec = 9.5;
                    float mSlot = floor(_Time.y / cycleSec);
                    float mFrac = frac(_Time.y / cycleSec);
                    // Active flash during first 1.25s of each slot when clear enough
                    if (mFrac < 0.14)
                    {
                        float pT = mFrac / 0.14;
                        float seedA = Hash21(float2(mSlot * 1.37, 4.19));
                        float seedB = Hash21(float2(mSlot * 2.91, 9.43));
                        float baseAz = (seedA * 2.0 - 1.0) * 3.14159;
                        float baseEl = lerp(0.32, 0.78, seedB);
                        float dAz = atan2(sin(az - baseAz), cos(az - baseAz));
                        float el = asin(saturate(y));
                        float2 rel = float2(dAz, el - baseEl);
                        float2 dirM = normalize(float2(seedA > 0.5 ? 0.85 : -0.85, -0.52));
                        float2 headPos = dirM * ((pT - 0.5) * 0.58);
                        float2 fromHead = rel - headPos;
                        float along = dot(fromHead, -dirM); // trailing behind head
                        float perp = abs(dot(fromHead, float2(-dirM.y, dirM.x)));
                        float tailMask = smoothstep(0.24, 0.0, along) * step(0.0, along);
                        float lineCore = exp(-perp * 260.0) * tailMask * sin(pT * 3.14159);
                        col += float3(1.0, 0.96, 0.84) * lineCore * starClear * 1.45;
                    }
                }

                // 7. Composite soft translucent watercolor indigo night clouds softly tinted by moon glow
                if (cloudMask > 0.002)
                {
                    float3 mDir2 = normalize(_OuterMoonDir.xyz);
                    float moonLit = pow(saturate(dot(d, mDir2)), 4.0) * _OuterMoonVis;
                    float3 cloudCol = lerp(float3(0.032, 0.056, 0.105), float3(0.115, 0.155, 0.235), moonLit * 0.85 + 0.15);
                    col = lerp(col, cloudCol, cloudMask * 0.68);
                }

                return half4(max(0.0, col) * _Exposure, 1.0h);
            }
            ENDHLSL
        }
    }
}
