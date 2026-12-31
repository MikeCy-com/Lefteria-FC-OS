<script lang="ts">
  import {onMount,tick} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import {positions,roles,isPosition,type Position} from './studio-positions.ts';
  import type {components} from '../api/schema';
  let {session,onExpired}:{session:string;onExpired:()=>void}=$props();
  type Assignment=components['schemas']['StudioAssignment'];
  let info=$state.raw<Assignment|null>(null),busy=$state(false),message=$state(''),copied=$state(false);
  let selected=$state<Position|null>(null),now=$state(Date.now()),request:AbortController|undefined;
  let section:HTMLElement,heading:HTMLHeadingElement;
  let positionControl:HTMLSelectElement|undefined,issueControl:HTMLButtonElement|undefined;
  let copyControl:HTMLButtonElement|undefined,refreshControl:HTMLButtonElement|undefined;
  const seconds=$derived(info?.expires_at?Math.max(0,Math.ceil((Date.parse(info.expires_at)-now)/1000)):0);
  const title=$derived(selected?positions[selected]:'Η θέση μου');
  const date=new Intl.DateTimeFormat('el-GR',{day:'numeric',month:'short',timeZone:'UTC'});
  // A new read deliberately clears the previous assignment and any code.
  // Move focus before removing a focused control, without retaining its data.
  function holdFocus(){
    const active=document.activeElement;
    if(!section?.contains(active)||!heading?.isConnected||document.hidden)return false;
    heading.focus({preventScroll:true});
    return document.activeElement===heading;
  }
  function restoreFocus(target:'position'|'code'|'refresh',current:()=>boolean){
    void tick().then(()=>{
      if(!current()||document.hidden||document.activeElement!==heading)return;
      const next=target==='position'?positionControl:target==='code'?(copyControl??issueControl):refreshControl;
      (next?.isConnected?next:refreshControl)?.focus({preventScroll:true});
    });
  }
  function clear(){request?.abort();request=undefined;info=null;copied=false;message='';selected=null;busy=false;}
  async function load(role:Position|null=null,issue=false){
    if(busy||document.hidden)return;
    const previous=info;
    if(issue&&(!role||!previous?.version||role!==previous.position))return;
    const focus=holdFocus();
    const target=issue?'code':role?'position':'refresh';
    clear();busy=true;
    const control=new AbortController();request=control;
    try{
      const api=createApiClient({baseUrl:location.origin});
      const {response,data}=await api.POST('/api/playerx/reading/assignment',{credentials:'omit',
        headers:{Authorization:'Bearer '+session},cache:'no-store',redirect:'error',
        signal:AbortSignal.any([control.signal,AbortSignal.timeout(15000)]),
        body:{position:role,version:issue?previous!.version:null}});
      if(control.signal.aborted)return;
      if(response.status===401){onExpired();return;}
      if(response.status===403){message='Η άσκηση ή η πρόσβασή σου άλλαξε. Έλεγξε ξανά τη θέση σου.';return;}
      if(!response.ok||!data||typeof data.fixed_position!=='boolean'||(role&&role!==data.position)||
        (data.position!==null&&!isPosition(data.position))||(data.fixed_position&&!data.position)||
        new Date(data.week_start).getUTCDay()!==1||!!data.code!==issue||
        (data.version!==null&&(!data.title||!data.objective||!data.position||!Number.isSafeInteger(data.version)||
          Number(data.version)<1||![5,7,9,11].includes(Number(data.size))))||
        issue&&(data.version!==previous?.version||data.week_start!==previous.week_start||
          !/^[0-9A-F]{16}$/.test(data.code??'')||!data.expires_at||!Number.isFinite(Date.parse(data.expires_at))))throw Error();
      selected=data.position;info=data;now=Date.now();
    }catch{if(!control.signal.aborted)message='Η εβδομάδα δεν φορτώθηκε. Έλεγξε τη σύνδεσή σου.';}
    finally{
      if(!control.signal.aborted){
        busy=false;
        if(focus)restoreFocus(target,()=>request===control&&!control.signal.aborted);
      }
    }
  }
  async function copy(){
    const code=info?.code;if(!code||!seconds)return;
    try{await navigator.clipboard.writeText(code);if(info?.code===code)copied=true;}
    catch{if(info?.code===code)message='Επίλεξε τον κωδικό και αντέγραψέ τον.';}
  }
  onMount(()=>{
    const sync=()=>document.hidden?clear():void load();
    const timer=setInterval(()=>{
      const stamp=Date.now();
      if(info?.code&&Date.parse(info.expires_at!)<=stamp){
        const focus=document.activeElement===copyControl&&holdFocus();
        const current=request;
        info={...info,code:null,expires_at:null};copied=false;message='Ο κωδικός έληξε. Ζήτησε νέο κωδικό.';
        if(focus)restoreFocus('code',()=>request===current&&!!info&&!info.code);
      }
      now=stamp;
    },1000);
    document.addEventListener('visibilitychange',sync);window.addEventListener('pagehide',clear);
    void load();
    return ()=>{clear();clearInterval(timer);document.removeEventListener('visibilitychange',sync);window.removeEventListener('pagehide',clear);};
  });
</script>
<section class="weekly3d" bind:this={section} aria-busy={busy}>
  <header><span>PLAYERX · UNITY</span>
    {#if info}<span>{date.format(new Date(info.week_start))} – {date.format(new Date(Date.parse(info.week_start)+6*86400000))}</span>{/if}
  </header>
  <h2 bind:this={heading} tabindex="-1">Η άσκηση της εβδομάδας</h2>
  {#if busy}<p role="status">Ελέγχουμε το πρόγραμμά σου…</p>{/if}
  {#if message}<p role="alert">{message}</p>{/if}
  {#if info}
    {#if !info.fixed_position}
      <label>Διάλεξε θέση<select bind:this={positionControl} value={selected??''} onchange={e=>{const role=e.currentTarget.value;if(isPosition(role))void load(role);}}>
        <option value="" disabled>Επίλεξε θέση</option>{#each roles as role}<option value={role}>{positions[role]}</option>{/each}
      </select></label>
    {/if}
    {#if selected}
      <article>
        <strong>{title}{info.size?' · '+info.size+'v'+info.size:''}</strong>
        {#if info.version}
          <h3>{info.title}</h3><p>{info.objective}</p>
          {#if info.code&&seconds}
            <p>Μία χρήση · {Math.floor(seconds/60)}:{String(seconds%60).padStart(2,'0')}</p>
            <code>{info.code.match(/.{4}/g)?.join(' ')}</code>
            <button bind:this={copyControl} onclick={copy}>{copied?'Αντιγράφηκε':'Αντιγραφή κωδικού'}</button>
            <p>Άνοιξε τον προσομοιωτή PlayerX, διάλεξε την άσκηση εβδομάδας και επικόλλησε τον κωδικό. Κράτησέ τον μόνο για σένα.</p>
          {:else}
            <button bind:this={issueControl} onclick={()=>load(selected,true)}>Κωδικός για Unity →</button>
            <p>Θα χρειαστείς τον προσομοιωτή PlayerX. Ο κωδικός ισχύει για μία χρήση και έως πέντε λεπτά.</p>
          {/if}
        {:else}<p>Η σχολή δεν έχει προγραμματίσει άσκηση για τη θέση σου αυτή την εβδομάδα.</p>{/if}
      </article>
    {/if}
  {/if}
  {#if !busy}<button class="quiet" bind:this={refreshControl} onclick={()=>load()}>Ανανέωση</button>{/if}
</section>
<style>
  .weekly3d{max-width:660px;padding:12px;margin:12px auto;color:#f5fbf4;font:1rem/1.55 var(--lf-body,system-ui);overflow-wrap:anywhere}
  header{display:flex;justify-content:space-between;gap:12px;flex-wrap:wrap;font-size:.86rem}
  header,strong{font-weight:750;color:var(--playerx-green,#50ff19)}
  article{background:linear-gradient(145deg,#192817,#0e1210);border:1px solid #334333;border-radius:20px;padding:clamp(16px,4vw,27px);margin:16px 0}
  h2,h3{font-weight:800;line-height:1.16;margin:12px 0 20px;font-size:clamp(1.45rem,5vw,2.1rem)}p{color:#c6d1c5}
  button,select{display:block;width:100%;padding:13px;border:1px solid transparent;border-radius:12px;min-height:48px;
    background:var(--playerx-green,#50ff19);color:black;cursor:pointer;font:700 1rem/1.4 var(--lf-body,system-ui)}
  .quiet,select{background:#121712;border-color:#516151;color:white}select{margin-top:7px}
  code{display:block;text-align:center;user-select:all;letter-spacing:.03em;background:#040805;padding:12px 4px;margin:8px 0 16px;
    color:white;font:700 clamp(14px,4.2vw,24px)/1.6 monospace}
  :focus-visible{outline:2px solid white;outline-offset:3px}
</style>

