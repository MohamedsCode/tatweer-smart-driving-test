// Fountain jets and splash foam for Quest: one small transparent mesh per fountain (all jets merged), no textures.
// uv.y runs along the water path (0 = nozzle, 1 = back in the pool); streaks scroll along it so the water visibly
// rises and falls. Vertex colour: r = 0 jet / 1 foam ring, a = opacity. Edges fade with the view angle so the
// columns read as round, translucent water. Kept thin and short to limit overdraw.
Shader "Tatweer/FountainJet"
{
    Properties
    {
        _Color ("Water", Color) = (0.86, 0.94, 1.0, 1)
        _Opacity ("Opacity", Range(0, 1)) = 0.5
        _Flow ("Flow speed", Float) = 1.6
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color; half _Opacity; float _Flow;
            CBUFFER_END

            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; float3 normalWS : TEXCOORD1; float3 positionWS : TEXCOORD2; half fog : TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };

            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 p = i.positionOS.xyz;
                float t = _Time.y;
                // jets wobble a little at the top (pressure pulses), foam rings breathe
                float jet = 1 - i.color.r;
                p.xz += float2(sin(t * 3.1 + p.y * 2.0), cos(t * 2.7 + p.y * 1.7)) * .03 * i.uv.y * jet;
                p.y *= 1 + sin(t * 1.9 + i.positionOS.x * 3.0) * .04 * jet;
                p.xz *= 1 + sin(t * 4.0 + i.positionOS.z) * .06 * i.color.r;
                o.positionWS = TransformObjectToWorld(p);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = i.uv; o.color = i.color;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            half4 frag(V i, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float t = _Time.y;
                float3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                float3 n = normalize(i.normalWS) * (front ? 1 : -1);
                half rim = saturate(abs(dot(n, v)));
                half a;
                if (i.color.r < .5)
                {
                    // streaks rising along the jet
                    float s = Noise(float2(i.uv.x * 6, i.uv.y * 9 - t * _Flow * 3)) * .6 + Noise(float2(i.uv.x * 13, i.uv.y * 21 - t * _Flow * 5)) * .4;
                    a = (.2 + s * .8) * rim * rim;                  // see-through at the silhouette edges
                }
                else
                {
                    // foam ring: churning, fading outwards
                    float s = Noise(float2(i.uv.x * 14 + t * .7, i.uv.y * 5 - t * 1.4));
                    a = (.3 + s * .9) * (1 - i.uv.y);
                }
                a *= i.color.a * _Opacity;
                Light l = GetMainLight();
                half3 col = _Color.rgb * (SampleSH(float3(0, 1, 0)) + l.color * (.55 + .45 * saturate(dot(n, l.direction))));
                col += l.color * pow(saturate(dot(reflect(-l.direction, n), v)), 24) * .6;   // sparkle
                return half4(MixFog(col, i.fog), saturate(a));
            }
            ENDHLSL
        }
    }
    FallBack Off
}
