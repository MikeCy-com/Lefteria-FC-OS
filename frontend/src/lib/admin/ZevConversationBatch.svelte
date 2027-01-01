<script lang="ts">
  import {onMount} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import type {AdminAuthController} from './controller.ts';
  import type {WorkspaceLink} from './workspace-directory.ts';
  import {actionReceipt,receiptMatches,type ActionCommand,type ActionReceipt} from './zev-actions.ts';
  import {conversationReceipt} from './zev-conversation.ts';
  import {batchFinanceContext,reportCommand,type ReportTask,type FinanceContext} from './zev-conversation-context.ts';

  let {auth,tasks,onDone,onDismiss,onDenied,onBusyChange,onFinanceObserved}:{
    auth:AdminAuthController;tasks:ReportTask[];
    onDone:(message:string,changed:boolean,link?:WorkspaceLink)=>void;
    onDismiss:()=>void;onDenied:()=>void;onBusyChange:(value:boolean)=>void;
    onFinanceObserved:(context:FinanceContext)=>void
  }=$props();
  let commands=$state.raw<ActionCommand[]>([]);
  let results=$state.raw<ActionReceipt[]>([]);
  let busy=$state(false),error=$state(''),blocked=$state(false);
  let active:AbortController|undefined;
  let mounted=false;
  let sessionGeneration:number|null=null;
  const currentSession=()=>mounted&&auth.isSessionCurrent(sessionGeneration);
  function stop(){
    const wasBusy=busy;
    active?.abort();active=undefined;busy=false;blocked=true;results=[];commands=[];
    if(currentSession()&&wasBusy){error='Η αναμονή διακόπηκε. Έλεγξε το ιστορικό και ξεκίνησε νέο αίτημα.';onBusyChange(false);}
  }
  const label=(task:ReportTask)=>task.kind==='fees'?'Οικονομική αναφορά Ακαδημίας · '+task.month:'Αναφορά ασφάλειας FootVers';
  const history:WorkspaceLink={id:'zev-receipt',name:'Ιστορικό ενεργειών',href:'/admin/zev#zev-actions-title'};

  async function run(){
    if(!currentSession()||document.hidden||busy||blocked||tasks.length!==2||results.length===tasks.length)return;
    if(!commands.length)commands=tasks.map(task=>reportCommand(task,crypto.randomUUID()));
    const c=new AbortController();active=c;busy=true;error='';onBusyChange(true);
    const live=()=>currentSession()&&!document.hidden&&active===c&&!c.signal.aborted;
    try{
      const api=createApiClient({baseUrl:location.origin});
      for(let index=results.length;index<commands.length;index++){
        if(!live())return;
        const command=commands[index];
        const r=await api.POST('/api/admin/zev/actions',{
          credentials:'same-origin',cache:'no-store',redirect:'error',
          signal:AbortSignal.any([c.signal,AbortSignal.timeout(15000)]),
          headers:{'X-Lefteria-Admin':'1'},body:command
        });
        if(!live())return;
        if(r.response.status===401||r.response.status===403){
          results=[];commands=[];
          if(r.response.status===401)auth.invalidateSession();else void auth.bootstrap();
          onDenied();return;
        }
        if(r.response.status===409||r.response.status===422){
          blocked=true;
          error='Η αναφορά '+(index+1)+' απορρίφθηκε. Δεν εκτελέστηκαν οι επόμενες εργασίες. Έλεγξε το ιστορικό.';
          return;
        }
        const receipt=r.response.ok?actionReceipt(r.data):null;
        if(!receipt||!receiptMatches(receipt,command))throw Error();
        results=[...results,receipt];
      }
      if(!live())return;
      const context=batchFinanceContext(tasks);
      if(context)onFinanceObserved(context);
      onDone('Ολοκληρώθηκαν '+results.length+' από '+tasks.length+' αναφορές.\n\n'+
        results.map(conversationReceipt).join('\n\n'),true,history);
    }catch{
      if(live())
        error='Δεν επιβεβαιώθηκε η αναφορά '+(results.length+1)+'. Η εκτέλεση σταμάτησε. Η επανάληψη θα χρησιμοποιήσει το ίδιο αναγνωριστικό, χωρίς νέα καταχώριση των ήδη επιβεβαιωμένων αναφορών.';
    }finally{if(live()){active=undefined;busy=false;onBusyChange(false);}}
  }

  function dismiss(){
    if(!currentSession()||document.hidden||busy)return;
    if(commands.length&&results.length<commands.length&&!window.confirm('Η εκτέλεση δεν ολοκληρώθηκε. Έλεγξε το ιστορικό πριν δημιουργήσεις νέο αίτημα. Κλείσιμο;'))return;
    if(results.length)onDone('Επιβεβαιώθηκαν '+results.length+' από '+tasks.length+' αναφορές. Οι υπόλοιπες δεν επιβεβαιώθηκαν.\n\n'+
      results.map(conversationReceipt).join('\n\n'),true,history);
    else onDismiss();
  }
  onMount(()=>{
    sessionGeneration=auth.captureSessionGeneration();mounted=true;
    const unsubscribe=auth.subscribe(()=>{if(!auth.isSessionCurrent(sessionGeneration))stop();});
    const visibility=()=>{if(document.hidden)stop();};
    document.addEventListener('visibilitychange',visibility);
    window.addEventListener('pagehide',stop);
    return()=>{mounted=false;unsubscribe();document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('pagehide',stop);stop();};
  });
</script>

<section class="batch" aria-label="Συνδυασμένες αναφορές ZEV" aria-busy={busy} data-testid="zev-conversation-batch">
  <header><strong>Συνδυασμένη εργασία · {results.length}/{tasks.length}</strong>
    <button class="admin-secondary" type="button" disabled={busy} onclick={dismiss}>Κλείσιμο</button>
  </header>
  <ol>
    {#each tasks as task,index}
      <li><div><strong>{label(task)}</strong><small>{index<results.length?'Επιβεβαιώθηκε':busy&&index===results.length?'Εκτελείται…':'Εκκρεμεί'}</small></div>
        {#if results[index]}<p class="result">{conversationReceipt(results[index])}</p>{/if}
      </li>
    {/each}
  </ol>
  <p>Κάθε αναφορά χρησιμοποιεί τα τρέχοντα δικαιώματα, αποθηκεύει ξεχωριστή απόδειξη και εκτελείται μόνο όταν επιβεβαιωθεί η προηγούμενη.</p>
  {#if error}<p class="admin-error" role="alert">{error}</p>{/if}
  {#if !blocked}<button class="admin-primary" type="button" disabled={busy} onclick={()=>void run()}>{commands.length?'Συνέχεια ίδιου αιτήματος':'Εκτέλεση δύο αναφορών'}</button>{/if}
  {#if commands.length}<a href={history.href}>{history.name}</a>{/if}
</section>
<style>
  .batch{display:grid;gap:12px;padding:12px;border:1px solid var(--admin-line);border-radius:var(--admin-radius);min-width:0}
  header{display:flex;justify-content:space-between;align-items:center;gap:10px;flex-wrap:wrap}
  ol{display:grid;gap:8px;margin:0;padding-inline-start:24px}
  li{padding:8px 0;border-bottom:1px solid var(--admin-line)}
  li div{display:grid;gap:4px}small,p{font-size:.875rem;line-height:1.55;color:var(--admin-muted)}
  p{margin:0}.result{white-space:pre-line;overflow-wrap:anywhere;margin-top:8px}
</style>
