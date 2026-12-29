Shader "PlayerX/Athlete"
{
    Properties
    {
        _FieldTex ("Grass fibres", 2D) = "gray" {}
        _Print ("Shirt number", 2D) = "black" {}
        _Skin ("Skin", 2D) = "white" {}
        _Hair ("Hair", 2D) = "white" {}
        _Jersey ("Jersey", Color) = (0.25,1,0.07,1)
        _Trim ("Trim", Color) = (0.08,0.15,0.16,1)
        _Boot ("Boots", Color) = (0.85,0.9,0.9,1)
        _Keeper ("Goalkeeper", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        // Project the moving silhouette onto the textured pitch once per pixel.
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex projectShadow
            #pragma fragment shade
            #include "UnityCG.cginc"
            #include "../Runtime/PitchLight.cginc"
            struct Projected
            {
                float4 position : SV_POSITION;
                float2 pitch : TEXCOORD0;
            };
            Projected projectShadow(float4 vertex : POSITION)
            {
                Projected o;
                float3 world = mul(unity_ObjectToWorld, vertex).xyz;
                world.xz += world.y * float2(.55,.50);
                world.y = .002;
                o.pitch = world.xz;
                o.position = mul(UNITY_MATRIX_VP, float4(world,1));
                return o;
            }
            fixed4 shade(Projected i) : SV_Target
            {
                float3 colour = fieldColour(i.pitch) * float3(.54,.62,.724);
                #ifndef UNITY_COLORSPACE_GAMMA
                colour = GammaToLinearSpace(colour);
                #endif
                return fixed4(colour,1);
            }
            ENDCG
        }
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "../Runtime/KitLight.cginc"
            sampler2D _Skin, _Hair, _Print;
            fixed4 _Jersey, _Trim, _Boot;
            half _Keeper;
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 surface : TEXCOORD1;
                half3 normal : TEXCOORD2;
                half3 view : TEXCOORD3;
                float2 panel : TEXCOORD4;
            };
            Varyings vert(float4 vertex : POSITION, float3 normal : NORMAL, float2 uv : TEXCOORD0, float2 surface : TEXCOORD1, float2 panel : TEXCOORD2)
            {
                Varyings o;
                o.position = UnityObjectToClipPos(vertex);
                o.uv = uv;
                o.surface = surface;
                o.panel = panel;
                o.normal = UnityObjectToWorldNormal(normal);
                o.view = normalize(WorldSpaceViewDir(vertex));
                return o;
            }
            fixed4 frag(Varyings i) : SV_Target
            {
                float slot = i.surface.x;
                float4 skin = tex2D(_Skin, i.uv);
                float4 hair = tex2D(_Hair, i.uv);
                if (slot > 5.5 && slot < 6.5) clip(hair.a - .32);
                float2 printUV = float2(i.panel.x,i.surface.y - 1.245) / .31 + .5;
                float ink = tex2D(_Print,printUV).r;
                float3 shirt = _Jersey.rgb, trim = _Trim.rgb, boot = _Boot.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                skin.rgb = LinearToGammaSpace(skin.rgb);
                hair.rgb = LinearToGammaSpace(hair.rgb);
                shirt = LinearToGammaSpace(shirt);
                trim = LinearToGammaSpace(trim);
                boot = LinearToGammaSpace(boot);
                #endif
                float3 rgb = kitColour(slot, i.uv, i.surface.y, i.panel, i.normal, i.view,
                                       skin, hair, ink, shirt, trim, boot, _Keeper);
                #ifndef UNITY_COLORSPACE_GAMMA
                rgb = GammaToLinearSpace(rgb);
                #endif
                return fixed4(rgb,1);
            }
            ENDCG
        }
    }
}
