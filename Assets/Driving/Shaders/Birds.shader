// Distant bird silhouettes: unlit, wings flap in the vertex shader (vertex colour R = wing weight, G = per-bird
// phase). Fogged so they sit in the haze. One draw per flock, a few dozen triangles.
Shader "Tatweer/Birds"
{
    Properties { _Color ("Colour", Color) = (0.16, 0.17, 0.19, 1) _Flap ("Flap speed", Float) = 9 }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+50" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color; float _Flap;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; half fog : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 p = i.positionOS.xyz;
                float ph = i.color.g * 6.2831;
                float flap = sin(_Time.y * _Flap + ph);
                p.y += flap * i.color.r * .55;                                   // wing tips up / down
                p.y += sin(_Time.y * 1.3 + ph) * .25;                            // gentle bobbing
                o.positionCS = TransformObjectToHClip(p);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 frag(V i) : SV_Target { UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i); return half4(MixFog(_Color.rgb, i.fog), 1); }
            ENDHLSL
        }
    }
    FallBack Off
}
