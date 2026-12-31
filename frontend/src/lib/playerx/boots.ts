import {BufferAttribute,type BufferGeometry} from 'three';
import type {FootballFootwear} from '../football/players.ts';
import {ease} from '../football/player-profiles.ts';
import pair from './boot-mesh.json' with {type:'json'};

// The original mesh splits its boots between the shorts (sole and studs),
// upper and trim (laces). Remove those triangles before building the skin
// and morph buffers. Unrelated surfaces retain their vertices and weights.
const SHORTS=4,SOCKS=5,BOOTS=7,TRIM=8;
const bytes=(text:string)=>Uint8Array.from(atob(text),c=>c.charCodeAt(0));

function fit(g:BufferGeometry,detail:'near'|'distant'){
  const vertices=new Int16Array(bytes(pair[detail].vertices).buffer);
  const triangles=new Uint16Array(bytes(pair[detail].indices).buffer);
  const p=g.getAttribute('position'),index=g.getIndex()!.array;
  const removed=new Uint8Array(p.count),remap=new Uint16Array(p.count);
  for(const slot of [SHORTS,BOOTS,TRIM]){
    const {start,count}=g.groups[slot];
    for(let i=start;i<start+count;i++){
      const id=index[i];
      if(p.getY(id)<.15)removed[id]=1;
    }
  }
  let body=0;
  for(let i=0;i<p.count;i++)if(!removed[i])remap[i]=body++;
  const perFoot=vertices.length/8,total=body+perFoot*2;
  if(total>p.count)throw Error('Footwear exceeds the skinned vertex budget');

  // Compact runs in place once per detail level, before any GPU upload.
  for(const [name,attribute] of Object.entries(g.attributes)){
    const {array,itemSize}=attribute;
    for(let i=0;i<p.count;){
      if(removed[i]){i++;continue;}
      const start=i;
      while(i<p.count&&!removed[i])i++;
      if(remap[start]!==start)array.copyWithin(remap[start]*itemSize,start*itemSize,i*itemSize);
    }
    g.setAttribute(name,new BufferAttribute(array.subarray(0,total*itemSize),itemSize));
  }
  const pos=g.getAttribute('position'),norm=g.getAttribute('normal'),uv=g.getAttribute('uv');
  const bones=g.getAttribute('skinIndex'),weights=g.getAttribute('skinWeight');
  function bind(i:number,side:number,influence=1){
    const foot=side<0?10:13;
    bones.setXYZW(i,foot,foot-1,0,0);
    weights.setXYZW(i,influence,1-influence,0,0);
  }
  // Ease the low stocking ring inside the collar, then transfer it to
  // the ankle. Keep the existing shin deformation above the transition.
  const socks=g.groups[SOCKS],seen=new Uint8Array(body);
  for(let j=socks.start;j<socks.start+socks.count;j++){
    const i=remap[index[j]];
    if(seen[i])continue;
    seen[i]=1;
    const x=pos.getX(i),y=pos.getY(i),z=pos.getZ(i),side=Math.sign(x);
    if(y>=.15)continue;
    const tuck=1-ease(.105,.15,y);
    pos.setXYZ(i,side*.101+(x-side*(.101+.008*tuck))*(1-.39*tuck),
      y-.036*tuck,z*(1-.29*tuck)-.022*tuck);
    let original=0;
    for(let k=0;k<4;k++){
      if(bones.getComponent(i,k)===(side<0?10:13))original+=weights.getComponent(i,k);
    }
    bind(i,side,1-(1-original)*ease(.123,.15,y));
  }
  for(const side of [-1,1]){
    const base=body+(side===1?perFoot:0);
    for(let i=0;i<perFoot;i++){
      const n=i*8,id=base+i;
      pos.setXYZ(id,side*(.101+vertices[n]/1e5),.08+vertices[n+1]/1e5,vertices[n+2]/1e5);
      norm.setXYZ(id,side*vertices[n+3]/32767,vertices[n+4]/32767,vertices[n+5]/32767);
      uv.setXY(id,vertices[n+6]/32767,1-vertices[n+7]/32767);
      bind(id,side);
    }
  }
  // Both boots, including studs, now share one existing material group.
  const next=new Uint16Array(index.length);
  let count=0;
  for(const group of g.groups){
    const start=count;
    if(group.materialIndex===BOOTS){
      for(let j=0;j<triangles.length;j+=3){
        const a=body+triangles[j],b=body+triangles[j+1],c=body+triangles[j+2];
        next[count++]=a;next[count++]=c;next[count++]=b;
        next[count++]=a+perFoot;next[count++]=b+perFoot;next[count++]=c+perFoot;
      }
    }else{
      for(let j=group.start;j<group.start+group.count;j+=3){
        const a=index[j],b=index[j+1],c=index[j+2];
        if(removed[a]!==removed[b]||removed[a]!==removed[c])throw Error('Boot seam crosses a body triangle');
        if(removed[a])continue;
        next[count++]=remap[a];next[count++]=remap[b];next[count++]=remap[c];
      }
    }
    group.start=start;group.count=count-start;
  }
  if(count>index.length||count%3)throw Error('Invalid boot triangle budget');
  g.setIndex(new BufferAttribute(next.subarray(0,count),1));
}

export const playerXBoots:FootballFootwear={
  fit,
  material(r){
    const fallback=r.canvasMap(1,1,ctx=>{ctx.fillStyle='#eeeae2';ctx.fillRect(0,0,1,1);});
    const map=r.imageMap('/football/players/playerx-boots.jpg',fallback.canvas);
    return r.standard('#ffffff',{map,roughness:.55});
  }
};
