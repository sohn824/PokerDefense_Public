/**
 * AdditiveSprite
 *
 * 빛 이펙트(Tracer·Beam·총구 Flash·타격)를 빛 겹침(Additive)으로 그리는 스프라이트 셰이더 (AdditiveSprite.mat)
 * 투명한 곳은 아무것도 더하지 않고, 겹칠수록 밝아져 어두운 경기장에서 빛이 살아남
 * 색·투명도는 SpriteRenderer의 color로 넣음
 */
Shader "PokerDefense/AdditiveSprite"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        // 알파만큼 색을 더함 (투명한 곳은 그대로)
        // 2D 프로젝트이므로 앞뒷면 구분·깊이 기록은 끔
        Blend SrcAlpha One
        Cull Off
        ZWrite Off

        Pass
        {
            // 2D 렌더러가 그리는 패스
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                // unity_SpriteColor - SRP Batcher로 그릴 때 SpriteRenderer의 color가 들어오는 곳
                output.color = input.color * unity_SpriteColor;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * input.color;
            }
            ENDHLSL
        }
    }
}
