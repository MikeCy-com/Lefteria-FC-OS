Shader "PlayerX/Match"
{
    Properties
    {
        _FieldTex ("Grass fibres", 2D) = "gray" {}
        _BallCentre ("Ball centre", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "../Runtime/StadiumLight.cginc"
            #include "../Runtime/PitchLight.cginc"
            float4 _BallCentre;
            struct Pixel
            {
                float4 position : SV_POSITION;
                fixed4 colour : COLOR;
                float3 world : TEXCOORD0;
                float3 objectPoint : TEXCOORD1;
            };
            Pixel vert(float4 vertex : POSITION, fixed4 tint : COLOR)
            {
                Pixel o;
                o.position = UnityObjectToClipPos(vertex);
                o.colour = tint;
                o.objectPoint = vertex.xyz;
                o.world = mul(unity_ObjectToWorld, vertex).xyz;
                return o;
            }
            fixed4 frag(Pixel i) : SV_Target
            {
                float3 rgb = venueColour(i.world, i.colour, _WorldSpaceCameraPos, _BallCentre.xyz, i.objectPoint);
                #ifndef UNITY_COLORSPACE_GAMMA
                rgb = GammaToLinearSpace(rgb);
                #endif
                return fixed4(rgb, 1);
            }
            ENDCG
        }
    }
}
