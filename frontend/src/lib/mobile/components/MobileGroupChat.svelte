<script lang="ts">
  import {onMount,tick} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {GroupChatRoom,GroupChatMessage} from '../group-chat.ts';
  import {validTextMessage} from '../group-chat.ts';
  import type {MobileRole} from '../navigation.ts';
  import MobileHoldAction from './MobileHoldAction.svelte';
  import MobileMessageActionMenu from './MobileMessageActionMenu.svelte';
  import MobileIcon from './MobileIcon.svelte';
  import type {ChatReaction} from '../chat-actions.ts';

  let {controller,actorId,role,onReadConfirmed,initialOrganization=null,initialGroup=null}:{controller:MobileAuthController;actorId:string;role:MobileRole;onReadConfirmed?:()=>void;initialOrganization?:string|null;initialGroup?:string|null}=$props();
  let rooms=$state.raw<GroupChatRoom[]>([]);
  let selected=$state.raw<GroupChatRoom|null>(null);
  let threadOpen=$state(false);
  let threadHeading=$state<HTMLHeadingElement>();
  let listHeading=$state<HTMLHeadingElement>();
  let messages=$state<GroupChatMessage[]>([]);
  let nextOffset=$state<number|null>(null);
  let draft=$state('');
  let menuMessage=$state<GroupChatMessage|null>(null);
  let mutationBusy=$state(false);
  let directoryBusy=$state(true),messageBusy=$state(false),sending=$state(false);
  let error=$state<string|null>(null),sendError=$state<string|null>(null);
  // Only acknowledgments explicitly triggered after viewport visibility.
  // No GET or offline inference may mark the message seen.
  const acknowledged=new Set<string>();
  const acknowledgmentsInFlight=new Set<string>();
  let requestNumber=0;
  let alive=true;
  onMount(()=>{
    alive=true;
    void refreshRooms();
    return ()=>{alive=false;requestNumber++;};
  });
  function messageOf(error:unknown):string {
    return error instanceof Error && error.message.length<=240
      ?error.message:'Η υπηρεσία δεν είναι διαθέσιμη.';
  }
  async function refreshRooms(){
    if(sending||mutationBusy)return;
    const request=++requestNumber;
    directoryBusy=true;messageBusy=false;menuMessage=null;error=null;selected=null;messages=[];nextOffset=null;
    rooms=[];draft='';sendError=null;
    try{
      const result=await controller.getChatRooms();
      if(!alive||request!==requestNumber)return;
      rooms=result;directoryBusy=false;
      if(initialOrganization!==null||initialGroup!==null){
        const target=result.find(room=>room.organization_id===initialOrganization&&room.group_id===initialGroup);
        if(target)void chooseRoom(target);
        else error='Η ζητούμενη ομάδα δεν είναι πλέον διαθέσιμη.';
      }else if(result.length===1)void chooseRoom(result[0]);
    }catch(caught){if(alive&&request===requestNumber){rooms=[];error=messageOf(caught);}}
    finally{if(alive&&request===requestNumber)directoryBusy=false;}
  }
  async function chooseRoom(room:GroupChatRoom){
    if(sending||mutationBusy||directoryBusy||!rooms.includes(room))return;
    menuMessage=null;
    // Invalidate any in-flight read before changing rooms. A response from
    // the previous group must never appear in the newly selected room.
    ++requestNumber;messageBusy=false;
    selected=room;threadOpen=true;messages=[];nextOffset=null;error=null;sendError=null;draft='';
    await loadMessages(false);
  }
  async function showRoom(room:GroupChatRoom){
    if(selected===room)threadOpen=true;
    else void chooseRoom(room);
    await tick();
    threadHeading?.focus();
  }
  async function showRooms(){
    threadOpen=false;
    await tick();
    listHeading?.focus();
  }
  async function loadMessages(more:boolean){
    const room=selected;
    if(!room||messageBusy||sending||mutationBusy||(more&&nextOffset===null))return;
    const request=++requestNumber;
    messageBusy=true;error=null;menuMessage=null;
    const offset=more?(nextOffset??0):0;
    if(!more){messages=[];nextOffset=null;}
    try{
      const page=await controller.getChatMessages(room,offset);
      if(!alive||request!==requestNumber)return;
      if(page.next_offset!==null&&page.next_offset<=offset)throw new Error('Μη έγκυρη σελίδα μηνυμάτων.');
      messages=more?[...new Map([...messages,...page.messages].map(m=>[m.id,m])).values()]:page.messages;
      nextOffset=page.next_offset!==null&&page.next_offset<=100000?page.next_offset:null;
    }catch(caught){if(alive&&request===requestNumber){messages=[];nextOffset=null;draft='';error=messageOf(caught);}}
    finally{if(alive&&request===requestNumber)messageBusy=false;}
  }
  async function mutateMessage(target:GroupChatMessage|null,operation:'edit'|'delete',content?:string):Promise<boolean> {
    const room=selected;
    if(!room||!target||target.sender_id!==actorId||target.is_deleted||mutationBusy||
       messageBusy||sending)return false;
    mutationBusy=true;sendError=null;
    try{
      const updated=operation==='edit'
        ?await controller.editChatMessage(room,target.id,target.version,content??'')
        :await controller.deleteChatMessage(room,target.id,target.version);
      if(!alive||selected!==room)return false;
      messages=messages.map(message=>message.id===updated.id?updated:message);
      menuMessage=null;
      return true;
    }catch(caught){
      if(alive&&selected===room)sendError=messageOf(caught);
      return false;
    }finally{if(alive)mutationBusy=false;}
  }
  async function toggleReaction(target:GroupChatMessage|null,emoji:ChatReaction):Promise<boolean> {
    const room=selected;
    if(!room||!target||target.is_deleted||mutationBusy||messageBusy||sending)return false;
    mutationBusy=true;sendError=null;
    try{
      const mine=target.reactions.some(reaction=>reaction.emoji===emoji&&reaction.mine);
      const result=await controller.setChatReaction(room,target.id,emoji,!mine);
      if(!alive||selected!==room)return false;
      // Modify only the confirmed reaction summary; do not overwrite
      // another user's concurrently edited text or deletion marker.
      messages=messages.map(message=>message.id===result.message_id
        ?{...message,reactions:result.reactions}:message);
      menuMessage=null;
      return true;
    }catch(caught){
      if(alive&&selected===room)sendError=messageOf(caught);
      return false;
    }finally{if(alive)mutationBusy=false;}
  }

  function seenOnScreen(node:HTMLElement,initial:GroupChatMessage) {
    const room=selected;
    if(!room||initial.sender_id===actorId||initial.is_deleted)return;
    let message=initial;
    let visible=false;
    function acknowledge(){
      const current=message;
      const key=room!.organization_id+'/'+room!.group_id+'/'+current.id+':'+current.version;
      if(!alive||!visible||document.visibilityState!=='visible'||
         !document.hasFocus()||selected!==room||
         acknowledged.has(key)||acknowledgmentsInFlight.has(key)||
         !messages.some(m=>m.id===current.id&&!m.is_deleted&&m.version===current.version))return;
      acknowledgmentsInFlight.add(key);
      void controller.acknowledgeChatRead(room!,current.id,current.version).then(confirmed=>{
        if(confirmed&&alive&&selected===room){acknowledged.add(key);onReadConfirmed?.();}
      }).catch(()=>{/* Never infer read status from a stale or rejected version. */})
        .finally(()=>acknowledgmentsInFlight.delete(key));
    }
    const observer=new IntersectionObserver(entries=>{
      visible=entries.some(entry=>entry.isIntersecting&&entry.intersectionRatio>=0.75);
      acknowledge();
    },{threshold:0.75});
    observer.observe(node);
    document.addEventListener('visibilitychange',acknowledge);
    window.addEventListener('focus',acknowledge);
    return {
      update(updated:GroupChatMessage){
        // Editing produces a new message version and requires a fresh
        // acknowledgment. The backend never credits stale versions.
        message=updated;
        acknowledge();
      },
      destroy(){
        visible=false;
        observer.disconnect();
        document.removeEventListener('visibilitychange',acknowledge);
        window.removeEventListener('focus',acknowledge);
      }
    };
  }

  async function send(){
    const room=selected,body=draft.trim();
    if(!room||sending||messageBusy||mutationBusy||error||!validTextMessage(body))return;
    sending=true;sendError=null;
    try{
      const sent=await controller.sendChatMessage(room,body);
      if(!alive||selected!==room)return;
      draft='';
      // The server confirmed persistence; do not fake an optimistic message.
      messages=[sent,...messages.filter(item=>item.id!==sent.id)];
      const page=await controller.getChatMessages(room,0);
      if(!alive||selected!==room)return;
      messages=page.messages;nextOffset=page.next_offset;
    }catch(caught){if(alive&&selected===room){messages=[];nextOffset=null;sendError=messageOf(caught);error='Ανανέωσε τη συνομιλία πριν συνεχίσεις.';}}
    finally{if(alive)sending=false;}
  }
</script>

<section class="chat-layout app-destination" aria-labelledby="group-chat-title" data-testid="mobile-group-chat">
  <header class="app-workspace-heading">
    <h1 id="group-chat-title">Μηνύματα ομάδας</h1>
    <button type="button" class="outline" disabled={directoryBusy||sending||mutationBusy}
      onclick={()=>void refreshRooms()} aria-label="Ανανέωση ομάδων">Ανανέωση</button>
  </header>
  <div class="app-split-pane chat-views" class:thread-open={threadOpen&&!!selected}>
    <aside class="chat-directory app-surface chat-list-view" aria-label="Ομάδες">
      <h2 bind:this={listHeading} tabindex="-1">Οι ομάδες μου</h2>
  {#if directoryBusy}<p role="status">Φόρτωση ομάδων…</p>
  {:else if !rooms.length && !error}
    <p class="empty" role="status">Δεν βρέθηκαν ενεργές ομάδες για αυτόν τον ρόλο.</p>
  {/if}
  {#if rooms.length}
    <div class="rooms" role="group" aria-label="Επιλογή ομάδας">
      {#each rooms as room (room.organization_id+':'+room.group_id)}
        <button type="button" class:active={selected?.organization_id===room.organization_id&&selected?.group_id===room.group_id}
          aria-pressed={selected?.organization_id===room.organization_id&&selected?.group_id===room.group_id}
          disabled={sending||mutationBusy} onclick={()=>void showRoom(room)}>
          <span class="room-mark" aria-hidden="true">{room.name.trim().charAt(0)}</span>
          <span><strong>{room.name}</strong><small>{room.kind==='team'?'Πρώτη ομάδα':'Ακαδημία'}</small></span>
        </button>
      {/each}
    </div>
  {/if}
    </aside>
  {#if selected}
    <section class="thread app-surface chat-thread-view" aria-label={'Συζήτηση '+selected.name}>
      <header><button type="button" class="outline thread-list-button" onclick={()=>void showRooms()}><MobileIcon name="back" size={17}/>Ομάδες</button>
        <h2 bind:this={threadHeading} tabindex="-1">{selected.name}</h2><button type="button" class="outline" disabled={messageBusy||sending||mutationBusy}
        onclick={()=>void loadMessages(false)}>Ανανέωση</button></header>
      {#if nextOffset!==null}
        <button type="button" class="outline load-more" disabled={messageBusy||sending}
          onclick={()=>void loadMessages(true)}>Παλαιότερα μηνύματα</button>
      {/if}
      {#if messageBusy}<p role="status">Φόρτωση μηνυμάτων…</p>
      {:else if messages.length===0 && !error}<p class="empty">Δεν υπάρχουν ακόμη μηνύματα.</p>{/if}
      <ol class="messages" aria-live="polite">
        {#each [...messages].reverse() as message (message.id)}
          <li class:own={message.sender_id===actorId} class:deleted={message.is_deleted}
            use:seenOnScreen={message}>
            <MobileHoldAction enabled={!message.is_deleted&&!mutationBusy&&!sending&&!messageBusy}
              onOpen={()=>{menuMessage=message;}} label="Ενέργειες μηνύματος">
              <div class="message-head"><strong>{message.sender_id===actorId?'Εσύ':message.sender_name}</strong>
                <time datetime={message.created_at}>{new Date(message.created_at).toLocaleString('el-CY',{dateStyle:'short',timeStyle:'short'})}</time></div>
              <p>{message.is_deleted?'Το μήνυμα διαγράφηκε':message.content}</p>
              {#if message.edited_at&&!message.is_deleted}<small class="edited">Επεξεργάστηκε</small>{/if}
              {#if !message.is_deleted&&message.reactions.length}
                <div class="reaction-summary" role="group" aria-label="Αντιδράσεις μηνύματος">
                  {#each message.reactions as reaction (reaction.emoji)}
                    <button type="button" class:mine={reaction.mine}
                      aria-pressed={reaction.mine}
                      aria-label={'Αντίδραση '+reaction.emoji+', '+reaction.count+' μέλη'}
                      disabled={mutationBusy||sending||messageBusy}
                      onclick={()=>void toggleReaction(message,reaction.emoji)}>
                      {reaction.emoji} <span>{reaction.count}</span>
                    </button>
                  {/each}
                </div>
              {/if}
            </MobileHoldAction>
          </li>
        {/each}
      </ol>
      <form onsubmit={event=>{event.preventDefault();void send();}}>
        <label for="group-message-input">Νέο μήνυμα</label>
        <input id="group-message-input" type="text" bind:value={draft} maxlength="10000"
          disabled={sending||messageBusy||mutationBusy||!!error} placeholder="Γράψε μήνυμα στην ομάδα…" />
        <button class="send" type="submit" disabled={sending||messageBusy||mutationBusy||!!error||!validTextMessage(draft.trim())}>
          {sending?'Αποστολή…':'Αποστολή'}
        </button>
      </form>
      {#if sendError}<p role="alert" class="error">{sendError}</p>{/if}
    </section>
  {:else if rooms.length && !directoryBusy && !error}
    <div class="app-surface empty">Επίλεξε ομάδα για να δεις τη συζήτησή της.</div>
  {/if}
  </div>
  {#if error}<p role="alert" class="error">{error}</p>{/if}
</section>
{#if menuMessage && selected}
  <MobileMessageActionMenu
    context={{kind:'message',role,actorId,senderId:menuMessage.sender_id,
      isDeleted:menuMessage.is_deleted,isParticipant:true,canReply:true,
      canEdit:true,canDelete:true,canReact:true,canSeeReaders:role==='management'}}
    content={menuMessage.content}
    onClose={()=>{menuMessage=null;}}
    onEdit={(text)=>mutateMessage(menuMessage,'edit',text)}
    onDelete={()=>mutateMessage(menuMessage,'delete')}
    onReact={(emoji)=>toggleReaction(menuMessage,emoji)}
    onSeenBy={role==='management'?
      ()=>controller.getChatReaders(selected!,menuMessage!.id):undefined}
  />
{/if}

<style>
  .chat-layout{color:var(--lf-text);font-family:var(--lf-body);font-size:15px}
  .thread header{display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:12px;padding-bottom:12px;border-bottom:1px solid var(--lf-line)}
  .outline{border:1px solid var(--lf-brand-edge);border-radius:8px;background:transparent;color:var(--lf-gold-light);min-height:44px;padding:7px 12px;cursor:pointer}
  .rooms{display:grid;gap:1px;margin:12px 0 0;background:var(--lf-line);border:1px solid var(--lf-line)}
  .rooms button{display:flex;align-items:center;gap:12px;text-align:left;background:var(--lf-bg);border:0;border-inline-start:3px solid transparent;color:white;min-height:58px;padding:9px 12px;cursor:pointer}
  .rooms button.active{border-inline-start-color:var(--lf-gold);background:var(--lf-accent-wash)}
  .room-mark{display:grid;place-items:center;flex:0 0 38px;height:38px;border-radius:8px;background:var(--lf-accent-wash);color:var(--lf-accent-bright);font-size:20px;font-weight:700}
  .rooms strong,.rooms small{display:block;overflow-wrap:anywhere}.rooms small{color:var(--lf-muted);font-size:12px;margin-top:4px}
  .thread{min-width:0}
  h2{font-family:var(--lf-heading);font-size:24px;margin:0}
  .load-more{width:100%;margin:10px 0}
  .messages{list-style:none;margin:16px 0;padding:0;display:flex;flex-direction:column;gap:10px;max-height:55vh;overflow:auto}
  .messages li{align-self:flex-start;width:min(94%,360px);border:1px solid var(--lf-line);border-radius:12px;background:var(--lf-elevated);padding:10px 12px;overflow-wrap:anywhere}
  .messages li.own{align-self:flex-end;border-color:var(--lf-brand-edge);background:var(--lf-accent-wash)}
  .messages li.deleted{opacity:.74}.messages li.deleted p{font-style:italic;color:var(--lf-muted)}
  .edited{display:block;margin-top:6px;font-size:10px;color:var(--lf-muted)}
  .reaction-summary{display:flex;flex-wrap:wrap;gap:5px;margin-top:9px}
  .reaction-summary button{min-height:34px;min-width:52px;cursor:pointer;border-radius:18px;
    border:1px solid var(--lf-line);background:#2d2f30;color:#fafafa;
    font-size:14px;padding:3px 8px}
  .reaction-summary button.mine{border-color:var(--lf-gold);background:#3e321d}
  .reaction-summary button:focus-visible{outline:2px solid var(--lf-gold);outline-offset:2px}
  .reaction-summary button:disabled{opacity:.5}
  .reaction-summary span{font-size:11px;color:var(--lf-gold-light)}
  .message-head{display:flex;justify-content:space-between;align-items:center;gap:8px}
  .message-head strong{font-size:11px;color:var(--lf-gold-light)}.message-head time{font-size:10px;color:var(--lf-muted)}
  .messages p{margin:7px 0 0;color:var(--lf-text);white-space:pre-wrap}
  .thread label{display:block;font-weight:600;font-size:12px;margin:10px 0 7px}
  .thread input{box-sizing:border-box;width:100%;min-height:44px;border:1px solid #56595a;border-radius:8px;background:var(--lf-bg);color:#fff;padding:10px;font:inherit}
  .send{min-height:44px;border:0;background:var(--lf-gold);color:#111;border-radius:8px;font-weight:700;padding:10px 18px;margin-top:9px;cursor:pointer}
  .empty{color:var(--lf-muted);text-align:center;padding:15px}
  .error{border:1px solid #8b433d;border-radius:8px;color:#ffd3cd;background:#301918;padding:11px;margin:12px 0}
</style>
