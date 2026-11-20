// Waving flag for Quest (vertex animation only, no textures). Colours come from vertex colour rgb; vertex alpha is
// the distance from the hoist (0 at the pole, 1 at the fly end). Travelling waves along the flag grow towards the fly
// end, the cloth streams with the city's wind (Wind.hlsl gusts) and droops a little in lulls. Two-sided, lit by
// the sun (with cloud-shadow cookie) and the ambient probe.
Shader "Tatweer/Flag"
{
    Properties
    {
        _Amplitude ("Wave amplitude (m)", Float) = 0.16
        _Speed ("Wave speed", Float) = 6.5
        _Length ("Flag length (m)", Float) = 3.2
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _LIGHT_COOKIES
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Amplitude, _Speed, _Length;
            CBUFFER_END
            #include "Wind.hlsl"

            struct A { float4 positionOS : POSITION; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V
            {
                float4 positionCS : SV_POSITION; half3 color : COLOR; float3 normalWS : TEXCOORD0; float3 positionWS : TEXCOORD1;
                half fog : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO
            };

            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 p = i.positionOS.xyz;
                float u = i.color.a;                                   // 0 hoist .. 1 fly end
                float3 originWS = TransformObjectToWorld(float3(0, 0, 0));
                float t = _Time.y;
                float gust = WindGust(originWS, t);                     // 0.1 .. 1
                float k = 6.2831 / (_Length * .9);
                float ph = p.x * k - t * _Speed * (.75 + gust * .5) + originWS.x * .3;
                float amp = _Amplitude * (.35 + gust) * u;
                // travelling wave across the cloth plus a slower secondary ripple, fly-end flutter
                float w = sin(ph) * amp + sin(ph * 1.9 + p.y * 2.3 + 1.7) * amp * .35;
                float dwdx = (cos(ph) * amp * k + cos(ph * 1.9 + p.y * 2.3 + 1.7) * amp * .35 * k * 1.9);
                p.z += w;
                // lulls: the fly end sags and swings back towards the pole a little
                float lull = saturate(1 - gust * 1.3);
                p.y -= u * u * lull * .35;
                p.x -= u * u * lull * .2;
                o.positionWS = TransformObjectToWorld(p);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(normalize(float3(-dwdx, 0, 1)));
                o.color = i.color.rgb;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(V i, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 n = normalize(i.normalWS) * (front ? 1 : -1);
                float4 sc = TransformWorldToShadowCoord(i.positionWS);
                Light l = GetMainLight(sc, i.positionWS, half4(1, 1, 1, 1));
                half ndl = saturate(dot(n, l.direction)) * .8 + .2;    // cloth: soft wrap, light passes through thin fabric
                half3 lit = i.color * (l.color * ndl * l.shadowAttenuation * l.distanceAttenuation + SampleSH(n));
                return half4(MixFog(lit, i.fog), 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
