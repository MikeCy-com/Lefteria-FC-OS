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
    float3 key = normalize(float3(-.44,.80,-.40));
    float strandPhase = uv.x * 32.0 + uv.y * 1.7 + pigment * 19.0;
    float fibre = .14 * sin(strandPhase) * saturate(1.0 - fwidth(strandPhase) * .32);
    float wrap = saturate(dot(n,key) * .75 + .25);
    float shine = pow(saturate(dot(n,normalize(key+view))),17.0);
    float rim = pow(1.0 - saturate(dot(n,view)),3.0);
    float light = (.48 + .68 * wrap + fibre) * (.66 + .42 * uv.y);
    return dye * pigment * light + float3(.97,.91,.85) * (.094*shine + .032*rim);
}

float3 portraitColour(float2 location, float coverage, float3 normalDir, float3 viewDir,
                      float3 skin, float3 detail, float blink, float3 expression)
{
    float3 n = normalize(normalDir);
    float3 eye = normalize(viewDir);
    float3 key = normalize(float3(-.44,.80,-.40));
    float wrap = saturate((dot(n,key) + .32) / 1.32);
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
    float3 sky = float3(.672,.684,.699) + n.y * .052;
    float3 diffuse = sky + wrap * float3(.366,.327,.278);
    float specular = pow(saturate(dot(n,normalize(key + eye))),37.0);
    float rim = pow(1.0 - saturate(dot(n,eye)),4.0) * (.034 + .04 * wrap);
    return pigment * diffuse * (.72 + .28 * neck) * (1.0 - .255 * hairline) + specular * (.043 + lid * .18 * (1.0 - closed))
           + rim * float3(.84,.923,1.0);
}

// The normal and view vectors arrive in world space. Work in the same
// display-referred palette for linear and gamma colour-space projects.
float3 kitColour(float slot, float2 uv, float height, float2 panel, float3 normalDir, float3 viewDir,
                 float4 skin, float4 hair, float ink, float3 shirt, float3 trim, float3 boot, float keeper, float3 drape, float3 dye)
{
    float3 n = normalize(normalDir);
    float3 eye = normalize(viewDir);
    float3 key = normalize(float3(-.44,.80,-.40));
    float3 base = trim;
    float shine = .042;
    float exponent = 21.0;
    float ao = 1.0;
    float skinWrap = 0.0;
    if (slot < 1.5)
    {
        base = skin.rgb * float3(1.0,.962,.918);
        if (slot > .5 && keeper > .5)
        {
            base = float3(.95,.969,.855);
            if (height > .777 || height < .665) base = trim;
            if (abs(height - .79) < .006 || abs(height - .685) < .008) base = shirt;
        }
        skinWrap = .17;
        shine = .10;
        exponent = 34.0;
        // Warm bounce under the face, reduced exposure beneath the chin.
        ao = .84 + .16 * smoothstep(1.48,1.595,height);
        if (height < 1.34) ao = .96;
    }
    else if (slot < 4.5)
    {
        float hem = 1.0 - smoothstep(.925,.992,height);
        float band = abs(frac(uv.x * 7.0) - .5);
        float piping = 1.0 - smoothstep(.013,.029,band);
        float freedom = 1.0 - smoothstep(1.12,1.385,height);
        float sway = (3.0*drape.x + 2.2*drape.z + panel.y*drape.y*17.0) * freedom;
        float ripple = sin(height * 94.0 + 1.87 * sin(panel.x * 24.0 + height * 8.0) + panel.y * 13.0 + sway);
        float weave = sin(uv.x * 864.0) * sin(uv.y * 1054.0);
        float filterWidth = length(fwidth(uv)) * 118.0;
        float fibre = .032 * weave * saturate(1.0 - filterWidth);
        float fold = ripple * (.029 + freedom*(.036+.069*abs(drape.z))) -
                     .076*freedom*drape.y*pow(.5+.5*ripple,5.0);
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
    float light = saturate((dot(n,key) + skinWrap) / (1.0 + skinWrap));
    float3 sky = float3(.475,.515,.579) + n.y * .104;
    float3 bounce = float3(.098,.135,.048) * saturate(-n.y);
    float specular = pow(saturate(dot(n,normalize(key + eye))),exponent) * shine;
    float rim = pow(1.0 - saturate(dot(n,eye)),4.0) * (.048 + .043 * light);
    return base * (sky + bounce + light * float3(.612,.56,.47)) * ao
           + float3(1.0,.977,.914) * specular + float3(.825,.908,1.0) * rim;
}
