<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import {educationalCatalog,type EducationCode} from '../training-achievements.ts';
  let {controller,onCollection}:{controller:MobileAuthController;onCollection:()=>void}=$props();
  let unseen=$state<EducationCode[]>([]),busy=$state(false),failed=$state(false);
  let alive=false,epoch=0,session:ReturnType<MobileAuthController['educationalAchievementSession']>=null;
  const badge=$derived(educationalCatalog.find(x=>x.code===unseen[0]));
  function hidden():boolean{return document.visibilityState==='hidden';}
  function clear(){epoch++;unseen=[];busy=false;failed=false;}
  async function refresh(code?:EducationCode,open=false){
    const capability=session,previous=unseen;
    if(!alive||hidden()||!capability?.isCurrent()||busy)return;
    const id=++epoch;busy=true;failed=false;
    try{
      const data=await capability.celebrations(code);
      if(!alive||id!==epoch||hidden()||!capability.isCurrent())return;
      unseen=data?.unseen??[];
      if(code&&data&&open)onCollection();
    }catch{if(alive&&id===epoch){unseen=code?previous:[];failed=!!code;}}
    finally{if(alive&&id===epoch)busy=false;}
  }
  function focus(){if(!hidden())void refresh();}
  function visibility(){if(hidden())clear();else void refresh();}
  onMount(()=>{
    alive=true;session=controller.educationalAchievementSession();void refresh();
    const unsubscribe=controller.subscribe(()=>{if(alive&&session&&!session.isCurrent())clear();});
    window.addEventListener('focus',focus);document.addEventListener('visibilitychange',visibility);
    const timer=window.setInterval(focus,30000);
    return()=>{alive=false;clear();session=null;unsubscribe();window.removeEventListener('focus',focus);document.removeEventListener('visibilitychange',visibility);window.clearInterval(timer);};
  });
</script>
{#if badge}
  <section class="celebration" aria-label="Νέο εκπαιδευτικό επίτευγμα" data-testid="training-celebration" aria-busy={busy}>
    <p class="kicker">TRAINING HUB · ΝΕΟ ΕΠΙΤΕΥΓΜΑ</p>
    <svg viewBox="0 0 64 64" width="70" height="70" aria-hidden="true"><path d="M32 3 55 15v31L32 61 9 46V15Z" fill="#29251a" stroke="#e4bd67" stroke-width="2"/><path d="m32 15 5 10 11 2-8 8 2 11-10-5-10 5 2-11-8-8 11-2Z" fill="#e4bd67"/></svg>
    <h2>Συγχαρητήρια!</h2><h3>{badge.title}</h3>
    <p>Ξεκλείδωσες ένα νέο εκπαιδευτικό επίτευγμα. Συνέχισε τη μάθησή σου με τον δικό σου ρυθμό.</p>
    <button type="button" disabled={busy} onclick={()=>void refresh(badge?.code,true)}>Τα επιτεύγματά μου</button>
    <button type="button" disabled={busy} onclick={()=>void refresh(badge?.code)}>Συνέχεια</button>
    {#if failed}<p role="status">Δεν επιβεβαιώθηκε η αναγνώριση. Δοκίμασε ξανά.</p>{/if}
  </section>
{/if}
<style>
  .celebration{text-align:center;border:1px solid #e4bd67;border-radius:14px;padding:20px;margin:12px 0;background:#25251e;min-width:0}
  .kicker{color:#e4bd67;font-size:11px;font-weight:700;letter-spacing:.08em}h2,h3{margin:8px 0}h3{color:#e4bd67}
  p{font-size:14px;line-height:1.55;overflow-wrap:anywhere}button{font:inherit;min-height:44px;padding:10px 12px;border:1px solid #e4bd67;border-radius:8px;background:#e4bd67;color:#171717;margin:4px;cursor:pointer}button:disabled{opacity:.5}
</style>
