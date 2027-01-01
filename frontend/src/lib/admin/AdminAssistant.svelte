<script lang="ts">
  import {onDestroy,tick} from 'svelte';
  import {get} from 'svelte/store';
  import {assistantScheduleIntents,type AssistantScheduleIntent} from './assistant-schedule.ts';
  import AdminAssistantSchedule from './AdminAssistantSchedule.svelte';
  import type {AdminAuthController,WebAdminSession} from './controller.ts';
  import ZevConversationAction from './ZevConversationAction.svelte';
  import type {ZevConversationTool} from './zev-conversation.ts';
  import ZevConversationBatch from './ZevConversationBatch.svelte';
  import ZevVoicePanel from './ZevVoicePanel.svelte';
  import type {VoiceReplyKind} from './zev-voice.ts';
  import {routeConversation,type FinanceContext,type ReportTask} from './zev-conversation-context.ts';
  import {canOpenZev} from './zev-access.ts';
  import {useAdminInbox} from './admin-inbox.svelte.ts';
  import {workspaceLinkReload} from './workspace-navigation.ts';
  import type {WorkspaceLink} from './workspace-directory.ts';
  import {dashboardCalendarOwners} from './dashboard-calendar.ts';
  import {privateTurn} from './zev-private-api.ts';
  import {AccessChanged,localIntent,answerAssistant,type AssistantReply,type AssistantContext} from './assistant-knowledge.ts';
  import PublicIcon from '../public/PublicIcon.svelte';
  import ContextHint from '../ui/ContextHint.svelte';

  let {user,onChange,onDenied,onSaving,zevAuth}:{
    user:WebAdminSession['user'];onChange:()=>void;onDenied:()=>void;onSaving:(value:boolean)=>void;
    zevAuth?:AdminAuthController
  }=$props();
  const id=$props.id();
  const inbox=useAdminInbox();
  const tools=$derived(assistantScheduleIntents(user));
  const calendar=$derived(dashboardCalendarOwners(user).length>0);
  const zevMode=$derived(!!zevAuth&&canOpenZev(user));
  const prompts=$derived([
    ...(calendar?[['Σήμερα','Τι έχω σήμερα;']]:[]),
    ...(tools.includes('match')?[['Νέος αγώνας','Δημιούργησε αγώνα']]:[]),
    ...(tools.includes('training')?[['Προπόνηση','Νέα προπόνηση']]:[]),
    ...(tools.includes('cancel')?[['Ακύρωση','Ακύρωσε την προπόνηση σήμερα']]:[]),
    ...(!calendar?[['Βοήθεια','Τι μπορείς να κάνεις;']]:[])
  ]);
  let keyboard=$state(false);
  let input=$state(''),waiting=$state(false),saving=$state(false);
  let entries=$state.raw<{question:string;answer:AssistantReply;chat?:boolean}[]>([]);
  let pending=$state.raw<{intent:AssistantScheduleIntent;prompt:string}>();
  let zevPending=$state.raw<ZevConversationTool>();
  let zevBatch=$state.raw<ReportTask[]>();
  let finance=$state.raw<FinanceContext|null>(null);
  let voicePanel=$state<{beginTurn:()=>void;reply:(text:string,kind?:VoiceReplyKind)=>void;stop:()=>void}>();
  let context=$state.raw<AssistantContext>({});
  let active:AbortController|undefined;
  let transcript=$state<HTMLDivElement>();
  let field=$state<HTMLInputElement>();
  onDestroy(()=>active?.abort());

  function clear(){
    if(saving||pending||zevPending||zevBatch)return;
    active?.abort();
    active=undefined;
    voicePanel?.stop();
    input='';waiting=false;entries=[];context={};finance=null;
    field?.focus({preventScroll:true});
  }
  async function scroll(){
    await tick();
    if(transcript)transcript.scrollTop=transcript.scrollHeight;
  }
  function finish(message:string,changed:boolean,link?:WorkspaceLink){
    pending=undefined;zevPending=undefined;zevBatch=undefined;
    saving=false;
    onSaving(false);
    entries=[...entries.slice(0,-1),{question:entries.at(-1)?.question??'',answer:{text:message,links:link?[link]:[]}}];
    if(changed)onChange();
    voicePanel?.reply(message,'result');
    void scroll();
    void tick().then(()=>field?.focus({preventScroll:true}));
  }
  async function readInbox(){
    const identity=inbox.identity();
    if(!identity)return null;
    await inbox.load();
    const snapshot=get(inbox);
    return snapshot.status==='ready'&&snapshot.key===identity&&identity===inbox.identity()?snapshot.groups:null;
  }
  async function ask(value:string){
    const question=value.trim();
    if(!question||waiting||pending||zevPending||zevBatch||saving)return;
    voicePanel?.beginTurn();
    const controller=new AbortController();
    active=controller;
    waiting=true;input='';
    const timer=setTimeout(()=>controller.abort(),zevMode?85000:15000);
    try{
      if(zevMode){
        const routed=routeConversation(question,finance);
        // A new task has no inherited authority. Only its verified result can
        // establish the next finance context; unrelated turns clear it.
        finance=null;
        if(routed.kind!=='fallback'){
          context={};
          if(routed.kind==='batch'){
            entries=[...entries.slice(-5),{question,answer:{text:routed.message}}];
            zevBatch=routed.tasks;
          }else if(routed.kind==='tool'){
            entries=[...entries.slice(-5),{question,answer:{text:routed.message}}];
            zevPending=routed.tool;
          }else if(routed.kind==='schedule'){
            if(!tools.includes(routed.intent)){
              entries=[...entries.slice(-5),{question,answer:{text:'Η ενέργεια δεν επιτρέπεται για τον λογαριασμό σου.'}}];
            }else{
              context={owner:routed.owner};
              entries=[...entries.slice(-5),{question,answer:{text:'Έλεγξε την ομάδα και τα στοιχεία πριν επιβεβαιώσεις.'}}];
              pending={intent:routed.intent,prompt:routed.prompt};
            }
          }else entries=[...entries.slice(-5),{question,answer:{text:routed.message}}];
          const review=!!(pending||zevPending||zevBatch);
          const automatic=routed.kind==='tool'&&(routed.tool.kind==='safety'||routed.tool.kind==='fees'&&!!routed.tool.month);
          voicePanel?.reply(entries.at(-1)?.answer.text??'',automatic?'progress':review?'review':'result');
          return;
        }
        // Keep private club results, links and tool instructions out of model context.
        // Generated replies are only displayed and spoken, never routed as commands.
        const intent=localIntent(question);
        if(intent==='unknown'||intent==='help'){
          context={};
          const last=entries.at(-1);
          const prior=last?.chat && question.length<=180 ?
            'Previous: '+last.question.slice(0,100)+' / '+last.answer.text.slice(0,160)+'\nNow: ':'';
          const language=/\p{Script=Greek}/u.test(question)?'el-GR':'en-US';
          let response:string;
          try{
            const reply=await privateTurn('answer',{language,text:prior+question},controller.signal);
            if(!reply.text)throw Error('Empty answer');
            response=reply.text;
          }catch(error){
            if(error instanceof AccessChanged||controller.signal.aborted)throw error;
            const text='Η ιδιωτική συνομιλία δεν είναι διαθέσιμη. Δοκίμασε ξανά σε λίγο.';
            entries=[...entries.slice(-5),{question,answer:{text}}];
            voicePanel?.reply(text);
            return;
          }
          entries=[...entries.slice(-5),{question,answer:{text:response},chat:true}];
          voicePanel?.reply(response);
          return;
        }
      }
      const answer=await answerAssistant(user,question,context,controller.signal,readInbox);
      controller.signal.throwIfAborted();
      context=answer.context??{};
      entries=[...entries.slice(-5),{question,answer}];
      if(answer.action){
        const explicit=/(?:^|\s)[ukκ]\s*\d{1,2}/iu.test(question);
        pending={intent:answer.action,prompt:question+(!explicit&&context.group?' '+context.group:'')};
      }
      voicePanel?.reply(answer.text,pending?'review':'result');
    }catch(error){
      if(active!==controller)return;
      if(error instanceof AccessChanged){
        voicePanel?.stop();entries=[];context={};finance=null;onDenied();
      }
      entries=[...entries.slice(-5),{question,answer:{text:error instanceof AccessChanged
        ?'Η πρόσβαση άλλαξε. Έλεγξε τον λογαριασμό σου.'
        :'Δεν μπόρεσα να επαληθεύσω τα στοιχεία. Δοκίμασε ξανά.'}}];
      if(!(error instanceof AccessChanged))voicePanel?.reply('','error');
    }finally{
      clearTimeout(timer);
      if(active===controller){
        active=undefined;waiting=false;
        void scroll();
      }
    }
  }
</script>

<section class="assistant" aria-labelledby={id+'-title'} data-testid="admin-assistant">
  <header>
    <h2 id={id+'-title'}>
      <svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linejoin="round" aria-hidden="true">
        <path d="M10 3c1.2 6.4 2.6 7.8 9 9-6.4 1.2-7.8 2.6-9 9-1.2-6.4-2.6-7.8-9-9 6.4-1.2 7.8-2.6 9-9Z"/>
        <path d="M19 1v6m-3-3h6"/>
      </svg>
      {zevMode?'ZÆVROX · ZEV':'Βοηθός συλλόγου'}
    </h2>
    {#if (entries.length||waiting) && !pending && !zevPending && !zevBatch}
      <button type="button" class="quiet" onclick={clear} data-testid="assistant-clear">Καθαρισμός</button>
    {/if}
    {#if zevMode&&!pending&&!zevPending&&!zevBatch}
      <button type="button" aria-expanded={keyboard} data-testid="zev-keyboard" aria-label="Πληκτρολόγιο"
        onclick={()=>{keyboard=!keyboard;if(keyboard)void tick().then(()=>field?.focus());}}>
        <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" aria-hidden="true">
          <rect x="1" y="5" width="22" height="14" rx="3"/><path stroke-width="2" stroke-dasharray="2 2" d="M5 9h15M5 12h15"/><path d="M8 16h8"/>
        </svg>
      </button>
    {/if}
    <ContextHint label="Πώς λειτουργεί ο βοηθός" context={JSON.stringify([user.role,waiting,entries.length])}
      text={zevMode?'Η ιδιωτική AI απαντά σε γενικές ερωτήσεις και μπορεί να κάνει λάθη. Θυμάται την προηγούμενη γενική ερώτηση και απάντηση για τη συνέχεια. Οι αλλαγές απαιτούν επιβεβαίωση.':"Χρησιμοποιώ τα στοιχεία που επιτρέπει ο ρόλος σου. Η συνομιλία μένει σε αυτή τη σελίδα. Για δυσνόητα αιτήματα, η προαιρετική υπηρεσία AI λαμβάνει μόνο λέξεις από προκαθορισμένο λεξιλόγιο. Μη γράφεις προσωπικά στοιχεία. Οι αλλαγές απαιτούν επιβεβαίωση."}/>
  </header>
  {#if zevMode}
    <ZevVoicePanel bind:this={voicePanel} onDenied={onDenied} blocked={waiting||saving||!!pending||!!zevPending||!!zevBatch} onCommand={value=>void ask(value)}/>
  {/if}
  {#if entries.length}
    <div bind:this={transcript} class="transcript" role="log" aria-label="Συνομιλία" data-testid="assistant-log">
      {#each entries as entry}
        <p class="question">{entry.question}</p>
        <p class="answer">{entry.answer.text}</p>
        {#each entry.answer.links??[] as link}
          <a href={link.href} data-sveltekit-reload={workspaceLinkReload(link.href)||undefined}>{link.name} <PublicIcon name="arrow" size={14}/></a>
        {/each}
      {/each}
    </div>
  {/if}
  {#if zevBatch && zevAuth && zevMode}
    <ZevConversationBatch auth={zevAuth} tasks={zevBatch} onDone={finish}
      onDismiss={()=>finish('Η συνδυασμένη εργασία έκλεισε.',false)}
      onFinanceObserved={value=>finance=value}
      onDenied={()=>{voicePanel?.stop();zevBatch=undefined;entries=[];context={};finance=null;saving=false;onSaving(false);onDenied();}}
      onBusyChange={value=>{saving=value;onSaving(value);}}/>
  {:else if zevPending && zevAuth && zevMode}
    <ZevConversationAction auth={zevAuth} tool={zevPending} onDone={finish}
      onDismiss={()=>finish('Η ενέργεια έκλεισε.',false)}
      onFinanceObserved={value=>finance=value}
      onDenied={()=>{voicePanel?.stop();zevPending=undefined;entries=[];context={};finance=null;saving=false;onSaving(false);onDenied();}}
      onBusyChange={value=>{saving=value;onSaving(value);}}/>
  {:else if pending}
    <AdminAssistantSchedule {user} intent={pending.intent} prompt={pending.prompt} owner={context.owner}
      onDone={finish} onDismiss={()=>finish('Η ενέργεια έκλεισε.',false)}
      onBusyChange={value=>{saving=value;onSaving(value);}} onDenied={()=>{voicePanel?.stop();finance=null;onDenied();}}/>
  {:else}
    {#if !zevMode||keyboard}
    <label for={id+'-prompt'}>{zevMode?'Γράψε στον ZEV':'Μήνυμα στον βοηθό'}</label>
    <form onsubmit={event=>{event.preventDefault();void ask(input);}}>
      <input id={id+'-prompt'} type="text" aria-label={zevMode?'Γράψε στον ZEV':'Μήνυμα στον βοηθό'} bind:this={field} bind:value={input}
        placeholder={calendar?'Ρώτησε ή δώσε μια εντολή…':'Τι θέλεις να βρεις;'}
        maxlength="500" autocomplete="off" disabled={waiting} data-testid="assistant-input"/>
      <button type="submit" class="send" disabled={waiting||!input.trim()} aria-label="Αποστολή" data-testid="assistant-send">
        <svg viewBox="0 0 24 24" width="21" height="21" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 20V4m-7 7 7-7 7 7"/></svg>
      </button>
    </form>
    {/if}
    {#if waiting}<p class="hint" role="status">Ελέγχω τα στοιχεία…</p>
    {:else if !zevMode&&!entries.length}
      <div class="examples">
        {#each prompts as choice}
          <button type="button" onclick={()=>void ask(choice[1])}>{choice[0]}</button>
        {/each}
      </div>
    {/if}
  {/if}
</section>

<style>
  .assistant { min-width:0; display:grid; border-top:1px solid var(--admin-line); padding:0 clamp(12px,1.2vw,18px) 9px; }
  header,h2,.examples,a,form { display:flex; align-items:center; gap:7px; }
  h2 { flex:1; margin:0; font:650 1rem/1.3 var(--admin-type); }
  h2 svg { color:var(--admin-gold); flex:none; }
  .assistant button { display:inline-grid; place-items:center; background:none; padding:0 6px; border:0; color:var(--admin-muted); font:550 .8125rem/1.2 var(--admin-type); }
  .assistant button:hover:not(:disabled) { color:var(--admin-gold); }
  form { background:var(--admin-ink); border:1px solid var(--admin-border); border-radius:var(--admin-radius); gap:0; padding:2px; margin-block-start:5px; }
  form:focus-within { border-color:var(--admin-gold); }
  .assistant form input { flex:1; min-width:0; font-size:1rem; border:0; background:none; outline:0; padding:8px; }
  .assistant .send { background:var(--admin-gold); color:var(--admin-ink); width:44px; flex:none; border-radius:6px; }
  .assistant .send:hover:not(:disabled) { background:var(--admin-text); color:var(--admin-ink); }
  .examples { flex-wrap:wrap; gap:0 5px; margin:4px 0 -6px; }
  .examples button { position:relative; isolation:isolate; padding-inline:9px; }
  .examples button::before { content:''; position:absolute; inset:6px 0; z-index:-1; border-radius:6px; background:var(--admin-elevated); }
  .transcript { overflow:auto; max-height:min(38dvh,18rem); min-width:0; margin-bottom:10px; scrollbar-width:thin; overscroll-behavior:contain; }
  .assistant p { margin:0; font:450 .9rem/1.5 var(--admin-type); overflow-wrap:anywhere; white-space:pre-line; }
  .assistant .question { color:var(--admin-gold); background:var(--admin-tint); padding:6px 10px; border-radius:9px 9px 1px 9px; margin:8px 0 8px auto; width:fit-content; max-width:90%; }
  .assistant .hint { margin-block:8px; color:var(--admin-muted); font-size:.8125rem; }
  .transcript a { font-size:.875rem; min-height:44px; width:fit-content; }
  @media(max-width:460px){ .examples { display:grid; grid-template-columns:repeat(2,minmax(0,1fr)); } }
</style>
