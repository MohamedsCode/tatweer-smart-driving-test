// Robe / kandura / abaya skirt with walking cloth motion done on the GPU (no CPU skinning).
// Per-pedestrian MaterialPropertyBlock: _Walk = (stride phase, amount 0..1, hip y, hem y), _Stride = (leg swing rad, leg length, speed, 0).
// Each side of the skirt follows the leg under it (front panel pushed by the forward knee/shin), the hem trails
// behind with walking speed and flutters slightly, so legs never cut through the cloth.
Shader "DesertDrive/ClothSway"
{
    Properties
    {
        _Walk ("Walk (phase, amount, hipY, hemY)", Vector) = (0, 0, 0.95, 0.06)
        _Stride ("Stride (swing, legLen, speed, 0)", Vector) = (0.35, 0.84, 1.3, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Cull Off
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Walk;
                float4 _Stride;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; half4 color : COLOR; half fog : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };

            float3 Sway(float3 p)
            {
                float t = saturate((_Walk.z - p.y) / max(0.01, _Walk.z - _Walk.w));   // 0 at hip, 1 at hem
                float side = clamp(p.x * 8.0, -1.0, 1.0);                             // -1 left .. +1 right
                // PedestrianAgent rotates the left leg by +sin(phase)*A about X (foot moves backward), the right leg by -.
                // Forward swing of the leg under this side of the skirt, blended smoothly across the centre line:
                float swing = sin(_Walk.x) * _Stride.x;
                float leg = swing * side;
                float front = saturate(p.z * 6.0 + 0.5);                              // front panel follows the leg more
                float forward = sin(leg) * (_Walk.z - p.y) * lerp(0.35, 0.85, front);
                float trail = -t * t * 0.045 * _Stride.z;
                float flutter = sin(_Walk.x * 2.0 + p.y * 9.0 + p.x * 7.0) * 0.012 * t;
                float3 o = p;
                o.z += (max(forward, -0.02) + trail) * _Walk.y;
                o.x += (flutter + sin(_Walk.x) * 0.01 * t) * _Walk.y;
                return o;
            }

            Varyings vert(Attributes i)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 p = Sway(i.positionOS.xyz);
                o.positionWS = TransformObjectToWorld(p);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.color = i.color;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 n = normalize(i.normalWS) * (front ? 1 : -1);
                Light L = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half wrap = saturate((dot(n, L.direction) + 0.35) / 1.35);
                half3 col = i.color.rgb * (L.color * wrap * L.shadowAttenuation + SampleSH(n)) * (front ? 1 : 0.55);
                return half4(MixFog(col, i.fog), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ColorMask 0
            HLSLPROGRAM
            #pragma vertex v
            #pragma fragment f
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 v(A i) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 ws = TransformObjectToWorld(i.positionOS.xyz);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(ws, TransformObjectToWorldNormal(i.normalOS), _LightDirection));
                #if UNITY_REVERSED_Z
                    cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return cs;
            }
            half4 f() : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
