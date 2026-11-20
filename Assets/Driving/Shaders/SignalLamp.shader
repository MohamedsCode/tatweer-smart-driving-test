// Traffic-signal lamp for Quest (no bloom / HDR on device, so "bright" has to be designed in):
//  - lens (vertex alpha 1, uv = position on the lens disc, |uv| = 1 at the rim): ON = a hot, slightly white centre
//    fading to the saturated signal colour with a faint LED / Fresnel-ring texture; OFF = dark tinted glass that
//    still reads as a lens (rim, sheen and a small sky highlight).
//  - glow (vertex alpha 0, all four vertices at the lamp centre, uv = corner): a camera-facing halo, added only when
//    ON and only towards the front of the head. Its size never drops below _MinAngle radians of the view, so a lit
//    signal stays a clear dot of colour at 100+ m where the 22 cm lens itself is only a couple of pixels.
// Premultiplied blending: lens pixels replace (alpha 1), glow pixels add (alpha 0).
// Pedestrian figures use the same shader with _Radial = 0 (flat figure colour).
Shader "Tatweer/SignalLamp"
{
    Properties
    {
        _Color ("Signal colour", Color) = (1, 0.1, 0.05, 1)
        _Hot ("Centre colour", Color) = (1, 0.75, 0.6, 1)
        _On ("On", Float) = 1
        _Radial ("Radial lens shading", Float) = 1
        _Glow ("Glow strength", Range(0, 2)) = 0.9
        _GlowSize ("Glow radius near (m)", Float) = 0.34
        _MinAngle ("Glow min angular radius (rad)", Float) = 0.0042
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One OneMinusSrcAlpha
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
                half4 _Color, _Hot;
                half _On, _Radial, _Glow;
                float _GlowSize, _MinAngle;
            CBUFFER_END

            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V
            {
                float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half glow : TEXCOORD1; half facing : TEXCOORD2;
                float3 normalWS : TEXCOORD3; float3 positionWS : TEXCOORD4; half fog : TEXCOORD5; half fade : TEXCOORD6; UNITY_VERTEX_OUTPUT_STEREO
            };

            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 pw = TransformObjectToWorld(i.positionOS.xyz);
                float3 nw = TransformObjectToWorldNormal(i.normalOS);
                float3 toCam = GetCameraPositionWS() - pw;
                float dist = length(toCam);
                o.facing = saturate(dot(nw, toCam / max(dist, 1e-3)));
                o.glow = 1 - i.color.a;
                o.fade = 1;
                if (o.glow > .5)
                {
                    // camera-facing halo, at least _MinAngle of the view; pulled slightly towards the camera so the
                    // visor / housing never clips it
                    float size = max(_GlowSize, _MinAngle * dist);
                    float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                    pw += (right * i.uv.x + up * i.uv.y) * size + toCam / max(dist, 1e-3) * .25;
                    o.fade = saturate((dist - 2.0) / 6.0) * (_On > .5 ? 1 : 0);              // no halo in your face; none when off
                }
                o.positionWS = pw;
                o.positionCS = TransformWorldToHClip(pw);
                o.normalWS = nw;
                o.uv = i.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if (i.glow > .5)
                {
                    float r = length(i.uv);
                    half g = exp(-r * r * 5.5) * .9 + exp(-r * r * 22) * .6;
                    g *= saturate(1 - r) * i.facing * i.facing * i.fade * _Glow;
                    half3 c = lerp(_Color.rgb, _Hot.rgb, .25) * g;
                    return half4(MixFogColor(c, half3(0, 0, 0), i.fog), 0);                // additive (alpha 0)
                }
                float r = saturate(length(i.uv)) * _Radial;
                half3 col;
                if (_On > .5)
                {
                    // hot centre -> saturated body -> slightly darker rim, with a faint ring texture (Fresnel lens / LEDs)
                    col = lerp(_Hot.rgb, _Color.rgb, smoothstep(0, .62, r));
                    col *= 1 - smoothstep(.82, 1, r) * .28;
                    col *= .975 + .025 * sin(r * 34);
                    // seen from the side the lens dims (visor and optics)
                    col *= lerp(.55, 1, i.facing);
                }
                else
                {
                    // unlit lens: dark tinted glass, a rim, a sky sheen and a small highlight
                    float3 v = normalize(GetCameraPositionWS() - i.positionWS);
                    float3 n = normalize(i.normalWS);
                    // dark enough that an unlit lens can never be mistaken for a lit one
                    col = _Color.rgb * (.028 + .018 * (1 - r)) + .012;
                    col += SampleSH(reflect(-v, n)) * .045 * (.25 + r * r);
                    col += smoothstep(.14, 0, length(i.uv - float2(-.38, .42))) * .16 * _Radial;
                    col *= 1 - smoothstep(.86, 1, r) * .5;
                }
                return half4(MixFog(col, i.fog), 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
