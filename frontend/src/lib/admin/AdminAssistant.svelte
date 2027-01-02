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
  import ZevArticleDraft from './ZevArticleDraft.svelte';
  import {useZevDock} from './ZevMini.svelte';
  import type {Activity} from './zev-neural.ts';
  import type {VoiceReplyKind} from './zev-voice.ts';
  import {routeConversation,type FinanceContext,type ReportTask} from './zev-conversation-context.ts';
  import {canOpenZev} from './zev-access.ts';
  import {useAdminInbox} from './admin-inbox.svelte.ts';
  import {workspaceLinkReload} from './workspace-navigation.ts';
  import type {WorkspaceLink} from './workspace-directory.ts';
  import {dashboardCalendarOwners} from './dashboard-calendar.ts';
  import {connectedRequest,type Connection} from './zev-connected.ts';
  import {runConnection,confirmConnection,recall,type ConnectedReply,type Review} from './zev-connected-api.ts';
  import type {WebResult} from './zev-web.ts';
  import {formats,formatKeys,type Format} from './zev-creations.ts';
  import {researchTopics} from './zev-research.ts';
  import {privateTurn,VoiceBusy} from './zev-private-api.ts';
  import {inputMode,privateInputLimit,privatePrompt} from './zev-chat-input.ts';
  import {AccessChanged,localIntent,answerAssistant,type AssistantContext} from './assistant-knowledge.ts';
  import PublicIcon from '../public/PublicIcon.svelte';
  import ContextHint from '../ui/ContextHint.svelte';

  let {user,onChange,onDenied,onSaving=()=>{},zevAuth,onClose}:{
    user:WebAdminSession['user'];onChange:()=>void;onDenied:()=>void;onSaving?:(value:boolean)=>void;
    zevAuth?:AdminAuthController;onClose?:()=>void
  }=$props();
  const id=$props.id();
  const dock=useZevDock();
  const compact=$derived(!!dock&&!dock.home);
  const immersive=$derived(dock?.immersive===true);
  const inbox=useAdminInbox();
  const tools=$derived(assistantScheduleIntents(user));
  const calendar=$derived(dashboardCalendarOwners(user).length>0);
  const zevMode=$derived(!!zevAuth&&canOpenZev(user));
  const greetingName=$derived([user.name.trim().split(/\s+/u)[0],user.username.trim()]
    .find(value=>/^[\p{L}\p{N}][\p{L}\p{M}\p{N}_.’'-]{0,39}$/u.test(value))??'');
  const prompts=$derived([
    ...(calendar?[['Σήμερα','Τι έχω σήμερα;']]:[]),
    ...(tools.includes('match')?[['Νέος αγώνας','Δημιούργησε αγώνα']]:[]),
    ...(tools.includes('training')?[['Προπόνηση','Νέα προπόνηση']]:[]),
    ...(tools.includes('cancel')?[['Ακύρωση','Ακύρωσε την προπόνηση σήμερα']]:[]),
    ...(!calendar?[['Βοήθεια','Τι μπορείς να κάνεις;']]:[])
  ]);
  let work=$state<Activity>('thinking');
  let input=$state(''),waiting=$state(false),saving=$state(false);
  let review=$state.raw<Review>();
  let publicQuestion=$state('');
  let outputFormat=$state<Format|''>('');
  let lesson=$state('');
  let entries=$state.raw<{question:string;answer:ConnectedReply;chat?:boolean;connection?:Connection;failed?:boolean}[]>([]);
  let pending=$state.raw<{intent:AssistantScheduleIntent;prompt:string}>();
  let zevPending=$state.raw<ZevConversationTool>();
  let zevBatch=$state.raw<ReportTask[]>();
  // A pending public question is local until the user actually sends it.
  const activity=$derived<Activity>(saving?
    (review?.kind==='web'||review?.kind==='research'?'web':'task'):
    waiting?work:review||pending||zevPending||zevBatch?'review':'idle');
  $effect(()=>{if(dock)dock.activity=activity;});
  let finance=$state.raw<FinanceContext|null>(null);
  let voicePanel=$state<{beginTurn:()=>void;reply:(text:string,kind?:VoiceReplyKind)=>void;stop:()=>void}>();
  let context=$state.raw<AssistantContext>({});
  let active:AbortController|undefined;
  let transcript=$state<HTMLDivElement>();
  let field=$state<HTMLInputElement|HTMLTextAreaElement>();
  onDestroy(()=>{active?.abort();active=undefined;});

  function prepareDraft(web:WebResult){
    if(!web.draft||review||waiting||saving||document.hidden||entries.at(-1)?.answer.web!==web)return;
    review={kind:'saveDraft',draft:web.draft,id:web.draft.id,el:web.el};
  }
  function prepareLesson(){
    const last=entries.at(-1);
    if(!last?.chat||review||waiting||saving||document.hidden||!zevMode)return;
    const id=crypto.randomUUID();
    lesson=last.answer.text;
    review={kind:'saveDraft',id,el:/\p{Script=Greek}/u.test(last.question),
      draft:{id,expected_revision:0,scope:'general',kind:'note',title:'',body:'',
        state:'draft',source_url:null,expires_on:new Date(Date.now()+30*86400000).toISOString().slice(0,10)}};
  }
  function hideResearch(){
    if(!document.hidden||!zevMode)return;
    if(waiting){active?.abort();active=undefined;waiting=false;}
    if(review?.kind==='web'||review?.kind==='saveDraft'){
      active?.abort();active=undefined;review=undefined;publicQuestion='';lesson='';
      saving=false;onSaving(false);
    }
    entries=entries.filter(entry=>!entry.failed&&!entry.answer.web&&
      !['web','creations','internet','player','platform','evolution','sites'].includes(entry.connection??''));
  }

  function clear(){
    if(saving||review||pending||zevPending||zevBatch)return;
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
  async function decide(approve:boolean){
    if(!review||!zevMode||!zevAuth||saving||document.hidden)return;
    const cmd=review.kind==='web'?{...review,query:publicQuestion.trim(),format:outputFormat||undefined}:
      review.kind==='saveDraft'&&review.draft.kind==='note'?{...review,draft:{...review.draft,
        title:lesson.trim().replace(/\s+/gu,' ').slice(0,95).trim(),body:lesson.trim()}}:review;
    const session=zevAuth.captureSessionGeneration();
    if(!zevAuth.isSessionCurrent(session))return;
    if(!approve){
      review=undefined;
      publicQuestion='';
      if(cmd.kind==='saveDraft'){lesson='';return;}
      if(cmd.kind==='web'){
        entries=entries.slice(0,-1);
        voicePanel?.reply(cmd.el?'Ακύρωση αναζήτησης.':'Search cancelled.');
        return;
      }
      finish(cmd.el?'Ακύρωση. Δεν έγινε καμία αλλαγή.':'Cancelled. Nothing was changed.',false);
      return;
    }
    if(cmd.kind==='web'&&(cmd.query.length<3||cmd.query.length>240))return;
    const controller=new AbortController();
    active=controller;saving=true;onSaving(true);
    try{
      const answer=await confirmConnection(cmd,controller.signal);
      if(controller.signal.aborted||!zevAuth.isSessionCurrent(session))return;
      if(cmd.kind==='saveDraft')entries=[...entries.slice(-5),{question:'',answer}];
      else entries=[...entries.slice(0,-1),{question:cmd.kind==='web'?cmd.query:entries.at(-1)?.question??'',answer,connection:cmd.kind}];
      voicePanel?.reply(answer.text);
    }catch(error){
      if(controller.signal.aborted||!zevAuth.isSessionCurrent(session))return;
      if(error instanceof AccessChanged){voicePanel?.stop();entries=[];onDenied();return;}
      const text=cmd.kind==='web'?(cmd.el?'Δεν επιβεβαιώθηκε αναζήτηση με πηγές. Δεν αποθηκεύτηκε γνώση.':
        'I couldn’t confirm a web search with usable sources. No knowledge was saved.'):
        cmd.el?'Δεν επιβεβαιώθηκε το αποτέλεσμα. Έλεγξε το ιστορικό του ZEV πριν προσπαθήσεις ξανά.':
        'I could not confirm the result. Check ZEV history before trying again.';
      entries=[...entries.slice(-5),{question:'',answer:{text}}];
      voicePanel?.reply(text,'error');
    }finally{
      if(active===controller){review=undefined;publicQuestion='';lesson='';active=undefined;saving=false;onSaving(false);void scroll();}
    }
  }
  async function ask(value:string){
    const question=zevMode?value:value.trim();
    if(!question.trim()||waiting||review||pending||zevPending||zevBatch||saving||document.hidden||compact&&!dock?.open&&!immersive)return;
    const session=zevAuth?.captureSessionGeneration()??null;
    const current=()=>!!zevAuth?.isSessionCurrent(session)&&!document.hidden;
    if(zevMode&&!current())return;
    if(zevMode&&inputMode(question)==='too-long'){
      const text='Το κείμενο ξεπερνά το όριο των 2.000 χαρακτήρων. Χώρισέ το σε μικρότερα πλήρη τμήματα. Δεν στάλθηκε τίποτα.';
      entries=[...entries.slice(-5),{question:'',answer:{text}}];
      voicePanel?.reply(text,'error');return;
    }
    const readOnly=zevMode&&inputMode(question)==='read-only';
    let displayQuestion=question;
    voicePanel?.beginTurn();
    const controller=new AbortController();
    active=controller;
    work='thinking';waiting=true;input='';
    const timer=setTimeout(()=>controller.abort(),zevMode?85000:15000);
    try{
      if(zevMode){
        const request=readOnly?null:connectedRequest(question,entries.at(-1)?.connection);
        if(request){
          work=['check','improve','report','assign','engineering','health','creations','internet','memory',
            'player','platform','evolution','sites'].includes(request.kind)?'task':'thinking';
          if(request.kind==='player')displayQuestion=request.el?'Αναζήτηση παίκτη':'Player search';
          finance=null;context={};
          const answer=await runConnection(request,controller.signal,user,current);
          controller.signal.throwIfAborted();
          if(!current())return;
          review=answer.review;
          if(review?.kind==='web'){publicQuestion=review.query;outputFormat=review.format??'';}
          entries=[...entries.slice(-5),{question:displayQuestion,answer,connection:request.kind}];
          voicePanel?.reply(answer.text,review?'review':'result');
          return;
        }
        const routed=readOnly?{kind:'fallback' as const}:routeConversation(question,finance);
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
        const intent=readOnly?'unknown':localIntent(question);
        if(intent==='unknown'||intent==='help'){
          context={};
          const remembered=readOnly?null:await recall(question,/\p{Script=Greek}/u.test(question),controller.signal).catch(error=>{
            if(error instanceof AccessChanged||controller.signal.aborted)throw error;
            return null;
          });
          controller.signal.throwIfAborted();
          if(!current())return;
          if(remembered){
            entries=[...entries.slice(-5),{question,answer:remembered}];
            voicePanel?.reply(remembered.text);
            return;
          }
          const prompt=privatePrompt(question,entries.at(-1));
          const language=/\p{Script=Greek}/u.test(question)?'el-GR':'en-US';
          let response:string;
          try{
            const reply=await privateTurn('answer',{language,text:prompt},controller.signal);
            if(controller.signal.aborted||!current())return;
            if(!reply.text)throw Error('Empty answer');
            response=reply.text;
          }catch(error){
            if(error instanceof AccessChanged||controller.signal.aborted)throw error;
            if(!current())return;
            const text=error instanceof VoiceBusy&&error.retryAfter?
              (language==='el-GR'?'Η φωνή είναι απασχολημένη. Δοκίμασε ξανά σε '+error.retryAfter+'″.':
                'Voice is busy. Try again in '+error.retryAfter+' s.'):
              'Η ιδιωτική συνομιλία δεν είναι διαθέσιμη. Δοκίμασε ξανά σε λίγο.';
            entries=[...entries.slice(-5),{question,answer:{text}}];
            if(error instanceof VoiceBusy)voicePanel?.stop();
            else voicePanel?.reply(text,'error');
            return;
          }
          entries=[...entries.slice(-5),{question,answer:{text:response},chat:true}];
          voicePanel?.reply(response);
          return;
        }
      }
      work='task';
      const answer=await answerAssistant(user,question,context,controller.signal,readInbox);
      controller.signal.throwIfAborted();
      if(zevMode&&!current())return;
      context=answer.context??{};
      entries=[...entries.slice(-5),{question,answer}];
      if(answer.action){
        const explicit=/(?:^|\s)[ukκ]\s*\d{1,2}/iu.test(question);
        pending={intent:answer.action,prompt:question+(!explicit&&context.group?' '+context.group:'')};
      }
      voicePanel?.reply(answer.text,pending?'review':'result');
    }catch(error){
      if(active!==controller||zevMode&&!current())return;
      if(error instanceof AccessChanged){
        voicePanel?.stop();entries=[];context={};finance=null;onDenied();
        displayQuestion='';
      }
      entries=[...entries.slice(-5),{question:displayQuestion,failed:true,answer:{text:error instanceof AccessChanged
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

<svelte:document onvisibilitychange={hideResearch}/>
<section class="assistant" class:zaevrox={zevMode} class:compact aria-labelledby={id+'-title'} data-testid="admin-assistant">
  <header>
    {#if compact}
      <h2 id={id+'-title'}><a href="/admin/zev" title="Άνοιγμα Catreen">Catreen</a></h2>
    {:else if zevMode}
      <h1 id={id+'-title'}>
        <svg width="30" height="32" viewBox="0 0 32 34" fill="none" stroke="currentColor" aria-hidden="true">
          <path d="M16 1.6 29.5 9.3V25L16 32.4 2.5 25V9.3Z" stroke-width="1.5"/>
          <path d="M9 11H22L10 23H23" stroke-width="2.6" stroke-linejoin="round"/>
          <circle cx="23" cy="23" r="2" fill="currentColor"/>
        </svg>
        Catreen
      </h1>
    {:else}
    <h2 id={id+'-title'}>
      <svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linejoin="round" aria-hidden="true">
        <path d="M10 3c1.2 6.4 2.6 7.8 9 9-6.4 1.2-7.8 2.6-9 9-1.2-6.4-2.6-7.8-9-9 6.4-1.2 7.8-2.6 9-9Z"/>
        <path d="M19 1v6m-3-3h6"/>
      </svg>
      Βοηθός συλλόγου
    </h2>
    {/if}
    {#if (entries.length||waiting) && !review && !pending && !zevPending && !zevBatch}
      <button type="button" class="quiet" onclick={clear} data-testid="assistant-clear">Καθαρισμός</button>
    {/if}
    {#if compact}
      <button id="zev-mini-close" type="button" class="control" data-testid="zev-mini-close"
        aria-label={immersive?'Κλείσιμο πεδίου κειμένου':'Κλείσιμο Catreen και διακοπή ακρόασης'} onclick={onClose}><PublicIcon name="close" size={20}/></button>
    {:else if zevMode}
      <a href="/admin/zev/settings" class="control" aria-label="Ρυθμίσεις ZEV" title="Ρυθμίσεις ZEV" data-testid="zev-control-link">
        <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" aria-hidden="true">
          <path stroke-linejoin="round" d="m9.5 2-.7 2.4-2.1 1.2-2.5-.5L2 9l1.8 1.7v2.6L2 15l2.2 3.9 2.5-.5 2.1 1.2.7 2.4h5l.7-2.4 2.1-1.2 2.5.5L22 15l-1.8-1.7v-2.6L22 9l-2.2-3.9-2.5.5-2.1-1.2-.7-2.4z"/><circle cx="12" cy="12" r="3.5"/>
        </svg>
      </a>
    {:else}
    <ContextHint label="Πώς λειτουργεί ο βοηθός" context={JSON.stringify([user.role,waiting,entries.length])}
      text={"Χρησιμοποιώ τα στοιχεία που επιτρέπει ο ρόλος σου. Η συνομιλία μένει σε αυτή τη σελίδα. Για δυσνόητα αιτήματα, η προαιρετική υπηρεσία AI λαμβάνει μόνο λέξεις από προκαθορισμένο λεξιλόγιο. Μη γράφεις προσωπικά στοιχεία. Οι αλλαγές απαιτούν επιβεβαίωση."}/>
    {/if}
  </header>
  {#if zevMode&&(!compact||dock?.open||immersive)}
      <ZevVoicePanel {compact} {immersive} {activity} {greetingName} auth={zevAuth} userId={user.id} expiresAt={zevAuth?.getState().session?.expires_at}
        bind:this={voicePanel} onDenied={onDenied} blocked={!!review||waiting||saving||!!pending||!!zevPending||!!zevBatch}
        onCommand={value=>void ask(value)}/>
  {/if}
  {#if immersive&&dock}
    <div class="immersive-help" data-testid="catreen-fallback-status">
      <p role="status">{dock.rendererMessage}</p>
      {#if ['unavailable','unloaded','reload-required'].includes(dock.rendererStatus)}
        <button type="button" data-testid="catreen-renderer-retry" onclick={()=>dock.retryRenderer?.()}>
          {dock.rendererStatus==='reload-required'?'Επαναφόρτωση σελίδας':'Φόρτωση 3D'}
        </button>
      {/if}
      <nav aria-label="Πλοήγηση Catreen">
        <a href="/admin/zev/settings" data-testid="catreen-settings-link">Ρυθμίσεις και εργασίες</a>
        <a href="/admin?view=overview">Επιστροφή στη διαχείριση</a>
      </nav>
    </div>
  {/if}
  <div class:conversation={zevMode}>
  {#if entries.length}
    <div bind:this={transcript} class="transcript" role="log" aria-label="Συνομιλία" data-testid="assistant-log">
      {#each entries as entry}
        {#if entry.question}<p class="question">{entry.question}</p>{/if}
        {#if entry.answer.web}
          {@const web=entry.answer.web}
          <p class="hint">{web.el?'Αναζήτηση ιστού · Έλεγξε τις πηγές':'Web search · Check the sources'} · {web.date}</p>
          <p class="answer">{#each web.parts as part}{#if part.url}<a class="source" href={part.url} target="_blank" rel="noopener noreferrer">{part.text}</a>{:else}{part.text}{/if}{/each}</p>
          {#if entry.answer.lesson}
            <p class="hint">{web.el?'Ελεγμένη οδηγία συλλόγου · ιδιωτική':'Reviewed club guidance · private'}</p>
            <p class="answer">{entry.answer.lesson}</p>
          {/if}
          {#if entries.at(-1)===entry&&!review&&!waiting&&zevMode}
            {#if entry.answer.article&&zevAuth}
              {#key entry.answer.article}
                <ZevArticleDraft auth={zevAuth} item={entry.answer.article} disabled={saving}/>
              {/key}
            {/if}
            {#if web.draft}
              <button type="button" class="draft" onclick={()=>prepareDraft(web)}>{web.el?'Ετοιμασία προσχεδίου γνώσης':'Prepare knowledge draft'}</button>
            {:else}
              <p class="hint">{web.el?'Το μήκος ή η διεύθυνση πηγής δεν υποστηρίζεται στη βιβλιοθήκη.':'The length or source URL is incompatible with the library.'}</p>
            {/if}
          {/if}
        {:else}
          <p class="answer">{entry.answer.text}</p>
          {#if entry.chat&&entries.at(-1)===entry&&!review&&!waiting&&zevMode}
            <button type="button" class="draft" onclick={prepareLesson}>{(/\p{Script=Greek}/u.test(entry.question))?'Ετοιμασία σημείωσης':'Prepare lesson'}</button>
          {/if}
          {#if entry.answer.source}<a href={entry.answer.source} target="_blank" rel="noopener noreferrer">Πηγή · {entry.answer.source}</a>{/if}
        {/if}
        {#if entry.answer.details}
          <details class="evidence"><summary>Στοιχεία ελέγχου · Details</summary><p>{entry.answer.details}</p></details>
        {/if}
        {#each entry.answer.links??[] as link}
          <a href={link.href} data-sveltekit-reload={workspaceLinkReload(link.href)||undefined}>{link.name} <PublicIcon name="arrow" size={14}/></a>
        {/each}
      {/each}
    </div>
  {/if}
  {#if review && zevAuth && zevMode}
    <section class="review" aria-label="Έλεγχος ZEV" data-testid="zev-reviewed-command">
      {#if review.kind==='web'}
        <label for={id+'-public'}>{review.el?'Δημόσια ερώτηση':'Public question'}</label>
        <input id={id+'-public'} type="text" autocomplete="off" disabled={saving} bind:value={publicQuestion} maxlength="240"/>
        <label for={id+'-format'}>{review.el?'Τι να ετοιμάσω;':'What should I create?'}</label>
        <select id={id+'-format'} disabled={saving} bind:value={outputFormat}>
          <option value="">{review.el?'Απάντηση με πηγές':'Research answer'}</option>
          {#each formatKeys as key}<option value={key}>{formats[key][review.el?1:0]}</option>{/each}
        </select>
        <p>{review.el?'Η τοπική AI μένει στον διακομιστή. Η ερώτηση θα σταλεί σε δημόσιες μηχανές αναζήτησης. Αφαίρεσε ονόματα, κωδικούς και ιδιωτικά δεδομένα.':
          'The AI runs on your server. Public search engines will receive this question. Remove names, credentials and private details.'}</p>
        {#if publicQuestion.trim().length>240}<p role="alert">{review.el?'Έως 240 χαρακτήρες.':'Use at most 240 characters.'}</p>{/if}
        {#if saving}<p role="status">{review.el?'Αναζητώ πηγές…':'Searching for sources…'}</p>{/if}
      {:else if review.kind==='saveDraft'}
        <p>{review.el?'Κοινό προσχέδιο · λήξη':'Shared draft · expires'} {review.draft.expires_on}</p>
        {#if review.draft.kind==='note'}
          <label for={id+'-lesson'}>{review.el?'Μάθημα για έλεγχο':'Lesson for review'}</label>
          <textarea id={id+'-lesson'} bind:value={lesson} rows="4" maxlength="1200" autocomplete="off" disabled={saving}></textarea>
          <p>{review.el?'Οι εξουσιοδοτημένοι διαχειριστές θα δουν μόνο το παραπάνω κείμενο. Αφαίρεσε προσωπικά δεδομένα και κωδικούς.':
            'Authorized administrators will see only the text above. Remove personal data and passwords.'}</p>
        {:else}
          <p><strong>{review.draft.title}</strong></p><p>{review.draft.body}</p>
          <p>{review.draft.source_url}</p>
        {/if}
      {:else if review.kind==='teach'||review.kind==='assign'}<p>{review.note}</p>
      {:else if review.kind==='research'}<p>Europe PMC · {researchTopics[review.topic]}</p>
      {:else}<p>{review.el?'Σχέδιο ελέγχου κώδικα':'Engineering review plan'}</p>{/if}
      <button type="button" disabled={saving||review.kind==='web'&&(publicQuestion.trim().length<3||publicQuestion.trim().length>240)||
        review.kind==='saveDraft'&&review.draft.kind==='note'&&!lesson.trim()} onclick={()=>void decide(true)}>
        {saving?'…':review.kind==='web'?(review.el?'Αναζήτηση στον ιστό':'Search the web'):
          review.kind==='saveDraft'?(review.el?'Αποθήκευση κοινού προσχεδίου':'Save shared draft'):
          review.kind==='assign'?(review.el?'Καταγραφή ανάθεσης':'Record shared task'):review.kind==='teach'?(review.el?'Επιβεβαίωση και κοινοποίηση':'Confirm and share note'):
          review.kind==='research'?(review.el?'Αναζήτηση':'Search Europe PMC'):(review.el?'Αποθήκευση σχεδίου':'Save plan')}
      </button>
      <button type="button" disabled={saving} onclick={()=>void decide(false)}>{review.el?'Ακύρωση':'Cancel'}</button>
    </section>
  {:else if zevBatch && zevAuth && zevMode}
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
    {#if !zevMode}<label for={id+'-prompt'}>Μήνυμα στον βοηθό</label>{/if}
    <form onsubmit={event=>{event.preventDefault();void ask(input);}}>
      {#if zevMode}
        <textarea id={id+'-prompt'} aria-label="Γράψε στον ZEV" bind:this={field} bind:value={input} rows="2"
          placeholder="Γράψε στην Catreen…" autocomplete="off" disabled={waiting} data-testid="assistant-input"
          aria-describedby={id+'-input-help'} aria-invalid={inputMode(input)==='too-long'}
          onkeydown={event=>{if(event.key==='Enter'&&!event.shiftKey&&!event.isComposing){event.preventDefault();void ask(input);}}}></textarea>
      {:else}
        <input id={id+'-prompt'} type="text" aria-label="Μήνυμα στον βοηθό" bind:this={field} bind:value={input}
          placeholder={calendar?'Ρώτησε ή δώσε μια εντολή…':'Τι θέλεις να βρεις;'} maxlength="500" autocomplete="off" disabled={waiting} data-testid="assistant-input"/>
      {/if}
      <button type="submit" class="send" disabled={waiting||!input.trim()} aria-label="Αποστολή" data-testid="assistant-send">
        <svg viewBox="0 0 24 24" width="21" height="21" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 20V4m-7 7 7-7 7 7"/></svg>
      </button>
    </form>
    {#if zevMode}
      <p id={id+'-input-help'} class="input-help" data-testid="zev-input-help" role={inputMode(input)==='too-long'?'alert':undefined}>
        {#if inputMode(input)==='too-long'}Το κείμενο ξεπερνά τους 2.000 χαρακτήρες. Χώρισέ το σε μικρότερα πλήρη τμήματα.
        {:else if inputMode(input)==='read-only'}Μεγάλο κείμενο: ιδιωτική ανάλυση, χωρίς ενέργειες ή δημόσια αναζήτηση. {input.length}/{privateInputLimit}
        {:else}Έως 2.000 χαρακτήρες · Shift+Enter για νέα γραμμή.{/if}
      </p>
      <div class="web-tools" role="group" aria-label="Εργαλεία ZEV">
        <button type="button" disabled={waiting||saving} data-testid="zev-web-search" onclick={()=>void ask('Ψάξε στο διαδίκτυο')}>
          <svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="12" r="9"/><ellipse cx="12" cy="12" rx="4" ry="9"/><path d="M3 12h18"/></svg>
          Αναζήτηση ιστού
        </button>
        <button type="button" disabled={waiting||saving} data-testid="zev-creations-shortcut" onclick={()=>void ask('Τι έφτιαξες;')}>
          <svg viewBox="0 0 24 24" aria-hidden="true"><path d="m3 8 9-5 9 5-9 5-9-5Zm0 5 9 5 9-5M3 17l9 5 9-5"/></svg>
          Δημιουργίες
        </button>
        <button type="button" disabled={waiting||saving} data-testid="zev-internet" aria-label="Έλεγχος σύνδεσης" title="Έλεγχος σύνδεσης" onclick={()=>void ask('Έλεγχος σύνδεσης')}>
          <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M2 8q10-9 20 0M5.5 11.5q6.5-6 13 0M9 15q3-3 6 0"/><circle cx="12" cy="19" r="1"/></svg>
          <span>Σύνδεση</span>
        </button>
      </div>
    {/if}
    {#if waiting&&!zevMode}<p class="hint" role="status">Ελέγχω τα στοιχεία…</p>
    {:else if !zevMode&&!entries.length}
      <div class="examples">
        {#each prompts as choice}
          <button type="button" onclick={()=>void ask(choice[1])}>{choice[0]}</button>
        {/each}
      </div>
    {/if}
  {/if}
  </div>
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
  .assistant form :is(input,textarea) { flex:1; min-width:0; font-size:1rem; border:0; background:none; outline:0; padding:8px; }
  .assistant form textarea { resize:vertical;min-height:44px;max-height:160px;line-height:1.35; }
  .input-help { margin:5px 8px 0;font-size:.75rem;color:var(--admin-muted); }
  .input-help[role=alert] { color:var(--admin-danger,#ffb4a9); }
  .assistant .send { background:var(--admin-gold); color:var(--admin-ink); width:44px; flex:none; border-radius:6px; }
  .assistant .send:hover:not(:disabled) { background:var(--admin-text); color:var(--admin-ink); }
  .examples { flex-wrap:wrap; gap:0 5px; margin:4px 0 -6px; }
  .examples button { position:relative; isolation:isolate; padding-inline:9px; }
  .examples button::before { content:''; position:absolute; inset:6px 0; z-index:-1; border-radius:6px; background:var(--admin-elevated); }
  .review { min-width:0;padding:10px;background:var(--admin-tint);border-radius:8px;overflow-wrap:anywhere; }
  .review input,.review textarea,.review select { display:block;box-sizing:border-box;width:100%;margin-block:8px;min-height:44px;font-size:1rem; }
  .transcript a { max-width:100%;overflow-wrap:anywhere; }
  .transcript a.source { display:inline;min-height:0;font-weight:650;color:var(--admin-gold);text-decoration:underline;margin-inline:3px; }
  .assistant button.draft { min-height:44px;color:var(--admin-gold); }
  .assistant:not(.zaevrox)>div { display:contents; }
  .zaevrox {
    --admin-muted:#c6bda8; --zev-edge:#483a23;
    display:flex;flex-direction:column;align-items:stretch;justify-content:space-between;
    isolation:isolate;position:relative;min-height:calc(100svh - var(--admin-header-height) - 74px);
    background:
      radial-gradient(ellipse 52% 47% at 50% 42%,#4a2d0b77,transparent),
      linear-gradient(135deg,#17150e 0%,#0b0b0a 28%,var(--admin-ink) 70%,#12110f) padding-box,
      linear-gradient(135deg,#976d28,#2d271b 26%,#29251d 74%,#654a20) border-box;
    border:1px solid transparent;border-radius:20px;padding:0 0 clamp(16px,4dvh,52px);
    gap:clamp(12px,2dvh,28px);color:var(--admin-text);
  }
  .zaevrox::before {
    content:'';position:absolute;inset:0;pointer-events:none;z-index:-1;
    background:repeating-linear-gradient(119deg,#ffdfa30c 0 1px,transparent 1px 7px);
    mask-image:linear-gradient(135deg,#000,transparent 33% 67%,#000);
  }
  .zaevrox header { gap:10px;padding:clamp(10px,1.3vw,20px) clamp(12px,2vw,28px) 0; }
  .zaevrox h1 { margin:0;padding:0;border:0;flex:1;display:flex;align-items:center;gap:11px;font:650 clamp(20px,1.7vw,26px)/1.2 var(--admin-type);letter-spacing:-.03em; }
  .zaevrox h1 svg { color:var(--admin-gold); }
  .control { width:44px; height:44px; justify-content:center; border-radius:50%;border:1px solid var(--zev-edge);color:var(--admin-muted); }
  .control:hover {color:var(--admin-gold);background:var(--admin-tint);}
  .conversation { margin-inline:auto; width:min(690px,calc(100% - 32px)); min-width:0;display:grid;grid-template-columns:minmax(0,1fr);gap:12px; }
  .zaevrox form { border-radius:30px;background:#171612;border-color:#65512f;padding:5px;margin:0;box-shadow:0 12px 32px #0002; }
  .zaevrox form:focus-within { border-color:var(--admin-gold); }
  .zaevrox form :is(input,textarea) { padding:8px 14px;min-height:44px;color:#fff; }
  .zaevrox form :is(input,textarea)::placeholder { color:var(--admin-muted);opacity:1; }
  .zaevrox .send { border-radius:50%;height:44px; }
  .zaevrox .send:disabled { background:#393328;color:#d5c6a9;opacity:1; }
  .zaevrox .transcript { margin:0;max-height:min(28dvh,18rem);padding:0 6px 6px 0; }
  .zaevrox .question { color:var(--admin-text);background:var(--admin-tint);padding:9px 14px;border-radius:16px 16px 3px 16px;margin:12px 0 10px auto; }
  .zaevrox p.answer {font-size:1rem;}
  .web-tools { display:flex;justify-content:center;align-items:center;flex-wrap:wrap;gap:8px; }
  .zaevrox .web-tools button { display:flex;gap:8px;justify-content:center;padding-inline:14px;min-width:44px;min-height:44px;border:1px solid var(--zev-edge);border-radius:26px;color:#f0eadc; }
  .web-tools svg { width:18px;height:18px;stroke:var(--admin-gold);fill:none;stroke-width:1.55;stroke-linecap:round;stroke-linejoin:round; }
  .zaevrox .web-tools button:hover:not(:disabled) { background:var(--admin-tint);border-color:var(--admin-accent-border); }
  @media(max-width:600px){
    .zaevrox { min-height:calc(100svh - var(--admin-header-height) - 56px);border-radius:16px; }
    .zaevrox h1 { gap:6px; }
    .zaevrox h1 svg { width:24px; }
    .zaevrox header { gap:4px; }
    .conversation { width:calc(100% - 22px); }
    .web-tools { gap:5px; }
    .zaevrox .web-tools button { padding-inline:9px;gap:5px;font-size:.75rem; }
    .web-tools span { display:none; }
  }
  .assistant .review button,.evidence summary { min-height:44px;cursor:pointer;color:var(--admin-gold); }
  .zaevrox.compact{min-height:0;gap:12px;padding-bottom:14px}
  .compact header{padding:4px 8px 0 16px}
  .compact .conversation{width:calc(100% - 24px)}
  .compact .web-tools{gap:5px}
  .compact .web-tools button{padding-inline:9px;font-size:.75rem}
  .compact .web-tools span{display:none}
  .immersive-help{margin:0 12px;padding:10px;border:1px solid var(--admin-line);border-radius:8px;color:var(--admin-muted)}
  .immersive-help nav{display:flex;flex-wrap:wrap;gap:8px 14px;margin-top:8px}
  .immersive-help a,.immersive-help button{min-height:44px;font-size:.8125rem;color:var(--admin-gold)}
  .immersive-help p{font-size:.8125rem}
  .evidence { font-size:.875rem;overflow-wrap:anywhere; }
  .transcript { overflow:auto; max-height:min(38dvh,18rem); min-width:0; margin-bottom:10px; scrollbar-width:thin; overscroll-behavior:contain; }
  .assistant p { margin:0; font:450 .9rem/1.5 var(--admin-type); overflow-wrap:anywhere; white-space:pre-line; }
  .assistant .question { color:var(--admin-gold); background:var(--admin-tint); padding:6px 10px; border-radius:9px 9px 1px 9px; margin:8px 0 8px auto; width:fit-content; max-width:90%; }
  .assistant .hint { margin-block:8px; color:var(--admin-muted); font-size:.8125rem; }
  .transcript a { font-size:.875rem; min-height:44px; width:fit-content; }
  @media(max-width:460px){ .examples { display:grid; grid-template-columns:repeat(2,minmax(0,1fr)); } }
</style>
