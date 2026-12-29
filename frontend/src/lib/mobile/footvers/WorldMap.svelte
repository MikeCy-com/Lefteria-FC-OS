<script lang="ts">
  import type {Business,Presence} from './world';
  import {category} from './world';
  import Arena from './Arena.svelte';
  import MobileIcon from '../components/MobileIcon.svelte';
  let {venues,peers,select,pick,me,sharing=false}:{
    venues:Business[];peers:Presence[];select:(id:string)=>void;sharing?:boolean;
    pick?:(lat:number,lon:number)=>void;me?:{latitude:number;longitude:number}|null
  }=$props();
  // Coordinates use Web Mercator. Only public venues can auto-centre an
  // optional street layer. A device fix or friend's position never selects tiles.
  const limit=85.05112878;
  const px=(lon:number)=>(lon+180)/360;
  const py=(lat:number)=>(1-Math.asinh(Math.tan(Math.max(-limit,Math.min(limit,lat))*Math.PI/180))/Math.PI)/2;
  const latOf=(y:number)=>Math.atan(Math.sinh(Math.PI*(1-2*y)))*180/Math.PI;
  const wrap=(v:number)=>v-Math.floor(v);
  let width=$state(0),height=$state(0),publicX=$state(px(33.042)),publicY=$state(py(34.684)),z=$state(13);
  // Only a lease ID may outlive a render. Never copy a friend's coordinates
  // into the draggable viewport, a drag snapshot or a street-tile request.
  let tracking=$state('');
  const focus=$derived(tracking ? peers.find(p=>p.id===tracking) : undefined);
  const x=$derived(focus ? px(Number(focus.longitude)) : publicX);
  const y=$derived(focus ? py(Number(focus.latitude)) : publicY);
  let streets=$state(false),failed=$state(false),first=$state(true);
  let marker=$state<{lat:number;lon:number}|null>(null);
  const scale=$derived(256*2**z);
  const meters=$derived(40075016.69*Math.cos(latOf(y)*Math.PI/180)/scale*92);
  // Project only this frame's marker DOM onto the ground plane. The imaginary
  // stadium receives no coordinates. Venue picking and street tiles stay flat.
  let flat=$state(false),unsupported=$state(false);
  const tilted=$derived(!pick && !streets && !flat && !unsupported);
  const focal=$derived(Math.max(1,height/(2*Math.tan(27*Math.PI/180))));
  const angle=Math.SQRT1_2;
  const depth=(lat:number)=>(py(lat)-y)*scale;
  const ratio=(lat:number)=>tilted ? 1-depth(lat)*angle/focal : 1;
  const left=(lon:number,lat:number)=>width/2+(wrap(px(lon)-x+.5)-.5)*scale/ratio(lat);
  const top=(lat:number)=>height/2+depth(lat)*(tilted?angle:1)/ratio(lat);
  const visible=(lon:number,lat:number)=>ratio(lat)>0 && left(lon,lat)>0 && left(lon,lat)<width && top(lat)>0 && top(lat)<height;
  function ground(e:PointerEvent) {
    if(!tilted)return {x:e.clientX,y:e.clientY};
    const box=(e.currentTarget as HTMLElement).getBoundingClientRect();
    const dy=e.clientY-box.top-height/2, perspective=1+dy/focal;
    return {x:(e.clientX-box.left-width/2)/perspective,y:dy/(angle*perspective)};
  }
  const tiles=$derived.by(()=>{
    if(sharing || !streets || tracking || failed || !width || !height) return [];
    const startX=x*scale-width/2,startY=y*scale-height/2,n=2**z;
    const items=[];
    for(let i=Math.floor(startX/256);i<=Math.floor((startX+width)/256);i++)
      for(let j=Math.max(0,Math.floor(startY/256));j<=Math.min(n-1,Math.floor((startY+height)/256));j++)
        items.push({id:i+'-'+j,src:'https://tile.openstreetmap.org/'+z+'/'+((i%n+n)%n)+'/'+j+'.png',left:i*256-startX,top:j*256-startY});
    return items;
  });
  $effect(()=>{
    if(first && venues.length && !pick) focusVenue(venues[0]);
    if(tracking && !focus)tracking='';
    if(sharing)streets=false;
  });
  export function focusVenue(b:Business) {
    drag=null;tracking='';first=false;publicX=px(Number(b.longitude));publicY=py(Number(b.latitude));z=15;
  }
  export function focusFriend(p:Presence) {
    // A private centre is never passed to a tile provider.
    if(!peers.some(row=>row.id===p.id))return;
    drag=null;streets=false;first=false;tracking=p.id;z=15;
  }
  function toggleStreets(){
    // A modal browser prompt can block the timers that must expire a marker.
    if(sharing)return;
    if(streets){streets=false;return;}
    if(!confirm('Για την προβολή δρόμων το OpenStreetMap θα λάβει τη διεύθυνση IP σου και την περιοχή του χάρτη που βλέπεις. Συνέχεια;'))return;
    if(venues.length&&!pick) focusVenue(venues[0]);
    else { drag=null;tracking='';publicX=px(33.042);publicY=py(34.684);z=13;first=false; }
    failed=false;streets=true;
  }
  let drag:{id:number;x:number;y:number;cx:number;cy:number}|null=null;
  function down(e:PointerEvent & {currentTarget:HTMLButtonElement}){
    if (!e.isPrimary)return;
    if(tracking){tracking='';return;}
    first=false;drag={id:e.pointerId,...ground(e),cx:publicX,cy:publicY};e.currentTarget.setPointerCapture(e.pointerId);
  }
  function move(e:PointerEvent){
    if(drag?.id!==e.pointerId)return;
    const point=ground(e);
    publicX=wrap(drag.cx-(point.x-drag.x)/scale);
    publicY=Math.min(1,Math.max(0,drag.cy-(point.y-drag.y)/scale));
  }
  function place(lat:number,lon:number){
    marker={lat,lon};pick?.(Number(lat.toFixed(5)),Number(lon.toFixed(5)));
  }
  function up(e:PointerEvent & {currentTarget:HTMLButtonElement}){
    if(drag?.id!==e.pointerId)return;
    if(pick && Math.hypot(e.clientX-drag.x,e.clientY-drag.y)<6){
      const box=e.currentTarget.getBoundingClientRect();
      place(latOf(y+(e.clientY-box.top-height/2)/scale),wrap(x+(e.clientX-box.left-width/2)/scale)*360-180);
    }
    drag=null;
  }
  function key(e:KeyboardEvent){
    if(tracking && e.key.startsWith('Arrow')){tracking='';e.preventDefault();return;}
    const step=80/scale;
    if(e.key==='ArrowLeft')publicX=wrap(publicX-step);
    else if(e.key==='ArrowRight')publicX=wrap(publicX+step);
    else if(e.key==='ArrowUp')publicY=Math.max(0,publicY-step);
    else if(e.key==='ArrowDown')publicY=Math.min(1,publicY+step);
    else if((e.key==='Enter'||e.key===' ')&&pick)place(latOf(y),x*360-180);
    else return;
    first=false;e.preventDefault();
  }
</script>

<div class="map" class:tilted bind:clientWidth={width} bind:clientHeight={height}>
  {#if tilted}
    <Arena backdrop unavailable={()=>{drag=null;unsupported=true;}}/>
    <div aria-hidden="true" class="plane" style:transform={'perspective('+focal+'px) rotateX(45deg)'}
      style:background-position={(-x*scale+width*1.5)+'px '+(-y*scale+height*1.5)+'px'}></div>
  {/if}
  <button type="button" class="grid" aria-label={pick?'Επίλεξε σημείο με πάτημα ή βέλη και Enter':'Χάρτης FootVers. Μετακίνηση με βέλη ή σύρσιμο. Enter για μεγέθυνση.'}
    onpointerdown={down} onpointermove={move} onpointerup={up} onpointercancel={()=>drag=null} onkeydown={key}
    onclick={e=>{if(e.detail===0&&!pick)z=Math.min(18,z+1);}}
    style:background-position={(-x*scale+width/2)+'px '+(-y*scale+height/2)+'px'}></button>
  {#each tiles as tile (tile.id)}
    <img alt="" referrerpolicy="origin" draggable="false" width="256" height="256" src={tile.src}
      style:left={tile.left+'px'} style:top={tile.top+'px'} onerror={()=>failed=true}/>
  {/each}
  <div class="compass" aria-hidden="true">↑ Β</div>
  {#each venues as b (b.id)}
    {#if visible(Number(b.longitude),Number(b.latitude))}
      <button type="button" class="pin venue" style:left={left(Number(b.longitude),Number(b.latitude))+'px'} style:top={top(Number(b.latitude))+'px'}
        aria-label={b.name+' · '+category(b.category)+' · Χορηγούμενο'} onclick={()=>select(b.id)}>
        <MobileIcon name="star" size={16}/> <span>{b.name}<small>Χορηγούμενο</small></span>
      </button>
    {/if}
  {/each}
  {#if me && visible(me.longitude,me.latitude)}
    <div class="pin self" style:left={left(me.longitude,me.latitude)+'px'} style:top={top(me.latitude)+'px'}>Εσύ</div>
  {/if}
  {#each peers as p (p.id)}
    {#if visible(Number(p.longitude),Number(p.latitude))}
      <div class="pin peer" style:left={left(Number(p.longitude),Number(p.latitude))+'px'} style:top={top(Number(p.latitude))+'px'}>
        <MobileIcon name="user" size={16}/>{p.display_name}
        {#if p.speed_kph!=null}<small>{Math.round(Number(p.speed_kph))} χλμ/ώρα</small>{/if}
      </div>
    {/if}
  {/each}
  {#if marker}<div class="pin picked" style:left={left(marker.lon,marker.lat)+'px'} style:top={top(marker.lat)+'px'}>●</div>{/if}
  {#if pick}<span class="cross" aria-hidden="true">+</span>{/if}
  <div class="zoom">
    <button type="button" aria-label="Μεγέθυνση" disabled={z>=18} onclick={()=>z++}>+</button>
    <button type="button" aria-label="Σμίκρυνση" disabled={z<=3} onclick={()=>z--}>−</button>
  </div>
  {#if tilted}<div class="scene-label">3D · Εικονικό φόντο</div>{:else}<div class="scale">{meters>1000?(meters/1000).toFixed(1)+' χλμ':Math.round(meters)+' μ'}</div>{/if}
  {#if streets&&!failed}
    <a class="source" href="https://www.openstreetmap.org/copyright" rel="noreferrer">© OpenStreetMap contributors</a>
  {/if}
</div>
<div class="map-actions">
  {#if !pick && !streets && !unsupported}
    <button class="secondary" type="button" onclick={()=>{drag=null;flat=!flat;}}>{tilted?'Χάρτης 2D':'Προβολή 3D'}</button>
  {:else if unsupported && !streets}<small role="status">Η συσκευή εμφανίζει τον χάρτη σε 2D.</small>{/if}
  {#if sharing}<small>Η προβολή δρόμων απενεργοποιείται όσο μοιράζεσαι τη θέση σου.</small>
  {:else}<button type="button" class="secondary" onclick={toggleStreets}>{streets?'Απόκρυψη δρόμων':'Εμφάνιση δρόμων'}</button>{/if}
  {#if pick}<button type="button" class="secondary" onclick={()=>place(latOf(y),x*360-180)}>Επιλογή κέντρου</button>{/if}
  {#if focus}<button type="button" class="secondary" onclick={()=>tracking=''}>Επιστροφή στους χώρους</button>
  {:else}<small>{latOf(publicY).toFixed(4)}° · {(publicX*360-180).toFixed(4)}°</small>{/if}
</div>
{#if failed&&streets}<p role="status">Οι δρόμοι δεν είναι διαθέσιμοι. Τα σημεία παραμένουν στον χάρτη.</p>{/if}
<style>
  .map{height:clamp(19rem,50dvh,38rem);border-radius:1rem;position:relative;overflow:hidden;isolation:isolate;touch-action:none;user-select:none;cursor:grab;
    background:radial-gradient(ellipse at center,var(--lf-accent-wash),transparent 75%),var(--lf-surface);border:1px solid var(--lf-line)}
  .map:active{cursor:grabbing}.grid{position:absolute;inset:0;width:100%;height:100%;border:0;cursor:grab;background-color:transparent;background-size:64px 64px;
    background-image:linear-gradient(to right,var(--lf-line) 1px,transparent 1px),linear-gradient(to bottom,var(--lf-line) 1px,transparent 1px)}
  .tilted .grid{background:linear-gradient(to bottom,#0004,#0002,#0006)}
  .plane{position:absolute;inset:-100%;pointer-events:none;background-size:64px 64px;
    background-image:linear-gradient(to right,#ffffff30 1px,transparent 1px),linear-gradient(to bottom,#ffffff30 1px,transparent 1px)}
  .scene-label{position:absolute;bottom:.6rem;left:.6rem;background:var(--lf-bg);color:var(--lf-text);font-size:.77rem;padding:.4rem .6rem;border-radius:.5rem;pointer-events:none}
  .tilted .pin{box-shadow:0 6px 16px #000b}
  .grid:focus-visible{z-index:1;outline:2px solid var(--lf-accent);outline-offset:-3px;background-image:none}
  .map img{position:absolute;max-width:none;pointer-events:none;filter:invert(.91) hue-rotate(178deg) saturate(.35)}
  .pin{position:absolute;transform:translate(-50%,-50%);border-radius:1.5rem;display:flex;align-items:center;gap:.4rem;
    box-shadow:0 3px 14px #0006;font-size:.8rem;max-width:min(48%,12rem);font-weight:700;overflow-wrap:anywhere;line-height:1.2;padding:.5rem .75rem;z-index:2}
  .pin small{display:block;font-weight:500}.pin span{overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
  .venue,.picked{color:var(--lf-on-accent);background:var(--lf-accent);border:0}.venue{cursor:pointer;min-height:44px}
  .peer,.self{background:var(--lf-text);color:var(--lf-bg);border:2px solid var(--lf-accent);pointer-events:none;flex-wrap:wrap}
  .self{background:var(--lf-bg);color:var(--lf-text)}
  @media(prefers-reduced-motion:no-preference){.peer,.self{transition:top .65s linear,left .65s linear}}
  .compass,.zoom,.source,.scale{position:absolute;z-index:3;background:var(--lf-bg);color:var(--lf-text);font-size:.77rem;padding:.3rem .6rem;border-radius:.5rem}
  .compass{top:.75rem;left:.75rem}.zoom{top:.75rem;right:.75rem;display:grid;padding:0}
  .zoom button{font:500 1.5rem/1 var(--lf-body);background:none;border:none;color:inherit;width:44px;height:44px;cursor:pointer}
  .zoom button:disabled{opacity:.5}.source{right:.5rem;bottom:.5rem;font:500 .68rem var(--lf-body);text-decoration:underline}
  .scale{bottom:.5rem;left:.5rem;width:92px;box-sizing:border-box;text-align:center;border-bottom:2px solid var(--lf-text);border-radius:0}
  .map-actions{display:flex;align-items:center;gap:.5rem;flex-wrap:wrap;margin:.6rem 0}.map-actions small{color:var(--lf-muted);margin-left:auto}
  .cross{position:absolute;top:50%;left:50%;transform:translate(-50%,-50%);pointer-events:none;color:var(--lf-accent);text-shadow:0 0 3px black;font-size:1.8rem}
</style>
