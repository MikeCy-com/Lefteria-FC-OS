// Coordinates in the original head's bind space follow the weighted vertices.
// The atlas stops before the hair and ears. No camera-space projection.
float2 eyeDirection(float2 location, float gaze)
{
    float iris = (1.0 - smoothstep(.16,.42,abs(abs(location.x) - 1.0))) *
                 (1.0 - smoothstep(.045,.109,abs(location.y)));
    return location + float2(.071*gaze*iris,0.0);
}

float2 portraitUV(float2 location, float4 landmarks)
{
    float2 xy = location * landmarks.zw;
    // Keep out of the photographed hairline and never sample the next cell.
    xy.x = clamp(xy.x,-128.0,128.0);
    xy.y += .70 * max(0.0, -57.0 - xy.y);
    xy.y = clamp(xy.y,-103.0,249.0);
    float2 pixel = landmarks.xy + xy;
    return float2(pixel.x / 1774.0, 1.0 - pixel.y / 887.0);
}

float3 hairColour(float2 uv, float pigment, float3 normalDir, float3 viewDir, float3 dye)
{
    float3 n = normalize(normalDir);
    float3 view = normalize(viewDir);
    float3 key = _MatchKey.xyz;
    float strandPhase = uv.x * 32.0 + uv.y * 1.7 + pigment * 19.0;
    float fibre = .14 * sin(strandPhase) * saturate(1.0 - fwidth(strandPhase) * .32);
    float wrap = saturate(dot(n,key) * .75 + .25);
    float shine = pow(saturate(dot(n,normalize(key+view))),17.0);
    float rim = pow(1.0 - saturate(dot(n,view)),3.0);
    float light = (.48 + .68 * wrap + fibre) * (.66 + .42 * uv.y);
    return dye * pigment * light + float3(.97,.91,.85) * (.094*shine + .032*rim);
}

// Approximate shallow scattering with a wider red terminator. All directions
// are world-space, in the same daylight as the projected pitch shadows.
float3 skinLight(float3 colour, float3 n, float3 eye, float ao, float oil, float thin)
{
    float3 key = _MatchKey.xyz;
    float facing = dot(n,key);
    float3 direct = saturate((facing + .16)/1.16) * float3(.493,.465,.434);
    float warmth = saturate((facing + .51)/1.51) - saturate((facing + .16)/1.16);
    float3 sky = lerp(float3(.417,.403,.375),float3(.666,.702,.751),.5+.5*n.y);
    float3 bounce = float3(.118,.164,.071) * saturate(-n.y);
    float edge = 1.0 - saturate(dot(n,eye));
    float fresnel = edge*edge*edge*edge;
    float alignment = saturate(dot(n,normalize(key+eye)));
    float gloss = pow(alignment,24.0);
    float coat = gloss * (.041 + .115*oil*gloss*gloss) * saturate(facing*4.0+.12);
    float transmission = thin * saturate(-facing) * saturate(.34-dot(eye,key));
    float3 indirect = warmth * float3(.247,.103,.059) + transmission * float3(.183,.034,.014);
    float3 shine = coat * float3(1.0,.963,.902) + fresnel * float3(.044,.058,.075);
    return (colour * (sky+bounce+direct+indirect) + shine) * ao;
}

// Gradient of a scalar carried by the deforming mesh, in world metres.
// The camera position is constant across the quad. Negating the unnormalised
// view derivatives gives the two world-space surface tangents. Mirrored
// triangles retain their sign, and edge-on triangles fade out safely.
float3 surfaceGradient(float3 n, float3 viewDir, float value)
{
    float3 dx = -ddx(viewDir);
    float3 dy = -ddy(viewDir);
    float3 u = cross(dy,n);
    float3 v = cross(n,dx);
    float area = dot(dx,u);
    float bound = max(1e-18, .0025 * dot(dx,dx) * dot(dy,dy));
    return (ddx(value)*u + ddy(value)*v) * (area/max(area*area,bound));
}

// The atlas follows the iris, the eyelid stays fixed on the face. Build
// a shallow cornea in the local eye plane for the two stadium reflections.
// The detailed head already supplies the coordinates, no extra sampler.
float3 corneaLight(float2 location, float2 gaze, float3 n, float3 right, float3 eye, float3 fill,
                   float blink, float closed, float focus, float resolved)
{
    float across = abs(location.x)-1.0;
    float opening = saturate(1.0-5.0*across*across);
    float aperture = .061*opening*(1.0-.17*focus);
    float visible = (1.0-smoothstep(aperture,aperture+.014,abs(location.y))) *
                    opening * (1.0-closed) * (1.0-smoothstep(.64,.97,blink)) * resolved;
    if (visible <= .001) return float3(0,0,0);
    float3 up = cross(right,n);
    float2 dome = float2((gaze.x-sign(location.x))*2.45,-gaze.y*5.6);
    float3 surface = normalize(n + right*dome.x + up*dome.y);
    float3 reflected = reflect(-eye,surface);
    float direct = pow(saturate(dot(reflected,_MatchKey.xyz)),54.0);
    float stand = pow(saturate(dot(reflected,fill)),29.0);
    float film = smoothstep(.016,.052,location.y)*(.24+.76*saturate(dot(n,eye)));
    return visible*(direct*float3(.37,.354,.31) + stand*float3(.085,.103,.13)
                    + film*float3(.026,.039,.049));
}

float3 portraitColour(float2 location, float2 gaze, float coverage, float3 normalDir, float3 viewDir,
                      float3 skin, float3 detail, float blink, float3 expression)
{
    float3 n = normalize(normalDir);
    float3 eye = normalize(viewDir);
    float3 key = _MatchKey.xyz;
    float socket = abs(abs(location.x) - 1.0);
    float lid = (1.0 - smoothstep(.065,.105,abs(location.y))) *
                (1.0 - smoothstep(.36,.60,socket));
    // Close from the upper lid with a thin curved lash line. Time comes
    // from the recorded pose, independent of rendering rate and wall time.
    float edge = -.108 + .156 * blink + .025 * socket;
    float closed = lid * smoothstep(0.0,.37,blink) * (1.0 - smoothstep(edge,edge+.028,location.y));
    float crease = 1.0 - smoothstep(.005,.021,abs(location.y - edge));
    detail = lerp(detail,skin * (.79 - .48 * crease),closed);
    // The jaw and cheek vertices move in the mesh. Shade the opening at
    // the lip seam, preserving the original albedo on both moving lips.
    float span = abs(location.x);
    float mouth = saturate(1.0 - span * span * 1.42);
    float lipY = location.y - 1.0 - .024*span*span + .029*expression.z*span*span;
    float gap = .077 * expression.x * mouth;
    float cavity = (1.0 - smoothstep(gap,gap+.013,abs(lipY))) *
                   smoothstep(.015,.16,mouth) * smoothstep(.07,.22,expression.x);
    float teeth = (1.0 - smoothstep(-.004,.012,lipY + .23*gap)) * smoothstep(.27,.75,expression.x);
    detail = lerp(detail,lerp(float3(.101,.033,.027),float3(.74,.691,.613),teeth),cavity);
    float brow = (1.0 - smoothstep(.018,.19,abs(location.y+.096))) *
                 (1.0 - smoothstep(.31,.77,socket));
    detail *= 1.0 - .156*expression.y*brow;
    float blend = smoothstep(.0,.99,coverage);
    float temple = smoothstep(1.47,1.98,abs(location.x)) * (1.0 - smoothstep(.27,.44,abs(location.y)));
    float3 pigment = lerp(skin * float3(.928,.897,.88),detail,blend * (1.0 - temple));
    float neck = 1.0 - smoothstep(1.40,2.20,location.y);
    float hairline = 1.0 - smoothstep(-1.16,-.58,location.y);
    float forehead = smoothstep(.16,.42,-location.y) * (1.0-smoothstep(.86,1.65,span));
    float nose = (1.0-smoothstep(.12,.48,span)) * (1.0-smoothstep(.26,.64,abs(location.y-.32)));
    float cheek = 1.0-smoothstep(.12,.55,length(float2(span-1.11,1.7*(location.y-.39))));
    float wet = saturate(.22+.56*forehead+.75*nose+.37*cheek+.11*expression.x) * (1.0-cavity);
    // Let the ridge of the brow shade the recessed socket under high
    // light. Fade this and the moisture line as the face gets smaller.
    float resolved = (1.0-smoothstep(.045,.17,fwidth(location.x)+fwidth(location.y))) * blend;
    float hollow = (1.0-smoothstep(.24,.62,socket)) *
                   (1.0-smoothstep(.042,.18,abs(location.y+.015)));
    float lowerLip = (1.0-smoothstep(.014,.059,abs(lipY-gap-.045))) * mouth;
    wet = saturate(wet + resolved*(.39*lowerLip*(1.0-cavity)-.18*hollow));
    // Skin grain is stationary in the atlas. Suppress it before a fragment
    // spans a pore so it cannot sparkle when the camera recedes.
    float2 grainUV = location*float2(94.0,198.0);
    float fine = saturate(1.0-length(fwidth(grainUV))*.57);
    float grain = sin(grainUV.x+2.7*sin(grainUV.y)) * sin(grainUV.y+.65*grainUV.x);
    pigment *= 1.0 + .029 * grain * fine * blend;
    // The local eye axis follows head roll as well as yaw. Use the fixed
    // face registration, independent of the moving iris and skin relief.
    float3 eyeNormal = n;
    float3 right = surfaceGradient(n,viewDir,location.x);
    right *= rsqrt(max(.001,dot(right,right)));
    float relief = fine*blend*(1.0-lid)*(1.0-cavity);
    float3 pores = surfaceGradient(n,viewDir,grain)*.000010;
    pores *= rsqrt(max(1.0,dot(pores,pores)*156.25));
    n = normalize(n - relief*pores);
    float occlusion = (.72+.28*neck) * (1.0-.27*hairline) * (1.0-.069*brow);
    occlusion *= 1.0 - resolved*hollow*(.04+.095*saturate(key.y)+.035*expression.y);
    float ears = smoothstep(1.91,2.13,span)*(1.0-smoothstep(.4,.96,abs(location.y-.13)));
    // Broad reflection from the opposite stand. This keeps the brow,
    // bridge and cheek legible when the sun sits behind the player.
    float3 fill = normalize(float3(-key.x,.54,-key.z));
    float bounced = saturate(dot(n,fill));
    float reflection = saturate(dot(n,normalize(fill+eye)));
    float sheen = pow(reflection,16.0)*wet;
    float3 reflected = pigment * (.109*bounced) + float3(.054,.061,.071)*sheen;
    return skinLight(pigment,n,eye,occlusion,wet,ears) + reflected*occlusion*blend
           + corneaLight(location,gaze,eyeNormal,right,eye,fill,blink,closed,expression.y,resolved);
}

// Close hands store the facing of the back of the hand and the transverse
// coordinate before flexion. Keep the nail beds off the underside and webs.
float3 handDetail(float3 colour, float height, float2 panel)
{
    float z = panel.y;
    float back = smoothstep(2.21,2.77,panel.x);
    float resolved = saturate(1.0 - 165.0*(fwidth(height)+fwidth(z)));
    float indexBed = length(float2((z-.004)/.0064,(height-.644)/.008));
    float middleBed = length(float2((z+.035)/.0066,(height-.637)/.0088));
    float ringBed = length(float2((z+.066)/.0061,(height-.653)/.0075));
    float littleBed = length(float2((z+.081)/.0048,(height-.691)/.0065));
    float edge = min(min(indexBed,middleBed),min(ringBed,littleBed));
    float nail = (1.0-smoothstep(.70,1.04,edge))*back*resolved;
    float outline = (1.0-smoothstep(.03,.24,abs(edge-1.0)))*back*resolved;
    float3 nailTint = lerp(colour,float3(.97,.724,.628),.33);
    colour = lerp(colour,nailTint,nail) * (1.0-.123*outline);
    // Knuckles follow the arch from the index toward the little finger.
    float arch = smoothstep(.024,.082,-z);
    float folded = height - .018*arch + .0013*sin(z*332.0);
    float joint = min(abs(folded-.683),abs(folded-.718));
    float crease = (1.0-smoothstep(.0004,.0022,joint))*resolved;
    float tendons = cos((z + .019 + (height-.73)*z*3.1)*227.0);
    float ridge = (1.0-smoothstep(.008,.045,abs(height-.752)))*back;
    return colour * (1.0 - crease*(.11-.064*back) + .048*tendons*ridge*resolved);
}

// The normal and view vectors arrive in world space. Work in the same
// display-referred palette for linear and gamma colour-space projects.
float3 kitColour(float slot, float2 uv, float height, float2 panel, float3 normalDir, float3 viewDir,
                 float4 skin, float4 hair, float ink, float3 shirt, float3 trim, float3 boot, float keeper, float3 drape, float3 dye)
{
    float3 n = normalize(normalDir);
    float3 eye = normalize(viewDir);
    float3 key = _MatchKey.xyz;
    float3 base = trim;
    float shine = .042;
    float exponent = 21.0;
    float ao = 1.0;
    if (slot < 1.5)
    {
        base = skin.rgb * float3(1.0,.962,.918);
        if (slot > .5 && keeper > .5)
        {
            base = float3(.95,.969,.855);
            if (height > .777 || height < .665) base = trim;
            if (abs(height - .79) < .006 || abs(height - .685) < .008) base = shirt;
        }
        else
        {
            float neckShade = height < 1.34 ? .99 : .79+.21*smoothstep(1.48,1.595,height);
            float fingers = slot > .5 ? 1.0-smoothstep(.69,.78,height) : 0.0;
            float joints = slot > .5 ? 1.0-smoothstep(.002,.012,abs(height-.717)) : 0.0;
            if (slot > .5 && panel.x > .9) base = handDetail(base,height,panel);
            base *= float3(1.0,1.0-.055*joints,1.0-.075*joints);
            return skinLight(base,n,eye,neckShade,.18+.12*joints,fingers);
        }
    }
    else if (slot < 4.5)
    {
        float hem = 1.0 - smoothstep(.925,.992,height);
        float band = abs(frac(uv.x * 7.0) - .5);
        float piping = 1.0 - smoothstep(.013,.029,band);
        float freedom = 1.0 - smoothstep(1.12,1.385,height);
        float sway = (3.0*drape.x + 2.2*drape.z + panel.y*drape.y*17.0) * freedom;
        // The same fold that darkens the knit also bends the highlight.
        // Fade before the ripple becomes finer than the projected pixel.
        float phase = height * 94.0 + 1.87 * sin(panel.x * 24.0 + height * 8.0) + panel.y * 13.0 + sway;
        float resolved = 1.0 - smoothstep(.72,2.7,fwidth(phase));
        float wave = sin(phase);
        float3 ridge = surfaceGradient(n,viewDir,wave) * (.00047 + .00092*freedom);
        ridge *= rsqrt(max(1.0,dot(ridge,ridge)*25.0));
        n = normalize(n - resolved*ridge);
        float ripple = wave*resolved;
        float weave = sin(uv.x * 864.0) * sin(uv.y * 1054.0);
        float filterWidth = length(fwidth(uv) * float2(864.0,1054.0)) * .37;
        float fibre = .032 * weave * saturate(1.0 - filterWidth);
        float fold = ripple * (.029 + freedom*(.036+.069*abs(drape.z))) -
                     .076*freedom*drape.y*resolved*pow(.5+.5*ripple,5.0);
        if (slot < 3.5)
        {
            float side = abs(panel.x);
            float shoulder = height + min(side,.26) * .17;
            float yoke = smoothstep(1.448,1.455,shoulder);
            float seam = abs(shoulder - 1.436);
            // Knit panels darken under the arms, with narrow bound seams.
            float sideShade = smoothstep(.097,.21,side) * (1.0 - smoothstep(1.18,1.425,height));
            base = shirt * (.886 + .071 * smoothstep(.1,.4,band) + fibre + fold - .265 * sideShade);
            base *= 1.0 - .06 * piping - .16 * hem;
            base = lerp(base, trim, .28 * yoke + .16 * (1.0 - smoothstep(.001,.004,seam)));
            base *= 1.0 - .18 * (1.0 - smoothstep(.0,.149,side)) * smoothstep(1.335,1.48,height);
            base += float3(.04,.04,.034) * (1.0 - smoothstep(.001,.003,abs(seam-.006)));
            if (slot < 2.5)
            {
                if (panel.y < -.02) base = lerp(base,trim,ink);
                float neckline = 1.449 + min(.063,side * .67);
                float tape = (1.0 - smoothstep(.03,.076,side));
                if (abs(height - neckline + .006) < .0025)
                    base = lerp(base,trim,.72 * tape);
                if (height > neckline || (abs(panel.x) > .162 && height < 1.294))
                    base = trim;
                // Two diagonal PlayerX chevrons, attached in rest space.
                float u = panel.x + .086;
                float v = height - 1.344;
                if (panel.y > .048 && abs(u) < .022 && abs(v) < .023 &&
                    min(abs(v + .82*u), abs(v - .82*u)) < .0045) base = trim;
            }
            else
            {
                if (height < 1.25 || abs(height - 1.269) < .005) base = trim;
                if (shoulder > 1.455 && abs(panel.y - .012) < .028)
                    base = lerp(trim,shirt,.18 + .12 * smoothstep(.014,.019,abs(panel.y - .012)));
            }
        }
        else
        {
            base = trim * (1.0 + fibre + fold);
            if (height < .739 && abs(panel.x) > .148 && height > .5) base = shirt;
            if (height > .712 && abs(abs(panel.x) + .042 * (height - .75) - .169) < .005)
                base = lerp(base, shirt,.63);
        }
        ao = .866 + .134 * smoothstep(.84,1.36,height);
    }
    else if (slot < 5.5)
    {
        base = height > .38 ? shirt : float3(.886,.922,.906);
        if (abs(height - .403) < .007) base = trim;
        ao = .76 + .24 * smoothstep(.09,.33,height);
    }
    else if (slot < 6.5)
    {
        float grain = saturate(hair.r*1.72);
        base = dye * (.49 + .45*grain) + hair.rgb * .076;
        shine = .046;
    }
    else if (slot < 7.5)
    {
        base = boot;
        shine = .19;
        exponent = 44.0;
        ao = .55 + .45 * smoothstep(.012,.092,height);
        if (height < .035) base *= .56;
        // Tongue and crossed laces follow the top of each boot.
        float localX = abs(panel.x) - .101;
        if (height > .058 && panel.y > .002 && panel.y < .119 && abs(localX) < .027)
        {
            float laces = min(abs(frac((panel.y + localX * .43) * 55.0)-.5),
                              abs(frac((panel.y - localX * .43) * 55.0)-.5));
            base = lerp(boot * .63,float3(.92,.943,.904),1.0 - smoothstep(.06,.16,laces));
        }
    }
    else if (slot > 8.5)
    {
        base = lerp(float3(.083,.064,.043),float3(.85,.82,.77),smoothstep(.15,.21,length(uv-.5)));
    }
    float light = saturate(dot(n,key));
    float3 sky = float3(.475,.515,.579) + n.y * .104;
    float3 bounce = float3(.098,.135,.048) * saturate(-n.y);
    float specular = pow(saturate(dot(n,normalize(key + eye))),exponent) * shine;
    float rim = pow(1.0 - saturate(dot(n,eye)),4.0) * (.048 + .043 * light);
    return base * (sky + bounce + light * float3(.612,.56,.47)) * ao
           + float3(1.0,.977,.914) * specular + float3(.825,.908,1.0) * rim;
}
