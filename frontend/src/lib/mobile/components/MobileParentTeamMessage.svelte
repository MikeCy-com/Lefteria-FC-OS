<script lang="ts">
  import { onDestroy } from 'svelte';
  import type { MobileAuthController } from '../controller.ts';
  import type { GuardianOption } from '../parent-team.ts';
  import MobileIcon from './MobileIcon.svelte';
  type TeamSession=NonNullable<ReturnType<MobileAuthController['guardianTeamSession']>>;
  let {session,teamId,memberId,onNavigate}:{session:TeamSession;teamId:string;memberId:string;onNavigate:(url:string)=>void|Promise<void>}=$props();
  let options=$state.raw<GuardianOption[]>([]);
  let step=$state<'closed'|'loading'|'choose'|'sending'|'error'|'unavailable'>('closed');
  let operation:AbortController|undefined;
  onDestroy(()=>operation?.abort());
  async function choose() {
    if (!session.isCurrent() || step==='loading' || step==='sending') return;
    operation?.abort(); const request=new AbortController(); operation=request;
    options=[];step='loading';
    try {
      const parents=await session.parents(teamId,memberId,request.signal);
      if (request.signal.aborted || !session.isCurrent()) return;
      options=parents??[]; step=options.length?'choose':'unavailable';
    } catch { if (!request.signal.aborted && session.isCurrent()) step='error'; }
  }
  async function openConversation(key:string) {
    if (step!=='choose' || !session.isCurrent() || !options.some(p=>p.key===key)) return;
    operation?.abort(); const request=new AbortController(); operation=request;step='sending';
    try {
      const id=await session.invite(teamId,memberId,key,request.signal);
      if (request.signal.aborted || !session.isCurrent()) return;
      if (!id) {options=[];step='unavailable';return;}
      await onNavigate('/app?'+new URLSearchParams({tab:'chat',chat_mode:'private',conversation:id}));
    } catch { if (!request.signal.aborted && session.isCurrent()) {options=[];step='error';} }
  }
</script>
{#if step==='closed'}
  <button type="button" class="start" data-testid="parent-team-player-message" onclick={choose}><MobileIcon name="messages" size={18}/>Μήνυμα στον γονέα</button>
{:else if step==='loading' || step==='sending'}
  <p role="status">{step==='loading'?'Έλεγχος διαθέσιμων γονέων…':'Άνοιγμα ιδιωτικής συνομιλίας…'}</p>
{:else if step==='error'}
  <p role="alert">Δεν ολοκληρώθηκε ο έλεγχος της συνομιλίας.</p><button type="button" onclick={choose}>Δοκιμή ξανά</button>
{:else if step==='unavailable'}
  <p role="status">Δεν υπάρχει διαθέσιμος γονέας για ιδιωτική συνομιλία.</p>
{:else}
  <h3>Επιλογή γονέα</h3><p>Αν δεν υπάρχει ήδη συνομιλία, θα σταλεί πρόσκληση. Τα μηνύματα ενεργοποιούνται όταν ο γονέας την αποδεχτεί.</p>
  {#each options as option (option.key)}
    <button type="button" data-testid="parent-team-parent-invite" onclick={()=>openConversation(option.key)}>Συνομιλία με {option.name}</button>
  {/each}
{/if}
<style>
  h3,p { margin:0; } p { font-size:14px; line-height:1.45; color:var(--lf-muted); }
  button { display:flex; align-items:center; justify-content:center; gap:9px; min-height:44px; padding:8px 12px; border-radius:6px; border:1px solid var(--lf-line); color:var(--lf-text); background:var(--lf-surface); cursor:pointer; }
  button.start { color:var(--lf-accent); border-color:var(--lf-accent); }
</style>
