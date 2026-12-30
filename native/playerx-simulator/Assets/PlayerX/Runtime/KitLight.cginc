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

float _MaterialLevel;
float4 _LeftArmShade, _RightArmShade;

float armOcclusion(float3 position, float4 elbow)
{
    float3 offset = elbow.xyz - position;
    float depth = dot(offset,_MatchKey.xyz);
    float across = length(offset - depth*_MatchKey.xyz);
    float blur = .019 + .16*saturate(depth);
    float penumbra = 1.0-smoothstep(elbow.w-blur,elbow.w+blur,across);
    float reach = smoothstep(.015,.092,depth)*(1.0-smoothstep(.32,.61,depth));
    float bounce = 1.0-smoothstep(.072,.197,length(offset));
    return .29*reach*penumbra + .16*bounce;
}

float armShade(float3 position)
{
    return 1.0-max(armOcclusion(position,_LeftArmShade),armOcclusion(position,_RightArmShade));
}

// Analytic head occluder. Project along the stadium key, widening the
// penumbra as it falls down the shoulder.
float selfShade(float3 world, float height, float slot, float4 head)
{
    if (head.w <= 0.0 || slot > 4.5 || height < .85) return 1.0;
    float3 offset = head.xyz-world;
    float depth = dot(offset,_MatchKey.xyz);
    float3 across = offset - depth*_MatchKey.xyz;
    float feather = .017 + .105*max(0.0,depth);
    float shadow = 1.0-smoothstep(head.w-feather,head.w+feather,length(across));
    float reach = smoothstep(.02,.14,depth)*(1.0-smoothstep(.39,.75,depth));
    float ambient = 1.0-smoothstep(head.w,head.w+.17,length(offset));
    return (1.0-.17*ambient)*(1.0-.42*shadow*reach);
}

float3 surfaceGradient(float3 n, float3 viewDir, float value);

float3 hairColour(float2 uv, float pigment, float3 normalDir, float3 viewDir, float3 dye)
{
    float3 n = normalize(normalDir);
    float3 view = normalize(viewDir);
    float3 key = _MatchKey.xyz;
    float strandPhase = uv.x * 47.0 + uv.y*1.7 + pigment * 19.0;
    float fine = 1.0-smoothstep(1.2,3.8,fwidth(strandPhase));
    float fibre = sin(strandPhase)*fine;
    float wrap = saturate(dot(n,key)*.71+.29);
    float3 halfAngle = normalize(key+view);
    // Two bands of reflection run along the grain of each tapered
    // lock. Keep the roots in shade and filter single-pixel fibres.
    float primary = pow(saturate(dot(n,halfAngle)),27.0);
    float rim = pow(1.0-saturate(dot(n,view)),2.0);
    float comb = sin(uv.y*13.0 + pigment*5.0 + .49*fibre);
    float tip = smoothstep(.06,.68,uv.y);
    float light = (.32 + .79*wrap + .27*fibre) * (.49 + .65*tip);
    float gloss = (.13*primary+.087*rim)*(.7 + .28*comb + .48*fibre)*tip;
    light *= .89+.29*tip+.17*fibre;
    if (_MaterialLevel > 1.5)
    {
        // Root-to-tip direction follows the individual lock, even as the
        // skull pitches. Two shifted lobes approximate reflection in fibres.
        float3 grain = surfaceGradient(n,viewDir,uv.y);
        float len2 = dot(grain,grain);
        grain *= rsqrt(max(.001,len2));
        float cosT = dot(grain,halfAngle);
        float shift = .075 + .047*comb;
        float first = pow(saturate(1.0-(cosT-shift)*(cosT-shift)),36.0);
        float second = pow(saturate(1.0-(cosT+.19)*(cosT+.19)),11.0);
        float resolved = saturate(len2*.01)*(1.0-smoothstep(.15,.55,fwidth(uv.y)));
        float glint = (.114*first+.053*second)*tip*(.4+.6*wrap)*(.83+.17*fibre);
        gloss = lerp(gloss,.39*gloss+glint,resolved);
    }
    return dye * pigment * light + float3(.986,.916,.854)*gloss;
}

// Approximate shallow scattering with a wider red terminator. All directions
// are world-space, in the same daylight as the projected pitch shadows.
float3 skinLight(float3 colour, float3 n, float3 eye, float ao, float oil, float thin)
{
    float3 key = _MatchKey.xyz;
    float facing = dot(n,key);
    float3 direct = saturate((facing + .16)/1.16) * float3(.694,.628,.574);
    float warmth = saturate((facing + .51)/1.51) - saturate((facing + .16)/1.16);
    float3 sky = lerp(float3(.298,.272,.255),float3(.539,.591,.676),.5+.5*n.y);
    float3 bounce = float3(.118,.164,.071) * saturate(-n.y);
    float edge = 1.0 - saturate(dot(n,eye));
    float fresnel = edge*edge*edge*edge;
    float alignment = saturate(dot(n,normalize(key+eye)));
    float gloss = pow(alignment,24.0);
    float coat = gloss * (.054 + .143*oil*gloss*gloss) * saturate(facing*4.0+.12);
    float transmission = thin * saturate(-facing) * saturate(.34-dot(eye,key));
    float3 indirect = warmth * float3(.247,.103,.059) + transmission * float3(.183,.034,.014);
    float3 shine = coat * float3(1.0,.963,.902) + fresnel * float3(.066,.082,.102);
    float3 bank = normalize(float3(-key.x,.32,-key.z));
    float rim = pow(saturate(dot(n,bank)),3.0)*edge*edge;
    shine += float3(.168,.216,.259)*rim;
    // Warm thin skin on the light boundary and soften backlit contours.
    float softEdge = saturate(1.0-abs(facing+.14)*2.1)*(.35+.65*edge);
    indirect += float3(.102,.034,.019)*softEdge;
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
    return visible*(direct*float3(.55,.516,.465) + stand*float3(.085,.103,.13)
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
    float gap = .063 * expression.x * mouth;
    float cavity = (1.0 - smoothstep(gap,gap+.021,abs(lipY))) *
                   smoothstep(.015,.16,mouth) * smoothstep(.07,.22,expression.x);
    // Upper teeth remain behind the lip. Fade at the corners and
    // shade the tongue below them to avoid a flat, black opening.
    float teeth = (1.0-smoothstep(-.004,.019,lipY+.21*gap)) * smoothstep(.22,.74,expression.x);
    teeth *= (.62+.38*mouth)*(1.0-.17*abs(sin(span*10.4)));
    float tongue = smoothstep(.006,.069,lipY)*mouth;
    detail = lerp(detail,lerp(float3(.126,.047,.046)+float3(.26,.108,.107)*tongue,float3(.749,.697,.601),teeth),cavity);
    float brow = (1.0 - smoothstep(.018,.19,abs(location.y+.096))) *
                 (1.0 - smoothstep(.31,.77,socket));
    detail *= 1.0 - .156*expression.y*brow;
    float blend = smoothstep(.0,.99,coverage);
    float temple = smoothstep(1.47,1.98,abs(location.x)) * (1.0 - smoothstep(.27,.44,abs(location.y)));
    // Preserve expression lines and beard texture as the portrait fades
    // around the temples. The atlas contains no usable detail on the ears.
    detail = max(float3(.018,.014,.013),detail*1.095-float3(.044,.041,.039));
    float3 pigment = lerp(skin * float3(.88,.826,.795),detail,blend * (1.0 - temple));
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
    // Shadow the upper lid independently of the moving eye. Preserve the
    // source iris colour and its darker outer ring. Both vanish on closure.
    float iris = length(float2((gaze.x-sign(location.x))/.168,gaze.y/.083));
    float limbus = (1.0-smoothstep(.05,.24,abs(iris-1.0)));
    float eyelight = resolved*lid*(1.0-closed)*(1.0-smoothstep(.62,.95,blink));
    float upper = (1.0-smoothstep(-.073,.012,location.y))*saturate(1.0-socket*2.4);
    pigment *= 1.0-eyelight*(.184*limbus+.158*upper);
    float flush = resolved*(1.0-lid)*(.023*cheek+.013*nose)*(.6+.4*expression.y);
    pigment *= float3(1.0+flush,1.0-.62*flush,1.0-.4*flush);
    float3 fill = normalize(float3(-key.x,.54,-key.z));
    float3 right = surfaceGradient(n,viewDir,location.x);
    right *= rsqrt(max(.001,dot(right,right)));
    float occlusion = (.55+.45*neck) * (1.0-.39*hairline) * (1.0-.081*brow);
    occlusion *= 1.0 - resolved*hollow*(.04+.095*saturate(key.y)+.035*expression.y);
    float ears = smoothstep(1.91,2.13,span)*(1.0-smoothstep(.4,.96,abs(location.y-.13)));
    if (_MaterialLevel < 1.5)
        return skinLight(pigment,n,eye,occlusion,wet,ears)
               + corneaLight(location,gaze,n,right,eye,fill,blink,closed,expression.y,resolved);
    // Skin grain is stationary in the atlas. Suppress it before a fragment
    // spans a pore so it cannot sparkle when the camera recedes.
    float2 grainUV = location*float2(94.0,198.0);
    float fine = saturate(1.0-length(fwidth(grainUV))*.57);
    float grain = sin(grainUV.x+2.7*sin(grainUV.y)) * sin(grainUV.y+.65*grainUV.x);
    pigment *= 1.0 + .029 * grain * fine * blend;
    // The local eye axis follows head roll as well as yaw. Use the fixed
    // face registration, independent of the moving iris and skin relief.
    float3 eyeNormal = n;
    float relief = fine*blend*(1.0-lid)*(1.0-cavity);
    float3 pores = surfaceGradient(n,viewDir,grain)*.000022;
    pores *= rsqrt(max(1.0,dot(pores,pores)*156.25));
    n = normalize(n - relief*pores);
    // Catch sweat along the temples and brow. Derive a shallow height
    // from continuous coordinates, filtering it before it can sparkle.
    float2 poresUV = location*float2(23.0,43.0);
    float beads = sin(poresUV.x+2.7*sin(poresUV.y*.34))*cos(poresUV.y+.51*sin(1.7*poresUV.x));
    float sweat = smoothstep(.72,1.0,beads);
    float3 film = surfaceGradient(n,viewDir,sweat)*.00035;
    film *= rsqrt(max(1.0,dot(film,film)*9.0));
    float coat = (1.0-smoothstep(.5,1.9,length(fwidth(poresUV))))*wet*resolved*(1.0-lid);
    n = normalize(n-film*coat);
    // The brow and zygomatic arch catch the light while the side
    // of the nose, temple and underside of the jaw fall away.
    float templeShade = smoothstep(1.16,1.88,span)*(1.0-smoothstep(.22,.83,abs(location.y+.28)));
    float philtrum = (1.0-smoothstep(.014,.152,span))*(1.0-smoothstep(.008,.144,abs(location.y-.814)));
    float jawShade = smoothstep(1.03,1.61,location.y);
    float malar = 1.0-smoothstep(.03,.56,length(float2(span-1.11,1.5*(location.y-.69))));
    occlusion *= 1.0 - blend*(.099*templeShade + .077*philtrum + .146*jawShade + .08*malar);
    float warm = (1.0-lid)*blend*(.057*cheek+.038*nose);
    pigment *= float3(1.0+warm,1.0-.14*warm,1.0-.46*warm);
    float highlight = pow(saturate(dot(n,normalize(key+eye))),93.0);
    float moisture = (.156+.19*grain*fine)*wet*highlight*(1.0-lid)*resolved;
    moisture += .47*coat*sweat*pow(saturate(dot(n,normalize(key+eye))),33.0);
    // Broad reflection from the opposite stand. This keeps the brow,
    // bridge and cheek legible when the sun sits behind the player.
    float bounced = saturate(dot(n,fill));
    float reflection = saturate(dot(n,normalize(fill+eye)));
    float sheen = pow(reflection,16.0)*wet;
    float3 reflected = pigment * (.109*bounced) + float3(.072,.079,.088)*sheen + float3(1.0,.963,.906)*moisture;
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

// The mesh reuses shorts for the plate and studs, trim for the lace bars.
// Rest height separates those islands at both LODs, even when inverted.
float3 footballBoot(float slot, float2 marker, float2 panel, float height, float3 boot, float3 n, float3 viewDir)
{
    float3 eye = normalize(viewDir);
    float3 key = _MatchKey.xyz;
    float x = abs(panel.x)-.101;
    float z = panel.y;
    float wide = abs(x);
    float px = max(.00015,max(fwidth(height),max(fwidth(z),fwidth(x))));
    float fine = 1.0-smoothstep(.0012,.0048,px);
    float3 graphite = float3(.047,.063,.092);
    float3 brass = float3(1.0,.746,.164);
    float3 frost = float3(.84,.885,.905);
    float dark = 1.0-smoothstep(.25,.68,boot.g);
    float3 accent = lerp(float3(.034,.143,.415),float3(.067,.81,.96),dark);
    float3 cord = lerp(float3(.985,.989,.998),float3(.83,.96,.994),dark);
    float3 pigment;
    float shine, power;
    if (slot < 4.5)
    {
        float stud = 1.0-smoothstep(.009,.014,height);
        float tip = 1.0-smoothstep(.002,.006,height);
        float rim = smoothstep(.016,.022,height);
        pigment = lerp(lerp(graphite,accent,.61*rim),float3(.32,.365,.394),stud);
        pigment = lerp(pigment,frost,.65*tip);
        shine = .29-.16*tip;
        power = 51.0;
    }
    else if (slot > 7.5)
    {
        // Dark, bound edges and eyelets surround the woven flat laces.
        float rim = marker.x < 0.0 ? 1.0 : 0.0;
        float braid = sin(1550.0*z)*sin(1580.0*x);
        pigment = lerp(cord*(.93+.065*fine*braid),lerp(graphite,accent,.37),rim);
        shine = .054+.23*rim;
        power = 18.0+25.0*rim;
        // The raised tongue, recessed grommets and collar use the
        // existing trim slot. Keep negative V exclusive to the cuff.
        if (marker.x > 1.5)
        {
            float knit = sin(1800.0*z)*sin(1430.0*x);
            pigment = lerp(graphite,accent,.19+.035*fine*knit);
            shine = .044;
            power = 12.0;
        }
        else if (marker.y > 0.0 && marker.x < 0.0)
        {
            float bevel = smoothstep(.1,1.9,marker.y);
            pigment = lerp(graphite,brass,.09+.91*bevel);
            shine = .15+.23*bevel;
            power = 47.0;
        }
        else if (marker.y < 0.0)
        {
            float binding = smoothstep(.117,.127,height);
            float tab = 1.0-smoothstep(.007,.010,wide);
            float rear = 1.0-smoothstep(-.059,-.042,z);
            float seam = abs(abs(height-.112-.007*rear)-.0021);
            float thread = (1.0-smoothstep(.00035,.00091+px,seam))*fine;
            float stitch = smoothstep(-.33,.33,sin(1360.0*(wide+z)));
            pigment = lerp(graphite,accent,.085+.25*binding+.19*tab*rear+.31*thread*stitch);
            shine = .064;
            power = 21.0;
        }
    }
    else
    {
        // Heel counter wraps farther forward below the ankle. A padded
        // collar and instep meet the sock above the rigid plate.
        float heelEdge = z + .009 + .48*(height-.063);
        float heel = 1.0-smoothstep(-.003,.003,heelEdge);
        float collar = smoothstep(.089,.108,height+.28*z)*(1.0-smoothstep(.003,.035,z));
        float plate = 1.0-smoothstep(.021,.026,height+.012*z);
        float top = smoothstep(.081,.095,height + .35*z);
        float tongueEnd = marker.x < 0.0 ? smoothstep(.121,.129,z) : smoothstep(.096,.117,z);
        float tongue = (1.0-smoothstep(.021,.029,wide+.047*z))*top*
                       smoothstep(-.012,.011,z)*(1.0-tongueEnd);
        float toeEdge = z-.157 + .49*wide;
        float toe = smoothstep(-.003,.003,toeEdge);
        float side = smoothstep(.024,.043,wide);
        float sweep = height - .036 - .22*(.118-z);
        float quarter = side*smoothstep(-.019,.008,z)*(1.0-smoothstep(.107,.143,z));
        float insert = quarter*(1.0-smoothstep(.006,.010,abs(sweep)));
        float seam = min(abs(heelEdge),min(abs(toeEdge),abs(sweep+.015)+.01*(1.0-quarter)));
        float welt = (1.0-smoothstep(.00045,.00155+px,seam))*fine;
        // Only the distance mesh needs projected runs.
        // Fade ribbing, narrow seams and laces before the pixel footprint
        // covers them. The slope perturbs the moving specular highlight.
        float2 paths = (z+.006 + float2(x,-x)*.37)/.017;
        float2 rows = abs(frac(paths)-.5);
        float threadDist = min(rows.x,rows.y);
        float projected = marker.x < 0.0 ? 0.0 : 1.0;
        float lace = projected*(1.0-smoothstep(.056,.118+px*21.0,threadDist))*tongue*fine;
        float rib = sin(1220.0*(z+.39*wide+.21*height));
        float reinforcement = smoothstep(.092,.132,z)*(1.0-smoothstep(.172,.204,z));
        float flex = sin(330.0*(z+.33*wide-.048*sin(14.0*x*x)));
        float flexZone = reinforcement*top*(1.0-tongue);
        float grip = rib*top*(1.0-tongue)*smoothstep(.059,.133,z);
        // Differentiate the unfiltered heights only. The coverage masks
        // above use fwidth, which cannot be differentiated a second time.
        float cordHeight = projected*(1.0-smoothstep(.056,.118,threadDist))*tongue;
        float seamDepth = 1.0-smoothstep(.00045,.00155,seam);
        // Offset rubber strike pads across the instep. Shade the recesses
        // and perturb the clear coat from the same unfiltered relief.
        float2 tread = float2(710.0*(z+.28*wide),911.0*(x+.48*height));
        float pod = smoothstep(.34,.81,sin(tread.x)*cos(tread.y));
        float padArea = smoothstep(.097,.14,z)*(1.0-tongue)*top;
        float3 ridge = surfaceGradient(n,viewDir,.00012*grip+.00074*cordHeight-.00039*seamDepth+
                                      .00044*flex*flexZone+.00036*pod*padArea);
        ridge *= rsqrt(max(1.0,dot(ridge,ridge)*12.25));
        n = normalize(n-fine*ridge);
        pigment = boot*(1.0-.12*toe-.12*quarter+.023*fine*grip+.036*fine*flex*flexZone);
        // Curved speed lines wrap around the outer and inner quarters.
        // Keep the forefoot light and reveal the carbon through the heel.
        float blade = height - .046 - .25*(z-.083) - 1.86*(z-.112)*(z-.112);
        float taper = 1.0-smoothstep(.04,.163,z);
        float stripe = 1.0-smoothstep(.004*taper,.004*taper+.001+px,abs(blade+.006));
        float wing = smoothstep(.016,.039,wide)*(1.0-smoothstep(.146,.164,z));
        float flare = smoothstep(.007,.112,z);
        float grooves = sin(702.0*(z-.42*height+.35*wide));
        pigment = lerp(pigment,accent,.78*insert+.22*heel);
        pigment = lerp(pigment,accent,.89*heel);
        pigment = lerp(pigment,frost,.56*flare*(1.0-dark));
        pigment = lerp(pigment,accent,wing*(1.0-smoothstep(.003,.005+px,abs(blade-.008*taper)-.012*taper)));
        pigment = lerp(pigment,frost,wing*stripe);
        float rail = abs(height-.028-.011*abs(z-.11));
        // Pearl forefoot, wrapped carbon heel and twin gold rails. The
        // short diagonal ribs belong to the quarter, away from the laces.
        float flash = smoothstep(.039,.099,z+.43*height-.31*wide);
        float3 pearl = lerp(float3(.957,.978,.982),boot,.095+.13*dark);
        float carbon = sin(893.0*(z+height))*sin(893.0*(z-height));
        float3 shell = lerp(graphite*(1.1+.19*carbon*fine),accent,smoothstep(-.06,.062,z));
        pigment = lerp(pigment,lerp(shell,pearl,flash),.94);
        float slash = height-.035-.35*(z-.042);
        float fin = wing*(1.0-smoothstep(.006,.007+px,abs(slash)));
        float finEdge = wing*(1.0-smoothstep(.0011,.0017+px,abs(slash-.010)));
        pigment = lerp(pigment,accent,fin);
        pigment = lerp(pigment,brass,max(finEdge,1.0-smoothstep(.0014,.0028+px,rail)));
        pigment *= 1.0+fine*(.08*grooves*quarter-.23*pod*padArea-.08*flex*flexZone);
        pigment = lerp(pigment,graphite,max(plate,max(collar,.79*tongue)));
        // Raised straps cast a short soft shade into the tongue. The
        // actual straps and rims have their own normals and silhouettes.
        float instep = (1.0-projected)*tongue*smoothstep(.021,.043,z);
        pigment = lerp(pigment,cord,lace)*(1.0-.37*welt)*(1.0-.35*instep);
        // Paired lines and offset toe seams appear on the close upper.
        float stitch = abs(sweep+.015);
        float dash = smoothstep(-.4,.4,sin(780.0*z));
        if (projected < .5)
        {
            stitch = min(stitch,abs(sweep+.0108));
            float capStitch = abs(abs(toeEdge+.006)-.002);
            float thread = (1.0-smoothstep(.00029,.00081+px,capStitch))*fine;
            pigment = lerp(pigment,graphite,.35*thread*top*smoothstep(-.33,.33,sin(1420.0*wide)));
        }
        pigment = lerp(pigment,accent,.48*dash*fine*quarter*
                       (1.0-smoothstep(.00037,.00094+px,stitch)));
        shine = .21+.157*heel-.086*max(collar,tongue);
        power = 34.0+25.0*heel-12.0*tongue;
    }
    float light = saturate(dot(n,key));
    float spec = pow(saturate(dot(n,normalize(key+eye))),power)*shine*saturate(light*5.0);
    float edge = pow(1.0-saturate(dot(n,eye)),4.0);
    float occlusion = .60+.40*smoothstep(.0,.072,height);
    float3 sky = float3(.47,.512,.571)+.114*n.y + float3(.084,.121,.046)*saturate(-n.y);
    return occlusion*(pigment*(sky+light*float3(.604,.555,.471))
                      + spec*float3(1,.966,.899)+edge*float3(.062,.075,.09));
}

// The normal and view vectors arrive in world space. Work in the same
// display-referred palette for linear and gamma colour-space projects.
float3 kitColour(float slot, float2 uv, float height, float2 panel, float3 normalDir, float3 viewDir,
                 float4 skin, float4 hair, float2 ink, float3 shirt, float3 trim, float3 boot, float keeper, float3 drape, float3 dye)
{
    float3 n = normalize(normalDir);
    float3 eye = normalize(viewDir);
    float3 key = _MatchKey.xyz;
    float3 base = trim;
    float shine = .042;
    float exponent = 21.0;
    float ao = 1.0;
    if ((slot > 6.5 && slot < 7.5) ||
        (height < .14 && ((slot > 3.5 && slot < 4.5) || (slot > 7.5 && slot < 8.5))))
        return footballBoot(slot,uv,panel,height,boot,n,viewDir);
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
            // The sock and sleeve shade the exposed skin. Limit warmth
            // to the kneecap and back of the elbow in the bind pose.
            float jointTone = 0.0;
            if (slot < .5)
            {
                float knee = (1.0-smoothstep(.011,.059,abs(height-.497)))*smoothstep(.0,.046,panel.y);
                float elbow = (1.0-smoothstep(.009,.058,abs(height-1.093)))*(1.0-smoothstep(-.037,.005,panel.y));
                jointTone = knee+elbow;
                float cuff = min(abs(height-.422),min(abs(height-.684),abs(height-1.224)));
                neckShade *= .77+.23*smoothstep(.003,.040,cuff);
                base *= float3(1.0,1.0-.09*jointTone,1.0-.073*jointTone);
            }
            float sinew = sin(47.0*height+24.0*panel.y)*sin(89.0*panel.x-5.0*height);
            float resolved = 1.0-smoothstep(.004,.016,fwidth(height)+fwidth(panel.x));
            float flex = smoothstep(.438,.512,height)*(1.0-smoothstep(.712,.859,height));
            base *= 1.0+resolved*(.073*flex+.037*jointTone)*sinew;
            base *= float3(.938,.881,.837);
            return skinLight(base,n,eye,neckShade,.27+.12*joints+.21*jointTone,fingers);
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
        // Narrow diagonal tension lines between the side seam and the
        // lower ribs interrupt the broad horizontal waves of loose cloth.
        float tension = 1.0-smoothstep(.018,.146,abs(height-1.159));
        tension *= smoothstep(.04,.137,abs(panel.x));
        float pull = sin(height*186.0 - abs(panel.x)*127.0 + sway + 2.7*sin(phase*.32));
        float fineFold = pull*tension*(1.0-smoothstep(.54,1.97,fwidth(phase)));
        float resolved = 1.0 - smoothstep(.72,2.7,fwidth(phase));
        float wave = sin(phase);
        float3 ridge = surfaceGradient(n,viewDir,wave+.84*pull*tension) * (.00034 + .00073*freedom);
        ridge *= rsqrt(max(1.0,dot(ridge,ridge)*25.0));
        n = normalize(n - resolved*ridge);
        float ripple = wave*resolved;
        float weave = sin(uv.x * 864.0) * sin(uv.y * 1054.0);
        float filterWidth = length(fwidth(uv) * float2(864.0,1054.0)) * .37;
        float fibre = .057 * weave * saturate(1.0 - filterWidth);
        float fold = .084*fineFold + ripple * (.034 + freedom*(.049+.062*abs(drape.z))) -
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
                // The back stays clear for the number. Shape the front
                // band in bind space so it bends with the rib cage.
                float aa = max(.00065,fwidth(height)+.6*fwidth(panel.x));
                float vee = height-.38*side;
                float jacquard = sin(vee*286.0)*(1.0-smoothstep(.002,.009,aa));
                // Tonal herringbone changes direction at the centre seam.
                // Taper the woven bars under the crest and clear the back.
                float rib = side*57.0 + .25*sin(vee*141.0);
                float yarn = 1.0-smoothstep(.67,1.92,aa*170.0);
                float inset = 1.0-smoothstep(.045,.15,abs(frac(rib)-.5));
                base *= 1.04+.069*jacquard-.121*inset*yarn;
                float lower = 1.0-smoothstep(.969,1.164,height-.48*side);
                float stitch = vee*22.0;
                float zig = lerp(smoothstep(.13,.21,frac(stitch)),.83,smoothstep(.17,.61,fwidth(stitch)));
                float shield = smoothstep(.039,.071,panel.y);
                base = lerp(base,trim*(1.28+fold),shield*lower*(.38+.55*zig));
                float trimTop = 1.413-side*.29;
                float cap = smoothstep(trimTop-aa,trimTop+aa,height);
                base = lerp(base,trim*(1.07+fold+fibre),cap);
                float pipingDist = abs(height-trimTop-.008);
                base = lerp(base,shirt,.92*(1.0-smoothstep(.0016,.0016+aa,pipingDist)));
                if (panel.y < -.02) base = lerp(base,trim,ink.x);
                if (panel.y > .012)
                {
                    float d = height-1.239-.19*side;
                    float stripe = abs(d);
                    float bandWidth = .054+.054*side;
                    float sash = 1.0-smoothstep(bandWidth,bandWidth+aa,stripe);
                    float pin = 1.0-smoothstep(.0019,.0019+aa,abs(stripe-bandWidth-.007));
                    float3 carbon = trim*(1.2+1.8*fold+fibre+.2*jacquard+.26*inset*yarn);
                    base = lerp(base,carbon,max(sash,pin));
                    float3 printDye = lerp(float3(.977,.987,1.0),shirt,1.0-smoothstep(-.096,-.09,panel.x));
                    float blur = clamp(aa*57.0,.046,.44);
                    float word = smoothstep(.5-blur,.5+blur,ink.y);
                    base = lerp(base,printDye*(1.04+fold),word);
                }
                float collarArc = abs(height-1.446-.41*side);
                float edging = 1.0-smoothstep(.0015,.0015+aa,abs(collarArc-.004));
                base = lerp(base,shirt,edging*(1.0-smoothstep(.048,.072,side)));
                float neckline = 1.449 + min(.063,side * .67);
                float tape = (1.0 - smoothstep(.03,.076,side));
                if (abs(height - neckline + .006) < .0025)
                    base = lerp(base,trim,.72 * tape);
                if (height > neckline || (abs(panel.x) > .162 && height < 1.294))
                    base = trim;
                // Wrap the waistband around both sides, across the overlapping
                // shorts and shirt. It follows the pelvis as the legs separate.
                float belt = height-.966-.009*smoothstep(.07,.17,side);
                float bound = max(.001,fwidth(belt));
                float thread = (1.0-smoothstep(.001,.002+bound,abs(belt+.007)))*saturate(1.0-bound*125.0);
                base = lerp(trim*(.81+.14*thread+.45*fold),base,smoothstep(-bound,bound,belt));
                // Embroidered shield, inset border and opposing bars.
                float u = panel.x + .086;
                float v = height - 1.342;
                float edge = max(abs(u)-.0225,max(v-.026,-v-.031+.51*abs(u)));
                float front = smoothstep(.027,.051,panel.y);
                float badge = front*(1.0-smoothstep(-aa,aa,edge));
                float crossbar = min(abs(v + .91*u),abs(v - .91*u));
                float emblem = (1.0-smoothstep(.003,.003+aa,crossbar))*(1.0-smoothstep(.012,.012+aa,abs(u)));
                float border = 1.0-smoothstep(.0008,.0008+aa,abs(edge+.0036));
                base = lerp(base,lerp(trim,shirt,max(emblem,border)),badge);
                float bars = max(abs(panel.x-.085)-.017,abs(abs(v-.36*(panel.x-.085))-.006)-.0026);
                base = lerp(base,trim,front*(1.0-smoothstep(-aa,aa,bars)));
            }
            else
            {
                float aa = max(.0007,fwidth(height));
                float raglan = smoothstep(1.413-aa,1.413+aa,height+.29*side);
                float cuff = 1.0-smoothstep(1.254,1.254+aa,height);
                base = lerp(base,trim*(1.04+fold+fibre),max(raglan,cuff));
                base = lerp(base,shirt,1.0-smoothstep(.002,.002+aa,abs(height-1.242)));
                base = lerp(base,trim,1.0-smoothstep(.003,.003+aa,abs(height-1.266)));
                float tape = abs(height+.29*side-1.421);
                base = lerp(base,shirt,.92*(1.0-smoothstep(.0016,.0016+aa,tape)));
            }
        }
        else
        {
            base = trim * (1.22 + fibre + 2.4*fold);
            float aa = max(.0007,fwidth(height));
            float pipingHeight = height-.711-.21*abs(panel.x);
            base = lerp(base,shirt,1.0-smoothstep(.0024,.0024+aa,abs(pipingHeight)));
            base = lerp(base,shirt,.67*(1.0-smoothstep(.0012,.0012+aa,abs(pipingHeight+.009))));
            if (height < .739 && abs(panel.x) > .148 && height > .5) base = shirt;
            if (height > .712 && abs(abs(panel.x) + .042 * (height - .75) - .169) < .005)
                base = lerp(base, shirt,.63);
        }
        ao = .866 + .134 * smoothstep(.84,1.36,height);
    }
    else if (slot < 5.5)
    {
        float cuff = smoothstep(.374,.383,height);
        float welt = 1.0-smoothstep(.005,.007,abs(height-.403));
        float cuffEnd = 1.0-smoothstep(.0,.012,abs(height-.419));
        float stretch = smoothstep(.149,.236,height);
        float phase = height*202.0 + 1.4*sin(panel.y*55.0+panel.x*28.0);
        float fold = sin(phase)*(1.0-stretch)*saturate(1.0-.38*fwidth(phase));
        float rib = sin(uv.x*628.0)*saturate(1.0-226.0*fwidth(uv.x));
        float ring = 1.0-smoothstep(.002,.003+fwidth(height),abs(abs(height-.359)-.007));
        float chevron = abs(height-.286-.52*abs(abs(panel.x)-.101));
        float mark = smoothstep(.031,.052,panel.y)*(1.0-smoothstep(.003,.005+fwidth(height),chevron));
        base = lerp(float3(.915,.935,.958),shirt,cuff);
        base = lerp(base,trim,max(ring,mark));
        base = lerp(base,trim,welt)*(.96+.043*rib+.087*fold-.089*cuffEnd);
        shine = .023;
        ao = .62 + .38 * smoothstep(.105,.27,height);
    }
    else if (slot < 6.5)
    {
        float grain = saturate(hair.r*1.72);
        base = dye * (.49 + .45*grain) + hair.rgb * .076;
        shine = .046;
    }
    else if (slot > 8.5)
    {
        base = lerp(float3(.083,.064,.043),float3(.85,.82,.77),smoothstep(.15,.21,length(uv-.5)));
    }
    float light = saturate(dot(n,key));
    float3 sky = float3(.367,.414,.498) + n.y * .122;
    float3 bounce = float3(.098,.135,.048) * saturate(-n.y);
    float specular = pow(saturate(dot(n,normalize(key + eye))),exponent) * shine;
    float rim = pow(1.0 - saturate(dot(n,eye)),3.0) * (.077 + .052 * light);
    return base * (sky + bounce + light * float3(.805,.728,.615)) * ao
           + float3(1.0,.977,.914) * specular + float3(.825,.908,1.0) * rim;
}
