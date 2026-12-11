// Floor overlay that blends the planar reflection over polished marble.
// Sampled in screen space at (1 - u, v) because the reflection camera is mirrored with a proper rotation.
Shader "MuseumCute/PlanarReflection"
{
    Properties
    {
        _Strength ("Strength", Range(0, 1)) = 0.3
        _Grazing ("Strength at grazing angles", Range(0, 1)) = 0.6
        _FresnelPower ("Fresnel Power", Range(0.5, 8)) = 3
        _Tint ("Tint", Color) = (1, 0.96, 0.97, 1)
        [Toggle] _FlipY ("Flip Y", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-50" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "PlanarReflection"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_PlanarReflectionTex);
            SAMPLER(sampler_PlanarReflectionTex);
            float _PlanarReflectionOn;

            CBUFFER_START(UnityPerMaterial)
                half _Strength;
                half _Grazing;
                half _FresnelPower;
                half4 _Tint;
                half _FlipY;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 screenPos : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.screenPos = ComputeScreenPos(p.positionCS);
                o.positionWS = p.positionWS;
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.screenPos.xy / i.screenPos.w;
                uv.x = 1.0 - uv.x;
                if (_FlipY > 0.5) uv.y = 1.0 - uv.y;
                half3 reflection = SAMPLE_TEXTURE2D(_PlanarReflectionTex, sampler_PlanarReflectionTex, uv).rgb * _Tint.rgb;
                float3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));
                half fresnel = pow(1.0 - saturate(viewDir.y), _FresnelPower);
                half alpha = lerp(_Strength, max(_Strength, _Grazing), fresnel) * _PlanarReflectionOn;
                reflection = MixFog(reflection, i.fog);
                return half4(reflection, alpha);
            }
            ENDHLSL
        }
    }
}
