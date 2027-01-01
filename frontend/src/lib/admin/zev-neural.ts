import type {VoicePhase} from './zev-voice.ts';

export type Activity='idle'|'thinking'|'web'|'task'|'review';
type Scene=VoicePhase|Activity;
type Point=[number,number];
type Pen=CanvasRenderingContext2D;

export function brainScene(phase:VoicePhase,activity:Activity):Scene{
  if(activity==='web'||activity==='task')return activity;
  if(phase==='speaking'||phase==='listening')return phase;
  return activity!=='idle'?activity:phase;
}

// Frontal projection. Keep the two hemispheres and every connection fixed
// between states. Only the signals on top of this drawing move.
const cortex='M4 -75 Q4 -98 21 -99 Q34 -104 46 -94 Q70 -97 80 -78 Q97 -77 103 -58 Q119 -48 118 -28 Q129 -12 122 5 Q131 24 118 39 Q119 55 103 63 Q96 80 75 78 Q57 90 40 77 Q18 81 10 64 Q2 59 4 41 C1 16 6 6 3 -12 Q0 -33 5 -46 Z';
const folds=[
  'M4 -72 Q17 -86 31 -75 T57 -75 Q70 -83 80 -78',
  'M48 -94 Q40 -89 44 -73 M15 -79 Q28 -68 17 -54 T13 -31',
  'M101 -59 Q84 -67 75 -54 T50 -50 Q32 -55 34 -35 T22 -11',
  'M69 -75 Q78 -71 75 -55 M50 -50 Q49 -61 37 -60 T18 -55',
  'M117 -30 Q107 -45 94 -34 T77 -29 Q67 -30 62 -16 T38 -3 Q18 -4 5 12',
  'M97 -60 Q88 -53 94 -34 M38 -3 Q35 -14 48 -22 T48 -50',
  'M122 4 Q111 -8 97 -2 T73 -2 Q64 -3 58 7 T34 17 Q18 15 20 33 T4 42',
  'M88 -31 Q77 -20 98 -2 M118 38 Q119 19 98 18 T72 25 Q61 38 44 31 T21 40 Q17 51 9 61',
  'M103 62 Q104 47 91 45 T60 53 Q38 54 41 76 M74 78 Q67 65 80 51 T73 25',
  'M43 32 Q32 42 46 55 M29 37 Q36 26 27 17 M108 18 Q105 6 114 -1',
  'M7 -29 Q22 -35 19 -17 T7 10 M60 53 Q54 45 58 34 M32 52 Q24 54 26 74'
];
const copper='#d07522',gold='#f6bb38',honey='#ffdc87',white='#fff7e1';
function randomGenerator(){
  let seed=814;
  return ()=>{seed=(Math.imul(seed,1664525)+1013904223)>>>0;return seed/4294967296;};
}
function glow(c:Pen,x:number,y:number,r:number,color:string,power:number){
  const g=c.createRadialGradient(x,y,0,x,y,r);
  g.addColorStop(0,color);g.addColorStop(.24,color+'72');g.addColorStop(1,color+'00');
  c.globalAlpha=power;c.fillStyle=g;c.fillRect(x-r,y-r,r*2,r*2);
}
function dot(c:Pen,x:number,y:number,r:number,color:string,power:number){
  c.globalAlpha=power;c.fillStyle=color;c.beginPath();c.arc(x,y,r,0,Math.PI*2);c.fill();
}
function line(c:Pen,path:Path2D,color:string,width:number,power:number){
  c.globalAlpha=power;c.strokeStyle=color;c.lineWidth=width;c.stroke(path);
}
function hemisphere(c:Pen,side:number,random:()=>number,hub:Point[]){
  c.save();
  c.scale(side,1);
  const boundary=new Path2D(cortex),paths=folds.map(d=>new Path2D(d));
  line(c,boundary,copper,10,.065);line(c,boundary,honey,3,.18);
  c.save();c.clip(boundary);
  const fill=c.createLinearGradient(0,-95,40,83);
  fill.addColorStop(0,'#573008');fill.addColorStop(.52,'#2b1d0c');fill.addColorStop(1,'#120e08');
  c.globalAlpha=1;c.fillStyle=fill;c.fill(boundary);
  for(const path of paths){
    line(c,path,honey,19,.085);line(c,path,'#100a05',7,.6);line(c,path,'#050402',2,.95);
    c.save();c.translate(-1.5,-3);line(c,path,honey,.65,.64);c.restore();
  }
  // Sample inside the contour in local coordinates for high-DPI canvas sizes.
  const nodes:Point[]=[];
  c.save();c.resetTransform();
  for(let i=0;i<1900;i++){
    const x=random()*129,y=random()*190-104;
    if(c.isPointInPath(boundary,x,y))nodes.push([x,y]);
  }
  c.restore();
  c.globalCompositeOperation='lighter';
  // A sparse near-neighbour graph, with a second layer of longer axons.
  const mesh=new Path2D(),axons=new Path2D();
  for(let i=0;i<nodes.length;i++){
    const [x,y]=nodes[i];
    for(let j=0;j<i;j++){
      const [a,b]=nodes[j],d=(x-a)**2+(y-b)**2;
      if(d<48||i<140&&d<660){
        const path=d<48?mesh:axons;
        path.moveTo(x,y);path.lineTo(a,b);
      }
    }
  }
  line(c,mesh,gold,.28,.16);line(c,axons,copper,.42,.32);
  for(const [x,y] of nodes){
    const brightness=random();
    dot(c,x,y,.25+brightness**4*.65,brightness>.65?honey:copper,.45+.54*brightness);
  }
  for(const [x,y] of nodes.slice(0,57)){
    const bright=random()>.79;
    hub.push([x*side,y]);
    glow(c,x,y,bright?10:6,bright?gold:copper,bright?.45:.38);
    dot(c,x,y,bright?1.18:.78,white,.94);
  }
  // Luminous ridges pick out the folds above the fine lattice.
  for(const path of [...paths,boundary]){
    c.save();c.translate(-1.1,-2);c.setLineDash([.15,1.9]);
    line(c,path,white,.8,.67);c.restore();
  }
  c.restore();line(c,boundary,honey,.68,.77);c.restore();
}
// Swept flights of gold filaments echo the dove on the Lefteria crest.
// Shorten the feathers on phones without distorting the brain or the signals.
function wing(c:Pen,span:number,random:()=>number){
  const reach=Math.min(span-6,309);
  for(let i=0;i<11;i++){
    const u=i/10,x=reach-(reach-109)*u**1.5*.77,y=-94+u*164;
    const root=87-33*u,base=-22+97*u;
    const point=(t:number,offset:number):Point=>[
      root+(x-root)*t,
      base+(y-base)*t+(26-18*u)*Math.sin(Math.PI*t)+offset*Math.sin(Math.PI*t)
    ];
    const feather=new Path2D();
    feather.moveTo(root,base);
    for(let k=1;k<=40;k++)feather.lineTo(...point(k/40,0));
    for(let k=39;k>=0;k--)feather.lineTo(...point(k/40,9-4*u));
    const gradient=c.createLinearGradient(root,0,x,0);
    gradient.addColorStop(0,'#bf690000');gradient.addColorStop(.64,'#dea43928');gradient.addColorStop(1,'#f9b03177');
    c.globalAlpha=.77;c.fillStyle=gradient;c.fill(feather);
    line(c,feather,gold,.4,.32);
    const filament=new Path2D();filament.moveTo(root,base);
    for(let k=1;k<=40;k++)filament.lineTo(...point(k/40,3));
    line(c,filament,honey,.48,.42);
    const [a,b]=point(.52+random()*.46,3);
    glow(c,a,b,4,gold,.65);dot(c,a,b,.85,white,.84);
  }
}

export function paintBrain(c:Pen,span:number){
  const random=randomGenerator(),hub:Point[]=[];
  c.lineCap='round';c.lineJoin='round';
  const dust=randomGenerator();
  c.save();c.scale(1.48,1);
  glow(c,0,0,115,'#cd7709',.44);c.restore();
  for(let i=0;i<550;i++){
    const x=(dust()*2-1)*span,y=dust()*228-114;
    const strength=(1-(y/114)**2)*(1-(x/span)**2);
    dot(c,x,y,.15+dust()**4*.62,honey,strength*dust());
  }
  for(const side of [-1,1]){
    c.save();c.scale(side,1);wing(c,span,dust);c.restore();
  }
  for(const side of [-1,1]){
    c.save();c.scale(side,1);
    // Cerebellar ridges taper toward the short central stem.
    for(let i=0;i<20;i++){
      const p=new Path2D();p.moveTo(4+i*.25,104-i*1.6);
      p.bezierCurveTo(6+i,62,54+i,110-i*1.8,87-i,58-i*.6);
      line(c,p,i%3?copper:honey,.6,.51);
    }
    c.restore();
    hemisphere(c,side,random,hub);
  }
  return hub;
}

function pulse(c:Pen,x:number,y:number,color:string,amount:number){
  glow(c,x,y,9,color,.68*amount);dot(c,x,y,1.28,white,amount);
}

export function paintSignals(c:Pen,hub:Point[],scene:Scene,seconds:number,span:number){
  const incoming=scene==='web',task=scene==='task',voice=scene==='speaking'||scene==='listening';
  const thinking=scene==='thinking'||scene==='processing';
  const tint=task||scene==='review'?gold:scene==='error'?'#ff8b89':scene==='speaking'?white:honey;
  c.save();c.globalCompositeOperation='lighter';c.lineCap='round';
  for(let i=0;i<hub.length;i+=3){
    const [x,y]=hub[i];
    const p=(Math.cos(i*7+seconds*(thinking?4:1.55))+1)/2;
    if(p>.45)pulse(c,x,y,i%4===0?gold:tint,p**4);
  }
  // Local processing lights connections across the central fissure.
  if(thinking||task){
    for(let i=0;i<9;i++){
      const [x,y]=hub[(i*13)%hub.length],[a,b]=hub[(i*7+56)%hub.length];
      const p=(seconds*(task?.65:1.05)+i*.22)%1;
      const link=new Path2D();link.moveTo(x,y);link.lineTo(a,b);line(c,link,tint,.62,.34);
      pulse(c,x+p*(a-x),y+p*(b-y),tint,1);
    }
  }
  for(const side of [-1,1]){
    c.save();c.scale(side,1);
    // Sweep from the periphery toward a fixed point on the cortex. On a
    // narrow screen the paths curl in from above and below instead.
    if(incoming||task){
      for(let j=-3;j<=3;j++){
        const end=104-Math.abs(j)*8,range=Math.max(span-10-end,37);
        const point=(t:number):Point=>[end+range*t,j*(15+18*t)+13*Math.sin(t*5+j)*t];
        const path=new Path2D();path.moveTo(...point(0));
        for(let i=1;i<=60;i++)path.lineTo(...point(i/60));
        line(c,path,tint,.6,.28);
        const t=1-(seconds*(task?.5:.84)+(j+3)*.327)%1;
        const [x,y]=point(t);
        if(task){c.globalAlpha=.9;c.fillStyle=tint;c.fillRect(x-2,y-2,4,4);}
        else pulse(c,x,y,tint,1);
        for(let i=1;i<13;i++){
          const [a,b]=point(Math.min(1,t+i*.008));
          dot(c,a,b,.85,tint,(1-i/13)*.7);
        }
      }
    }else if(voice){
      const offset=Math.min(span*.67,127);
      for(let i=0;i<32;i++){
        const x=offset+i*(span-offset)/32,amp=1+Math.sin(Math.PI*i/32)**2*18;
        const wave=amp*(.58+.42*Math.cos(i*.77+seconds*(scene==='speaking'?-8:5)));
        const bar=new Path2D();bar.moveTo(x,1-wave);bar.lineTo(x,1+wave);
        line(c,bar,tint,1.12,(1-i/33)*.84);
      }
    }
    c.restore();
  }
  c.restore();
}
