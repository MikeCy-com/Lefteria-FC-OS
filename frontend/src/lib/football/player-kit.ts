import * as THREE from 'three';
import {FOOTBALL_COLOURS,type FootballResources} from './resources.ts';
import type {FootballPlayerIdentity} from './players.ts';

const {ink,gold,white}=FOOTBALL_COLOURS;
const kits={
  home:{base:gold,panel:'#d99111',edge:'#12161f',print:'#10141c',sheen:'#f4d492'},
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
      for(let y=133;y<593;y+=13)line(ctx,panel,4,x,y,x+dir*148,y-91);
      ctx.globalAlpha=1;
      const shade=ctx.createLinearGradient(x+dir*66,0,x+dir*143,0);
      shade.addColorStop(0,'rgba(24,16,15,0)');shade.addColorStop(1,'rgba(24,16,15,.24)');
      ctx.fillStyle=shade;ctx.fillRect(x,0,dir*200,512);
      // The torso is planar, so a curved vertical border would meet itself
      // halfway down the side. Keep its concealed join tonal and continuous.
      line(ctx,panel,28,x+dir*140,78,x+dir*128,492);
      line(ctx,panel,2,x+dir*121,96,x+dir*109,490);
      ctx.globalAlpha=.32;
      for(let i=0;i<4;i++){
        line(ctx,'#805115',3,x+dir*130,391+i*25,x+dir*(47+i*12),372+i*31);
        line(ctx,'#fff2dc',2,x+dir*130,395+i*25,x+dir*(47+i*12),376+i*31);
      }
      ctx.globalAlpha=1;
      // Raglan shoulder tape and stitched V-neck.
      line(ctx,edge,37,x+dir*42,1,x+dir*203,91);
      line(ctx,base,3,x+dir*41,10,x+dir*203,100);
      line(ctx,edge,16,x,x===256?50:20,x+dir*50,-3);
      line(ctx,panel,3,x,x===256?64:34,x+dir*50,9);
    }
    const waist=ctx.createLinearGradient(0,343,0,511);
    waist.addColorStop(0,'rgba(20,16,12,0)');waist.addColorStop(.79,'rgba(20,16,12,.12)');
    waist.addColorStop(.86,'rgba(255,244,218,.08)');waist.addColorStop(1,'rgba(20,16,12,.22)');
    ctx.fillStyle=waist;ctx.fillRect(x-170,343,340,168);
  }
  ctx.fillStyle=edge;ctx.fillRect(0,490,1024,3);ctx.fillRect(0,500,1024,12);
  ctx.textAlign='center';ctx.textBaseline='middle';ctx.fillStyle=print;
  ctx.font='900 33px sans-serif';ctx.fillText('ΛΕΥΤΕΡΙΑ',256,205,193);
  ctx.font='900 122px sans-serif';ctx.fillText(String(id),256,304,118);
  ctx.font='800 31px sans-serif';ctx.fillText(kit==='away'?'ACADEMY':'ΛΕΥΤΕΡΙΑ FC',768,106,210);
  ctx.font='900 257px sans-serif';ctx.strokeStyle=kit==='home'?'#ffde79':edge;ctx.lineWidth=8;
  ctx.strokeText(String(id),768,275,187);ctx.fillText(String(id),768,275,187);
}

export function footballKits(r:FootballResources,weave:THREE.Texture){
  // The ten material slots and all texture ownership are shared by both LODs.
  const cloth=(map:THREE.Texture)=>{
    map.wrapS=map.wrapT=THREE.RepeatWrapping;
    return r.standard('#ffffff',{map,vertexColors:true,roughness:.84,bumpMap:weave,bumpScale:.0011});
  };
  function accessories(kit:FootballPlayerIdentity['kit']){
    const {base,panel,edge,print}=kits[kit];
    const shorts=cloth(r.canvasMap(256,256,ctx=>{
      ctx.fillStyle='#14191f';ctx.fillRect(0,0,256,256);
      ctx.fillStyle='#292f38';ctx.fillRect(0,0,256,44);ctx.fillRect(0,235,256,5);
      ctx.fillStyle='#0c1016';ctx.fillRect(0,44,256,5);ctx.fillRect(0,241,256,15);
      for(const x of [0,128,256]){
        ctx.fillStyle='#28313c';ctx.fillRect(x-9,46,18,190);
        ctx.fillStyle=base;ctx.fillRect(x-2,46,4,197);
        ctx.fillStyle=panel;ctx.fillRect(x-2,190,4,4);
      }
      ctx.fillStyle=base;ctx.fillRect(0,246,256,3);
    }).map);
    const socks=cloth(r.canvasMap(64,256,ctx=>{
      ctx.fillStyle=base;ctx.fillRect(0,0,64,256);
      ctx.fillStyle=edge;ctx.fillRect(0,0,64,24);ctx.fillRect(0,32,64,6);ctx.fillRect(0,217,64,39);
      ctx.fillStyle=panel;ctx.fillRect(0,196,64,14);
      ctx.fillStyle='#eedfc8';ctx.fillRect(0,214,64,6);
      ctx.fillStyle='#f0f3ef';ctx.fillRect(0,221,64,35);
      ctx.fillStyle='#a1a6a7';ctx.fillRect(0,230,64,2);ctx.fillRect(0,240,64,2);
      ctx.globalAlpha=.14;ctx.fillStyle=ink;
      for(let x=1;x<64;x+=4)ctx.fillRect(x,0,1,256);
    }).map);
    const sleeves=cloth(r.canvasMap(64,128,ctx=>{
      ctx.fillStyle=base;ctx.fillRect(0,0,64,128);
      ctx.fillStyle=panel;ctx.fillRect(0,89,64,3);
      ctx.fillStyle=edge;ctx.fillRect(0,0,64,35);ctx.fillRect(0,99,64,29);
      ctx.fillStyle=base;ctx.fillRect(0,26,64,3);ctx.fillRect(0,109,64,3);
      ctx.globalAlpha=.12;ctx.fillStyle=edge;
      for(let y=35;y<87;y+=4)ctx.fillRect(0,y,64,1);
    }).map);
    const trim=r.standard(print,{roughness:.72});
    return {sleeves,socks,shorts,trim};
  }
  const cache=new Map<string,ReturnType<typeof accessories>>();
  return (identity:FootballPlayerIdentity)=>{
    const {kit}=identity;
    const shared=cache.get(kit)??accessories(kit);
    cache.set(kit,shared);
    const atlas=r.canvasMap(1024,512,ctx=>shirt(ctx,identity));
    r.brand(image=>{atlas.context.drawImage(image,286,88,68,73);atlas.map.needsUpdate=true;});
    atlas.map.wrapS=atlas.map.wrapT=THREE.RepeatWrapping;
    const jersey=r.material(new THREE.MeshPhysicalMaterial({
      color:'#ffffff',map:atlas.map,vertexColors:true,roughness:.85,metalness:0,bumpMap:weave,bumpScale:.0014,
      sheen:.31,sheenColor:new THREE.Color(kits[kit].sheen),sheenRoughness:.88
    }));
    return {...shared,jersey};
  };
}
