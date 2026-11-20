// Fountain-pool water for Quest: opaque (no overdraw), no textures. Rippled normals come from a few travelling
// sine waves (plus rings around the jets, from _JetsA/_JetsB in object space); colour blends deep teal into the
// reflected sky (ambient probe) with a Fresnel term, and the sun leaves a sharp glint. Cloud-shadow cookie applies.
Shader "Tatweer/Water"
{
    Properties
    {
        _Deep ("Deep colour", Color) = (0.02, 0.17, 0.22, 1)
        _Shallow ("Shallow colour", Color) = (0.07, 0.36, 0.42, 1)
        _Ripple ("Ripple strength", Range(0, 1)) = 0.35
        _JetsA ("Jet centres (xz, xz) object space", Vector) = (0, 0, 0, 0)
        _JetsB ("Jet centres (xz, xz) object space", Vector) = (0, 0, 0, 0)
        _JetCount ("Jet count", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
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
                half4 _Deep, _Shallow;
                half _Ripple;
                float4 _JetsA, _JetsB;
                float _JetCount;
            CBUFFER_END

            struct A { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float2 posOS : TEXCOORD1; half fog : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };

            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.posOS = i.positionOS.xz;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float2 Ring(float2 p, float2 c, float t)
            {
                float2 d = p - c; float r = length(d) + 1e-3;
                float a = sin(r * 9.0 - t * 5.0) * exp(-r * .55);       // rings spreading from the splash
                return d / r * a;
            }

            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float t = _Time.y;
                float2 p = i.positionWS.xz;
                float2 g = 0;
                g += float2(.8, .6) * cos(dot(p, float2(.8, .6)) * 3.1 + t * 1.6) * .5;
                g += float2(-.5, .86) * cos(dot(p, float2(-.5, .86)) * 5.3 + t * 2.3) * .3;
                g += float2(.97, -.24) * cos(dot(p, float2(.97, -.24)) * 9.7 + t * 3.4) * .18;
                float2 q = i.posOS;
                if (_JetCount > 0) g += Ring(q, _JetsA.xy, t);
                if (_JetCount > 1) g += Ring(q, _JetsA.zw, t + 1.3);
                if (_JetCount > 2) g += Ring(q, _JetsB.xy, t + 2.1);
                if (_JetCount > 3) g += Ring(q, _JetsB.zw, t + .7);
                float3 n = normalize(float3(-g.x * _Ripple, 1, -g.y * _Ripple));
                float3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                float fres = pow(1 - saturate(dot(n, v)), 5) * .55 + .03;
                float3 r = reflect(-v, n);
                half3 sky = SampleSH(r) * half3(.75, .9, 1.1);                       // sky reflection, kept blue
                float4 sc = TransformWorldToShadowCoord(i.positionWS);
                Light l = GetMainLight(sc, i.positionWS, half4(1, 1, 1, 1));
                half shade = l.shadowAttenuation * l.distanceAttenuation;
                half3 body = lerp(_Deep.rgb, _Shallow.rgb, .35 + .25 * saturate(dot(n, l.direction))) * (SampleSH(float3(0, 1, 0)) * .8 + l.color * shade * .45);
                half3 col = lerp(body, sky, fres);
                float3 h = normalize(l.direction + v);
                col += l.color * shade * pow(saturate(dot(n, h)), 260) * 3.0;      // sun glint
                return half4(MixFog(col, i.fog), 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
