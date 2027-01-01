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
const blue='#699bff',ice='#69ebff',gold='#ffd483',white='#e5fbff';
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
  line(c,boundary,blue,10,.065);line(c,boundary,ice,3,.18);
  c.save();c.clip(boundary);
  const fill=c.createLinearGradient(0,-95,40,83);
  fill.addColorStop(0,'#1a4c78');fill.addColorStop(.52,'#0d2f56');fill.addColorStop(1,'#0d1d45');
  c.globalAlpha=1;c.fillStyle=fill;c.fill(boundary);
  for(const path of paths){
    line(c,path,ice,19,.085);line(c,path,'#081432',7,.6);line(c,path,'#050e24',2,.95);
    c.save();c.translate(-1.5,-3);line(c,path,ice,.65,.64);c.restore();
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
  line(c,mesh,ice,.28,.18);line(c,axons,blue,.42,.37);
  for(const [x,y] of nodes){
    const brightness=random();
    dot(c,x,y,.25+brightness**4*.65,brightness>.65?ice:blue,.45+.54*brightness);
  }
  for(const [x,y] of nodes.slice(0,57)){
    const bright=random()>.79;
    hub.push([x*side,y]);
    glow(c,x,y,bright?10:6,bright?ice:blue,bright?.58:.45);
    dot(c,x,y,bright?1.18:.78,white,.94);
  }
  // Luminous ridges pick out the folds above the fine lattice.
  for(const path of [...paths,boundary]){
    c.save();c.translate(-1.1,-2);c.setLineDash([.15,1.9]);
    line(c,path,white,.8,.67);c.restore();
  }
  c.restore();line(c,boundary,ice,.68,.77);c.restore();
}

export function paintBrain(c:Pen,span:number){
  const random=randomGenerator(),hub:Point[]=[];
  c.lineCap='round';c.lineJoin='round';
  // Fit the original two orbits inside the stage even on narrow phones.
  for(const tilt of [-.21,.21]){
    const orbit=new Path2D();
    orbit.ellipse(0,0,Math.min(span-4,178),102,tilt,0,2*Math.PI);
    line(c,orbit,'#6ac2ff',.7,.14);
  }
  c.save();c.scale(1.37,1);
  glow(c,0,0,115,'#136cbd',.58);c.restore();
  for(const side of [-1,1]){
    c.save();c.scale(side,1);
    // Cerebellar ridges taper toward the short central stem.
    for(let i=0;i<20;i++){
      const p=new Path2D();p.moveTo(4+i*.25,104-i*1.6);
      p.bezierCurveTo(6+i,62,54+i,110-i*1.8,87-i,58-i*.6);
      line(c,p,i%3?blue:ice,.6,.51);
    }
    c.restore();
    hemisphere(c,side,random,hub);
  }
  return hub;
}

function pulse(c:Pen,x:number,y:number,color:string,amount:number){
  glow(c,x,y,9,color,.68*amount);dot(c,x,y,1.28,white,amount);
}

export function paintSignals(c:Pen,hub:Point[],scene:Scene,seconds:number){
  const incoming=scene==='web',task=scene==='task',voice=scene==='speaking'||scene==='listening';
  const thinking=scene==='thinking'||scene==='processing';
  const tint=task||scene==='review'?gold:scene==='error'?'#ff8b89':scene==='speaking'?'#9cafff':ice;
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
      const px=x+p*(a-x),py=y+p*(b-y);
      if(task){c.globalAlpha=.95;c.fillStyle=tint;c.fillRect(px-2,py-2,4,4);}
      else pulse(c,px,py,tint,1);
    }
  }
  // Keep the waves and incoming light on the two lobes at every viewport.
  if(incoming||voice)for(const side of [-1,1]){
    c.save();c.scale(side,1);c.clip(new Path2D(cortex));
    if(incoming){
      for(let j=0;j<8;j++){
        const angle=(j-3.5)*.37;
        const t=(seconds*.73+j*.39)%1;
        const x=18+108*Math.cos(angle)*(1-t),y=-10+95*Math.sin(angle)*(1-t);
        for(let i=1;i<=12;i++){
          dot(c,x+i*Math.cos(angle),y+i*Math.sin(angle),1,tint,(1-i/13)*.75);
        }
        pulse(c,x,y,tint,1);
      }
    }else{
      for(let i=0;i<32;i++){
        const x=8+i*3.35,amp=1+Math.sin(Math.PI*i/32)**2*18;
        const wave=amp*(.58+.42*Math.cos(i*.77+seconds*(scene==='speaking'?-8:5)));
        const bar=new Path2D();bar.moveTo(x,1-wave);bar.lineTo(x,1+wave);
        line(c,bar,tint,1.12,(1-i/40)*.9);
      }
    }
    c.restore();
  }
  c.restore();
}
