<script lang="ts">
  import ChoiceSearch from '../../ui/ChoiceSearch.svelte';
  import RecordActions from '../../public/RecordActions.svelte';
  import {onMount} from 'svelte';
  import {SvelteSet} from 'svelte/reactivity';
  import type {MobileAuthController} from '../controller.ts';
  import {ROLE_NAMES,type MobileRole} from '../navigation.ts';
  import type {GroupChatRoom} from '../group-chat.ts';
  import {validPrivateText,type PrivateContact,type PrivateConversation,
    type PrivateMessage} from '../private-chat.ts';
  import {canOpenPrivateChat,canStartPrivateChat} from '../invitation-actions.ts';
  import MobileHoldAction from './MobileHoldAction.svelte';
  import MobileMessageActionMenu from './MobileMessageActionMenu.svelte';
  import MobileIcon from './MobileIcon.svelte';
  import {focusChatHeading} from './chat-focus.ts';
  import './mobile-chat.css';

  interface Props {
    controller: MobileAuthController;
    actorId: string;
    role: MobileRole;
    initialConversation?: string | null;
    initialInvite?: boolean;
    onOpenConversation: (id: string) => Promise<void>;
    onOpenInvite: () => Promise<void>;
    onCloseRecord: (outcome?: 'invite-sent') => Promise<void>;
    onGroups?: () => void;
    onReadConfirmed?: () => void;
  }
  let {controller,actorId,role,initialConversation=null,initialInvite=false,
    onOpenConversation,onOpenInvite,onCloseRecord,onGroups,onReadConfirmed}:Props=$props();
  let rooms=$state<GroupChatRoom[]>([]);
  let roomKey=$state('');
  let contacts=$state<PrivateContact[]>([]);
  let contactId=$state('');
  let conversations=$state<PrivateConversation[]>([]);
  let selected=$state<PrivateConversation|null>(null);
  const canInvite=$derived(canStartPrivateChat(role));
  const composingInvitation=$derived(canInvite && initialInvite && initialConversation===null);
  let messages=$state<PrivateMessage[]>([]);
  let nextOffset=$state<number|null>(null);
  let draft=$state('');
  let menuMessage=$state<PrivateMessage|null>(null);
  let menuConversation=$state<PrivateConversation|null>(null);
  let busy=$state(false),loading=$state(true),messageLoading=$state(false),contactLoading=$state(false);
  let error=$state<string|null>(null),messageError=$state<string|null>(null);
  let sequence=0,contactSequence=0,alive=true;
  const acknowledged=new SvelteSet<string>();
  const receiptPending=new SvelteSet<string>();
  let receiptError=$state<string|null>(null);
  const chosenRoom=$derived(rooms.find(r=>r.organization_id+':'+r.group_id===roomKey));
  const allowedRole=$derived(canOpenPrivateChat(role));

  onMount(()=>{
    alive=true;void refresh();
    return ()=>{alive=false;sequence++;contactSequence++;};
  });
  function fault(e:unknown){
    return e instanceof Error&&e.message.length<=240?e.message:'Η υπηρεσία δεν είναι διαθέσιμη.';
  }
  async function refresh(){
    const request=++sequence;
    ++contactSequence;
    busy=false;loading=true;error=null;selected=null;messages=[];nextOffset=null;
    draft='';messageLoading=false;contactLoading=false;contacts=[];contactId='';conversations=[];rooms=[];
    menuConversation=null;menuMessage=null;
    if(!allowedRole){loading=false;error='Η λειτουργία δεν είναι διαθέσιμη σε αυτόν τον ρόλο.';return;}
    try{
      const [inbox,directory]=await Promise.all([
        controller.getPrivateConversations(),composingInvitation ? controller.getChatRooms() : []
      ]);
      if(!alive||request!==sequence)return;
      conversations=inbox;rooms=directory;loading=false;
      if(!directory.some(room=>room.organization_id+':'+room.group_id===roomKey))
        roomKey=directory.length?directory[0].organization_id+':'+directory[0].group_id:'';
      if(chosenRoom)void loadContacts(chosenRoom);
      if(initialConversation!==null){
        const target=inbox.find(item=>item.id===initialConversation&&item.status==='accepted');
        if(target)void openConversation(target);
        else error='Η ζητούμενη συνομιλία δεν είναι πλέον διαθέσιμη.';
      }
    }catch(e){if(alive&&request===sequence){error=fault(e);conversations=[];rooms=[];}}
    finally{if(alive&&request===sequence)loading=false;}
  }
  async function loadContacts(room:GroupChatRoom){
    if(!canInvite)return;
    const key=room.organization_id+':'+room.group_id,request=++contactSequence;
    contactLoading=true;contacts=[];contactId='';
    try{
      const found=await controller.getPrivateContacts(room);
      if(!alive||request!==contactSequence||roomKey!==key)return;
      contacts=found;
    }catch(e){if(alive&&request===contactSequence&&roomKey===key)error=fault(e);}
    finally{if(alive&&request===contactSequence&&roomKey===key)contactLoading=false;}
  }
  function changeRoom(){
    if(chosenRoom)void loadContacts(chosenRoom);
    else{++contactSequence;contacts=[];contactId='';contactLoading=false;}
  }
  async function invite(){
    const room=chosenRoom,target=contactId;
    if(!canInvite||!room||!target||busy||contactLoading||!contacts.some(c=>c.id===target))return;
    busy=true;error=null;
    try{
      await controller.invitePrivateContact(room,target);
      if(!alive)return;
      await onCloseRecord('invite-sent');
    }catch(e){if(alive)error=fault(e);}
    finally{if(alive)busy=false;}
  }
  async function respond(item:PrivateConversation,accept:boolean){
    if(busy||item.status!=='pending'||item.is_initiator)return;
    if(!accept&&!window.confirm('Να απορριφθεί η πρόσκληση για συνομιλία;'))return;
    busy=true;error=null;
    try{
      await controller.respondPrivateInvitation(item.id,accept);
      if(!alive)return;
      conversations=await controller.getPrivateConversations();
    }catch(e){if(alive)error=fault(e);}
    finally{if(alive)busy=false;}
  }
  async function openConversation(item:PrivateConversation){
    if(busy||item.status!=='accepted')return;
    const request=++sequence;
    receiptError=null;
    selected=item;messages=[];nextOffset=null;messageError=null;draft='';
    menuMessage=null;menuConversation=null;messageLoading=true;
    try{
      const page=await controller.getPrivateMessages(item.id,0);
      if(!alive||request!==sequence||selected?.id!==item.id)return;
      messages=page.messages;nextOffset=page.next_offset;
    }catch(e){if(alive&&request===sequence){messages=[];nextOffset=null;draft='';messageError=fault(e);}}
    finally{if(alive&&request===sequence)messageLoading=false;}
  }
  async function reloadMessages(more=false){
    const item=selected;
    if(!item||messageLoading||busy||(more&&nextOffset===null))return;
    const request=++sequence;
    messageLoading=true;messageError=null;receiptError=null;
    try{
      const offset=more?(nextOffset??0):0;
      const page=await controller.getPrivateMessages(item.id,offset);
      if(!alive||request!==sequence||selected?.id!==item.id)return;
      if(page.next_offset!==null&&page.next_offset<=offset)throw new Error('Μη έγκυρη σελίδα μηνυμάτων.');
      messages=more?[...new Map([...messages,...page.messages].map(m=>[m.id,m])).values()]:page.messages;
      nextOffset=page.next_offset;
    }catch(e){if(alive&&request===sequence){messages=[];nextOffset=null;draft='';messageError=fault(e);}}
    finally{if(alive&&request===sequence)messageLoading=false;}
  }
  function receiptKey(message:PrivateMessage){
    return message.conversation_id+'/'+message.id+':'+message.version;
  }
  async function confirmRead(message:PrivateMessage){
    const conv=selected,key=receiptKey(message),request=sequence;
    if(!alive||!conv||conv.status!=='accepted'||message.conversation_id!==conv.id||
      message.sender_id===actorId||message.is_deleted||messageLoading||
      document.visibilityState!=='visible'||!document.hasFocus()||
      acknowledged.has(key)||receiptPending.has(key)||
      !messages.some(m=>m.id===message.id&&m.version===message.version&&!m.is_deleted))return;
    receiptPending.add(key);receiptError=null;
    try{
      if(!await controller.acknowledgePrivateRead(conv.id,message.id,message.version))
        throw new Error('Read not confirmed.');
      if(alive&&sequence===request&&selected?.id===conv.id){
        acknowledged.add(key);onReadConfirmed?.();
      }
    }catch{
      if(alive&&sequence===request&&selected?.id===conv.id)
        receiptError='Δεν επιβεβαιώθηκε η ανάγνωση. Δοκίμασε ξανά.';
    }finally{receiptPending.delete(key);}
  }
  function seenOnScreen(node:HTMLElement,initial:PrivateMessage){
    let current=initial,visible=false;
    function acknowledge(){if(visible)void confirmRead(current);}
    if(typeof IntersectionObserver==='undefined')return {};
    const observer=new IntersectionObserver(entries=>{
      visible=entries.some(entry=>entry.isIntersecting&&entry.intersectionRatio>=0.75);
      acknowledge();
    },{threshold:0.75});
    observer.observe(node);
    document.addEventListener('visibilitychange',acknowledge);
    window.addEventListener('focus',acknowledge);
    return {update(message:PrivateMessage){current=message;acknowledge();},
      destroy(){visible=false;observer.disconnect();
        document.removeEventListener('visibilitychange',acknowledge);
        window.removeEventListener('focus',acknowledge);}};
  }
  async function send(){
    const item=selected,body=draft.trim();
    if(!item||busy||messageLoading||!validPrivateText(body))return;
    busy=true;messageError=null;
    try{
      const sent=await controller.sendPrivateMessage(item.id,body);
      if(!alive||selected?.id!==item.id)return;
      draft='';
      messages=[sent,...messages.filter(m=>m.id!==sent.id)];
      const page=await controller.getPrivateMessages(item.id,0);
      if(!alive||selected?.id!==item.id)return;
      messages=page.messages;nextOffset=page.next_offset;
      conversations=await controller.getPrivateConversations();
    }catch(e){if(alive&&selected?.id===item.id)messageError=fault(e);}
    finally{if(alive)busy=false;}
  }
  async function mutate(item:PrivateMessage|null,action:'edit'|'delete',content?:string):Promise<boolean>{
    const conv=selected;
    if(!conv||!item||item.sender_id!==actorId||item.is_deleted||busy||messageLoading)return false;
    busy=true;messageError=null;
    try{
      const changed=action==='edit'
        ?await controller.editPrivateMessage(conv.id,item.id,item.version,content??'')
        :await controller.deletePrivateMessage(conv.id,item.id,item.version);
      if(!alive||selected?.id!==conv.id)return false;
      messages=messages.map(m=>m.id===changed.id?changed:m);
      menuMessage=null;
      return true;
    }catch(e){if(alive)messageError=fault(e);return false;}
    finally{if(alive)busy=false;}
  }
  async function hide():Promise<boolean>{
    const conv=menuConversation??selected;
    if(!conv||busy)return false;
    busy=true;messageError=null;
    try{
      const confirmed=await controller.hidePrivateConversationForMe(conv.id);
      if(!confirmed||!alive)return false;
      onReadConfirmed?.();
      if(initialConversation===conv.id){
        await onCloseRecord();
        return true;
      }
      menuConversation=null;
      conversations=await controller.getPrivateConversations();
      return true;
    }catch(e){if(alive)messageError=fault(e);return false;}
    finally{if(alive)busy=false;}
  }
</script>

<section class="private-layout member-chat app-destination" data-testid="mobile-private-chat" aria-label="Ιδιωτικά μηνύματα">
  <header class="chat-heading" class:inside-thread={!!selected}>
    {#if onGroups}<button class="to-groups" type="button" aria-label="Επιστροφή στις ομαδικές συζητήσεις" onclick={onGroups}><MobileIcon name="back" size={18}/></button>{/if}
    <h1 data-chat-list-heading tabindex="-1">Ιδιωτικές συνομιλίες</h1>
    {#if canInvite}<button type="button" class="new-private" aria-expanded={composingInvitation} aria-label={composingInvitation ? 'Κλείσιμο νέας πρόσκλησης' : 'Νέα ιδιωτική συνομιλία'} disabled={busy || loading} onclick={()=>void (composingInvitation ? onCloseRecord() : onOpenInvite())}>
      <MobileIcon name="plus" size={18}/>
    </button>{/if}
    <button type="button" class="outline" disabled={busy||loading} onclick={()=>void refresh()}>Ανανέωση</button>
    <p>{role==='player'?'Προσωπικά μηνύματα με τους προπονητές και το επιτελείο σου. Αποδέξου την πρόσκληση για να απαντήσεις.':'Ιδιωτικές συνομιλίες με μέλη της κοινής σου ομάδας. Κάθε συνομιλία ξεκινά μετά την αποδοχή πρόσκλησης.'}</p>
  </header>
  {#if !allowedRole}<p role="alert">Η λειτουργία δεν είναι διαθέσιμη σε αυτόν τον ρόλο.</p>
  {:else}
    <div class="app-split-pane chat-views" class:thread-open={!!selected}>
    <div class="private-directory chat-list-view">
    {#if loading}<p role="status">Φόρτωση ιδιωτικών συνομιλιών…</p>
    {:else}
      {#if composingInvitation}<section class="invite app-surface" aria-label="Νέα πρόσκληση">
        <h3 use:focusChatHeading={true} tabindex="-1">Νέα ιδιωτική συνομιλία</h3>
        <label for="private-group">Κοινή ομάδα</label>
        <ChoiceSearch title="Κοινή ομάδα">
          <select id="private-group" bind:value={roomKey} disabled={busy} onchange={changeRoom}>
            {#each rooms as room (room.organization_id+room.group_id)}
              <option value={room.organization_id+':'+room.group_id}>{room.name}</option>
            {/each}
          </select>
        </ChoiceSearch>
        <label for="private-contact">Παραλήπτης</label>
        <ChoiceSearch title="Παραλήπτης">
          <select id="private-contact" bind:value={contactId} disabled={busy||contactLoading||!contacts.length}>
            <option value="">Επιλογή επαφής</option>
            {#each contacts as contact (contact.id)}
              <option value={contact.id}>{contact.name} · {ROLE_NAMES[contact.role]}</option>
            {/each}
          </select>
        </ChoiceSearch>
        {#if contactLoading}<p class="hint" role="status">Έλεγχος διαθέσιμων επαφών…</p>{/if}
        <button type="button" class="gold" disabled={busy||!contactId||contactLoading}
          onclick={()=>void invite()}>Αποστολή πρόσκλησης</button>
      </section>{/if}
      <section class="inbox" aria-label="Προσκλήσεις και συζητήσεις">
        <h3>Συνομιλίες και προσκλήσεις</h3>
        {#if conversations.length===0}<p class="hint">Δεν υπάρχουν ακόμη ιδιωτικές συνομιλίες.</p>{/if}
        <div class="conversation-list">
          {#each conversations as conv (conv.id)}
            <div class:current={selected?.id===conv.id} class="conversation">
              {#if conv.status==='accepted'}
                <MobileHoldAction enabled={!busy}
                  label={'Ενέργειες ιδιωτικής συνομιλίας με '+conv.partner_name}
                  onOpen={()=>{menuConversation=conv;menuMessage=null;}}>
                  <div role="button" tabindex="0" class="conversation-target"
                    onclick={()=>void onOpenConversation(conv.id)}
                    onkeydown={e=>{if(e.key==='Enter'||e.key===' '){e.preventDefault();void onOpenConversation(conv.id);}}}>
                    <span class="contact-avatar" aria-hidden="true">{conv.partner_name.trim().charAt(0)}</span><strong>{conv.partner_name}</strong><small>Αποδεκτή · Ιδιωτική · {ROLE_NAMES[conv.partner_role]}</small>
                  </div>
                </MobileHoldAction>
              {:else}
                <div class="conversation-target">
                  <span class="contact-avatar" aria-hidden="true">{conv.partner_name.trim().charAt(0)}</span><strong>{conv.partner_name}</strong>
                  <small>{ROLE_NAMES[conv.partner_role]} · {conv.is_initiator?'Αναμονή αποδοχής':'Νέα αίτηση συνομιλίας'}</small>
                </div>
                {#if !conv.is_initiator}
                  <RecordActions label={'Συνομιλία: '+conv.partner_name} context={`${actorId}:${role}:${conv.id}:${conv.status}:${conv.is_initiator}`}>
                    {#snippet primary()}
                    <button type="button" class="gold" disabled={busy} onclick={()=>void respond(conv,true)}>Αποδοχή</button>
                    {/snippet}
                    {#snippet more()}
                    <button type="button" data-danger disabled={busy} onclick={()=>void respond(conv,false)}>Απόρριψη</button>
                    {/snippet}
                  </RecordActions>
                {/if}
              {/if}
            </div>
          {/each}
        </div>
      </section>
    {/if}
    </div>
    {#if selected}
      <section class="thread chat-thread-view" aria-label={'Ιδιωτική συνομιλία με '+selected.partner_name}>
        <header>
          <button type="button" class="outline thread-list-button" onclick={()=>void onCloseRecord()}><MobileIcon name="back" size={18}/><span class="chat-sr-only">Συνομιλίες</span></button>
          <span class="thread-avatar" aria-hidden="true">{selected.partner_name.trim().charAt(0)}</span>
          <h3 use:focusChatHeading={true} tabindex="-1">{selected.partner_name}</h3>
          <button type="button" class="outline thread-refresh" disabled={busy||messageLoading} onclick={()=>void reloadMessages()}><svg aria-hidden="true" width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M20 7v5h-5M4 17v-5h5M6 7a7 7 0 0 1 12-1l2 4M4 14l2 4a7 7 0 0 0 12-1"/></svg><span class="chat-sr-only">Ανανέωση</span></button>
        </header>
        {#if nextOffset!==null}
          <button type="button" class="outline older" disabled={busy||messageLoading}
            onclick={()=>void reloadMessages(true)}>Παλαιότερα μηνύματα</button>
        {/if}
        {#if messageLoading}<p role="status">Φόρτωση μηνυμάτων…</p>{/if}
        <ol class="messages" aria-live="polite">
          {#each [...messages].reverse() as message (message.id)}
            <li class:own={message.sender_id===actorId} class:deleted={message.is_deleted} use:seenOnScreen={message}>
              <MobileHoldAction enabled={message.sender_id===actorId&&!message.is_deleted&&!busy&&!messageLoading}
                onOpen={()=>{menuMessage=message;menuConversation=null;}} label="Ενέργειες μηνύματος">
                <div class="message-head"><strong>{message.sender_id===actorId?'Εσύ':message.sender_name}</strong>
                  <time datetime={message.created_at}>{new Date(message.created_at).toLocaleString('el-CY',{dateStyle:'short',timeStyle:'short'})}</time>
                </div>
                <p>{message.is_deleted?'Το μήνυμα διαγράφηκε':message.content}</p>
                {#if message.edited_at&&!message.is_deleted}<small>Επεξεργάστηκε</small>{/if}
              </MobileHoldAction>
              {#if !message.is_deleted&&message.sender_id!==actorId}
                {#if acknowledged.has(receiptKey(message))}
                  <small class="read-confirmed">✓ Διαβάστηκε</small>
                {:else}
                  <button type="button" class="outline read-action"
                    disabled={messageLoading||receiptPending.has(receiptKey(message))}
                    onclick={()=>void confirmRead(message)}>
                    {receiptPending.has(receiptKey(message))?'Επιβεβαίωση…':'Σήμανση ως αναγνωσμένο'}
                  </button>
                {/if}
              {/if}
            </li>
          {/each}
        </ol>
        <form class="chat-composer" onsubmit={e=>{e.preventDefault();void send();}}>
          <label for="private-message-input">Νέο ιδιωτικό μήνυμα</label>
          <input id="private-message-input" bind:value={draft} maxlength="10000"
            disabled={busy||messageLoading} placeholder="Γράψε ένα μήνυμα…" />
          <button type="submit" class="gold" disabled={busy||messageLoading||!validPrivateText(draft.trim())}><span class="chat-sr-only">Αποστολή</span><MobileIcon name="arrow" size={19}/></button>
        </form>
        {#if receiptError}<p role="alert" class="error">{receiptError}</p>{/if}
        {#if messageError}<p role="alert" class="error">{messageError}</p>{/if}
      </section>
    {:else if !loading && conversations.some(conversation => conversation.status === 'accepted') && !error}
      <div class="app-surface desktop-chat-hint">Επίλεξε μια αποδεκτή συνομιλία για να δεις τα μηνύματα.</div>
    {/if}
    </div>
    {#if error}<p class="error" role="alert">{error}</p>{/if}
  {/if}
</section>

{#if menuMessage && selected}
  <MobileMessageActionMenu
    context={{kind:'message',role,actorId,senderId:menuMessage.sender_id,
      isDeleted:menuMessage.is_deleted,isParticipant:true,canReply:true,
      canEdit:true,canDelete:true,canReact:false,canSeeReaders:false}}
    content={menuMessage.content}
    onClose={()=>{menuMessage=null;}}
    onEdit={text=>mutate(menuMessage,'edit',text)}
    onDelete={()=>mutate(menuMessage,'delete')}
  />
{/if}
{#if menuConversation && menuConversation.status==='accepted'}
  <MobileMessageActionMenu
    context={{kind:'conversation',role,conversationKind:'private',
      isParticipant:true,canHideForSelf:true}}
    onClose={()=>{menuConversation=null;}}
    onHideChat={hide}
  />
{/if}

<style>
  @media(max-width:779px){.desktop-chat-hint{display:none}}
  .private-layout{color:var(--lf-text);font-family:var(--lf-body);font-size:15px}
  .private-directory{display:grid;gap:12px;min-width:0}
  .thread header{display:flex;justify-content:space-between;align-items:center;gap:12px;flex-wrap:wrap;padding-bottom:12px;border-bottom:1px solid var(--lf-line)}
  h3{font:700 16px/1.2 var(--lf-heading);margin:0 0 10px}
  .to-groups{display:grid;place-items:center;width:44px;height:44px;padding:0;border:0;background:transparent;color:var(--lf-muted);cursor:pointer}
  @media(min-width:780px){.to-groups{display:none}}
  .new-private{display:grid;place-items:center;width:44px;height:44px;padding:0;border:0;border-radius:50%;background:var(--lf-accent);color:#080808;cursor:pointer}
  .new-private[aria-expanded=true] :global(svg){transform:rotate(45deg)}
  .inbox h3{font:700 13px/1.4 var(--lf-body);text-transform:uppercase;color:var(--lf-muted)}
  .contact-avatar{display:grid;place-items:center;grid-row:1 / 3;width:44px;height:44px;border-radius:50%;background:#1a1a1a;color:#a6a6a6;font-size:14px;font-weight:700}
  .hint{color:var(--lf-muted);font-size:14px;line-height:1.55;margin:8px 0}
  label{display:block;font-weight:600;font-size:12px;margin:9px 0 5px}
  select,input{width:100%;background:var(--lf-bg);color:var(--lf-text);border:1px solid var(--lf-line);border-radius:9px;min-height:44px;padding:10px;font:inherit}
  .gold,.outline{min-height:44px;border-radius:8px;padding:8px 12px;cursor:pointer;font:inherit}
  .gold{background:var(--lf-gold);color:#121212;border:1px solid var(--lf-gold);font-weight:700;margin-top:10px}
  .outline{background:transparent;border:1px solid var(--lf-brand-edge);color:var(--lf-gold-light)}
  button:disabled{opacity:.55;cursor:default}
  .conversation-list{display:grid;gap:8px}
  .conversation{border:1px solid var(--lf-line);background:var(--lf-surface);padding:12px;border-radius:var(--lf-radius)}
  .conversation.current{border-color:var(--lf-accent);background:var(--lf-accent-wash)}
  .private-layout .chat-heading{padding:12px;border-inline-start:3px solid var(--lf-accent);background:var(--lf-surface)}
  .private-layout .chat-heading h1{font-size:var(--lf-workspace-title);min-width:min(100%,150px)}
  .private-layout .chat-heading p{font-size:14px;line-height:1.45}
  .private-layout .chat-heading .outline{padding-inline:6px}
  .private-layout .new-private{border-radius:var(--lf-radius)}
  .private-layout :is(input,select),.private-layout .messages li p{font-size:16px}
  .private-layout .messages .message-head time{font-size:12px}
  .conversation.current .contact-avatar {background:var(--lf-accent);color:var(--lf-on-accent)}
  .conversation-target{display:grid;grid-template-columns:44px minmax(0,1fr);column-gap:12px;align-items:center;align-content:center;min-height:44px}.conversation-target[role=button]{cursor:pointer}
  .conversation-target strong,.conversation-target small{display:block}
  .conversation-target strong{color:var(--lf-text);font-size:16px;font-weight:600;overflow-wrap:anywhere}
  .conversation-target small{color:var(--lf-muted);font-size:13px;margin-top:4px}
  .conversation-target:focus-visible{outline:2px solid var(--lf-gold)}
  .older{width:100%;margin:8px 0}
  .messages li.deleted{opacity:.7}
  .read-action{margin-top:8px;font-size:12px;text-align:left}.read-confirmed{display:block;margin-top:7px;color:var(--lf-gold-light);font-size:12px}
  .error{border:1px solid #853c35;background:#2b1c1a;color:#ffcebf;border-radius:8px;padding:10px;font-size:12px}
</style>
