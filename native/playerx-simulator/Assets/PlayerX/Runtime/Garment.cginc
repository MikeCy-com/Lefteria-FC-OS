// Same world-space contact for the lit surface and its projected silhouette.
// Unity has already applied the blend shapes, skinning and root transform.
float4 _KitBones[13];

float3 clothPush(float3 p, float4 a, float4 b, float3 across)
{
    float3 axis = b.xyz-a.xyz;
    float t = saturate(dot(p-a.xyz,axis)/max(.000001,dot(axis,axis)));
    float3 d = p-(a.xyz+t*axis);
    float x = dot(d,across);
    float dist = sqrt(max(.0000001,dot(d,d)-.40*x*x));
    float depth = lerp(a.w,b.w,t)-dist;
    return d*(max(0.0,depth)/dist);
}

float3 clothSurface(float3 p, float2 surface, float side)
{
    float slot = surface.x, y = surface.y;
    if (slot < 1.5 || slot > 4.5 || y <= .65) return p;
    float w = slot < 2.5 ? smoothstep(.922,.970,y)*(1.0-smoothstep(1.328,1.375,y)) :
              slot < 3.5 ? 1.0-smoothstep(1.311,1.35,y) : 1.0-smoothstep(.845,.865,y);
    if (w <= 0.0) return p;
    float3 moved = p;
    float3 roundAxis = float3(0,0,0);
    if (slot < 2.5)
    {
        // A forearm crossing the abdomen first presses the loose panel in.
        // The torso then limits compression, including during a keeper dive.
        float3 arms = clothPush(p,_KitBones[4],_KitBones[5],roundAxis)
                    + clothPush(p,_KitBones[7],_KitBones[8],roundAxis);
        moved += arms*min(1.0,.008/max(.0001,length(arms)));
        float3 across = normalize(_KitBones[6].xyz-_KitBones[3].xyz);
        moved += y < 1.115 ? clothPush(moved,_KitBones[0],_KitBones[1],across)
                           : clothPush(moved,_KitBones[1],_KitBones[2],across);
    }
    else if (slot < 3.5)
        moved += side < 0.0 ? clothPush(p,_KitBones[3],_KitBones[4],roundAxis)
                           : clothPush(p,_KitBones[6],_KitBones[7],roundAxis);
    else
        moved += side < 0.0 ? clothPush(p,_KitBones[9],_KitBones[10],roundAxis)
                           : clothPush(p,_KitBones[11],_KitBones[12],roundAxis);
    float3 delta = moved-p;
    return p+delta*(w*min(1.0,.021/max(.0001,length(delta))));
}
