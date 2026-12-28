import type {PerspectiveCamera} from 'three';
import {footballGoal} from '../football/pitch-goal.ts';
import {paintConcourse} from './football-iq-concourse.ts';

function surface(w:number,h:number){
  const c=document.createElement('canvas');c.width=w;c.height=h;
  const paint=c.getContext('2d',{willReadFrequently:true});
  if(!paint)throw Error('Missing 2D context');
  return paint;
}

/** A directional mowing pattern and the shared markings in pitch metres.
 * Keep a procedural surface if an offline device cannot load the grass map. */
export function practiceGround(w:number,d:number,invalidate:()=>void){
  const goal=footballGoal(w,d),rw=w/2+2.5,rd=d/2+2.5;
  const pitch=surface(1536,Math.round(1536*rd/rw)),sw=pitch.canvas.width,sh=pitch.canvas.height;
  const board=surface(1536,600);
  paintConcourse(board);
  board.fillStyle='#0a131a';board.fillRect(0,512,1536,88);
  board.fillStyle='#ffc738';board.fillRect(0,592,1536,5);
  board.fillStyle='#fff';board.font='bold 34px sans-serif';board.textAlign='center';
  board.fillText('ΛΕΥΤΕΡΙΑ  FC',384,566);board.fillText('ΣΧΟΛΗ  ΠΟΔΟΣΦΑΙΡΟΥ',1152,566);
  const crowd=new Uint32Array(board.getImageData(0,0,1536,600).data.buffer);
  let texels:Uint32Array;
  function paint(grass?:HTMLImageElement){
    const patch=surface(512,512);
    if(grass)patch.drawImage(grass,0,0,512,512);
    const texture=patch.getImageData(0,0,512,512).data;
    const image=pitch.createImageData(sw,sh),pixels=image.data;
    let seed=594;
    for(let row=0;row<sh;row++){
      const z=rd*(row*2/sh-1);
      for(let col=0;col<sw;col++){
        const i=4*(row*sw+col),j=4*((row&511)*512+(col&511));
        const x=rw*(col*2/sw-1);
        seed=(Math.imul(seed,1664525)+1013904223)>>>0;
        const grain=grass?(texture[j+1]-108)*.27:0;
        const stripe=Math.sin((x+goal.line)*Math.PI*6/goal.line);
        const wear=Math.max(0,1-((Math.abs(x)-goal.line+.5)/1.45)**2-(z/2.5)**2);
        const border=Math.abs(x)>w/2+.63||Math.abs(z)>d/2+.63;
        const n=(seed/4294967296-.5)*16+grain+Math.sin(z*1.52+x*.7)*2;
        const l=(stripe>0?1.06:.92)*(1+.065*Math.sin(z*.26-x*.078));
        pixels[i]=border?48:57*l+n+wear*39;
        pixels[i+1]=border?75:124*l+n-wear*17;
        pixels[i+2]=border?49:53*l+.64*n-wear*8;
        pixels[i+3]=255;
      }
    }
    pitch.putImageData(image,0,0);
    pitch.setTransform(sw/(2*rw),0,0,sh/(2*rd),sw/2,sh/2);
    pitch.strokeStyle='rgba(246,249,230,.93)';pitch.fillStyle=pitch.strokeStyle;pitch.lineWidth=.09;
    const x=goal.line,z=d/2-.28,box=Math.min(w*.16,d*.4),half=d*.24,small=Math.max(half*.58,goal.width*.5+.24);
    const spot=x-box*.66,rad=Math.min(box*.55,half*.8),span=Math.acos((spot-(x-box))/rad);
    pitch.strokeRect(-x,-z,2*x,2*z);
    pitch.beginPath();pitch.moveTo(0,-z);pitch.lineTo(0,z);pitch.stroke();
    pitch.beginPath();pitch.arc(0,0,Math.min(d*.15,w*.2),0,2*Math.PI);pitch.stroke();
    for(const dir of [-1,1]){
      pitch.strokeRect(dir*x,-half,-dir*box,half*2);
      pitch.strokeRect(dir*x,-small,-dir*box*.37,small*2);
      const angle=dir===1?Math.PI:0;
      pitch.beginPath();pitch.arc(dir*spot,0,rad,angle-span,angle+span);pitch.stroke();
    }
    for(const centre of [-spot,0,spot]){pitch.beginPath();pitch.arc(centre,0,.1,0,Math.PI*2);pitch.fill();}
    pitch.resetTransform();
    texels=new Uint32Array(pitch.getImageData(0,0,sw,sh).data.buffer);
  }
  paint();
  const grass=new Image();
  grass.onload=()=>{try{paint(grass);invalidate();}catch{/* The authored fallback remains usable. */}};
  grass.src='/football/pitch/grass_ground_diff_1k.jpg';
  // With an upright camera the eye ray has the same Y across a scanline.
  // Intersect it with the ground or the far side of the stands, whichever
  // is reached first. The camera may sit outside the stadium looking in.
  function draw(camera:PerspectiveCamera,image:ImageData){
    const {width,height}=image,pixels=new Uint32Array(image.data.buffer);
    const m=camera.matrixWorld.elements,eye=camera.position;
    const du=2/(height*camera.projectionMatrix.elements[5]);
    const ux=m[0]*du,uz=m[2]*du;
    for(let row=0;row<height;row++){
      const v=(height*.5-row-.5)*du;
      const dy=m[5]*v-m[9];
      const t=dy<-.00001?-eye.y/dy:Infinity;
      let dx=m[4]*v-m[8]-ux*(width-1)*.5,dz=m[6]*v-m[10]-uz*(width-1)*.5;
      for(let i=row*width,stop=i+width;i<stop;i++,dx+=ux,dz+=uz){
        const x=eye.x+dx*t,z=eye.z+dz*t;
        if(Math.abs(x)<rw&&Math.abs(z)<rd){
          pixels[i]=texels[Math.floor((z/rd+1)*sh*.5)*sw+Math.floor((x/rw+1)*sw*.5)];
          continue;
        }
        const tx=(Math.sign(dx)*rw-eye.x)/dx,tz=(Math.sign(dz)*rd-eye.z)/dz;
        const wall=Math.min(tx||Infinity,tz||Infinity);
        const altitude=eye.y+dy*wall;
        if(wall<0||altitude<0){pixels[i]=0xff26372b;continue;}
        if(altitude>=8.25){pixels[i]=0xffdcc4a1;continue;}
        const along=tx<tz?(eye.z+dz*wall)*Math.sign(dx):-(eye.x+dx*wall)*Math.sign(dz);
        const u=(along+80)/20;
        pixels[i]=crowd[Math.min(599,Math.floor((1-altitude/8.25)*600))*1536+Math.floor((u-Math.floor(u))*1536)];
      }
    }
  }
  return {draw,dispose(){grass.onload=null;grass.removeAttribute('src');}};
}
