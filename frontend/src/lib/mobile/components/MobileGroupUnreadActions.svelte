<script lang="ts">
  import ContextHint from '../../ui/ContextHint.svelte';
  import MobileIcon from './MobileIcon.svelte';
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {GroupChatUnreadSummary} from '../group-chat.ts';
  let {controller,onOpen,privateMode=false}:{controller:MobileAuthController;onOpen:()=>void|Promise<void>;privateMode?:boolean}=$props();
  let summary=$state<GroupChatUnreadSummary|null>(null);
  let status=$state<'loading'|'ready'|'error'>('loading');
  let alive=false,request=0;
  async function refresh(){
    if(!alive)return;
    const marker=++request;
    status='loading';summary=null;
    try{
      const result=privateMode?await controller.getPrivateChatUnreadSummary():await controller.getGroupChatUnreadSummary();
      if(!alive||marker!==request)return;
      summary=result;status='ready';
    }catch{if(alive&&marker===request){summary=null;status='error';}}
  }
  onMount(()=>{
    alive=true;void refresh();
    function visibility(){
      if(document.visibilityState==='hidden'){request++;summary=null;status='loading';}
      else void refresh();
    }
    document.addEventListener('visibilitychange',visibility);
    return()=>{alive=false;request++;document.removeEventListener('visibilitychange',visibility);};
  });
</script>
<section class="unread-actions" class:pending={!!summary?.unread_count} aria-label={privateMode?'Ιδιωτικά μηνύματα':'Ομαδικά μηνύματα'} data-testid={privateMode?'mobile-private-unread-actions':'mobile-group-unread-actions'}>
  <header><h2>{privateMode?'Ιδιωτικά μηνύματα':'Ομαδικά μηνύματα'}</h2>
    <ContextHint label="Ποια μηνύματα μετρούν ως μη αναγνωσμένα" context={privateMode?'private':'group'} text={privateMode?'Μόνο αποδεκτές ιδιωτικές συνομιλίες με ενεργή κοινή ομάδα.':'Μόνο μηνύματα ενεργών ομάδων. Οι ιδιωτικές συνομιλίες δεν περιλαμβάνονται.'}/>
    <button type="button" class="refresh" aria-label="Ανανέωση {privateMode?'ιδιωτικών':'ομαδικών'} μηνυμάτων" disabled={status==='loading'} onclick={()=>void refresh()}><MobileIcon name="refresh" size={17}/></button></header>
  {#if status==='loading'}<p role="status">Έλεγχος μηνυμάτων…</p>
  {:else if status==='error'}<p role="alert">Τα μη αναγνωσμένα μηνύματα δεν επαληθεύτηκαν.</p>
  {:else if summary?.enabled}
    <p class="count" role="status"><strong>{summary.unread_count===999?'999+':summary.unread_count}</strong> {privateMode?'μη αναγνωσμένα ιδιωτικά μηνύματα':'μη αναγνωσμένα ομαδικά μηνύματα'}</p>
  {:else}<p>Οι ειδοποιήσεις μηνυμάτων είναι απενεργοποιημένες στις προτιμήσεις σου.</p>{/if}
  <button type="button" class="destination" onclick={()=>void onOpen()}>{privateMode?'Άνοιγμα ιδιωτικών συνομιλιών':'Άνοιγμα ομαδικών μηνυμάτων'} <MobileIcon name="arrow" size={18}/></button>
</section>
<style>
  .unread-actions{padding:14px;border:1px solid var(--lf-line);border-radius:2px;background:var(--lf-surface);color:var(--lf-text);font-family:var(--lf-body)}
  .pending{border-inline-start:3px solid var(--lf-gold)}
  header,.destination,.count{display:flex;justify-content:space-between;align-items:center;gap:10px}
  header{gap:4px}
  h2{min-width:0;overflow-wrap:anywhere;flex:1;font:700 20px/1.2 var(--lf-heading);margin:0}
  p{font-size:14px;line-height:1.45;margin:10px 0}
  .count{justify-content:start}
  strong{min-width:36px;text-align:center;padding:5px;background:var(--lf-elevated);font:700 21px/1.15 var(--lf-heading);font-variant-numeric:tabular-nums}
  .pending strong{background:var(--lf-accent);color:var(--lf-on-accent)}
  button{min-height:44px;padding:8px 10px;border:1px solid var(--lf-line);background:var(--lf-elevated);color:var(--lf-text);border-radius:2px;cursor:pointer}
  button:hover{border-color:var(--lf-accent)}
  button:disabled{opacity:.5;cursor:default}
  button:focus-visible{outline:2px solid var(--lf-gold);outline-offset:2px}
  .refresh{display:grid;place-items:center;flex:0 0 44px}
  .destination{width:100%;text-align:left;font-weight:700;color:var(--lf-gold-light)}
</style>
