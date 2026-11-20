// Architecture kit (Blender-modelled buildings merged into city cells) on Quest 2: the CityVertexLit model plus a
// baked ambient-occlusion atlas on UV0 (one shared texture for the whole kit). AO darkens albedo gently and the
// ambient term strongly (reveals, soffits, balconies, contact with the ground).
// Lightweight URP shader for combined city geometry on Quest 2.
// Albedo comes from vertex colour (rgb); vertex alpha is glossiness (0 = matte plaster, 1 = glass).
// One material therefore draws an entire city cell in one call, with unlimited colour variety.
Shader "Tatweer/ArchitectureLit"
{
    Properties
    {
        _DetailMap ("Detail (R = albedo variation, GB = packed surface normal)", 2D) = "gray" {}
        _AOMap ("Baked AO (R, UV0)", 2D) = "white" {}
        _AOStrength ("AO Strength", Range(0, 1)) = 0.85
        _NormalStrength ("Surface Relief", Range(0, 1.5)) = 0.6
        _GroundAO ("Ground Contact Shade", Range(0, 1)) = 0.35
        _Wind ("Wind Sway (foliage)", Range(0, 0.3)) = 0
        _DetailStrength ("Detail Strength", Range(0, 1)) = 0.35
        _Wrap ("Wrap Lighting (foliage)", Range(0, 1)) = 0
        _Specular ("Specular", Range(0, 1)) = 0.6
        _Reflection ("Environment Reflection", Range(0, 1)) = 0.8
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _DetailMap_ST;
            half _AOStrength;
            half _DetailStrength;
            half _Wrap;
            half _Specular;
            half _Reflection;
            half _Cull;
            half _NormalStrength;
            half _GroundAO;
            float _Wind;
        CBUFFER_END
        #include "Wind.hlsl"
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile _ _LIGHT_COOKIES

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_DetailMap);
            SAMPLER(sampler_DetailMap);
            TEXTURE2D(_AOMap);
            SAMPLER(sampler_AOMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half fogFactor : TEXCOORD2;
                float2 uv : TEXCOORD3;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs positions = GetVertexPositionInputs(WindSway(input.positionOS.xyz, _Wind));
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color;
                output.uv = input.uv;
                output.fogFactor = ComputeFogFactor(positions.positionCS.z);
                return output;
            }

            half4 frag(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 normalWS = normalize(input.normalWS);
                normalWS = IS_FRONT_VFACE(face, normalWS, -normalWS);
                half gloss = input.color.a;

                // World-space planar projection: no UVs stored in the combined meshes.
                half3 axis = abs(normalWS);
                bool horizontal = axis.y > 0.6h;
                bool facesX = axis.x > axis.z;
                float2 uvw = horizontal ? input.positionWS.xz : (facesX ? input.positionWS.zy : input.positionWS.xy);
                half3 dt = SAMPLE_TEXTURE2D(_DetailMap, sampler_DetailMap, uvw * _DetailMap_ST.xy + _DetailMap_ST.zw).rgb;
                half detail = dt.r;
                // Packed normal (GB) perturbs the shading normal along the projection plane's axes: plaster/stone relief
                // without geometry. Glass (high gloss) stays smooth.
                half2 bump = (dt.gb * 2.0h - 1.0h) * _NormalStrength * (1.0h - gloss * 0.9h);
                half3 tA = horizontal ? half3(1, 0, 0) : (facesX ? half3(0, 0, 1) : half3(1, 0, 0));
                half3 tB = horizontal ? half3(0, 0, 1) : half3(0, 1, 0);
                normalWS = normalize(normalWS + tA * bump.x + tB * bump.y);
                half3 albedo = input.color.rgb * lerp(1.0h, detail * 2.0h, _DetailStrength * (1.0h - gloss));
                // Contact shade where vertical surfaces meet the ground, plus gentle weathering in the lowest metre.
                half vertical = saturate(1.0h - axis.y * 1.6h);
                half ground = saturate(input.positionWS.y / 1.8h);
                albedo *= lerp(1.0h - _GroundAO * vertical, 1.0h, ground * ground);

                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord, input.positionWS, half4(1, 1, 1, 1));   // + cloud-shadow cookie
                half attenuation = mainLight.shadowAttenuation * mainLight.distanceAttenuation;
                half nDotL = dot(normalWS, mainLight.direction);
                half diffuse = saturate((nDotL + _Wrap) / (1.0h + _Wrap));

                half3 viewWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half3 halfDir = normalize(mainLight.direction + viewWS);
                half specPower = lerp(10.0h, 160.0h, gloss);
                half specular = pow(saturate(dot(normalWS, halfDir)), specPower) * gloss * _Specular;

                half fresnel = 0.06h + 0.94h * pow(1.0h - saturate(dot(normalWS, viewWS)), 4.0h);
                half reflectAmount = gloss * lerp(0.35h, 1.0h, fresnel) * _Reflection;
                half3 reflection = GlossyEnvironmentReflection(reflect(-viewWS, normalWS), 1.0h - gloss * 0.85h, 1.0h);

                half ao = SAMPLE_TEXTURE2D(_AOMap, sampler_AOMap, input.uv).r;
                half aoAlbedo = lerp(1.0h, ao, _AOStrength * 0.45h), aoAmbient = lerp(1.0h, ao, _AOStrength);
                albedo *= aoAlbedo;
                half3 ambient = SampleSH(normalWS) * aoAmbient;
                half3 lit = albedo * (mainLight.color * diffuse * attenuation * lerp(1.0h, ao, 0.25h) + ambient);
                half3 color = lerp(lit, reflection, reflectAmount * 0.75h) + mainLight.color * specular * attenuation;
                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 ShadowVert(ShadowAttributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 positionWS = TransformObjectToWorld(WindSway(input.positionOS.xyz, _Wind));
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirection = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirection = _LightDirection;
                #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirection));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return positionCS;
            }

            half4 ShadowFrag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            struct DepthAttributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            DepthVaryings DepthVert(DepthAttributes input)
            {
                DepthVaryings output = (DepthVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(WindSway(input.positionOS.xyz, _Wind));
                return output;
            }

            half DepthFrag(DepthVaryings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return input.positionCS.z;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
