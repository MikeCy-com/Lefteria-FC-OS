// The same world coordinates shade the pitch and its projected silhouettes.
// All authored colours below are display-referred, converted once on output.
sampler2D _FieldTex;

float linePaint(float distanceToLine, float halfWidth, float footprint)
{
    float w = max(.001, footprint * .55);
    float cover = saturate((halfWidth + w - distanceToLine) / (2.0 * w));
    return min(cover, halfWidth / w);
}

float3 fieldColour(float2 pitch)
{
    float2 p = abs(pitch + float2(-16.0, 10.5));
    float2 d = float2(15.73, 10.23) - p;
    float footprint = max(.001, min(.11,length(fwidth(pitch))));
    float3 fibre = tex2D(_FieldTex, pitch * float2(.53,.45)).rgb;
    float2 field = tex2D(_FieldTex, pitch * float2(.039,.042)).gb;
    float2 streak = tex2D(_FieldTex, pitch * float2(.174,.019)).gr;
    float stripe = smoothstep(-.16,.16,sin((pitch.x - .27) * 1.598));
    float growth = .54 * field.x + .32 * streak.x + .14 * fibre.y;
    float wear = (1.0 - smoothstep(.5,4.0,length(float2(d.x - .55,p.y * .64)))) * .63;
    wear += .23 * (1.0 - smoothstep(.2,2.4,length(p)));
    float3 leaf = lerp(float3(.138,.348,.137),float3(.326,.533,.205),growth);
    leaf = lerp(leaf,float3(.48,.493,.244),wear * (.24 + .64 * field.y));
    float blade = (fibre.x - .5) * .68 + (fibre.z - .5) * .21;
    leaf *= .893 + .148 * stripe + blade + (streak.x - .5) * .094 + (streak.y - .5) * .17;
    // Anti-aliased chalk with subtle dry gaps and worn edges.
    float inside = max(p.x - 15.73, p.y - 10.23);
    float markDistance = abs(inside);
    markDistance = min(markDistance, max(p.x, -d.y));
    markDistance = min(markDistance, abs(length(p) - 3.46));
    float box = max(d.x - 5.2, p.y - 5.0);
    markDistance = min(markDistance, max(abs(box),-d.x));
    markDistance = min(markDistance, max(abs(length(d) - .72),-min(d.x,d.y)));
    float spot = min(length(p),length(float2(d.x - 3.9,p.y)));
    float paint = max(linePaint(markDistance,.0425 + .012 * (fibre.z - .5),min(footprint,fwidth(markDistance))),
                      linePaint(spot,.117,footprint));
    float chalk = .85 + .21 * (fibre.r - .5) + .08 * (growth - .5);
    float3 colour = lerp(leaf, float3(chalk, chalk * 1.025, chalk * .957), paint * .97);
    return colour * (.76 + .24 * smoothstep(-2.2,1.1,min(d.x,d.y))) * stadiumTint(pitch);
}

float lampHalo(float3 ray,float3 cameraPos,float x,float z)
{
    float3 offset = float3(x,12.12,z)-cameraPos;
    float axis = saturate(dot(ray,normalize(offset)));
    // Narrow bright core with a softer outer glow. The apparent size
    // falls with distance instead of filling the sky at the far end.
    float falloff = 1.0 / (1.0 + (1.0-axis) * clamp(dot(offset,offset),240.0,1600.0));
    return falloff * (.28 + .72*falloff);
}

float3 daySky(float3 viewRay,float3 cameraPos)
{
    float h = saturate(viewRay.y);
    float2 uv = viewRay.xz / (h + .09) - float2(.031,.024)*_MatchAir.x;
    float clouds = tex2D(_FieldTex,uv * .016).g * .63 + tex2D(_FieldTex,uv * .037).g * .37;
    float3 sky = lerp(float3(.866,.907,.926),float3(.257,.52,.766),smoothstep(.0,.63,h));
    float haze = .46 * smoothstep(.44,.8,clouds) * smoothstep(.02,.23,h);
    float3 dusk = lerp(float3(1.0,.596,.334),float3(.248,.304,.535),smoothstep(.0,.54,h));
    float3 dark = lerp(float3(.128,.182,.266),float3(.016,.029,.083),smoothstep(.0,.62,h));
    float sun = pow(saturate(dot(viewRay,_MatchKey.xyz)),12.0);
    sky = lerp(sky,dusk,_MatchAir.y);
    sky = lerp(sky,float3(1.0,.939,.881),haze) + sun * float3(.28,.225,.151);
    float banks = lampHalo(viewRay,cameraPos,-3.2,4.25) + lampHalo(viewRay,cameraPos,35.2,4.25) +
                  lampHalo(viewRay,cameraPos,-3.2,-25.25) + lampHalo(viewRay,cameraPos,35.2,-25.25);
    return lerp(sky,dark+float3(.57,.71,.88)*banks,_MatchKey.w);
}

float3 ballColour(float3 tone, float3 radial, float3 eye)
{
    float3 n = normalize(radial);
    float3 key = _MatchKey.xyz;
    float diffuse = saturate(dot(n,key));
    float glint = pow(saturate(dot(n,normalize(key + eye))),42.0);
    float3 sky = float3(.42,.47,.54) + float3(.06,.046,.047) * n.y;
    float3 grass = float3(.075,.116,.032) * saturate(-n.y);
    return tone * (sky + grass + float3(.63,.581,.495) * diffuse) + .28 * glint;
}

float3 venueColour(float3 world, float4 tint, float3 cameraPos, float3 centre)
{
    float3 direction = world - cameraPos;
    float3 ray = normalize(direction);
    float kind = tint.a;
    if (kind < .06) return fieldColour(world.xz);
    if (kind < .18) return daySky(ray,cameraPos);
    if (kind < .32)
    {
        // Tinted glass carries a cool sky reflection above a darker apron.
        float band = smoothstep(.6,4.5,world.y);
        float3 pane = lerp(float3(.112,.182,.205),float3(.448,.561,.613),band);
        float3 window = pane * tint.rgb + .078 * smoothstep(.93,.999,abs(ray.z));
        return lerp(window*stadiumTint(world.xz),float3(.78,.612,.407)*tint.rgb,_MatchKey.w*.76);
    }
    if (kind < .46) return ballColour(tint.rgb, world - centre, -ray) * stadiumTint(world.xz);
    if (kind < .58) return lerp(tint.rgb*.81,float3(.963,.992,1.0),_MatchKey.w);
    float fog = smoothstep(9.0,65.0,length(direction));
    float3 mist = lerp(float3(.671,.755,.806),float3(.069,.108,.174),_MatchKey.w);
    float apron = smoothstep(0.0,6.0,max(abs(world.x-16.0)-16.0,abs(world.z+10.5)-10.5));
    float3 surface = tint.rgb * stadiumTint(world.xz)*(1.0-apron*_MatchKey.w*.53);
    return lerp(surface,mist,fog*(.28+.32*_MatchKey.w));
}
