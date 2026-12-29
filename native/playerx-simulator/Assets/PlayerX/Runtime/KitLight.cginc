// The normal and view vectors arrive in world space. Work in the same
// display-referred palette for linear and gamma colour-space projects.
float3 kitColour(float slot, float2 uv, float height, float2 panel, float3 normalDir, float3 viewDir,
                 float4 skin, float4 hair, float ink, float3 shirt, float3 trim, float3 boot, float keeper)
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
        if (slot > .5 && keeper > .5) base = float3(.95,.969,.855);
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
        float ripple = sin(height * 94.0 + 1.87 * sin(panel.x * 24.0 + height * 8.0) + panel.y * 13.0);
        float weave = sin(uv.x * 864.0) * sin(uv.y * 1054.0);
        float filterWidth = length(fwidth(uv)) * 118.0;
        float fibre = .032 * weave * saturate(1.0 - filterWidth);
        float fold = ripple * (.029 + .049 * (1.0 - smoothstep(1.00,1.24,height)));
        if (slot < 3.5)
        {
            base = shirt * (.90 + .083 * smoothstep(.1,.4,band) + fibre + fold);
            base *= 1.0 - .06 * piping - .16 * hem;
            if (slot < 2.5)
            {
                if (panel.y < -.02) base = lerp(base,trim,ink);
                // V collar with a narrow neck tape and side panel.
                float neckline = 1.412 + min(.067,abs(panel.x) * .79);
                if (height > neckline || (abs(panel.x) > .162 && height < 1.294))
                    base = trim;
                // Two diagonal PlayerX chevrons, attached in rest space.
                float u = panel.x + .086;
                float v = height - 1.344;
                if (panel.y > .048 && abs(u) < .034 && abs(v) < .027 &&
                    min(abs(v + .7*u), abs(v - .7*u)) < .007) base = trim;
            }
            else if (height < 1.25 || abs(height - 1.269) < .006) base = trim;
        }
        else
        {
            base = trim * (1.0 + fibre + fold);
            if (height < .739 && abs(panel.x) > .148) base = shirt;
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
        base = hair.rgb * .69;
        shine = .064;
    }
    else if (slot < 7.5)
    {
        base = boot;
        shine = .19;
        exponent = 44.0;
        ao = .55 + .45 * smoothstep(.012,.092,height);
        if (height < .035) base *= .56;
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
