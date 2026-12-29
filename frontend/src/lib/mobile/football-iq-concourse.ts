import * as THREE from 'three';
import type {FootballResources} from '../football/resources.ts';

export function paintConcourse(paint:CanvasRenderingContext2D){
    let seed=903;
    const random=()=>{seed=(Math.imul(seed,1664525)+1013904223)>>>0;return seed/4294967296;};
    function strip(x:number,y:number,w:number,h:number,colour:string){
      paint.fillStyle=colour;paint.fillRect(x,y,w,h);
    }
    strip(0,0,1536,512,'#18232b');
    const shirts=['#424d55','#859196','#e3b346','#bca469','#b8afa0','#333c42','#dee0d5','#768994'];
    // Three recessed bays, with aisles, a shaded seating area and a row
    // of glazed suites. The two outer piers meet across the repeat seam.
    for(let i=0;i<3;i++){
      const left=i*512;
      for(const row of [0,1,2,3,4,5,6,7,8,9]){
        const y=188+30*row;
        strip(left,y,512,5,'#435257');
        strip(left+8,y,35,8,'#808888');
        strip(left+8,y+9,35,3,'#bda250');
        for(let col=0;col<17;col++){
          if(random()<.13)continue;
          const x=left+60+col*26+random()*5,top=y-14-random()*9;
          const colour=shirts[Math.floor(random()*shirts.length)];
          strip(x-8,top+8,17,19,colour);
          strip(x-10,top+11,21,11,colour);
          strip(x-4,top-1,9,10,random()<.36?'#876858':'#be987e');
          strip(x-5,top-2,10,5,random()<.67?'#242122':'#604d3d');
          strip(x-8,top+17,17,10,'rgba(6,13,23,.32)');
        }
      }
      for(let j=0;j<12;j++){
        const x=left+21+40*j;
        strip(x,38,38,60,j%3===0?'#394d59':'#455965');
        strip(x,59,38,37,'#273340');
        strip(x+2,46,26,3,'#cab994');
        strip(x,37,2,61,'#94a1a1');
      }
      strip(left,98,512,44,'#141c22');
      strip(left,111,512,5,'#a68944');
      strip(left,118,512,2,'#d9b866');
      strip(left,132,512,3,'#566169');
      for(const y of [145,278,411]){
        strip(left,y,512,4,'#829092');
        for(let j=0;j<8;j++)strip(left+64*j,y,2,28,'#646f74');
      }
      strip(left,0,13,512,'#10181c');
      strip(left,0,4,512,'#59696e');
    }
    const shade=paint.createLinearGradient(0,0,0,512);
    shade.addColorStop(0,'rgba(7,15,23,.66)');
    shade.addColorStop(.24,'rgba(7,15,23,.12)');
    shade.addColorStop(.35,'rgba(7,15,23,.52)');
    shade.addColorStop(.7,'rgba(7,15,23,.18)');
    shade.addColorStop(1,'rgba(7,15,23,.72)');
    paint.fillStyle=shade;paint.fillRect(0,0,1536,512);
    strip(0,0,1536,6,'#76878a');strip(0,19,1536,5,'#465759');
}

/**
 * Distant concourse behind the open ends of the stands. All four walls face
 * the pitch, so an outside TV camera sees straight through the near side.
 * One mipmapped surface and eight triangles, with no shadows or pick targets.
 */
export function addFootballConcourse(scene:THREE.Scene,r:FootballResources,width:number,depth:number){
  const {map}=r.canvasMap(1536,512,paintConcourse);
  map.wrapS=THREE.RepeatWrapping;
  const x=width/2+12,z=depth/2+12,h=8.5;
  const positions:number[]=[],uv:number[]=[],index:number[]=[];
  for(const [a,b,c,d] of [[-x,-z,x,-z],[x,-z,x,z],[x,z,-x,z],[-x,z,-x,-z]]){
    const base=positions.length/3,repeat=Math.round(Math.hypot(a-c,b-d)/(3*h));
    positions.push(a,-.08,b,c,-.08,d,c,h,d,a,h,b);
    uv.push(0,0,repeat,0,repeat,1,0,1);
    index.push(base,base+1,base+2,base,base+2,base+3);
  }
  const geometry=r.geometry(new THREE.BufferGeometry());
  geometry.setAttribute('position',new THREE.Float32BufferAttribute(positions,3));
  geometry.setAttribute('uv',new THREE.Float32BufferAttribute(uv,2));
  geometry.setIndex(index);
  const surface=r.material(new THREE.MeshBasicMaterial({map,toneMapped:false}));
  r.mesh(geometry,surface,scene).name='Stadium concourse';
}
