<script lang="ts">
  import {onMount, tick} from 'svelte';
  import {validTextMessage} from '../group-chat.ts';
  import MobileIcon from './MobileIcon.svelte';
  import {availableChatActions, CHAT_REACTION_EMOJIS, validReaders,
    type ChatReaction, type ChatSurface} from '../chat-actions.ts';

  let {context,content='',onClose,onEdit,onDelete,onReact,onHideChat,onSeenBy}:{
    context:ChatSurface; content?:string; onClose:()=>void;
    onEdit?:(text:string)=>boolean|Promise<boolean>;
    onDelete?:()=>boolean|Promise<boolean>;
    onReact?:(emoji:ChatReaction)=>boolean|Promise<boolean>;
    onHideChat?:()=>boolean|Promise<boolean>;
    onSeenBy?:()=>Promise<unknown>;
  }=$props();
  const available=$derived(availableChatActions(context).filter(a=>
    a==='edit'?!!onEdit:a==='delete'?!!onDelete:a==='react'?!!onReact:
      a==='seen-by'?!!onSeenBy:!!onHideChat));
  type Mode='actions'|'edit'|'react'|'confirm'|'seen-by'|'discard';
  let mode=$state<Mode>('actions');
  let leaveDialog=false,alive=false;
  let previousMode:Mode='actions';
  let editText=$state('');
  const validEdit=$derived(validTextMessage(editText.trim()));
  let busy=$state(false), error=$state<string|null>(null);
  let readers=$state<{id:string;name:string}[]|null>(null);
  let dialog=$state<HTMLDialogElement>();
  const id=$props.id();

  onMount(()=>{
    const previous=document.activeElement instanceof HTMLElement?document.activeElement:null;
    // A pending message write temporarily removes the trigger from its keyed row.
    const row=previous?.matches('[data-chat-menu-trigger]')?previous.parentElement:null;
    const modal=dialog;
    alive=true;modal?.showModal();
    void focusControl('.close');
    return ()=>{
      alive=false;modal?.close();
      if(previous?.isConnected)previous.focus();
      else if(row)void tick().then(()=>{
        if(row.isConnected&&document.activeElement===document.body)
          row.querySelector<HTMLButtonElement>('[data-chat-menu-trigger]')?.focus();
      });
    };
  });
  async function focusControl(selector:string){
    await tick();
    if(alive&&dialog?.open)dialog.querySelector<HTMLElement>(selector)?.focus();
  }
  function show(next:Mode){
    if(busy)return;
    mode=next;error=null;readers=null;
    if(next==='actions'){
      editText='';
      void focusControl('[data-option="'+previousMode+'"]');
    }else{
      if(next!=='discard')previousMode=next;
      void focusControl(next==='edit'?'textarea':next==='react'?'.emojis button':'.safe');
    }
  }
  function leave(close=true){
    if(busy)return;
    if(mode==='discard'){show('edit');return;}
    if(mode==='edit'&&editText!==content){
      leaveDialog=close;show('discard');return;
    }
    if(close)onClose();else show('actions');
  }
  function keys(event:KeyboardEvent){
    if(!dialog?.open)return;
    if(event.key==='Escape'){event.preventDefault();leave();return;}
    if(event.key!=='Tab' || !dialog)return;
    const focusable=[...dialog.querySelectorAll<HTMLElement>('button:not(:disabled),textarea:not(:disabled)')];
    if(!focusable.length){event.preventDefault();return;}
    if(event.shiftKey && document.activeElement===focusable[0]){
      event.preventDefault();focusable[focusable.length-1].focus();
    }else if(!event.shiftKey && document.activeElement===focusable[focusable.length-1]){
      event.preventDefault();focusable[0].focus();
    }
  }
  async function execute(action:'edit'|'delete'|'react'|'delete-chat-for-me',emoji?:ChatReaction){
    if(busy || !available.includes(action))return;
    if(action==='edit' && !validEdit){
      error='Γράψε έγκυρο μήνυμα έως 10.000 χαρακτήρες.';return;
    }
    busy=true;error=null;void focusControl('h2');
    try{
      const result=action==='edit'?await onEdit?.(editText.trim()):
        action==='delete'?await onDelete?.():
        action==='react' && emoji?await onReact?.(emoji):
        action==='delete-chat-for-me'?await onHideChat?.():false;
      if(!alive)return;
      if(result===true)onClose();
      else error='Η αλλαγή δεν επιβεβαιώθηκε από τον διακομιστή.';
    }catch{if(alive)error='Η ενέργεια απέτυχε. Δοκίμασε ξανά.';}
    finally{
      busy=false;
      if(alive&&error)void focusControl(mode==='edit'?'textarea':mode==='confirm'?'.safe':'.emojis button');
    }
  }
  async function loadReaders(){
    if(busy || !available.includes('seen-by') || !onSeenBy)return;
    mode='seen-by';previousMode='seen-by';readers=null;error=null;busy=true;void focusControl('h2');
    try{
      const response=await onSeenBy();
      if(!alive||!available.includes('seen-by'))return;
      if(!validReaders(response,150))throw new Error('Invalid read-receipt data');
      readers=response.readers;
    }catch{if(alive)error='Η λίστα ανάγνωσης δεν είναι διαθέσιμη.';}
    finally{busy=false;if(alive)void focusControl('h3');}
  }
  function back(){leave(false);}
</script>

<svelte:window onkeydown={keys}/>
<dialog bind:this={dialog} aria-modal="true" aria-labelledby={id+'-title'} aria-busy={busy}
  oncancel={event=>{event.preventDefault();leave();}}>
<div class="chat-overlay" data-testid="mobile-chat-action-overlay" role="presentation"
  onclick={event=>{if(event.target===event.currentTarget)leave();}}>
  <section class="chat-dialog" data-testid="mobile-chat-action-menu">
    <div class="chat-title">
      <h2 tabindex="-1" id={id+'-title'}>{mode==='discard'?'Απόρριψη αλλαγών;':mode==='edit'?'Επεξεργασία μηνύματος':
        mode==='react'?'Αντίδραση':context.kind==='announcement'?'Ανακοίνωση':
        context.kind==='conversation'?'Ιδιωτική συνομιλία':'Μήνυμα'}</h2>
      <button type="button" class="close" aria-label="Κλείσιμο" disabled={busy}
        onclick={()=>leave()}><MobileIcon name="close" size={20}/></button>
    </div>
    {#if mode==='actions'}
      {#if available.includes('edit')}
        <button type="button" class="choice" data-option="edit" onclick={()=>{editText=content;show('edit');}}><MobileIcon name="messages" size={18}/>Επεξεργασία</button>
      {/if}
      {#if available.includes('react')}
        <button type="button" class="choice" data-option="react" onclick={()=>show('react')}><MobileIcon name="star" size={18}/>Αντίδραση</button>
      {/if}
      {#if available.includes('seen-by')}
        <button type="button" class="choice" onclick={()=>void loadReaders()}
          data-option="seen-by" data-testid="mobile-chat-seen-by"><MobileIcon name="users" size={18}/>Διαβάστηκε από</button>
      {/if}
      {#if available.includes('delete')}
        <button type="button" class="choice destructive" data-option="confirm" onclick={()=>show('confirm')}><MobileIcon name="close" size={18}/>Διαγραφή μηνύματος</button>
      {/if}
      {#if available.includes('delete-chat-for-me')}
        <p class="notice">Το ιστορικό κρύβεται μόνο από τον λογαριασμό σου. Οι άλλοι συμμετέχοντες το διατηρούν.</p>
        <button type="button" class="choice destructive" data-option="confirm" onclick={()=>show('confirm')}>Διαγραφή συνομιλίας μόνο για μένα</button>
      {/if}
      {#if available.length===0}<p class="notice" role="status">Δεν υπάρχουν διαθέσιμες ενέργειες.</p>{/if}
    {:else if mode==='edit' && available.includes('edit')}
      <label for={id+'-edit'}>Νέο κείμενο μηνύματος</label>
      <textarea id={id+'-edit'} bind:value={editText} maxlength="10000"
        disabled={busy} rows="4" data-testid="mobile-chat-edit-input"></textarea>
      <div class="measure">
        <span>{validEdit?'Μία γραμμή κειμένου':'Γράψε μήνυμα σε μία γραμμή.'}</span>
        <span>{editText.length} / 10.000</span>
      </div>
      <button type="button" class="primary" disabled={busy || !validEdit}
        onclick={()=>void execute('edit')} data-testid="mobile-chat-edit-save">Αποθήκευση αλλαγών</button>
      <button type="button" class="choice" disabled={busy} onclick={back}>Πίσω</button>
    {:else if mode==='react' && available.includes('react')}
      <p class="notice">Επίλεξε αντίδραση</p>
      <div class="emojis" data-testid="mobile-chat-emoji-reactions">
        {#each CHAT_REACTION_EMOJIS as emoji (emoji)}
          <button type="button" aria-label={'Αντίδραση '+emoji} disabled={busy}
            onclick={()=>void execute('react',emoji)}>{emoji}</button>
        {/each}
      </div>
      <button type="button" class="choice" disabled={busy} onclick={back}>Πίσω</button>
    {:else if mode==='seen-by' && available.includes('seen-by')}
      <h3 tabindex="-1">Διαβάστηκε από{readers?' · '+readers.length:''}</h3>
      {#if busy}<p role="status">Φόρτωση επιβεβαιωμένων αναγνώσεων…</p>
      {:else if readers}
        {#if readers.length===0}
          <p class="notice" role="status">Δεν υπάρχουν επιβεβαιωμένες αναγνώσεις.</p>
        {:else}
          <ul class="readers" data-testid="mobile-chat-readers">
            {#each readers as reader (reader.id)}<li><MobileIcon name="check" size={16}/>{reader.name}</li>{/each}
          </ul>
        {/if}
      {/if}
      <button type="button" class="choice" disabled={busy} onclick={back}>Πίσω</button>
    {:else if mode==='discard'}
      <p class="notice">Οι αλλαγές στο μήνυμά σου δεν έχουν αποθηκευτεί.</p>
      <button class="primary safe" type="button" onclick={()=>show('edit')}>Συνέχεια επεξεργασίας</button>
      <button class="choice destructive" type="button" onclick={()=>{if(leaveDialog)onClose();else show('actions');}}>Απόρριψη αλλαγών</button>
    {:else if mode==='confirm'}
      <p class="notice">{context.kind==='conversation'?'Το ιστορικό θα κρυφτεί μόνο από τον λογαριασμό σου. Οι άλλοι συμμετέχοντες το διατηρούν.':'Να διαγραφεί το μήνυμα; Η ενέργεια δεν αναιρείται από αυτό το μενού.'}</p>
      <button type="button" class="choice destructive" disabled={busy}
        onclick={()=>void execute(context.kind==='conversation'?'delete-chat-for-me':'delete')}
        data-testid="mobile-chat-delete-confirm">{context.kind==='conversation'?'Απόκρυψη συνομιλίας':'Διαγραφή μηνύματος'}</button>
      <button type="button" class="choice safe" disabled={busy} onclick={back}>Ακύρωση</button>
    {/if}
    {#if busy&&mode!=='seen-by'}<p role="status">Αναμονή επιβεβαίωσης…</p>{/if}
    {#if error}<p class="chat-error" role="alert">{error}</p>{/if}
  </section>
</div>
</dialog>

<style>
  dialog{position:fixed;inset:0;width:100%;height:100dvh;max-width:none;max-height:none;padding:0;border:0;background:transparent;color:var(--lf-text);font:400 15px/1.45 var(--lf-body)}
  dialog::backdrop{background:#000b;backdrop-filter:blur(4px)}
  .chat-overlay{display:grid;place-items:center;min-height:100%;padding:14px;box-sizing:border-box;grid-template-columns:minmax(0,1fr)}
  .chat-dialog{box-sizing:border-box;max-height:calc(100dvh - 40px);width:min(100%,420px);overflow:auto;overscroll-behavior:contain;border:1px solid var(--lf-line);border-top:3px solid var(--lf-accent);background:var(--lf-bg);padding:16px;overflow-wrap:anywhere;display:flex;flex-direction:column;gap:10px}
  .chat-dialog>*{flex:none}
  .chat-title{display:flex;justify-content:space-between;gap:12px;align-items:center;margin:-16px -16px 4px;padding:10px 12px 10px 16px;background:var(--lf-surface);border-bottom:1px solid var(--lf-line)}
  h2,h3{font:700 23px/1.2 var(--lf-heading);margin:0}
  h3{font-size:18px}
  button{display:flex;align-items:center;justify-content:center;gap:12px;cursor:pointer;min-height:44px;background:var(--lf-elevated);border:1px solid var(--lf-line);color:var(--lf-text);font:700 17px/1.25 var(--lf-heading);padding:10px}
  button:hover{border-color:var(--lf-accent)}
  button:disabled{opacity:.55;cursor:default}
  :is(button,h2,h3,textarea):focus-visible{outline:2px solid var(--lf-accent);outline-offset:2px}
  .close{flex:0 0 44px;background:transparent}
  .choice[data-option]{justify-content:flex-start;text-align:start;padding:14px}
  .choice:not(.destructive) :global(svg),.readers :global(svg){color:var(--lf-accent)}
  .destructive{color:#ffb4a9;border-color:#7c3e37;background:#2a1c1a;margin-top:8px}
  p{margin:0}
  .notice,.measure{color:var(--lf-muted)}
  .measure{display:flex;align-items:start;justify-content:space-between;gap:10px;font-size:14px}
  .measure span:last-child{white-space:nowrap;font-variant-numeric:tabular-nums}
  .primary{background:var(--lf-accent);color:var(--lf-on-accent);border-color:var(--lf-accent)}
  textarea{box-sizing:border-box;width:100%;min-height:108px;resize:vertical;border:1px solid var(--lf-brand-edge);background:var(--lf-surface);color:var(--lf-text);padding:12px;font:400 16px/1.5 var(--lf-body)}
  .emojis{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:8px;margin-block:6px}
  .emojis button{font-size:24px;padding:8px 0}
  .readers{list-style:none;padding:0;margin:0}
  .readers li{display:flex;align-items:center;gap:10px;padding-block:12px;border-bottom:1px solid var(--lf-line)}
  .readers :global(svg){flex:none}
  .chat-error{border-left:3px solid #8b433d;padding:10px;color:#ffd3cd}
  @media(max-width:600px){
    .chat-overlay{align-items:end;padding:0}
    .chat-dialog{max-height:calc(100dvh - 20px);padding-bottom:calc(16px + env(safe-area-inset-bottom,0px))}
  }
  @media(prefers-reduced-motion:reduce){dialog::backdrop{backdrop-filter:none}}
</style>
