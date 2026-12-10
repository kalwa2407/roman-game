Shader "Hidden/ImperialRome/GodRays"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

        float4 _SunScreen;   // xy = sun viewport uv, z = strength
        float4 _RayTint;     // rgb tint, a intensity
        float _RayDecay;
        float _RayDensity;
        #define RAY_SAMPLES 48
        ENDHLSL

        Pass
        {
            Name "Rays"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragRays

            half4 FragRays(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord;
                float2 delta = (uv - _SunScreen.xy) * (_RayDensity / RAY_SAMPLES);
                float illum = 1.0;
                float acc = 0.0;
                [unroll(RAY_SAMPLES)]
                for (int s = 0; s < RAY_SAMPLES; s++)
                {
                    uv -= delta;
                    float raw = SampleSceneDepth(uv);
                    #if UNITY_REVERSED_Z
                        float sky = raw <= 0.00001 ? 1.0 : 0.0;
                    #else
                        float sky = raw >= 0.99999 ? 1.0 : 0.0;
                    #endif
                    float3 c = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
                    float lum = max(0.0, dot(c, float3(0.299, 0.587, 0.114)) - 0.55);
                    acc += sky * lum * illum;
                    illum *= _RayDecay;
                }
                acc /= RAY_SAMPLES;
                float fade = saturate(1.0 - length((i.texcoord - _SunScreen.xy) * float2(1.0, 0.65)) * 0.9);
                return half4(acc * _RayTint.rgb * _RayTint.a * _SunScreen.z * fade * 4.0, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Composite"
            Blend One One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragAdd
            half4 FragAdd(Varyings i) : SV_Target
            {
                return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, i.texcoord);
            }
            ENDHLSL
        }
    }
}
