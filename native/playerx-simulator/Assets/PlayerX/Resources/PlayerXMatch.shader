Shader "PlayerX/Match"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Pixel
            {
                float4 position : SV_POSITION;
                fixed4 colour : COLOR;
                float2 pitch : TEXCOORD0;
            };
            Pixel vert(float4 vertex : POSITION, fixed4 tint : COLOR)
            {
                Pixel o;
                o.position = UnityObjectToClipPos(vertex);
                o.colour = tint;
                o.pitch = vertex.xz;
                return o;
            }
            fixed4 frag(Pixel i) : SV_Target
            {
                fixed3 rgb = i.colour.rgb;
                // Variation is anchored in pitch space. Fade it away before it shimmers at distance.
                if (i.colour.a < 0.5)
                {
                    float2 cell = floor(i.pitch * 22);
                    float grain = frac(52.982 * frac(dot(cell, float2(.06711, .00584))));
                    float fade = saturate(1 - length(fwidth(i.pitch)) * 11);
                    rgb *= 1 + (grain - .5) * .17 * fade;
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                rgb = GammaToLinearSpace(rgb);
                #endif
                return fixed4(rgb, 1);
            }
            ENDCG
        }
    }
}
