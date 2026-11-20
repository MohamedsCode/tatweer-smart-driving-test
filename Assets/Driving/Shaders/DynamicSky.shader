// Procedural desert sky for Quest 2 (single-pass stereo): gradient + sun + two drifting cloud layers.
// Cost: 2 texture samples per sky pixel (the sky only fills what buildings and the car don't).
//  - gradient: zenith -> mid -> horizon haze, warm low haze near the ground line
//  - sun: tight disc, near glow and a wide forward-scatter glow, from URP's main light direction
//  - clouds: one tileable noise texture (R = large forms, G = detail) projected on a curved dome; the two layers
//    drift at different speeds / scales (parallax), are lit on the sun side, shaded where thick, get a silver
//    lining towards the sun and fade into the horizon haze.
Shader "Tatweer/DynamicSky"
{
    Properties
    {
        _CloudTex ("Cloud noise (R forms, G detail)", 2D) = "black" {}
        _Zenith ("Zenith", Color) = (0.07, 0.27, 0.76, 1)
        _Mid ("Mid sky", Color) = (0.22, 0.50, 0.93, 1)
        _Horizon ("Horizon", Color) = (0.66, 0.82, 0.98, 1)
        _Haze ("Low haze", Color) = (0.80, 0.86, 0.92, 1)
        _Ground ("Below horizon", Color) = (0.74, 0.70, 0.62, 1)
        _SunColor ("Sun", Color) = (1.0, 0.95, 0.85, 1)
        _CloudLit ("Cloud lit", Color) = (1.0, 0.99, 0.97, 1)
        _CloudShade ("Cloud shade", Color) = (0.64, 0.70, 0.80, 1)
        _Coverage ("Cloud coverage", Range(0, 1)) = 0.52
        _Softness ("Cloud softness", Range(0.02, 0.6)) = 0.22
        _Scale ("Cloud scale", Float) = 0.16
        _Wind ("Wind (xy layer 1, zw layer 2), UV / s", Vector) = (0.0045, 0.0018, 0.0028, -0.0009)
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_CloudTex); SAMPLER(sampler_CloudTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _CloudTex_ST;
                half4 _Zenith, _Mid, _Horizon, _Haze, _Ground, _SunColor, _CloudLit, _CloudShade;
                half _Coverage, _Softness;
                float _Scale;
                float4 _Wind;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 d = normalize(i.dir);
                float y = d.y;
                float3 L = normalize(_MainLightPosition.xyz);
                float mu = dot(d, L);

                // gradient
                float up = saturate(y);
                half3 sky = lerp(_Horizon.rgb, _Mid.rgb, saturate(pow(up, .5) * 1.4));
                sky = lerp(sky, _Zenith.rgb, saturate(pow(up, 1.4)));
                sky = lerp(sky, _Haze.rgb, saturate(1 - y * 9) * .65);
                if (y < 0) sky = lerp(_Haze.rgb, _Ground.rgb, saturate(-y * 5));

                // sun: disc + near glow + wide forward scatter (stronger near the horizon)
                half sunDisc = smoothstep(.99955, .9998, mu);
                half glow = pow(saturate(mu), 180) * .9 + pow(saturate(mu), 14) * .22 + pow(saturate(mu), 3) * .08 * (1 - up);
                sky += _SunColor.rgb * glow;

                // clouds on a curved dome above the city
                half cloud = 0, thick = 0;
                if (y > 0)
                {
                    float2 uv = d.xz / (y + .16) * _Scale;
                    float t = _Time.y;
                    half a = SAMPLE_TEXTURE2D(_CloudTex, sampler_CloudTex, uv + _Wind.xy * t).r;
                    half b = SAMPLE_TEXTURE2D(_CloudTex, sampler_CloudTex, uv * 2.3 + _Wind.zw * t + .37).g;
                    half dens = a * .72 + b * .38;
                    cloud = smoothstep(_Coverage, _Coverage + _Softness, dens);
                    thick = smoothstep(_Coverage + .05, _Coverage + .5, dens);
                    cloud *= smoothstep(.0, .14, y);                            // dissolve into the horizon haze
                }
                half sunSide = saturate(mu * .5 + .5);
                half3 cloudCol = lerp(_CloudLit.rgb, _CloudShade.rgb, thick * (1 - sunSide * .55));
                cloudCol += _SunColor.rgb * pow(saturate(mu), 10) * (1 - thick) * .65;      // silver lining towards the sun
                cloudCol = lerp(cloudCol, _Haze.rgb, saturate(1 - y * 5) * .5);              // aerial perspective
                half3 col = lerp(sky, cloudCol, cloud * .96);
                col += _SunColor.rgb * sunDisc * (1 - cloud) * 3.0;
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
