Shader "PlayerX/Contact"
{
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend DstColor Zero
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Pixel
            {
                float4 position : SV_POSITION;
                float3 patchData : TEXCOORD0;
            };
            Pixel vert(float4 vertex : POSITION, fixed4 tint : COLOR)
            {
                Pixel o;
                o.position = UnityObjectToClipPos(vertex);
                o.patchData = float3(tint.rg * 2 - 1, tint.a);
                return o;
            }
            fixed4 frag(Pixel i) : SV_Target
            {
                float falloff = saturate(1 - dot(i.patchData.xy, i.patchData.xy));
                float amount = falloff * falloff * i.patchData.z;
                float3 rgb = 1 - amount * float3(1,.954,.82);
                #ifndef UNITY_COLORSPACE_GAMMA
                rgb = GammaToLinearSpace(rgb);
                #endif
                return fixed4(rgb,1);
            }
            ENDCG
        }
    }
}
