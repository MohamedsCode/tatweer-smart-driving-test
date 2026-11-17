// Real-time mirror glass: shows the mirror camera's render texture (UV = position on the glass, already
// mirrored by the mesh UVs), with silvered-glass reflectance, a faint blue tint, and a soft darkening toward
// the bezel so the image reads as being *in* the glass rather than a pasted picture.
Shader "DesertDrive/MirrorGlass"
{
    Properties
    {
        _MirrorTex ("Mirror Texture", 2D) = "grey" {}
        _Tint ("Tint", Color) = (0.86, 0.89, 0.93, 1)
        _EdgeDarken ("Edge Darkening", Range(0, 1)) = 0.35
        _Sheen ("Surface Sheen", Range(0, 0.3)) = 0.06
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "MirrorGlass"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MirrorTex); SAMPLER(sampler_MirrorTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                half _EdgeDarken;
                half _Sheen;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; half3 normalWS : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes i)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = i.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 col = SAMPLE_TEXTURE2D(_MirrorTex, sampler_MirrorTex, i.uv).rgb * _Tint.rgb;
                float2 e = min(i.uv, 1 - i.uv);
                half edge = saturate(min(e.x * 9, e.y * 7));
                col *= lerp(1 - _EdgeDarken, 1, edge);
                half3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half fres = pow(1 - saturate(abs(dot(normalize(i.normalWS), v))), 4);
                col += _Sheen * (0.4 + fres);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
