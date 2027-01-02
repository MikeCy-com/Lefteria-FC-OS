<script lang="ts">
  import {onMount,untrack} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import type {AdminAuthController} from './controller.ts';
  import type {Activity} from './zev-neural.ts';
  import type {VoicePhase} from './zev-voice.ts';
  import ZevBrain from './ZevBrain.svelte';
  import {activitySnapshot,acceptsSnapshot,freshFor,observedChanges,localSignal,retainObservations,visibleSignals,
    signalLifetime,type ActivitySnapshot,type ActivityObservation} from './zev-activity.ts';

  let {auth,phase,activity,showBrain=true}:{auth:AdminAuthController;phase:VoicePhase;activity:Activity;showBrain?:boolean}=$props();
  const id=$props.id();
  let board=$state.raw<ActivitySnapshot|null>(null),history=$state.raw<ActivityObservation[]>([]);
  let busy=$state(false),failed=$state(false),ready=$state(false),now=$state(0),received=$state(0);
  let selected=$state<string|null>(null),focused=$state<string|null>(null),hovered=$state<string|null>(null),showHistory=$state(false);
  let active:AbortController|undefined,poll:ReturnType<typeof setTimeout>|undefined,expiry:ReturnType<typeof setTimeout>|undefined;
  let generation:number|null=null,sequence=0,localKey='',attempts=0;
  let root:HTMLElement;
  const pinned=$derived([...new Set([selected,focused,hovered].filter((v):v is string=>!!v))]);
  const fresh=$derived(!!board&&!failed&&freshFor(board,Math.max(0,now-received))>0);
  const signals=$derived(visibleSignals(history,now,pinned,fresh));
  const detail=$derived(history.find(row=>row.id===selected));
  const date=new Intl.DateTimeFormat('el-CY',{dateStyle:'short',timeStyle:'medium',timeZone:'Asia/Nicosia'});
  const format=(value:string)=>date.format(new Date(value));
  const current=()=>ready&&auth.isSessionCurrent(generation)&&!document.hidden;
  const snapshotLabel=$derived(failed?'Δεν επιβεβαιώθηκε νέα ενημέρωση':!board?(busy?'Έλεγχος δραστηριότητας…':'Δεν υπάρχει επιβεβαιωμένη δραστηριότητα'):
    board.freshness==='off'?'Παρακολούθηση ανενεργή':board.freshness==='unavailable'?'Η πηγή δραστηριότητας δεν είναι διαθέσιμη':
    fresh?'Πρόσφατη παρατήρηση worker':'Τελευταία παρατήρηση · δεν επιβεβαιώνεται τώρα');

  function scheduleExpiry(){
    clearTimeout(expiry);expiry=undefined;
    if(!current())return;
    const time=performance.now();
    const deadlines=history.filter(row=>row.expires>time&&!pinned.includes(row.id)).map(row=>row.expires-time);
    if(board&&!failed){const duration=freshFor(board,time-received);if(duration>0)deadlines.push(duration);}
    if(deadlines.length)expiry=setTimeout(()=>{now=performance.now();scheduleExpiry();},Math.max(1,Math.min(...deadlines)+1));
  }
  function stop(){
    clearTimeout(poll);clearTimeout(expiry);poll=undefined;expiry=undefined;
    active?.abort();active=undefined;busy=false;failed=false;board=null;history=[];
    selected=null;focused=null;hovered=null;showHistory=false;localKey='';attempts=0;
  }
  async function load(){
    if(!current()||active)return;
    clearTimeout(poll);poll=undefined;
    const controller=new AbortController(),started=performance.now();active=controller;busy=true;
    const signal=AbortSignal.any([controller.signal,AbortSignal.timeout(8000)]);
    const live=()=>current()&&active===controller&&!controller.signal.aborted;
    try{
      const result=await createApiClient({baseUrl:location.origin}).GET('/api/admin/zev/activity',{
        credentials:'same-origin',cache:'no-store',redirect:'error',
        signal});
      if(!live())return;
      if(signal.aborted)throw Error('Observation timed out');
      if(result.response.status===401||result.response.status===403){
        stop();
        if(result.response.status===401)auth.invalidateSession();else void auth.bootstrap();
        return;
      }
      const next=result.response.status===200?activitySnapshot(result.data):null;
      if(!next||!acceptsSnapshot(board,next))throw Error('Unconfirmed activity');
      now=performance.now();
      if(board?.source_id&&next.source_id!==board.source_id){
        history=history.filter(row=>row.source==='local');
        if(selected&&!history.some(row=>row.id===selected))selected=null;
      }
      history=retainObservations(history,observedChanges(next,board,now,now-started),pinned);
      // Include the full request round-trip conservatively. A delayed response
      // must not acquire another ten seconds of apparent freshness on arrival.
      board=next;received=started;failed=false;attempts=0;
    }catch{if(live()){failed=true;attempts++;now=performance.now();}}
    finally{
      if(active===controller){
        active=undefined;busy=false;scheduleExpiry();
        if(current()){
          const working=board?.cycle&&['testing','researching','verifying'].includes(board.cycle.phase);
          const delay=failed?Math.min(60000,15000*2**Math.min(attempts-1,2)):board?.freshness==='off'?60000:working?8000:30000;
          poll=setTimeout(()=>void load(),delay);
        }
      }
    }
  }
  function pin(kind:'focus'|'hover',value:string|null){
    if(kind==='focus')focused=value;else hovered=value;
    now=performance.now();scheduleExpiry();
  }
  function choose(value:string){selected=selected===value?null:value;now=performance.now();scheduleExpiry();}
  function closeDetail(){
    const previous=selected;selected=null;now=performance.now();
    const button=[...root.querySelectorAll<HTMLButtonElement>('[data-observation]')].find(el=>el.dataset.observation===previous);
    (button??root.querySelector<HTMLButtonElement>('[data-testid="zev-activity-history"]'))?.focus();
    scheduleExpiry();
  }
  $effect(()=>{
    const signal=localSignal(phase,activity),mounted=ready;
    untrack(()=>{
      if(!mounted||!current())return;
      if(!signal){localKey='';return;}
      if(signal.key===localKey)return;
      localKey=signal.key;now=performance.now();
      history=retainObservations(history,[{id:'local:'+ ++sequence,source:'local',kind:'local',title:signal.title,detail:signal.detail,
        at:new Date().toISOString(),expires:now+signalLifetime,tone:signal.tone,
        sourceId:null,revision:null,operationId:null,fingerprint:null,proposalId:null,targets:[],href:null}],pinned);
      scheduleExpiry();
    });
  });
  onMount(()=>{
    generation=auth.captureSessionGeneration();ready=true;now=performance.now();
    const unsubscribe=auth.subscribe(()=>{if(!auth.isSessionCurrent(generation))stop();});
    const visibility=()=>{if(document.hidden)stop();else void load();};
    const hide=()=>stop();
    document.addEventListener('visibilitychange',visibility);window.addEventListener('pagehide',hide);window.addEventListener('pageshow',visibility);
    void load();
    return()=>{ready=false;generation=null;unsubscribe();stop();document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('pagehide',hide);window.removeEventListener('pageshow',visibility);};
  });
</script>

<section class="activity" class:without-brain={!showBrain} bind:this={root} aria-label="Δραστηριότητα ZEV" data-testid="zev-activity">
  <div class="visual">
    {#if showBrain}<ZevBrain {phase} {activity}/>{/if}
    <div class="signals" aria-label="Πρόσφατα σήματα δραστηριότητας">
      {#each signals as row,index (row.id)}
        <button type="button" class="signal" class:pinned={pinned.includes(row.id)} class:still={row.source==='worker'&&!fresh}
          style:--slot={index} data-tone={row.tone} data-source={row.source} data-observation={row.id}
          data-testid="zev-activity-signal" aria-expanded={selected===row.id} aria-controls={id+'-detail'}
          onfocus={()=>pin('focus',row.id)} onblur={()=>pin('focus',null)}
          onmouseenter={()=>pin('hover',row.id)} onmouseleave={()=>pin('hover',null)} onclick={()=>choose(row.id)}>
          <span class="dot" aria-hidden="true"></span><span><small>{row.source==='local'?'Αυτή η συνεδρία':'Παρατήρηση worker'}</small><strong>{row.title}</strong></span>
        </button>
      {/each}
    </div>
  </div>
  <div class="bar">
    <div><p data-testid="zev-activity-status">{snapshotLabel}</p>
      {#if board}<small>Ανάγνωση <time datetime={board.observed_at}>{format(board.observed_at)}</time> · Κύπρος</small>{/if}</div>
    <div class="actions">
      <button type="button" disabled={busy} onclick={()=>void load()} data-testid="zev-activity-refresh">{busy?'Έλεγχος…':'Ανανέωση'}</button>
      <button type="button" onclick={()=>showHistory=!showHistory} aria-expanded={showHistory} aria-controls={id+'-history'}
        data-testid="zev-activity-history">Πρόσφατα ({history.length}/20)</button>
    </div>
  </div>
  {#if failed}<p class="notice" role="status">Η τελευταία παρατήρηση παραμένει στο ιστορικό. Η σύνδεση θα ελεγχθεί ξανά.</p>{/if}
  {#if detail}
    <section class="detail" id={id+'-detail'} aria-labelledby={id+'-detail-title'} data-testid="zev-activity-detail">
      <header><div><small>{detail.source==='local'?'Τοπικό σήμα συνεδρίας':'Καταγεγραμμένη παρατήρηση worker'}</small>
        <h3 id={id+'-detail-title'}>{detail.title}</h3></div>
        <button type="button" onclick={closeDetail} aria-label="Κλείσιμο λεπτομερειών δραστηριότητας">Κλείσιμο</button></header>
      <p>{detail.detail}</p>
      {#if detail.source==='worker'&&(!fresh||detail.sourceId!==board?.source_id||detail.revision!==board?.revision)}
        <p>Ιστορική παρατήρηση. Δεν επιβεβαιώνει την τρέχουσα κατάσταση.</p>
      {/if}
      <dl>
        <div><dt>Παρατηρημένη αλλαγή · Κύπρος</dt><dd><time datetime={detail.at}>{format(detail.at)}</time></dd></div>
        {#if detail.sourceId}<div><dt>Πηγή / αναθεώρηση</dt><dd><code>{detail.sourceId}</code> / {detail.revision}</dd></div>{/if}
        {#if detail.operationId}<div><dt>Εργασία</dt><dd><code>{detail.operationId}</code></dd></div>{/if}
        {#if detail.fingerprint}<div><dt>Αποτύπωμα βάσης πηγαίου κώδικα worker · SHA-256</dt><dd><code>{detail.fingerprint}</code></dd></div>{/if}
        {#if detail.proposalId}<div><dt>Πρόταση</dt><dd><code>{detail.proposalId}</code></dd></div>{/if}
        {#if detail.targets.length}<div><dt>Συγκεκριμένοι ολοκληρωμένοι έλεγχοι</dt><dd>{detail.targets.join(' · ')}</dd></div>{/if}
      </dl>
      {#if detail.href}<a href={detail.href}>Άνοιγμα στοιχείων για έλεγχο</a>{/if}
    </section>
  {/if}
  {#if showHistory}
    <div class="history" id={id+'-history'} data-testid="zev-activity-recent">
      <p>Έως 20 παρατηρήσεις αυτής της προβολής. Τα ενδιάμεσα βήματα που δεν παρατηρήθηκαν δεν ανακατασκευάζονται.</p>
      {#if !history.length}<p>Δεν υπάρχουν ακόμη παρατηρήσεις.</p>{/if}
      <ol>{#each history as row (row.id)}<li>
        <button type="button" data-observation={row.id} onclick={()=>choose(row.id)} aria-expanded={selected===row.id} aria-controls={id+'-detail'}
          onfocus={()=>pin('focus',row.id)} onblur={()=>pin('focus',null)}>
          <span>{row.title}</span><small>{row.source==='local'?'Αυτή η συνεδρία':'Worker'} · {format(row.at)}</small>
        </button>
      </li>{/each}</ol>
    </div>
  {/if}
  <nav class="reviews" aria-label="Έλεγχος και εγκρίσεις εκτός συνομιλίας" data-testid="zev-activity-reviews">
    <a href="/admin/zev#zev-creations-title">Προτάσεις για έλεγχο</a>
    <a href="/admin/zev#zev-cycle-panel">Έλεγχος και εγκρίσεις κώδικα</a>
    <a href="/admin/zev#zev-release-title">Εκδόσεις preview</a>
  </nav>
</section>

<style>
  .activity{min-width:0;display:grid;gap:8px}.visual{position:relative;min-width:0}
  .signals{position:absolute;inset:0;pointer-events:none}
  .signal{position:absolute;pointer-events:auto;display:flex;align-items:center;gap:8px;text-align:left;width:clamp(125px,25%,210px);
    min-height:52px;padding:9px 11px;background:#0a182be8;border:1px solid #65b5e850;border-radius:12px;color:var(--admin-text);
    box-shadow:0 6px 24px #02071155;cursor:pointer;animation:signal-arrival 8s ease-in-out both}
  .signal:nth-child(odd){left:2%}.signal:nth-child(even){right:2%}
  .signal:nth-child(-n+2){top:12%}.signal:nth-child(n+3){bottom:13%}
  .signal span:last-child{display:grid;gap:4px;min-width:0}.signal small{font-size:.64rem;line-height:1.2;color:#99b2c9}
  .signal strong{font:550 .77rem/1.35 var(--admin-type);overflow-wrap:anywhere}
  .dot{width:7px;height:7px;flex:none;border-radius:50%;background:#7bd9ff;box-shadow:0 0 11px #7bd9ff80}
  .signal[data-tone=review] .dot{background:var(--admin-gold)}.signal[data-tone=error] .dot{background:#ffb2a1}
  .signal[data-tone=done] .dot{background:#94e6b7}.signal[data-tone=waiting] .dot{background:#b4becb;box-shadow:none}
  .signal.pinned,.signal.still{animation:none;opacity:1;transform:none}.signal:focus-visible{outline:2px solid var(--admin-gold);outline-offset:3px}
  .without-brain .signals{position:relative;display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:8px}
  .without-brain .signal{position:static;width:auto;min-width:0}
  .bar,.bar>.actions,.detail header,.reviews{display:flex;align-items:center;justify-content:space-between;gap:8px;flex-wrap:wrap}
  .bar p,.notice,.detail p,.history p{margin:0;color:var(--admin-muted);font-size:.78rem;line-height:1.5}
  .bar small,.detail small{font-size:.68rem;color:var(--admin-muted)}
  .actions button,.detail button,.history button,.reviews a,.detail>a{min-height:44px;background:transparent;border:0;color:var(--admin-gold);font:500 .76rem/1.4 var(--admin-type);cursor:pointer;padding:7px}
  .actions button:disabled{opacity:.55;cursor:default}.reviews{justify-content:flex-start;border-top:1px solid var(--admin-line);gap:3px 14px}
  .reviews a,.detail>a{display:inline-flex;align-items:center;text-decoration:none}.reviews a:hover,.detail>a:hover{text-decoration:underline}
  .detail,.history{border:1px solid var(--admin-line);background:var(--admin-soft);border-radius:10px;padding:12px;display:grid;gap:9px;min-width:0}
  .detail header{align-items:flex-start}.detail h3{margin:3px 0;font:600 .92rem/1.4 var(--admin-type)}
  dl{display:grid;gap:7px;margin:0}dt{font-size:.7rem;color:var(--admin-muted)}dd{margin:3px 0 0;font-size:.78rem;overflow-wrap:anywhere}code{font-size:.72rem}
  .history ol{list-style:none;padding:0;margin:0;display:grid;gap:4px;max-height:300px;overflow:auto}.history li{min-width:0}
  .history button{width:100%;display:grid;gap:3px;text-align:left;border-bottom:1px solid var(--admin-line)}.history small{color:var(--admin-muted);font-size:.68rem}
  @keyframes signal-arrival{0%{opacity:0;transform:translateY(10px)}10%,75%{opacity:1;transform:translateY(0)}88%{opacity:1;transform:translateY(-5px)}100%{opacity:0;transform:translateY(-10px)}}
  @media(max-width:600px){.signal{width:43%;padding:7px;min-height:50px}.signal:nth-child(-n+2){top:0}.signal:nth-child(n+3){bottom:0}.signal small{font-size:.6rem}.signal strong{font-size:.7rem}.bar{align-items:flex-start}.reviews{gap:0}}
  @media(prefers-reduced-motion:reduce){.signal{animation:none;transform:none;opacity:1}}
</style>
