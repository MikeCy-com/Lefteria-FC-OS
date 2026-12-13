<script lang="ts">
  import {onMount,tick} from 'svelte';
  import MobileIcon from './MobileIcon.svelte';
  import {nextEducationalGoal} from '../training-educational-celebrations.ts';
  import MobileEducationalSharePanel from './MobileEducationalSharePanel.svelte';
  import type {ShareCapability} from '../training-achievement-browser-share.ts';
  import type {MobileAuthController} from '../controller.ts';
  import {educationalCatalog,type EducationalAchievements,type EducationCode} from '../training-achievements.ts';
  let {controller,onClose,initialCode}:{controller:MobileAuthController;onClose:()=>void;initialCode?:EducationCode}=$props();
  let collection=$state<EducationalAchievements|null>(null),busy=$state(true),selected=$state<EducationCode|null>(null);
  let sharing=$state<ShareCapability|null>(null),shareCode=$state<EducationCode|null>(null);
  let alive=false,epoch=0,session:ReturnType<MobileAuthController['educationalAchievementSession']>=null;
  const detail=$derived(educationalCatalog.find(x=>x.code===selected));
  const selectedBadge=$derived(collection?.items.find(x=>x.code===selected));
  const earned=$derived(collection?.items.filter(item=>item.earned).length??0);
  const next=$derived(collection?nextEducationalGoal(collection):null);
  const detailId=$props.id();
  let grid=$state<HTMLDivElement>(),heading=$state<HTMLHeadingElement>();
  async function focusBadge(id:number){
    await tick();
    if(alive&&epoch===id&&!hidden()&&session?.isCurrent()&&heading?.isConnected){
      heading.focus({preventScroll:true});
      heading.scrollIntoView({block:'center'});
    }
  }
  function selectBadge(code:EducationCode){
    if(busy||hidden()||!session?.isCurrent()||!collection?.items.some(item=>item.code===code))return;
    closeShare();selected=selected===code?null:code;
    if(selected)void focusBadge(epoch);
  }
  async function returnToCollection(){
    const button=grid?.querySelector<HTMLButtonElement>('button[aria-pressed=true]');
    const id=epoch;
    closeShare();selected=null;
    await tick();
    if(alive&&epoch===id&&!hidden()&&session?.isCurrent()&&button?.isConnected)button.focus();
  }
  function hidden():boolean{return document.visibilityState==='hidden';}
  function closeShare(){shareCode=null;sharing=null;}
  function clear(){epoch++;closeShare();collection=null;selected=null;busy=false;}
  function openShare(code:EducationCode){
    if(!collection?.items.some(x=>x.code===code&&x.earned)||!session?.isCurrent())return;
    const capability=controller.educationalShareSession();
    if(capability?.isCurrent()){sharing=capability;shareCode=code;}
  }
  async function refresh(focusInitial=false){
    const capability=session,previous=selected;
    clear();const id=epoch;
    if(!alive||hidden()||!capability?.isCurrent())return;
    busy=true;
    try{
      const data=await capability.read();
      if(alive&&id===epoch&&!hidden()&&capability.isCurrent()){
        collection=data;selected=data?previous:null;
        if(focusInitial&&selected&&document.activeElement===document.body)void focusBadge(id);
      }
    }catch{if(alive&&id===epoch)collection=null;}
    finally{if(alive&&id===epoch)busy=false;}
  }
  function focus(){if(!busy&&!shareCode&&document.visibilityState!=='hidden')void refresh();}
  function visibility(){if(document.visibilityState==='hidden')clear();else void refresh();}
  onMount(()=>{
    alive=true;selected=initialCode??null;session=controller.educationalAchievementSession();void refresh(true);
    const unsubscribe=controller.subscribe(()=>{if(alive&&session&&!session.isCurrent())clear();});
    window.addEventListener('focus',focus);document.addEventListener('visibilitychange',visibility);
    const interval=window.setInterval(focus,30000);
    return()=>{alive=false;clear();session=null;unsubscribe();window.removeEventListener('focus',focus);
      document.removeEventListener('visibilitychange',visibility);window.clearInterval(interval);};
  });
</script>
<section class="educational" data-testid="training-achievements" aria-busy={busy}>
  <header>
    <div><p class="kicker">TRAINING HUB · ΨΗΦΙΑΚΗ ΜΑΘΗΣΗ</p>
      <h2>Τα εκπαιδευτικά μου επιτεύγματα</h2></div>
    <button type="button" class="action" onclick={onClose}><MobileIcon name="back" size={16}/>Πίσω στο Training Hub</button>
  </header>
  <p>Δες τι έχεις κερδίσει στα μαθήματα και στο Football IQ. Επίλεξε επίτευγμα για οδηγίες.</p>
  {#if busy}<p role="status">Επαλήθευση επιτευγμάτων…</p>
  {:else if collection}
    <div class="badges" bind:this={grid}>
      <div class="summary">
        <p data-testid="training-achievements-count"><strong>{earned} / {educationalCatalog.length}</strong> επιτεύγματα</p>
        <div class="segments" aria-hidden="true">
          {#each educationalCatalog as item,i (item.code)}<span class:filled={i<earned}></span>{/each}
        </div>
        {#if next}
          <span>Επόμενος στόχος</span>
          <strong>{next.title}</strong>
        {:else}
          <strong>Ολοκλήρωσες τη συλλογή!</strong>
        {/if}
      </div>
      {#each collection.items as badge,i (badge.code)}
        {@const meta=educationalCatalog[i]}
        <button type="button" class:earned={badge.earned} data-testid={'educational-badge-'+badge.code}
          aria-pressed={selected===badge.code} aria-controls={selected===badge.code?detailId:undefined}
          onclick={()=>selectBadge(badge.code)}>
          <svg class:locked={!badge.earned} width="68" height="68" viewBox="0 0 64 64" aria-hidden="true">
            <path d="M32 3 55 15v31L32 61 9 46V15Z" fill="#22252b" stroke="currentColor" stroke-width="2"/>
            <g stroke="currentColor" stroke-width="2.6" fill="none" stroke-linecap="round" stroke-linejoin="round">
            {#if meta.icon==='book'}<path d="M17 20q10-3 15 3 5-6 15-3v24q-10-3-15 3-5-6-15-3Zm15 3v24"/>
            {:else if meta.icon==='check'}<rect x="20" y="16" width="24" height="34" rx="3"/><path d="m25 33 5 5 9-11M26 16v-3h12v3"/>
            {:else if meta.icon==='calendar'}<rect x="17" y="20" width="30" height="29" rx="3"/><path d="M17 28h30M24 15v10m16-10v10m-15 12 5 5 9-9"/>
            {:else if meta.icon==='scholar'}<path d="m15 25 17-9 17 9-17 9Zm9 5v13q8 6 16 0V30m9-5v17"/>
            {:else if meta.icon==='ball'}<circle cx="32" cy="32" r="15"/><path d="m32 25 7 5-3 8h-8l-3-8Zm0 0v-8m7 13 7-3m-10 11 5 7m-13-7-5 7m2-15-7-3"/>
            {:else if meta.icon==='compass'}<circle cx="32" cy="32" r="15"/><path d="m38 23-5 13-9 5 5-13Z"/>
            {:else}<circle cx="32" cy="27" r="13"/><path d="m23 37-3 14 12-5 12 5-3-14m-9-17 2 5 5 .5-4 3 1 5-4-3-4 3 1-5-4-3 5-.5Z"/>{/if}
            </g>
          </svg>
          <span class="label">
            <strong>{meta.title}</strong>
            <span class="state">{badge.earned?'Ξεκλειδώθηκε':'Κλειδωμένο'} · {badge.progress}/{badge.target}</span>
            <span class="track" aria-hidden="true"><span style:width={100*badge.progress/badge.target+'%'}></span></span>
          </span>
          <span class="indicator"><MobileIcon name={badge.earned?'check':'arrow'} size={18}/></span>
        </button>
      {/each}
    </div>
    {#if detail&&selectedBadge}
      <div class="detail" id={detailId} data-testid="educational-badge-detail">
        <div>
        <p class="kicker">{selectedBadge.earned?'ΞΕΚΛΕΙΔΩΘΗΚΕ':'ΠΡΟΟΔΟΣ'} · {selectedBadge.progress} / {selectedBadge.target}</p>
        <h3 tabindex="-1" bind:this={heading}>{detail.title}</h3><p>{detail.instruction}</p>
        <p>{selectedBadge.earned?'Το έχεις κατακτήσει!':'Συνέχισε τη μάθησή σου με τον δικό σου ρυθμό.'}</p>
        <meter min="0" max={selectedBadge.target} value={selectedBadge.progress} aria-label="Πρόοδος επιτεύγματος">{selectedBadge.progress}/{selectedBadge.target}</meter>
        </div>
        <div class="actions">
        {#if selectedBadge.earned&&controller.educationalShareSession()}
          <button type="button" class="action primary" onclick={()=>openShare(selectedBadge.code)}>Κοινοποίηση επιτεύγματος</button>
        {/if}
        <button type="button" class="action" data-testid="awards-detail-back" onclick={returnToCollection}>Πίσω στη συλλογή</button>
        </div>
      </div>
    {/if}
    {#if shareCode&&sharing}
      {#key shareCode}<MobileEducationalSharePanel capability={sharing} code={shareCode} onClose={closeShare}/>{/key}
    {/if}
  {:else}<p role="status">Τα εκπαιδευτικά επιτεύγματα δεν είναι διαθέσιμα για την τρέχουσα συνεδρία.</p>{/if}
  <button type="button" class="action" disabled={busy} onclick={()=>void refresh()}>Ανανέωση επιτευγμάτων</button>
</section>
<style>
  .educational{min-width:0;container-type:inline-size;display:grid;gap:14px;overflow-wrap:anywhere}
  header{display:flex;justify-content:space-between;align-items:center;gap:12px;flex-wrap:wrap}
  h2,h3,p{margin:0}
  h2,h3{font:700 24px/1.2 var(--lf-heading)}
  p,.state,.summary span{font:400 15px/1.4 var(--lf-body);color:var(--lf-muted)}
  .kicker{color:var(--lf-accent);font:700 13px/1.4 var(--lf-heading);letter-spacing:.06em}
  .badges{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:10px}
  .summary,.badges button{min-width:0;display:grid;gap:8px;align-items:center;padding:16px;background:var(--lf-surface);border:1px solid var(--lf-line);text-align:left}
  .summary{align-content:center;border-color:var(--lf-brand-edge);background:linear-gradient(112deg,transparent 79%,var(--lf-accent-wash) 79% 83%,transparent 83% 86%,var(--lf-accent-wash) 86% 90%,transparent 90%),var(--lf-bg)}
  .summary strong,.label strong{font:700 19px/1.15 var(--lf-heading)}
  .summary p strong{color:var(--lf-accent);font-size:30px}
  .segments{display:flex;gap:4px;margin-bottom:6px}
  .segments span{height:5px;flex:1;background:var(--lf-elevated)}
  .segments .filled,.track span{background:var(--lf-accent)}
  button{font:700 16px/1.2 var(--lf-heading);color:inherit;cursor:pointer;min-height:44px;scroll-margin-block:96px}
  button:focus-visible,h3:focus-visible{outline:2px solid var(--lf-accent);outline-offset:3px}
  .badges button{grid-template-columns:1fr auto}
  .label{display:grid;gap:5px;min-width:0;grid-column:1/-1;align-self:end}
  .state{font-size:14px}
  .track{height:4px;background:var(--lf-bg)}
  .track span{display:block;height:100%}
  .indicator{grid-area:1/2;color:var(--lf-muted)}
  .locked{color:var(--lf-muted)}
  .badges button.earned{border-color:var(--lf-brand-edge)}
  .earned svg,.earned .indicator{color:var(--lf-accent)}
  .badges button[aria-pressed=true],button:hover{background:var(--lf-accent-wash);border-color:var(--lf-accent)}
  .detail{display:grid;grid-template-columns:1fr auto;align-items:center;gap:18px;padding:18px;border:1px solid var(--lf-line);border-inline-start:3px solid var(--lf-accent);background:var(--lf-surface)}
  .detail>div{display:grid;min-width:0;gap:8px}
  meter{width:100%;height:14px;accent-color:var(--lf-accent)}
  meter::-webkit-meter-bar{background:var(--lf-bg);border-radius:0;border:none}
  meter::-webkit-meter-optimum-value{background:var(--lf-accent)}
  meter::-moz-meter-bar{background:var(--lf-accent)}
  .action{display:flex;justify-content:center;align-items:center;gap:8px;padding:10px 14px;background:var(--lf-elevated);border:1px solid var(--lf-line)}
  .action.primary{background:var(--lf-accent);color:var(--lf-on-accent)}
  .action:disabled{opacity:.55}
  .educational>.action{justify-self:start}
  @container(max-width:850px){
    .badges{grid-template-columns:repeat(2,minmax(0,1fr))}
    .summary{gap:4px}
    .summary strong{font-size:18px}
    .summary p strong{font-size:25px}
    .badges button{grid-template-columns:auto minmax(0,1fr) auto;padding:10px}
    .label{grid-column:2;align-self:center}
    .indicator{grid-area:1/3}
    .badges svg{width:46px;height:46px}
  }
  @container(max-width:620px){
    .badges,.detail{grid-template-columns:1fr;gap:8px}
    .label strong{font-size:17px}
    .summary{padding:12px}
    .badges svg{width:42px;height:42px}
  }
</style>
