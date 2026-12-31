Shader "PlayerX/Perimeter"
{
    Properties
    {
        _MainTex ("Glyphs", 2D) = "white" {}
        _Ink ("Light", Color) = (1,1,1,1)
        _Shift ("Offset", Float) = 0
        _Fade ("Brightness", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _Shift, _Fade;
            fixed4 _Ink;
            struct V { float4 position:SV_POSITION; float4 atlas:TEXCOORD0; float facing:TEXCOORD1; };
            V vert(float4 vertex:POSITION, float3 n:NORMAL, float4 uv:TEXCOORD0)
            {
                V o;
                vertex.xyz-=cross(n,float3(0,1,0))*uv.w*_Shift;
                o.position=UnityObjectToClipPos(vertex);
                o.atlas=float4(uv.xy,uv.z-_Shift,uv.w);
                o.facing=dot(ObjSpaceViewDir(vertex),n);
                return o;
            }
            fixed4 frag(V i):SV_Target
            {
                clip(i.facing);
                fixed3 base=unity_ColorSpaceGrey.rgb*.09;
                if(i.atlas.w<.1) return fixed4(base,1);
                clip(i.atlas.z);
                float light=tex2D(_MainTex,i.atlas.xy).a*_Fade;
                return fixed4(lerp(base,_Ink.rgb,light),1);
            }
            ENDCG
        }
    }
}
