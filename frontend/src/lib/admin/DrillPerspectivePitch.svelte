<script lang="ts">
 import type {ObjectKind,Position} from './drill-animation.ts';
 import {projectPitch,pitchLine,groundCircle,cameraObjects,type TacticalCamera,type Point3} from './drill-perspective.ts';
 let {positions,objects,camera}:{positions:Position[];objects:ObjectKind[];camera:TacticalCamera}=$props();
 const colors:Record<ObjectKind,string>={player:'#f9c537',opponent:'#ef7070',keeper:'#55d8ee',ball:'#fff',cone:'#ff983a',mannequin:'#ad94ed',goal:'#ddd'};
 const ground=(x:number,y:number):Point3=>({x,y,z:0});
 const rectangle=(l:number,t:number,r:number,b:number)=>[ground(l,t),ground(r,t),ground(r,b),ground(l,b),ground(l,t)];
 const sorted=$derived(cameraObjects(positions,camera));
 function goal(p:Position){
  const a={x:p.x,y:p.y-5,z:0},b={x:p.x,y:p.y+5,z:0},c={...b,z:2.4},d={...a,z:2.4};
  return [a,d,c,b];
 }
</script>
<svg viewBox="0 0 600 400" aria-label="Τρισδιάστατη προβολή γηπέδου" role="img" data-testid="drill-perspective-pitch">
 <rect width="600" height="400" fill="#192d23"/>
 <polygon points={pitchLine(rectangle(0,0,100,100),camera)} fill="#287748" stroke="#dbe8d6" stroke-width="1.5"/>
 {#each [0,20,40,60,80] as stripe}
  <polygon points={pitchLine(rectangle(stripe,0,stripe+10,100),camera)} fill="#ffffff" opacity=".045"/>
 {/each}
 <g fill="none" stroke="#e9f2d5" stroke-width="1.5" opacity=".85">
  <polyline points={pitchLine([ground(50,0),ground(50,100)],camera)}/>
  <polyline points={pitchLine(groundCircle(50,50,9),camera)}/>
  <polyline points={pitchLine(rectangle(0,25,15,75),camera)}/>
  <polyline points={pitchLine(rectangle(85,25,100,75),camera)}/>
  <polyline points={pitchLine(rectangle(0,38,5,62),camera)}/>
  <polyline points={pitchLine(rectangle(95,38,100,62),camera)}/>
 </g>
 {#each sorted as item (item.index)}
  {@const k=objects[item.index]}
  {@const g=item.ground}
  {@const p=item.position}
  {@const top=projectPitch({...p,z:k==='mannequin'?1.8:1.55},camera)}
  {@const head=projectPitch({...p,z:1.8},camera)}
  <ellipse cx={g.x} cy={g.y+1} rx={10*g.scale} ry={4*g.scale} fill="#101a13" opacity=".45"/>
  {#if k==='ball'}
   {@const ball=projectPitch({...p,z:.15},camera)}
   <circle cx={ball.x} cy={ball.y} r={5*g.scale} fill="#fff" stroke="#333"/>
  {:else if k==='cone'}
   {@const tip=projectPitch({...p,z:.65},camera)}
   <path d={'M '+(g.x-7*g.scale)+' '+g.y+' L '+tip.x+' '+tip.y+' L '+(g.x+7*g.scale)+' '+g.y+' Z'} fill={colors[k]} stroke="#252525" stroke-width="1"/>
  {:else if k==='goal'}
   <polyline points={pitchLine(goal(p),camera)} fill="none" stroke="#f0f0f0" stroke-width="2.5" stroke-linejoin="round"/>
  {:else}
   <line x1={g.x-3*g.scale} y1={g.y} x2={top.x-3*g.scale} y2={top.y+8*g.scale} stroke="#20252a" stroke-width={5*g.scale} stroke-linecap="round"/>
   <line x1={g.x+3*g.scale} y1={g.y} x2={top.x+3*g.scale} y2={top.y+8*g.scale} stroke="#20252a" stroke-width={5*g.scale} stroke-linecap="round"/>
   <rect x={top.x-8*g.scale} y={top.y} width={16*g.scale} height={14*g.scale} rx={3*g.scale} fill={colors[k]} stroke="#252525" stroke-width=".7"/>
   <circle cx={head.x} cy={head.y-3*g.scale} r={5*g.scale} fill={k==='mannequin'?colors[k]:'#e7b891'} stroke="#252525" stroke-width=".7"/>
   {#if k!=='mannequin'}<text x={top.x} y={top.y+10*g.scale} text-anchor="middle" font-size={9*g.scale} font-weight="bold" fill="#171717">{item.index+1}</text>{/if}
  {/if}
 {/each}
</svg>
<style>svg{display:block;width:100%;height:auto;aspect-ratio:3/2;border-radius:6px;overflow:hidden}</style>
