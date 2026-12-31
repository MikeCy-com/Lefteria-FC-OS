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
    bool game = _MatchField.x > 0;
    bool fullSize = _MatchField.z > 7;
    float2 centre = fieldExtent();
    float2 p = abs(pitch + centre*float2(-1,1));
    float2 d = (game ? centre : float2(15.73,10.23)) - p;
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
    float inside = max(-d.x,-d.y);
    float markDistance = abs(inside);
    markDistance = min(markDistance, max(p.x, -d.y));
    float circle = game ? (fullSize ? 9.15 : min(centre.y*.30,centre.x*.40)) : 3.46;
    markDistance = min(markDistance, abs(length(p) - circle));
    float2 area = !game ? float2(5.2,5.0) : fullSize ? float2(16.5,20.16) :
                  float2(min(centre.x*.32,centre.y*.8),centre.y*.48);
    float box = max(d.x - area.x, p.y - area.y);
    markDistance = min(markDistance, max(abs(box),-d.x));
    markDistance = min(markDistance, max(abs(length(d) - (game ? (fullSize ? 1.0 : .45) : .72)),-min(d.x,d.y)));
    float penalty = !game ? 3.9 : fullSize ? 11.0 : area.x*.66;
    float distanceToSpot = length(float2(d.x - penalty,p.y));
    if (game)
    {
        float2 six = fullSize ? float2(5.5,9.16) : float2(area.x*.37,max(area.y*.58,_MatchField.z*.5+.24));
        float goalArea = max(d.x - six.x,p.y - six.y);
        float arc = fullSize ? 9.15 : min(area.x*.55,area.y*.8);
        markDistance = min(markDistance,max(abs(goalArea),-d.x));
        markDistance = min(markDistance,max(abs(distanceToSpot-arc),area.x-d.x));
    }
    float spot = min(length(p),distanceToSpot);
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
    float2 farCorner = fieldExtent()*float2(2,-2) + float2(3.2,-4.25);
    float banks = lampHalo(viewRay,cameraPos,-3.2,4.25) + lampHalo(viewRay,cameraPos,farCorner.x,4.25) +
                  lampHalo(viewRay,cameraPos,-3.2,farCorner.y) + lampHalo(viewRay,cameraPos,farCorner.x,farCorner.y);
    return lerp(sky,dark+float3(.57,.71,.88)*banks,_MatchKey.w);
}

// Paint and embossed grain rotate with the panels, lighting stays in
// stadium space. The vertex attributes come from MatchBall.Build.
float3 ballColour(float3 panel, float3 radial, float3 eye, float3 objectPoint)
{
    float3 n = normalize(radial);
    float3 p = normalize(objectPoint);
    float3 key = _MatchKey.xyz;
    float width = max(.002,fwidth(panel.y));
    float detail = 1.0-smoothstep(.04,.31,width);
    float ring = abs(panel.y-.777);
    float rim = (1.0-smoothstep(.026,.026+width,ring))*detail;
    float seam = saturate(panel.z+.21*smoothstep(.92,.99,panel.y));
    float3 pearl = float3(.97,.982,.987);
    float3 ink = float3(.031,.077,.173);
    float3 cyan = float3(.042,.805,.969);
    float3 gold = float3(1.0,.791,.148);
    // Offset sweeping arcs give the spin a visible axis on either foot.
    float arc = p.y+.33*p.x-.21*p.z+.148*sin(5.0*p.x+2.1*p.z);
    float aa = max(.001,fwidth(arc));
    float sweep = 1.0-smoothstep(.079,.079+aa,abs(arc-.14));
    float pin = (1.0-smoothstep(.014,.014+aa,abs(arc-.274)))*detail;
    float3 accent = lerp(cyan,gold,smoothstep(-.4,.32,p.x+.5*p.z));
    float3 white = lerp(pearl,ink,.19*rim+.09*smoothstep(.83,1.0,panel.y));
    white = lerp(white,lerp(ink,accent,smoothstep(.089,.21,arc)),sweep);
    white = lerp(white,accent,pin);
    float cut = smoothstep(.57,.59+width,panel.y)*(1.0-smoothstep(.81,.83+width,panel.y));
    float3 dark = lerp(ink,accent,cut*(.49+.51*detail));
    dark = lerp(dark,pearl,.9*rim);
    // Tapered pinwheel graphics run across panels. Keep fine lacquer
    // and binding fixed to the spinning cover in ball-local coordinates.
    float brush = p.y + .56*p.z*p.x + .21*sin(4.0*p.x - .89*p.z);
    float curve = abs(sin(4.77*brush + 1.64*p.z));
    float pen = max(.004,fwidth(curve));
    float wing = 1.0-smoothstep(.264,.264+pen,curve);
    float linework = 1.0-smoothstep(.018,.018+pen,abs(curve-.364));
    float slash = smoothstep(-.31,.27,sin(64.0*p.x-22.0*p.y+46.0*p.z));
    float3 paint = lerp(float3(.035,.145,.427),accent,curve*2.2*(.68+.19*slash*detail));
    white = lerp(white,paint,wing);
    white = lerp(white,gold,linework*detail);
    float border = 1.0-smoothstep(.012,.012+width,abs(panel.y-.882));
    dark = lerp(dark,gold,border*detail);
    float3 pigment = lerp(white,dark,panel.x);
    float3 cell = p*249.0;
    float fine = 1.0-smoothstep(1.3,4.0,length(fwidth(cell)));
    float grain = (sin(cell.x)*sin(cell.y)+sin(cell.z)*cos(cell.y+cell.x))*.5*fine;
    float pits = smoothstep(.13,.47,grain)*fine;
    float bond = smoothstep(.87,.982,panel.y);
    float diffuse = saturate(dot(n,key));
    float spec = saturate(dot(n,normalize(key+eye)));
    float edge = 1.0-saturate(dot(n,eye));
    float3 sky = float3(.387,.449,.534) + n.y*.093;
    float3 grass = float3(.069,.127,.039) * saturate(-n.y);
    float3 lit = pigment*(sky + grass + float3(.658,.609,.514)*diffuse);
    lit += .155*pow(spec,29.0)+.193*pow(spec,109.0)+.095*edge*edge*edge;
    lit += .09*detail*pow(spec,12.0)*(1.0-pits);
    return lit*(1.0+.099*grain-.105*pits-.12*bond-.71*seam);
}

float3 venueColour(float3 world, float4 tint, float3 cameraPos, float3 centre, float3 objectPoint)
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
    if (kind < .46) return ballColour(tint.rgb, world - centre, -ray, objectPoint) * stadiumTint(world.xz);
    if (kind < .58) return lerp(tint.rgb*.81,float3(.963,.992,1.0),_MatchKey.w);
    float fog = smoothstep(9.0,65.0,length(direction));
    float3 mist = lerp(float3(.671,.755,.806),float3(.069,.108,.174),_MatchKey.w);
    float2 edge = abs(world.xz - fieldExtent()*float2(1,-1)) - fieldExtent();
    float apron = smoothstep(0.0,6.0,max(edge.x,edge.y));
    float3 surface = tint.rgb * stadiumTint(world.xz)*(1.0-apron*_MatchKey.w*.53);
    return lerp(surface,mist,fog*(.28+.32*_MatchKey.w));
}
