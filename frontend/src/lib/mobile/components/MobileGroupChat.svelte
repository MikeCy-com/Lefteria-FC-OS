<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {GroupChatRoom,GroupChatMessage,GroupChatChannel} from '../group-chat.ts';
  import {validTextMessage,canUsePlayersChannel,validGroupChatChannel} from '../group-chat.ts';
  import {canStartPrivateChat} from '../invitation-actions.ts';
  import type {MobileRole} from '../navigation.ts';
  import MobileHoldAction from './MobileHoldAction.svelte';
  import MobileMessageActionMenu from './MobileMessageActionMenu.svelte';
  import MobileIcon from './MobileIcon.svelte';
  import {focusChatHeading} from './chat-focus.ts';
  import './mobile-chat.css';
  import type {ChatReaction} from '../chat-actions.ts';

  interface Props {
    controller: MobileAuthController;
    actorId: string;
    role: MobileRole;
    initialOrganization?: string | null;
    initialGroup?: string | null;
    initialChannel?: GroupChatChannel;
    onOpenRoom: (room: GroupChatRoom,channel:GroupChatChannel) => Promise<void>;
    onChangeChannel?: (channel:GroupChatChannel) => void | Promise<void>;
    onCloseRecord: () => Promise<void>;
    onPrivate?: (invite: boolean) => void;
    onReadConfirmed?: () => void;
  }
  let {controller,actorId,role,initialOrganization=null,initialGroup=null,initialChannel='shared',
    onOpenRoom,onChangeChannel,onCloseRecord,onPrivate,onReadConfirmed}:Props=$props();
  const channelAllowed=$derived(validGroupChatChannel(initialChannel)&&(initialChannel==='shared'||canUsePlayersChannel(role)));
  let rooms=$state.raw<GroupChatRoom[]>([]);
  let roomQuery=$state('');
  const normalizeRoom=(value:string)=>value.trim().normalize('NFD').replace(/\p{M}/gu,'').toLocaleLowerCase('el-GR').replace(/ς/g,'σ');
  const roomFilter=$derived(normalizeRoom(roomQuery));
  const matchingRooms=$derived(roomFilter ? rooms.filter(room=>normalizeRoom(room.name).includes(roomFilter)) : rooms);
  let selected=$state.raw<GroupChatRoom|null>(null);
  const threadOpen=$derived(!!selected && selected.organization_id===initialOrganization && selected.group_id===initialGroup);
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
    rooms=[];roomQuery='';draft='';sendError=null;
    if(!channelAllowed){directoryBusy=false;error='Αυτό το κανάλι δεν είναι διαθέσιμο για τον ρόλο σου.';return;}
    try{
      const result=await controller.getChatRooms();
      if(!alive||request!==requestNumber)return;
      rooms=result;directoryBusy=false;
      if(initialOrganization!==null||initialGroup!==null){
        const target=result.find(room=>room.organization_id===initialOrganization&&room.group_id===initialGroup);
        if(target)void chooseRoom(target);
        else error='Η ζητούμενη ομάδα δεν είναι πλέον διαθέσιμη.';
      }else if(result.length===1 && window.matchMedia('(min-width:780px)').matches)void chooseRoom(result[0]);
    }catch(caught){if(alive&&request===requestNumber){rooms=[];error=messageOf(caught);}}
    finally{if(alive&&request===requestNumber)directoryBusy=false;}
  }
  async function chooseRoom(room:GroupChatRoom){
    if(sending||mutationBusy||directoryBusy||!channelAllowed||!rooms.includes(room))return;
    menuMessage=null;
    // Invalidate any in-flight read before changing rooms. A response from
    // the previous group must never appear in the newly selected room.
    ++requestNumber;messageBusy=false;
    selected={...room,channel:initialChannel};messages=[];nextOffset=null;error=null;sendError=null;draft='';
    await loadMessages(false);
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
      const key=room!.organization_id+'/'+room!.group_id+'/'+room!.channel+'/'+current.id+':'+current.version;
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

<section class="chat-layout member-chat app-destination" aria-labelledby="group-chat-title" data-testid="mobile-group-chat">
  <header class="chat-heading" class:inside-thread={threadOpen}>
    <div class="heading-copy"><h1 id="group-chat-title">Μηνύματα</h1><p>{initialChannel==='players'?'Το κανάλι των παικτών της ομάδας':'Συζητήσεις με την ομάδα'}</p></div>
    {#if onPrivate&&canStartPrivateChat(role)}<button type="button" class="new-conversation" aria-label="Νέα ιδιωτική συνομιλία" onclick={()=>onPrivate?.(true)}><MobileIcon name="plus" size={16}/></button>{/if}
  </header>
  <div class="channel-context">
  {#if canUsePlayersChannel(role)&&onChangeChannel}
    <div class="channel-selector" role="group" aria-label="Κανάλι ομάδας" data-testid="mobile-group-channel-selector">
      <button type="button" aria-pressed={initialChannel==='players'} disabled={sending||mutationBusy} onclick={()=>onChangeChannel?.('players')}>Παίκτες</button>
      <button type="button" aria-pressed={initialChannel==='shared'} disabled={sending||mutationBusy} onclick={()=>onChangeChannel?.('shared')}>Κοινή συζήτηση</button>
    </div>
  {/if}
  {#if channelAllowed}<p class="channel-members" data-testid="mobile-group-channel-members">{initialChannel==='players'?'Παίκτες, προπονητές και επιτελείο ομάδας.':'Παίκτες, γονείς και επιτελείο ομάδας.'}</p>{/if}
  </div>
  <div class="app-split-pane chat-views" class:thread-open={threadOpen}>
    <aside class="chat-directory chat-list-view" aria-label="Ομάδες">
      <div class="directory-actions">
        <h2 data-chat-list-heading tabindex="-1">Ομαδικές συζητήσεις</h2>
        <button type="button" class="refresh" disabled={directoryBusy||sending||mutationBusy}
          onclick={()=>void refreshRooms()} aria-label="Ανανέωση ομάδων"><MobileIcon name="refresh" size={15}/>Ανανέωση</button>
      </div>
  {#if directoryBusy}<p role="status">Φόρτωση ομάδων…</p>
  {:else if !rooms.length && !error}
    <p class="empty" role="status">Δεν βρέθηκαν ενεργές ομάδες για αυτόν τον ρόλο.</p>
  {/if}
  {#if rooms.length}
    {#if rooms.length>1}
      <label class="room-search">
        <MobileIcon name="search" size={18}/>
        <input type="search" placeholder="Αναζήτηση ομάδας" aria-label="Αναζήτηση ομάδας" maxlength="100"
          autocomplete="off" bind:value={roomQuery} data-testid="chat-room-search"
          onkeydown={event=>{if(event.key==='Escape' && roomQuery){event.preventDefault();roomQuery='';}}}/>
      </label>
    {/if}
    <div class="rooms" role="group" aria-label="Επιλογή ομάδας">
      {#each matchingRooms as room (room.organization_id+':'+room.group_id)}
        <button type="button" class:active={selected?.organization_id===room.organization_id&&selected?.group_id===room.group_id}
          aria-pressed={selected?.organization_id===room.organization_id&&selected?.group_id===room.group_id}
          disabled={sending||mutationBusy} onclick={()=>void onOpenRoom({...room,channel:initialChannel},initialChannel)}>
          <span class="room-mark" aria-hidden="true"><MobileIcon name="crest" size={18}/></span>
          <span><strong>{room.name}</strong><small>{room.kind==='team'?'Πρώτη ομάδα':'Ακαδημία'} · {initialChannel==='players'?'Παίκτες':'Κοινή συζήτηση'}</small></span>
        </button>
      {:else}
        <p role="status">Δεν βρέθηκε ομάδα. Δοκίμασε άλλο όνομα.</p>
        <button type="button" class="reset" onclick={()=>roomQuery=''}>Όλες οι ομάδες</button>
      {/each}
    </div>
  {/if}
    {#if onPrivate}<button class="open-inbox" type="button" onclick={()=>onPrivate?.(false)}><MobileIcon name="messages" size={18}/><span>Ιδιωτικές συνομιλίες</span><MobileIcon name="arrow" size={16}/></button>{/if}
    </aside>
  {#if selected}
    <section class="thread chat-thread-view" aria-label={'Συζήτηση '+selected.name}>
      <header><button type="button" class="outline thread-list-button" onclick={()=>void onCloseRecord()}><MobileIcon name="back" size={18}/><span class="chat-sr-only">Ομάδες</span></button>
        <span class="thread-avatar team" aria-hidden="true"><MobileIcon name="crest" size={18}/></span>
        <h2 use:focusChatHeading={threadOpen} tabindex="-1">{selected.name}</h2><button type="button" class="outline thread-refresh" disabled={messageBusy||sending||mutationBusy}
        onclick={()=>void loadMessages(false)}><svg aria-hidden="true" width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M20 7v5h-5M4 17v-5h5M6 7a7 7 0 0 1 12-1l2 4M4 14l2 4a7 7 0 0 0 12-1"/></svg><span class="chat-sr-only">Ανανέωση</span></button></header>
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
      <form class="chat-composer" onsubmit={event=>{event.preventDefault();void send();}}>
        <label for="group-message-input">Νέο μήνυμα</label>
        <input id="group-message-input" type="text" bind:value={draft} maxlength="10000"
          disabled={sending||messageBusy||mutationBusy||!!error} placeholder="Γράψε μήνυμα στην ομάδα…" />
        <button class="send" type="submit" disabled={sending||messageBusy||mutationBusy||!!error||!validTextMessage(draft.trim())}>
          <span class="chat-sr-only">{sending?'Αποστολή…':'Αποστολή'}</span><MobileIcon name="arrow" size={19}/>
        </button>
      </form>
      {#if sendError}<p role="alert" class="error">{sendError}</p>{/if}
    </section>
  {:else if rooms.length && !directoryBusy && !error}
    <div class="app-surface empty desktop-chat-hint">Επίλεξε ομάδα για να δεις τη συζήτησή της.</div>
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
  .chat-layout.member-chat{row-gap:12px}.channel-context{min-width:0}.channel-context:empty{display:none}.channel-selector{display:flex;gap:4px;padding:4px;margin:0;max-width:440px;background:var(--lf-surface);border:1px solid var(--lf-line);border-radius:8px}.channel-selector button{flex:1;min-width:0;min-height:44px;padding:9px 12px;border:0;border-radius:5px;background:transparent;color:var(--lf-muted);font:600 13px/1.3 var(--lf-body);cursor:pointer}.channel-selector button[aria-pressed='true']{background:var(--lf-accent);color:var(--lf-on-accent)}.channel-selector button:focus-visible{outline:2px solid var(--lf-accent);outline-offset:3px}.channel-selector button:disabled{opacity:.5;cursor:default}.channel-members{margin:8px 0 0;color:var(--lf-muted);font:400 12px/1.5 var(--lf-body)}
  .new-conversation{display:grid;place-items:center;width:44px;height:44px;padding:0;border:0;border-radius:var(--lf-radius);background:var(--lf-accent);color:var(--lf-on-accent);cursor:pointer}
  .chat-layout .chat-heading {border-inline-start:3px solid var(--lf-accent);padding:12px;background:var(--lf-surface)}
  .chat-layout .chat-heading h1 {font-size:var(--lf-workspace-title)}
  .directory-actions {display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:4px 12px}
  .room-search{display:flex;align-items:center;gap:8px;min-height:46px;padding:0 12px;background:var(--lf-surface);border:1px solid var(--lf-line);color:var(--lf-accent)}
  .room-search input{flex:1;min-width:0;height:44px;border:0;outline:none;background:transparent;color:var(--lf-text);font-size:16px}
  .room-search:focus-within{outline:2px solid var(--lf-accent);outline-offset:2px}
  .directory-actions .refresh,.open-inbox{display:flex;align-items:center;gap:8px;min-height:44px;padding:0;border:0;background:transparent;color:var(--lf-accent);font-size:13px;cursor:pointer}
  .open-inbox{width:100%;margin-top:12px;border-top:1px solid var(--lf-line);text-align:start}
  .open-inbox span{flex:1}
  @media(min-width:780px){.open-inbox,.new-conversation{display:none}}
  @media(max-width:779px){
    .desktop-chat-hint { display:none; }
  }
  .heading-copy{flex:1;min-width:0}
  .heading-copy p{margin:2px 0 0;color:var(--lf-muted);font-size:12px}
  .chat-layout{color:var(--lf-text);font-family:var(--lf-body);font-size:15px}
  .thread header{display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:12px;padding-bottom:12px;border-bottom:1px solid var(--lf-line)}
  .outline{border:1px solid var(--lf-brand-edge);border-radius:8px;background:transparent;color:var(--lf-gold-light);min-height:44px;padding:7px 12px;cursor:pointer}
  .rooms{display:grid;gap:6px;margin:8px 0 0}
  .rooms button{display:flex;align-items:center;gap:12px;text-align:left;background:var(--lf-surface);border:1px solid var(--lf-line);border-radius:var(--lf-radius);color:var(--lf-text);min-height:68px;padding:12px;cursor:pointer}
  .rooms button.active,.rooms button:hover{border-color:var(--lf-accent)}
  .rooms button.active{background:var(--lf-accent-wash)}
  .rooms button.reset{color:var(--lf-accent);min-height:44px;justify-content:center}
  .rooms strong{font-size:16px;font-weight:600}.room-mark{display:grid;place-items:center;flex:0 0 44px;height:44px;border-radius:50%;background:var(--lf-accent-wash);color:var(--lf-accent)}
  .rooms .active .room-mark{background:var(--lf-accent);color:var(--lf-on-accent)}
  .chat-layout .chat-composer input {font-size:16px}
  .chat-layout .messages li p {font-size:16px;line-height:1.5}
  .chat-layout .messages .message-head time {font-size:12px}
  .rooms strong,.rooms small{display:block;overflow-wrap:anywhere}.rooms small{color:var(--lf-muted);font-size:12px;margin-top:4px}
  .thread{min-width:0}
  h2{font:700 16px/1.2 var(--lf-heading);margin:0}
  .chat-directory h2{font:700 13px/1.4 var(--lf-body);text-transform:uppercase;color:var(--lf-muted)}
  .load-more{width:100%;margin:10px 0}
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
  .empty{color:var(--lf-muted);text-align:center;padding:15px}
  .error{border:1px solid #8b433d;border-radius:8px;color:#ffd3cd;background:#301918;padding:11px;margin:12px 0}
</style>
