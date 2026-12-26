<script lang="ts">
  import { onDestroy, tick } from 'svelte';
  import type { MobileAuthController } from '../controller.ts';
  import type { GuardianOption } from '../parent-team.ts';
  import MobileIcon from './MobileIcon.svelte';
  type TeamSession=NonNullable<ReturnType<MobileAuthController['guardianTeamSession']>>;
  let {session,teamId,memberId,onNavigate}:{session:TeamSession;teamId:string;memberId:string;onNavigate:(url:string)=>void|Promise<void>}=$props();
  let options=$state.raw<GuardianOption[]>([]);
  let step=$state<'closed'|'loading'|'choose'|'sending'|'error'|'unavailable'>('closed');
  let operation:AbortController|undefined;
  let start=$state<HTMLButtonElement>(),heading=$state<HTMLHeadingElement>();
  onDestroy(()=>operation?.abort());
  async function cancel(){
    if(step==='sending')return;
    operation?.abort();operation=undefined;
    step='closed';options=[];
    await tick();
    if(session.isCurrent())start?.focus();
  }
  async function focusChoice(request:AbortController){
    await tick();
    if(!request.signal.aborted&&session.isCurrent()&&document.activeElement===document.body)heading?.focus();
  }
  async function choose() {
    if (!session.isCurrent() || step==='loading' || step==='sending') return;
    operation?.abort(); const request=new AbortController(); operation=request;
    options=[];step='loading';
    try {
      const parents=await session.parents(teamId,memberId,request.signal);
      if (request.signal.aborted || !session.isCurrent()) return;
      options=parents??[]; step=options.length?'choose':'unavailable';
    } catch { if (!request.signal.aborted && session.isCurrent()) step='error'; }
    void focusChoice(request);
  }
  async function openConversation(key:string) {
    if (step!=='choose' || !session.isCurrent() || !options.some(p=>p.key===key)) return;
    operation?.abort(); const request=new AbortController(); operation=request;step='sending';
    try {
      const id=await session.invite(teamId,memberId,key,request.signal);
      if (request.signal.aborted || !session.isCurrent()) return;
      if (!id) {options=[];step='unavailable';void focusChoice(request);return;}
      await onNavigate('/app?'+new URLSearchParams({tab:'chat',chat_mode:'private',conversation:id}));
    } catch { if (!request.signal.aborted && session.isCurrent()) {options=[];step='error';void focusChoice(request);} }
  }
</script>
{#if step==='closed'}
  <button type="button" class="start" data-testid="parent-team-player-message" bind:this={start} onclick={choose}>
    <MobileIcon name="messages" size={18}/>Μήνυμα στον γονέα
  </button>
{:else}
  <section class="guardian-chat" aria-label="Ιδιωτική συνομιλία γονέων" aria-busy={step==='loading'||step==='sending'}>
    <header>
      <MobileIcon name="messages" size={20}/>
      <h3 tabindex="-1" bind:this={heading}>{step==='choose'?'Επιλογή γονέα':'Ιδιωτική συνομιλία'}</h3>
    </header>
    {#if step==='loading' || step==='sending'}
      <p role="status">{step==='loading'?'Έλεγχος διαθέσιμων γονέων…':'Άνοιγμα ιδιωτικής συνομιλίας…'}</p>
    {:else if step==='choose'}
      <p>Επίλεξε γονέα για να ανοίξεις τη συνομιλία. Αν δεν υπάρχει ήδη, θα σταλεί πρόσκληση.</p>
      <div class="options">
        {#each options as option (option.key)}
          <button type="button" data-testid="parent-team-parent-invite" onclick={()=>openConversation(option.key)}>
            <MobileIcon name="user" size={18}/><span>Συνομιλία με <strong>{option.name}</strong></span><MobileIcon name="arrow" size={18}/>
          </button>
        {/each}
      </div>
      <p class="consent"><MobileIcon name="shield" size={17}/>Τα μηνύματα ενεργοποιούνται μόλις γίνει αποδεκτή η πρόσκληση.</p>
    {:else if step==='error'}
      <p role="alert">Δεν ολοκληρώθηκε ο έλεγχος της συνομιλίας.</p>
    {:else}
      <p role="status">Δεν υπάρχει διαθέσιμος γονέας για ιδιωτική συνομιλία.</p>
    {/if}
    {#if step!=='sending'}
      <footer>
        {#if step==='error'||step==='unavailable'}
          <button type="button" onclick={choose}><MobileIcon name="refresh" size={16}/>Δοκιμή ξανά</button>
        {/if}
        <button type="button" onclick={cancel}>Ακύρωση</button>
      </footer>
    {/if}
  </section>
{/if}
<style>
  .guardian-chat{display:grid;min-width:0;width:100%;gap:12px;padding:14px;background:var(--lf-bg);border:1px solid var(--lf-line);border-top:3px solid var(--lf-accent);overflow-wrap:anywhere}
  header,.consent,button,footer{display:flex;align-items:center;gap:10px}
  h3{margin:0;font:700 21px/1.2 var(--lf-heading)}
  p{margin:0;font:400 15px/1.45 var(--lf-body)}
  .consent{font-size:14px;align-items:start;color:var(--lf-muted)}
  .guardian-chat :global(svg){flex:none;color:var(--lf-accent)}
  button{font:700 16px/1.2 var(--lf-heading);justify-content:center;min-height:44px;padding:10px 12px;color:var(--lf-text);background:var(--lf-surface);border:1px solid var(--lf-line);cursor:pointer}
  button.start{background:var(--lf-accent);color:var(--lf-on-accent)}
  button:hover{border-color:var(--lf-accent)}
  button,h3{scroll-margin-block:96px}
  button:focus-visible,h3:focus-visible{outline:2px solid var(--lf-accent);outline-offset:3px}
  .options{display:grid;gap:8px;grid-template-columns:repeat(auto-fit,minmax(min(100%,240px),1fr))}
  .options button{text-align:start;border-color:var(--lf-brand-edge)}
  .options button:hover{background:var(--lf-accent-wash)}
  .options span{flex:1;min-width:0;color:var(--lf-muted);font:400 14px/1.35 var(--lf-body)}
  strong{display:block;color:var(--lf-text);font:700 18px/1.3 var(--lf-heading)}
  footer{flex-wrap:wrap;justify-content:flex-end}
  footer button{background:transparent}
  [role=alert]{color:#ffb4a9}
</style>
