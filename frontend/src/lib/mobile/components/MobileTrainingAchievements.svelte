<script lang="ts">
  import {onMount} from 'svelte';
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
  function hidden():boolean{return document.visibilityState==='hidden';}
  function closeShare(){shareCode=null;sharing=null;}
  function clear(){epoch++;closeShare();collection=null;selected=null;busy=false;}
  function openShare(code:EducationCode){
    if(!collection?.items.some(x=>x.code===code&&x.earned)||!session?.isCurrent())return;
    const capability=controller.educationalShareSession();
    if(capability?.isCurrent()){sharing=capability;shareCode=code;}
  }
  async function refresh(){
    const capability=session,previous=selected;
    clear();const id=epoch;
    if(!alive||hidden()||!capability?.isCurrent())return;
    busy=true;
    try{
      const data=await capability.read();
      if(alive&&id===epoch&&!hidden()&&capability.isCurrent()){
        collection=data;selected=data?previous:null;
      }
    }catch{if(alive&&id===epoch)collection=null;}
    finally{if(alive&&id===epoch)busy=false;}
  }
  function focus(){if(!busy&&!shareCode&&document.visibilityState!=='hidden')void refresh();}
  function visibility(){if(document.visibilityState==='hidden')clear();else void refresh();}
  onMount(()=>{
    alive=true;selected=initialCode??null;session=controller.educationalAchievementSession();void refresh();
    const unsubscribe=controller.subscribe(()=>{if(alive&&session&&!session.isCurrent())clear();});
    window.addEventListener('focus',focus);document.addEventListener('visibilitychange',visibility);
    const interval=window.setInterval(focus,30000);
    return()=>{alive=false;clear();session=null;unsubscribe();window.removeEventListener('focus',focus);
      document.removeEventListener('visibilitychange',visibility);window.clearInterval(interval);};
  });
</script>
<section class="educational" data-testid="training-achievements" aria-busy={busy}>
  <p class="kicker">TRAINING HUB · ΨΗΦΙΑΚΗ ΜΑΘΗΣΗ</p>
  <h2>Τα εκπαιδευτικά μου επιτεύγματα</h2>
  <p>Η συλλογή αφορά μόνο την ψηφιακή ποδοσφαιρική εκπαίδευση, όχι τα αγωνιστικά τρόπαια.</p>
  {#if busy}<p role="status">Επαλήθευση επιτευγμάτων…</p>
  {:else if collection}
    <p data-testid="training-achievements-count">{collection.items.filter(x=>x.earned).length} / {educationalCatalog.length} επιτεύγματα</p>
    <div class="badges">
      {#each collection.items as badge,i (badge.code)}
        {@const meta=educationalCatalog[i]}
        <button type="button" class:earned={badge.earned} data-testid={'educational-badge-'+badge.code}
          aria-pressed={selected===badge.code} onclick={()=>{closeShare();selected=selected===badge.code?null:badge.code;}}>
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
          <strong>{meta.title}</strong><span>{badge.earned?'Ξεκλειδώθηκε':'Κλειδωμένο'} · {badge.progress}/{badge.target}</span>
        </button>
      {/each}
    </div>
    {#if detail&&selectedBadge}
      <div class="detail" data-testid="educational-badge-detail">
        <h3>{detail.title}</h3><p>{detail.instruction}</p>
        <p>{selectedBadge.earned?'Το έχεις κατακτήσει!':'Συνέχισε τη μάθησή σου με τον δικό σου ρυθμό.'}</p>
        <meter min="0" max={selectedBadge.target} value={selectedBadge.progress} aria-label="Πρόοδος επιτεύγματος">{selectedBadge.progress}/{selectedBadge.target}</meter>
        {#if selectedBadge.earned&&controller.educationalShareSession()}
          <button type="button" class="action" onclick={()=>openShare(selectedBadge.code)}>Κοινοποίηση επιτεύγματος</button>
        {/if}
      </div>
    {/if}
    {#if shareCode&&sharing}
      {#key shareCode}<MobileEducationalSharePanel capability={sharing} code={shareCode} onClose={closeShare}/>{/key}
    {/if}
  {:else}<p role="status">Τα εκπαιδευτικά επιτεύγματα δεν είναι διαθέσιμα για την τρέχουσα συνεδρία.</p>{/if}
  <button type="button" class="action" disabled={busy} onclick={()=>void refresh()}>Ανανέωση επιτευγμάτων</button>
  <button type="button" class="action" onclick={onClose}>Πίσω στο Training Hub</button>
</section>
<style>
  .educational{min-width:0}.kicker{color:var(--lf-accent);font-size:11px;font-weight:700;letter-spacing:.08em}
  h2{font-size:22px}p{font-size:14px;line-height:1.55;overflow-wrap:anywhere}
  .badges{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,140px),1fr));gap:10px}
  button{font:inherit;color:inherit;cursor:pointer}.badges button{min-width:0;min-height:145px;background:#222428;border:1px solid #666;border-radius:12px;padding:12px;color:var(--lf-muted);display:flex;flex-direction:column;align-items:center;gap:6px;overflow-wrap:anywhere}
  .badges button.earned{color:var(--lf-accent);border-color:var(--lf-accent)}.badges button[aria-pressed=true]{outline:2px solid var(--lf-accent);outline-offset:2px}
  .locked{filter:blur(1.5px);opacity:.6}.badges span{font-size:12px;color:#ddd}.badges strong{font-size:14px}
  .detail{padding:12px;border:1px solid var(--lf-brand-edge);border-radius:9px;margin:12px 0}.detail meter{width:100%;accent-color:var(--lf-accent)}
  .action{min-height:44px;background:var(--lf-elevated);border:1px solid #777;border-radius:8px;margin:8px 8px 0 0;padding:10px 12px}.action:disabled{opacity:.5}
</style>
