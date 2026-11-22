// Editor-only (op qa-mesh-cull): renders triangle IDs through a normal URP camera. Each target renderer gets its
// triangle offset in _BaseF (MaterialPropertyBlock); occluders use _BaseF = -1 and write 0. Output: 24-bit ID + 1 in RGB.
Shader "Hidden/Tatweer/TriId"
{
    Properties { _Cull ("Cull", Float) = 2 }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZWrite On ZTest LEqual Cull [_Cull]
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex v
            #pragma fragment f
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Cull;
                float _BaseF;
            CBUFFER_END
            float4 v(float4 p : POSITION) : SV_POSITION { return TransformObjectToHClip(p.xyz); }
            float4 f(float4 pos : SV_POSITION, uint pid : SV_PrimitiveID) : SV_Target
            {
                if (_BaseF < 0) return float4(0, 0, 0, 1);
                uint id = (uint)(_BaseF + 0.5) + pid + 1;
                return float4((id & 255) / 255.0, ((id >> 8) & 255) / 255.0, ((id >> 16) & 255) / 255.0, 1);
            }
            ENDHLSL
        }
    }
}
