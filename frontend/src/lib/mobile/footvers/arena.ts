// The stadium is imaginary. Geometry and lighting are built entirely on device.
// This module accepts camera controls, never a map centre, a person or a venue.
import * as T from 'three';

type Point = [number, number, number];
export type Lens = 'Arena' | 'Pitch' | 'City' | 'Map';
const tau = Math.PI * 2;
const white = 0xf0fbff, lime = 0x8cff29, ice = 0x76ecff, gold = 0xffc258;
const steel = 0x344656, ink = 0x09131f;

// Batch the architecture into one mesh and the crowd and windows into two
// point clouds. No per-seat objects, remote textures, animation loop or shadows.
function build(scene: T.Scene) {
  let seed = 41;
  function sample() {
    seed = (seed * 16807) % 2147483647;
    return seed / 2147483647;
  }
  const vertices:number[] = [], colors:number[] = [];
  const lights:number[] = [], lightColors:number[] = [];
  const crowd:number[] = [], shirts:number[] = [];
  const tint = new T.Color();
  function quad(a:Point, b:Point, c:Point, d:Point, color:number) {
    vertices.push(...a, ...b, ...c, ...c, ...d, ...a);
    tint.setHex(color);
    for(let i=0;i<6;i++) colors.push(tint.r,tint.g,tint.b);
  }
  function dot(p:Point, color:number, fan=false) {
    tint.setHex(color);
    (fan ? crowd : lights).push(...p);
    (fan ? shirts : lightColors).push(tint.r,tint.g,tint.b);
  }
  function slab(x:number, y:number, z:number, w:number, d:number, color:number) {
    quad([x-w/2,y,z-d/2],[x+w/2,y,z-d/2],[x+w/2,y,z+d/2],[x-w/2,y,z+d/2],color);
  }
  function block(x:number,y:number,z:number,w:number,h:number,d:number,face:number,side:number,roof:number) {
    const l=x-w/2, r=x+w/2, f=z-d/2, b=z+d/2, t=y+h;
    for(const a of [l,r]) quad([a,y,f],[a,y,b],[a,t,b],[a,t,f],side);
    for(const a of [f,b]) quad([l,y,a],[r,y,a],[r,t,a],[l,t,a],face);
    slab(x,t,z,w,d,roof);
  }

  // Night district. Leave an open concourse around the ground.
  slab(0,-.6,0,2400,2400,0x081320);
  for(let i=-11;i<=11;i++){
    const street = i*44+22;
    slab(street,-.42,0,7,1030,0x1d3242);
    slab(0,-.43,street,1030,7,0x1d3242);
    // Headlights along the lanes, including the approaches to the stadium.
    if(Math.abs(street)>98){
      slab(street,-.32,0,.49,1008,i%2?0x487284:0x8c6139);
      slab(0,-.31,street,1008,.49,i%2?0x8c6139:0x487284);
    }
    for(let s=-510;s<510;s+=7) {
      if(Math.abs(street)<98 && Math.abs(s)<98)continue;
      dot([street+2,0,s],sample()>.3?gold:white);
      dot([s,0,street-2],sample()>.45?ice:gold);
    }
    for(let j=-11;j<=11;j++){
      if(Math.abs(i)<3 && Math.abs(j)<3) continue;
      const x=i*44,z=j*44;
      const h=7+sample()**3*Math.min(108,Math.hypot(i,j)**2*1.35);
      const w=17+15*sample(), d=17+15*sample();
      const tone=sample()>.78 ? gold : sample()>.5 ? ice : white;
      block(x,-.5,z,w,h,d,0x112339,0x0b1626,0x1e3344);
      block(x+1,h-.5,z, w*.68,2,d*.62,0x172b40,0x101c2f,0x253b50);
      if(h>28)block(x,h-2,z,w+.2,.57,d+.2,tone,tone,tone);
      if(h>60)block(x+w/2,h*.2,z+d/2,.67,h*.8,.67,tone,tone,tone);
      for(let f=3;f<h-3;f+=3.8) {
        for(let l=-.42;l<.43;l+=.14){
          if(sample()>.54)dot([x+l*w,f,z-Math.sign(j||1)*(d/2+.1)],tone);
          if(sample()>.64)dot([x-Math.sign(i||1)*(w/2+.1),f,z+l*d],tone);
        }
      }
    }
  }

  for(const s of [-1,1]) {
    slab(0,-.3,81*s,198,12,0x243948);
    slab(97*s,-.31,0,9,174,0x243948);
    for(let i=-9;i<=9;i++) {
      slab(i*10,-.18,77*s,8,.7,ice);
      slab(94*s,-.18,i*8,.55,6,lime);
      block(i*10,0,s*85,1.1,2.1,1.1,steel,steel,gold);
      block(i*10,2.1,s*85,1.5,1.1,1.5,gold,gold,white);
    }
  }

  // Superellipse cross sections give four continuous curved stands and
  // a cantilevered segmented roof, lit separately on the fascia and edge.
  function ring(t:number,r:number,y:number):Point {
    const x=Math.cos(t),z=Math.sin(t);
    const scale=(Math.abs(x)**5+Math.abs(z)**5)**(-.2);
    return [x*scale*(58+r),y,z*scale*(39+r)];
  }
  const count=128;
  function band(i:number,r:number,y:number,r2:number,y2:number,color:number) {
    const a=tau*i/count,b=tau*(i+1)/count;
    quad(ring(a,r,y),ring(b,r,y),ring(b,r2,y2),ring(a,r2,y2),color);
  }
  for(let i=0;i<count;i++){
    band(i,0,0,0,1.3,i%8<3?lime:0x14283a);
    band(i,0,1.3,1,1.5,ink);
    for(const [start,base,rows] of [[1,1.5,13],[13,10.5,12]]){
      for(let row=0; row<rows; row++) {
        const r=start+row*.88,y=base+row*.57;
        band(i,r,y,r+.88,y+.57,i%8===0?steel:row%2?0x223342:0x111c2c);
        if(i%8===0)continue;
        const a=ring(tau*i/count,r,y),b=ring(tau*(i+1)/count,r,y);
        const seats=Math.ceil(Math.hypot(a[0]-b[0],a[2]-b[2])/.64);
        for(let k=0;k<seats;k++){
          const t=(k+sample())/seats,n=sample();
          dot([a[0]+(b[0]-a[0])*t,y+.45+sample()*.36,a[2]+(b[2]-a[2])*t],
            n>.94?white:n>.72?(i%16<8?lime:gold):n>.42?0x516273:ink,true);
        }
      }
    }
    band(i,12.4,8.85,12.4,10.6,ink);
    band(i,12.35,9.3,12.35,9.85,i%4?lime:white);
    band(i,23.5,17,25,20,steel);
    band(i,25,0,25,20,i%2?ink:0x192c40);
    for(const y of [2,6,12,17])band(i,25.1,y,25.1,y+.52,y===17?lime:ice);
    band(i,25,20,27,22,steel);
    band(i,27,22,14,23,i%2?0x7893a9:0x526c86);
    band(i,27,21,27,22,lime);
    band(i,14,23,14,21,0x152636);
    band(i,14,21,14,21.8,white);
    const a=tau*i/count;
    quad(ring(a,27.2,21.8),ring(a+.005,27.2,21.8),ring(a+.005,13.7,23.35),ring(a,13.7,23.35),0xb2cfe0);
    if(i%2===0) {
      quad(ring(a,26,0),ring(a+.012,26,0),ring(a+.012,26,21),ring(a,26,21),steel);
      dot(ring(a,13.9,20.8),white);
    }
  }

  // Painted 105 × 68 pitch, centre circle, boxes and goal frames.
  slab(0,0,0,116,78,0x197840);
  for(let i=0;i<18;i++)slab((i-8.5)*6.25,.04,0,6.25,74,i%2?0x33b75c:0x299e4b);
  const mark=(x:number,z:number,w:number,d:number)=>slab(x,.11,z,w,d,white);
  mark(0,0,.24,68);
  for(let i=0;i<72;i++){
    const polar=(j:number,r:number):Point=>[r*Math.cos(tau*j/72),.12,r*Math.sin(tau*j/72)];
    quad(polar(i,9),polar(i+1,9),polar(i+1,9.3),polar(i,9.3),white);
  }
  mark(0,0,.53,.53);
  for(const s of [-1,1]){
    mark(0,s*34,105,.26);
    mark(s*52.5,0,.26,68);
    mark(s*41.5,0,.46,.46);
    for(const [w,d] of [[16.5,40.32],[5.5,18.32]]){
      mark(s*(52.5-w),0,.26,d);
      for(const k of [-1,1])mark(s*(52.5-w/2),k*d/2,w,.26);
    }
    for(const k of [-1,1]){
      block(s*52.5,.1,k*3.66,.22,2.44,.22,white,white,white);
      block(s*52.5,.1,k*34,.1,1.6,.1,white,white,white);
      block(s*52.5,1.2,k*34,.7,.5,.08,gold,gold,gold);
    }
    block(s*52.5,2.54,0,.22,.21,7.54,white,white,white);
    for(let j=-3.6;j<=3.6;j+=.42)
      block(s*54,.1,j,.05,2.4,.05,steel,white,white);
  }

  // Local branded scoreboards, without invented matches or live scores.
  const board=document.createElement('canvas');
  board.width=768;board.height=160;
  const type=board.getContext('2d')!;
  type.fillStyle='#06110d';type.fillRect(0,0,768,160);
  type.fillStyle='#83ff16';type.fillRect(0,0,768,6);type.fillRect(0,154,768,6);
  type.textBaseline='middle';type.font='italic 1000 118px sans-serif';
  type.textAlign='right';type.fillStyle='white';type.fillText('Foot',378,88);
  type.textAlign='left';type.fillStyle='#83ff16';type.fillText('Vers',378,88);
  const banner=new T.CanvasTexture(board);
  banner.colorSpace=T.SRGBColorSpace;
  const screen=new T.PlaneGeometry(25,5.2);
  const sign=new T.MeshBasicMaterial({map:banner});
  for(const s of [-1,1]) {
    block(s*75,22,0,1.8,7.2,26,ink,ink,steel);
    for(const side of [-1,1]) {
      const mesh=new T.Mesh(screen,sign);
      mesh.rotation.y=side*Math.PI/2;
      mesh.position.set(s*75+side,26,0);
      scene.add(mesh);
    }
    const entrance=new T.Mesh(screen,sign);
    entrance.position.set(0,11,65.5*s);
    entrance.rotation.y=s>0?0:Math.PI;
    block(0,6,64.4*s,29,9,2,ink,ink,steel);
    scene.add(entrance);
  }

  const sky=document.createElement('canvas');
  sky.width=sky.height=1024;
  const air=sky.getContext('2d')!;
  const horizon=air.createLinearGradient(0,0,0,1024);
  horizon.addColorStop(0,'#030918');horizon.addColorStop(.26,'#0e2647');
  horizon.addColorStop(.41,'#225079');horizon.addColorStop(.51,'#478295');horizon.addColorStop(1,'#12283e');
  air.fillStyle=horizon;air.fillRect(0,0,1024,1024);
  for(let i=0;i<850;i++) {
    air.fillStyle=sample()>.85?'#d9faffae':'#ccdeff55';
    air.fillRect(sample()*1024,sample()*440,1+sample()*1.5,1+sample());
  }
  const skyTexture=new T.CanvasTexture(sky);
  skyTexture.colorSpace=T.SRGBColorSpace;
  scene.background=skyTexture;

  const glow=document.createElement('canvas');
  glow.width=glow.height=128;
  const ctx=glow.getContext('2d')!;
  const halo=ctx.createRadialGradient(64,64,0,64,64,64);
  halo.addColorStop(0,'#ffffff');halo.addColorStop(.14,'#dcfaffbb');
  halo.addColorStop(.36,'#98dfff45');halo.addColorStop(1,'#439aff00');
  ctx.fillStyle=halo;ctx.fillRect(0,0,128,128);
  const lampTexture=new T.CanvasTexture(glow);
  const bloom=new T.SpriteMaterial({map:lampTexture,blending:T.AdditiveBlending,depthWrite:false,transparent:true});
  for(const x of [-61,61]) for(const z of [-49,49]) {
    for(const dx of [-1,1])block(x+dx,21,z,.55,19,.55,steel,steel,white);
    block(x-1,39,z-1,2,6,2,ink,steel,white);
    for(let j=-2;j<=2;j++){
      block(x,42+j*1.25,z,12,.87,2.4,white,ice,white);
    }
    const lamp=new T.Sprite(bloom);
    lamp.scale.set(48,48,1);lamp.position.set(x,42,z);
    scene.add(lamp);
  }

  function geometry(p:number[],c:number[]) {
    const geo=new T.BufferGeometry();
    geo.setAttribute('position',new T.Float32BufferAttribute(p,3));
    geo.setAttribute('color',new T.Float32BufferAttribute(c,3));
    return geo;
  }
  const solid=new T.Mesh(geometry(vertices,colors),new T.MeshBasicMaterial({vertexColors:true,side:T.DoubleSide}));
  const windows=new T.Points(geometry(lights,lightColors),new T.PointsMaterial({vertexColors:true,size:1.43}));
  const seats=new T.Points(geometry(crowd,shirts),new T.PointsMaterial({vertexColors:true,size:.63}));
  scene.add(solid,windows,seats);
  return ()=>{
    for(const obj of [solid,windows,seats]){obj.geometry.dispose();obj.material.dispose();}
    banner.dispose();sign.dispose();screen.dispose();skyTexture.dispose();
    bloom.dispose();lampTexture.dispose();scene.clear();
  };
}

export function openArena(canvas:HTMLCanvasElement) {
  const renderer=new T.WebGLRenderer({canvas,antialias:true,alpha:false,powerPreference:'low-power'});
  const scene=new T.Scene();
  scene.fog=new T.FogExp2(0x15344a,.0013);
  const camera=new T.PerspectiveCamera(54,1,.4,1800);
  const dispose=build(scene);
  const reduced=matchMedia('(prefers-reduced-motion: reduce)');
  type View={yaw:number; distance:number; height:number; aim:number; fov:number};
  let view:View|undefined;
  let flight:{from:View; start:number}|undefined;
  let frame=0,previousWidth=0,previousHeight=0;
  let lens:Lens='Arena',angle=0,zoom=1;

  function draw(next:Lens,bearing:number,magnification:number) {
    if(next!==lens) {
      flight=view && next!=='Map' && lens!=='Map' && !document.hidden && !reduced.matches
        ? {from:view,start:performance.now()} : undefined;
    } else if(angle!==bearing || zoom!==magnification) {
      // Manual rotation and zoom always take precedence.
      flight=undefined;
    }
    lens=next;angle=bearing;zoom=magnification;
    if(!frame)frame=requestAnimationFrame(render);
  }

  function render(now:number) {
    frame=0;
    const w=canvas.clientWidth,h=canvas.clientHeight;
    if(!w||!h)return;
    if(previousWidth!==w || previousHeight!==h) {
      renderer.setPixelRatio(Math.min(2,window.devicePixelRatio,1440/Math.max(w,h)));
      renderer.setSize(w,h,false);
      previousWidth=w;previousHeight=h;
    }
    camera.aspect=w/h;
    const city=lens==='City',pitch=lens==='Pitch',map=lens==='Map';
    const elevation=pitch ? .148 : city ? .43 : map ? Math.PI/4 : .76;
    const radius=pitch?55:Math.max(1,1/camera.aspect)*(city?264:map?204:211)/zoom;
    view={
      yaw:angle+(pitch?1.76:city?-.65:map?0:.46),
      distance:radius*Math.cos(elevation),height:radius*Math.sin(elevation),
      aim:pitch?10:0,fov:pitch?76/zoom:54
    };
    if(flight && !reduced.matches && !document.hidden && now-flight.start<650) {
      // Travel on the shortest arc. Rise above the stands before flying out
      // from pitch level, descend last when returning to the field.
      const {from,start}=flight;
      const t=T.MathUtils.smoothstep(now-start,0,650);
      const turn=view.yaw-from.yaw;
      const mix=T.MathUtils.lerp;
      view={
        yaw:from.yaw+t*Math.atan2(Math.sin(turn),Math.cos(turn)),
        distance:mix(from.distance,view.distance,t),
        height:mix(from.height,view.height,t)+50*Math.sin(Math.PI*t),
        aim:mix(from.aim,view.aim,t),fov:mix(from.fov,view.fov,t)
      };
      frame=requestAnimationFrame(render);
    } else flight=undefined;
    const {yaw,distance,height,aim,fov}=view;
    camera.position.set(distance*Math.sin(yaw),height,distance*Math.cos(yaw));
    camera.fov=fov;
    camera.lookAt(0,aim,0);
    camera.updateProjectionMatrix();
    renderer.render(scene,camera);
  }
  return {draw,close(){cancelAnimationFrame(frame);dispose();renderer.dispose();}};
}
