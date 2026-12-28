import * as THREE from 'three';
import {FOOTBALL_COLOURS,type FootballResources} from './resources.ts';
import type {FootballPlayerIdentity} from './players.ts';

const {ink,gold,white}=FOOTBALL_COLOURS;
const kits={
  home:{base:gold,panel:'#d79a16',edge:ink,print:ink,sheen:'#f2d578'},
  away:{base:'#c72741',panel:'#9c1830',edge:'#521b2d',print:white,sheen:'#deafb8'},
  keeper:{base:'#10aa91',panel:'#0a8378',edge:'#083b41',print:white,sheen:'#91dac7'}
};

function line(ctx:CanvasRenderingContext2D,colour:string,width:number,x:number,y:number,u:number,v:number){
  ctx.strokeStyle=colour;ctx.lineWidth=width;ctx.beginPath();ctx.moveTo(x,y);ctx.lineTo(u,v);ctx.stroke();
}

/** The authored chest and back are centred at U=.25 and .75 respectively.
 * Place the badge and numbers on these panels, clear of the underarm seams. */
function shirt(ctx:CanvasRenderingContext2D,{id,kit}:FootballPlayerIdentity){
  const {base,panel,print,edge}=kits[kit];
  ctx.fillStyle=base;ctx.fillRect(0,0,1024,512);
  for(const x of [256,768]){
    // Tonal herringbone over the torso, with a darker vent under each arm.
    for(const dir of [-1,1]){
      ctx.globalAlpha=.24;
      for(let y=140;y<600;y+=17)line(ctx,panel,6,x,y,x+dir*148,y-75);
      ctx.globalAlpha=1;
      const shade=ctx.createLinearGradient(x+dir*66,0,x+dir*143,0);
      shade.addColorStop(0,'rgba(24,16,15,0)');shade.addColorStop(1,'rgba(24,16,15,.24)');
      ctx.fillStyle=shade;ctx.fillRect(x,0,dir*200,512);
      line(ctx,panel,30,x+dir*147,95,x+dir*113,492);
      line(ctx,edge,5,x+dir*146,95,x+dir*112,492);
      // Raglan shoulder tape and stitched V-neck.
      line(ctx,edge,31,x+dir*35,2,x+dir*204,86);
      line(ctx,base,3,x+dir*35,5,x+dir*204,89);
      line(ctx,edge,13,x, x===256?54:24,x+dir*54,-3);
      line(ctx,panel,3,x, x===256?65:35,x+dir*54,7);
    }
    const waist=ctx.createLinearGradient(0,343,0,511);
    waist.addColorStop(0,'rgba(20,16,12,0)');waist.addColorStop(.79,'rgba(20,16,12,.12)');
    waist.addColorStop(.86,'rgba(255,244,218,.08)');waist.addColorStop(1,'rgba(20,16,12,.22)');
    ctx.fillStyle=waist;ctx.fillRect(x-170,343,340,168);
  }
  ctx.fillStyle=edge;ctx.fillRect(0,487,1024,5);ctx.fillRect(0,499,1024,13);
  ctx.textAlign='center';ctx.textBaseline='middle';ctx.fillStyle=print;
  ctx.font='800 29px sans-serif';ctx.fillText('ΛΕΥΤΕΡΙΑ',256,210,182);
  ctx.font='900 110px sans-serif';ctx.fillText(String(id),256,300,116);
  ctx.font='800 31px sans-serif';ctx.fillText(kit==='away'?'ACADEMY':'ΛΕΥΤΕΡΙΑ FC',768,106,210);
  ctx.font='900 257px sans-serif';ctx.strokeStyle=kit==='home'?'#ffde79':edge;ctx.lineWidth=8;
  ctx.strokeText(String(id),768,275,187);ctx.fillText(String(id),768,275,187);
}

export function footballKits(r:FootballResources,weave:THREE.Texture){
  // The ten material slots and all texture ownership are shared by both LODs.
  const cloth=(map:THREE.Texture)=>{
    map.wrapS=map.wrapT=THREE.RepeatWrapping;
    return r.standard('#ffffff',{map,roughness:.89,bumpMap:weave,bumpScale:.0011});
  };
  const shorts=cloth(r.canvasMap(128,128,ctx=>{
    ctx.fillStyle='#14191f';ctx.fillRect(0,0,128,128);
    ctx.fillStyle='#222a32';ctx.fillRect(0,0,128,19);ctx.fillRect(0,114,128,3);
    ctx.fillStyle='#0c1016';ctx.fillRect(0,20,128,3);ctx.fillRect(0,121,128,7);
  }).map);
  function accessories(kit:FootballPlayerIdentity['kit']){
    const {base,panel,edge,print}=kits[kit];
    const socks=cloth(r.canvasMap(64,256,ctx=>{
      ctx.fillStyle=base;ctx.fillRect(0,0,64,256);
      ctx.fillStyle=edge;ctx.fillRect(0,0,64,24);ctx.fillRect(0,32,64,6);ctx.fillRect(0,217,64,39);
      ctx.fillStyle=panel;ctx.fillRect(0,196,64,14);
      ctx.globalAlpha=.14;ctx.fillStyle=ink;
      for(let x=1;x<64;x+=4)ctx.fillRect(x,0,1,256);
    }).map);
    const sleeves=cloth(r.canvasMap(64,128,ctx=>{
      ctx.fillStyle=base;ctx.fillRect(0,0,64,128);
      ctx.fillStyle=panel;ctx.fillRect(0,65,64,24);
      ctx.fillStyle=edge;ctx.fillRect(0,0,64,29);ctx.fillRect(0,104,64,24);
      ctx.fillStyle=base;ctx.fillRect(0,22,64,3);ctx.fillRect(0,111,64,3);
    }).map);
    const trim=r.standard(print,{roughness:.72});
    return {sleeves,socks,trim};
  }
  const cache=new Map<string,ReturnType<typeof accessories>>();
  return (identity:FootballPlayerIdentity)=>{
    const {kit}=identity;
    const shared=cache.get(kit)??accessories(kit);
    cache.set(kit,shared);
    const atlas=r.canvasMap(1024,512,ctx=>shirt(ctx,identity));
    r.brand(image=>{atlas.context.drawImage(image,294,95,60,67);atlas.map.needsUpdate=true;});
    atlas.map.wrapS=atlas.map.wrapT=THREE.RepeatWrapping;
    const jersey=r.material(new THREE.MeshPhysicalMaterial({
      color:'#ffffff',map:atlas.map,roughness:.89,metalness:0,bumpMap:weave,bumpScale:.0014,
      sheen:.31,sheenColor:new THREE.Color(kits[kit].sheen),sheenRoughness:.88
    }));
    return {...shared,jersey,shorts};
  };
}
