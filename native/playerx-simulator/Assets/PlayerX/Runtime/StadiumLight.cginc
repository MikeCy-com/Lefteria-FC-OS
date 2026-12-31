// Local to the pitch and its kit materials. The same key projects the
// moving player silhouette and the CPU ball contact patch.
float4 _MatchKey;
float4 _MatchAir;
float4 _MatchField; // Match half-extents and clear goal width and height. Zero for practice.
float2 fieldExtent()
{
    return _MatchField.x > 0 ? _MatchField.xy : float2(16.0,10.5);
}

float cloudShade(float2 field)
{
    float along = .18*field.x + .143*field.y - _MatchAir.x;
    float cover = .68*sin(along) + .32*sin(.93*along-.28*field.y+1.6);
    return _MatchAir.z * smoothstep(-.45,.81,cover);
}

// Broad overlapping spill from the four corner banks. Mirror the two axes
// about midfield to share the same local footprint in all four quadrants.
float floodPool(float2 field)
{
    float2 size = fieldExtent();
    float2 d = abs(field - size*float2(1,-1)) * (float2(16.0,10.5)/size) - float2(9.2,5.75);
    return 1.0 / (1.0 + dot(d,d)*.021);
}

float3 stadiumTint(float2 field)
{
    float3 daylight = lerp(float3(1.032,1.023,1.012),float3(1.132,.942,.765),_MatchAir.y);
    float3 shade = float3(1.0,1.0,1.0) - cloudShade(field)*float3(1.05,.87,.61);
    float3 banks = float3(.718,.798,.91) + float3(.35,.293,.209)*floodPool(field);
    return lerp(daylight*shade,banks,_MatchKey.w);
}

float3 underPlayer(float2 field)
{
    float amount = _MatchAir.w * (1.0 - 2.45*cloudShade(field));
    return float3(1.0,1.0,1.0) - amount*float3(.46,.38,.276);
}

float3 athleteLight(float3 colour,float2 field,float3 normalDir,float3 viewDir)
{
    float3 n = normalize(normalDir);
    float rim = 1.0 - saturate(dot(n,normalize(viewDir)));
    float fill = saturate(dot(n,float3(.659,.587,.47)));
    float edgeLight = rim*rim*fill;
    float3 edge = float3(.158,.209,.266) * (_MatchKey.w*edgeLight);
    float3 sun = float3(.194,.097,.046) * (_MatchAir.y*edgeLight);
    float3 back = float3(.082,.102,.136) * (fill*fill*_MatchKey.w);
    return colour * (stadiumTint(field)+back) + edge + sun;
}
