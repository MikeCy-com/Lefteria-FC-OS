Shader "PlayerX/Athlete"
{
    Properties
    {
        _FieldTex ("Grass fibres", 2D) = "gray" {}
        _Print ("Number and chest print", 2D) = "black" {}
        _Skin ("Skin", 2D) = "white" {}
        _Hair ("Hair", 2D) = "white" {}
        _Faces ("PlayerX face atlas", 2D) = "white" {}
        _Features ("Eyes and mouth in atlas", Vector) = (224,169,68,152)
        _Finish ("Skin and hair tone", Vector) = (1,1,0,0)
        _Blink ("Lid closure", Range(0,1)) = 0
        _HairColour ("Locks",Color) = (.12,.11,.09,1)
        _Expression ("Breath, focus, smile", Vector) = (0,0,0,0)
        _HeadShade ("Head centre and radius", Vector) = (0,0,0,0)
        _Drape ("Cross, drag, ripple", Vector) = (0,0,0,0)
        _Jersey ("Jersey", Color) = (1,0.855,0.157,1)
        _Trim ("Trim", Color) = (0.078,0.098,0.137,1)
        _BootMap ("PlayerX boots", 2D) = "white" {}
        _Keeper ("Goalkeeper", Float) = 0
        _MaterialLevel ("Material budget", Float) = 3
        _LeftArmShade ("Left elbow and radius", Vector) = (0,0,0,0)
        _RightArmShade ("Right elbow and radius", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        // Project the moving silhouette onto the textured pitch once per pixel.
        Pass
        {
            Name "PROJECTED"
            Cull Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex projectShadow
            #pragma fragment shade
            #include "UnityCG.cginc"
            #include "../Runtime/Garment.cginc"
            #include "../Runtime/StadiumLight.cginc"
            #include "../Runtime/PitchLight.cginc"
            struct Projected
            {
                float4 position : SV_POSITION;
                float2 pitch : TEXCOORD0;
            };
            Projected projectShadow(float4 vertex : POSITION, float2 surface : TEXCOORD1, float2 panel : TEXCOORD2)
            {
                Projected o;
                float3 world = clothSurface(mul(unity_ObjectToWorld, vertex).xyz,surface,panel.x);
                world.xz -= world.y * _MatchKey.xz / max(.1,_MatchKey.y);
                world.y = .002;
                o.pitch = world.xz;
                o.position = mul(UNITY_MATRIX_VP, float4(world,1));
                return o;
            }
            fixed4 shade(Projected i) : SV_Target
            {
                float3 colour = fieldColour(i.pitch) * underPlayer(i.pitch);
                #ifndef UNITY_COLORSPACE_GAMMA
                colour = GammaToLinearSpace(colour);
                #endif
                return fixed4(colour,1);
            }
            ENDCG
        }
        Pass
        {
            Name "SURFACE"
            Cull Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "../Runtime/Garment.cginc"
            #include "../Runtime/StadiumLight.cginc"
            #include "../Runtime/KitLight.cginc"
            sampler2D _Skin, _Hair, _Print, _Faces, _BootMap;
            float4 _Features, _Finish, _HeadShade;
            half _Blink;
            half4 _HairColour, _Expression, _Drape;
            fixed4 _Jersey, _Trim;
            half _Keeper;
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 surface : TEXCOORD1;
                half3 normal : TEXCOORD2;
                // Preserve length for world-space surface derivatives in the pixel shader.
                float3 view : TEXCOORD3;
                float2 panel : TEXCOORD4;
                float2 field : TEXCOORD5;
            };
            Varyings vert(float4 vertex : POSITION, float3 normal : NORMAL, float2 uv : TEXCOORD0, float2 surface : TEXCOORD1, float2 panel : TEXCOORD2)
            {
                Varyings o;
                float3 initial = mul(unity_ObjectToWorld,vertex).xyz;
                float3 world = clothSurface(initial,surface,panel.x);
                o.position = mul(UNITY_MATRIX_VP,float4(world,1));
                o.uv = uv;
                o.surface = surface;
                o.panel = panel;
                o.field = world.xz;
                float3 shaded = UnityObjectToWorldNormal(normal);
                o.normal = normalize(shaded + (world-initial)*11.0);
                o.view = _WorldSpaceCameraPos.xyz-world;
                return o;
            }
            fixed4 frag(Varyings i) : SV_Target
            {
                float slot = i.surface.x;
                float3 dye = _HairColour.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                dye = LinearToGammaSpace(dye);
                #endif
                if (slot > 10.5)
                {
                    float3 strand = hairColour(i.uv,i.surface.y,i.normal,i.view,dye);
                    strand = athleteLight(strand,i.field,i.normal,i.view);
                    #ifndef UNITY_COLORSPACE_GAMMA
                    strand = GammaToLinearSpace(strand);
                    #endif
                    return fixed4(strand,1);
                }
                if (slot > 6.5 && slot < 7.5)
                {
                    float3 leather = tex2D(_BootMap,i.uv).rgb;
                    #ifndef UNITY_COLORSPACE_GAMMA
                    leather = LinearToGammaSpace(leather);
                    #endif
                    float3 boot = footballBoot(leather,i.surface.y,normalize(i.normal),i.view);
                    boot = athleteLight(boot,i.field,i.normal,i.view);
                    #ifndef UNITY_COLORSPACE_GAMMA
                    boot = GammaToLinearSpace(boot);
                    #endif
                    return fixed4(boot,1);
                }
                float4 skin = tex2D(_Skin, i.uv);
                if (slot > 9.5)
                {
                    float2 gaze = eyeDirection(i.panel, _Expression.w);
                    float4 detail = tex2D(_Faces, portraitUV(gaze, _Features));
                    #ifndef UNITY_COLORSPACE_GAMMA
                    detail.rgb = LinearToGammaSpace(detail.rgb);
                    skin.rgb = LinearToGammaSpace(skin.rgb);
                    #endif
                    float3 face = portraitColour(i.panel, gaze, i.surface.y, i.normal, i.view,
                                                 skin.rgb * _Finish.x, detail.rgb, _Blink, _Expression.xyz);
                    face = athleteLight(face,i.field,i.normal,i.view);
                    #ifndef UNITY_COLORSPACE_GAMMA
                    face = GammaToLinearSpace(face);
                    #endif
                    return fixed4(face,1);
                }
                float4 hair = tex2D(_Hair, i.uv);
                if (slot > 5.5 && slot < 6.5) clip(hair.a - .32);
                float2 printUV = float2(i.panel.x,i.surface.y - 1.245) / .31 + .5;
                float2 ink = tex2D(_Print,printUV).rg;
                float3 shirt = _Jersey.rgb, trim = _Trim.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                skin.rgb = LinearToGammaSpace(skin.rgb);
                hair.rgb = LinearToGammaSpace(hair.rgb);
                shirt = LinearToGammaSpace(shirt);
                trim = LinearToGammaSpace(trim);
                #endif
                skin.rgb *= _Finish.x;
                hair.rgb *= _Finish.y;
                float3 rgb = kitColour(slot, i.uv, i.surface.y, i.panel, i.normal, i.view,
                                       skin, hair, ink, shirt, trim, _Keeper, _Drape.xyz, dye);
                float3 world = _WorldSpaceCameraPos.xyz-i.view;
                rgb *= selfShade(world,i.surface.y,slot,_HeadShade);
                if (slot > 1.5 && slot < 2.5 && _MaterialLevel > 1.5)
                    rgb *= armShade(world);
                rgb = athleteLight(rgb,i.field,i.normal,i.view);
                #ifndef UNITY_COLORSPACE_GAMMA
                rgb = GammaToLinearSpace(rgb);
                #endif
                return fixed4(rgb,1);
            }
            ENDCG
        }
    }
}
