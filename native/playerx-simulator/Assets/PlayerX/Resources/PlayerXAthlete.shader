Shader "PlayerX/Athlete"
{
    Properties
    {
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
        // Flatten the same skinned outline onto the level practice surface.
        // One opaque shade prevents darker overlaps between limbs.
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma vertex projectShadow
            #pragma fragment shade
            #include "UnityCG.cginc"
            float4 projectShadow(float4 vertex : POSITION) : SV_POSITION
            {
                float3 world = mul(unity_ObjectToWorld, vertex).xyz;
                world.xz += world.y * float2(.55,.5);
                world.y = .015;
                return mul(UNITY_MATRIX_VP, float4(world,1));
            }
            fixed4 shade() : SV_Target
            {
                fixed3 colour = fixed3(.078,.291,.186);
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
                half slot = i.surface.x;
                fixed3 baseColour = _Trim.rgb;
                if (slot < 1.5)
                {
                    baseColour = tex2D(_Skin, i.uv).rgb;
                    if (slot > .5 && _Keeper > .5) baseColour = fixed3(.96,.97,.87);
                }
                else if (slot < 3.5)
                {
                    // Tonal fabric stripes, contrasting cuffs, dark hem.
                    half stripe = smoothstep(.44,.55,frac(i.uv.x * 10));
                    baseColour = _Jersey.rgb * (.92 + .08 * stripe);
                    if (slot > 2.5 && i.surface.y < 1.25) baseColour = _Trim.rgb;
                    if (i.surface.y < .97) baseColour *= .77;
                    float2 printUV = float2(i.panel.x, i.surface.y - 1.245) / .31 + .5;
                    half ink = tex2D(_Print, printUV).r;
                    if (slot < 2.5 && i.panel.y < -.02)
                        baseColour = lerp(baseColour, _Trim.rgb, ink);
                    if (slot < 2.5 && i.surface.y > 1.425 && abs(i.panel.x) < .083)
                        baseColour = _Trim.rgb;
                }
                else if (slot < 4.5) baseColour = _Trim.rgb;
                else if (slot < 5.5)
                {
                    baseColour = i.surface.y > .38 ? _Jersey.rgb : fixed3(.89,.94,.92);
                    if (abs(i.surface.y - .403) < .007) baseColour = _Trim.rgb;
                }
                else if (slot < 6.5)
                {
                    fixed4 hair = tex2D(_Hair, i.uv);
                    clip(hair.a - .32);
                    baseColour = hair.rgb * .69;
                }
                else if (slot < 7.5) baseColour = _Boot.rgb;
                else if (slot > 8.5) baseColour = lerp(fixed3(.08,.06,.04),fixed3(.85,.82,.77),smoothstep(.15,.21,length(i.uv-.5)));
                half3 n = normalize(i.normal);
                half sun = saturate(dot(n,normalize(half3(-.44,.8,-.4))));
                half rim = pow(1 - saturate(dot(n,normalize(i.view))), 3);
                half fill = .56 + .09 * n.y + .46 * sun;
                return fixed4(baseColour * fill + .065 * rim, 1);
            }
            ENDCG
        }
    }
}
