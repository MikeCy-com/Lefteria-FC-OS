<script lang="ts">
  import {browser} from '$app/env';
  import {getContext,untrack,onDestroy} from 'svelte';
  import {validMatchQueueRow,matchQueueConflict,type MatchQueueRow} from './group-match-queue.ts';
  import {validPrivateMatchResult,validResultInput,matchingPrivateMatchResult,type PrivateMatchResult,type PrivateResultStatus} from './private-match-result.ts';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from './controller.ts';

  type Owner='lefteria_fc'|'lefteria_fc_academy';
  type Catalog={id:string;name:string;scope_id:string;organization_id:Owner;is_active:boolean;google_maps_url?:string|null};
  type Scope={id:string;organization_id:Owner;team_id:string|null;can_write_catalog:boolean};
  type Location={id:string;can_manage:boolean};
  type Assigned={id:string;scope_id:string;location_id:string};
  type MatchDraft=Partial<PrivateMatchResult>&{id:string;scope_id:string;organization_id:Owner;home_game?:boolean;
    academy_group_id:string|null;club_team_id:string|null;
    opponent_id:string;playing_field_id:string;
    match_date:string;kickoff_local:string;status:'draft';competition:string;arrival_local?:string|null;match_type?:string|null;google_maps_url?:string|null};
  type Directory={organization_id:Owner;groups:Assigned[];scopes:Scope[];
    locations:Location[];opponents:Catalog[];playing_fields:Catalog[];match_drafts:MatchDraft[]};

  let {groupId,organization,actorId,canWrite=false,groupName=''}:{
    groupId:string;organization:Owner;actorId:string;canWrite:boolean;groupName?:string
  }=$props();
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  let directory=$state<Directory|null>(null);
  let loading=$state(false),saving=$state(false),revision=$state(0);
  let error=$state(''),message=$state('');
  let formOpen=$state(false);
  let resultTarget=$state<MatchDraft|null>(null),resultStatus=$state<PrivateResultStatus>('completed');
  let resultHome=$state<number|undefined>(undefined),resultAway=$state<number|undefined>(undefined);
  let resultConfirmed=$state(false);
  let resultController:AbortController|null=null;
  onDestroy(()=>resultController?.abort());
  let queue=$state<MatchQueueRow[]>([]),confirmed=$state(false),bulkBusy=$state(false);
  let bulkProgress=$state('');
  let bulkController:AbortController|null=null;
  onDestroy(()=>bulkController?.abort());
  let opponentId=$state(''),fieldId=$state(''),matchDate=$state(''),
    matchTime=$state('17:00'),competition=$state(''),homeGame=$state(true);
  let arrivalTime=$state(''),matchType=$state('friendly'),mapUrl=$state('');
  let newCatalog=$state<'opponent'|'playing_field'|null>(null),catalogName=$state(''),catalogAddress=$state(''),catalogMap=$state(''),catalogCrest=$state(''),catalogBusy=$state(false);
  const matchTypeLabels:Record<string,string>={friendly:'Φιλικός',official:'Επίσημος',tournament:'Τουρνουά',other:'Άλλος'};
  const assignment=$derived(organization==='lefteria_fc_academy'
    ?directory?.groups.find(group=>group.id===groupId):null);
  const scope=$derived(organization==='lefteria_fc_academy'
    ?directory?.scopes.find(s=>s.id===assignment?.scope_id)
    :directory?.scopes.find(s=>s.team_id===groupId));
  const location=$derived(organization==='lefteria_fc_academy'
    ?directory?.locations.find(l=>l.id===assignment?.location_id):null);
  const mayWrite=$derived(Boolean(canWrite&&scope&&(
    organization==='lefteria_fc'?scope.can_write_catalog:location?.can_manage)));
  const canCreateCatalog=$derived(mayWrite&&scope?.can_write_catalog===true);
  const opponents=$derived((directory?.opponents??[]).filter(row=>
    row.scope_id===scope?.id&&row.organization_id===organization&&row.is_active));
  const fields=$derived((directory?.playing_fields??[]).filter(row=>
    row.scope_id===scope?.id&&row.organization_id===organization&&row.is_active));
  const drafts=$derived((directory?.match_drafts??[]).filter(row=>
    row.organization_id===organization&&row.scope_id===scope?.id&&row.status==='draft'&&
    (organization==='lefteria_fc_academy'?row.academy_group_id===groupId:row.club_team_id===groupId)));
  function validDirectory(value:unknown,owner:Owner):value is Directory{
    if(!value||typeof value!=='object'||Array.isArray(value))return false;
    const obj=value as Record<string,unknown>;
    if(obj.organization_id!==owner)return false;
    for(const name of ['groups','scopes','locations','opponents','playing_fields','match_drafts']){
      const list=obj[name];
      if(!Array.isArray(list)||list.length>3000||list.some(item=>!item||
        typeof item!=='object'||Array.isArray(item)||
        typeof item.id!=='string'))return false;
    }
    return (obj.scopes as Scope[]).every(row=>row.organization_id===owner&&
      typeof row.can_write_catalog==='boolean'&&typeof row.id==='string')&&
      (obj.opponents as Catalog[]).every(row=>row.organization_id===owner)&&
      (obj.playing_fields as Catalog[]).every(row=>row.organization_id===owner)&&
      (obj.match_drafts as MatchDraft[]).every(row=>
        row.organization_id===owner&&row.status==='draft'&&
        (row.result_version===undefined&&row.result_status===undefined&&row.home_score===undefined&&row.away_score===undefined||
          validPrivateMatchResult(row)&&typeof row.home_game==='boolean'));
  }

  $effect(()=>{
    const owner=organization,actor=actorId,id=groupId;
    void revision;
    resultController?.abort();resultTarget=null;resultConfirmed=false;
    directory=null;loading=false;error='';formOpen=false;
    if(!browser||!actor||!id)return;
    const controller=new AbortController();
    loading=true;
    untrack(()=>void(async()=>{
      try{
        const response=await fetch('/api/admin/football/territories?organization_id='+encodeURIComponent(owner),{
          credentials:'same-origin',cache:'no-store',signal:controller.signal,
          headers:{Accept:'application/json'}
        });
        if(controller.signal.aborted)return;
        if(response.status===401){auth.invalidateSession();return;}
        if(response.status===403){void auth.bootstrap();throw Error('Η ανάθεση πρόσβασης άλλαξε.');}
        if(!response.ok)throw Error('Ο επαληθευμένος κατάλογος αγώνων δεν είναι διαθέσιμος.');
        const raw:unknown=await response.json();
        if(!validDirectory(raw,owner))throw Error('Η απάντηση καταλόγου δεν επαληθεύτηκε.');
        if(!controller.signal.aborted)directory=raw;
      }catch(e){
        if(!controller.signal.aborted)error=e instanceof Error?e.message:'Ο κατάλογος αγώνων δεν είναι διαθέσιμος.';
      }finally{if(!controller.signal.aborted)loading=false;}
    })());
    return()=>controller.abort();
  });

  function beginResult(draft:MatchDraft){
    if(!mayWrite||saving||bulkBusy||catalogBusy||!validPrivateMatchResult(draft))return;
    resultTarget=draft;resultStatus='completed';resultHome=draft.home_score??undefined;resultAway=draft.away_score??undefined;
    resultConfirmed=false;error='';message='';
  }
  async function saveResult(){
    const target=resultTarget,owner=organization,actor=actorId,host=groupId;
    if(!browser||!mayWrite||saving||bulkBusy||catalogBusy||!target||!validPrivateMatchResult(target)||!resultConfirmed)return;
    const status=resultStatus,home=status==='completed'?resultHome:null,away=status==='completed'?resultAway:null;
    if(!validResultInput(status,home,away)||!drafts.some(d=>d.id===target.id&&d.result_version===target.result_version))return;
    const controller=new AbortController();resultController=controller;
    const current=()=>!controller.signal.aborted&&owner===organization&&actor===actorId&&host===groupId&&mayWrite;
    saving=true;resultConfirmed=false;error='';message='';
    try{
      const response=await fetch('/api/admin/football/territories?organization_id='+encodeURIComponent(owner),{
        method:'POST',credentials:'same-origin',cache:'no-store',signal:controller.signal,
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({kind:'match_result_draft',data:{match_id:target.id,host_id:host,expected_version:target.result_version,result_status:status,home_score:home,away_score:away}})
      });
      if(!current())return;
      if(response.status===401){auth.invalidateSession();return;}
      if(response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση στον αγώνα άλλαξε.');}
      if(response.status===409){revision++;throw Error('Το αποτέλεσμα άλλαξε. Ανανεώστε και ελέγξτε την τελευταία έκδοση.');}
      if(!response.ok)throw Error('Το ιδιωτικό αποτέλεσμα δεν αποθηκεύτηκε. Ελέγξτε την ώρα αγώνα και το σκορ.');
      const raw:unknown=await response.json();
      if(!current())return;
      if(!matchingPrivateMatchResult(raw,owner,host,target.id,target.result_version+1,status,home,away))throw Error('Η αποθήκευση δεν επαληθεύτηκε. Ανανεώστε πριν προσπαθήσετε ξανά.');
      resultTarget=null;message='Το ιδιωτικό αποτέλεσμα αποθηκεύτηκε. Δεν έχει δημοσιευτεί.';revision++;
    }catch(e){if(current())error=e instanceof Error?e.message:'Αποτυχία αποθήκευσης αποτελέσματος.';}
    finally{if(resultController===controller){resultController=null;saving=false;}}
  }

  function beginCatalog(kind:'opponent'|'playing_field'){
    if(!canCreateCatalog||catalogBusy||saving||bulkBusy)return;
    newCatalog=kind;catalogName='';catalogAddress='';catalogMap='';catalogCrest='';error='';
  }
  async function createCatalog(){
    const kind=newCatalog,selectedScope=scope?.id,owner=organization,actor=actorId,id=groupId;
    if(!browser||!kind||!selectedScope||!canCreateCatalog||catalogBusy||saving||bulkBusy||!catalogName.trim())return;
    if(catalogName.trim().length>160||catalogAddress.length>300||catalogMap.length>2048||catalogCrest.length>2048)return;
    const url='/api/admin/football/territories?organization_id='+encodeURIComponent(owner);
    const current=()=>owner===organization&&actor===actorId&&id===groupId&&scope?.id===selectedScope&&canCreateCatalog;
    catalogBusy=true;error='';
    try{
      const data={scope_id:selectedScope,name:catalogName.trim(),...(kind==='opponent'?{crest_url:catalogCrest.trim()}:{address:catalogAddress.trim(),google_maps_url:catalogMap.trim()})};
      const response=await fetch(url,{method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},body:JSON.stringify({kind,data})});
      if(!current())return;
      if(response.status===401){auth.invalidateSession();return;}
      if(response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση στον κατάλογο άλλαξε.');}
      if(!response.ok)throw Error(response.status===409?'Υπάρχει ήδη καταχώριση. Επιλέξτε από τον κατάλογο.':'Η καταχώριση δεν αποθηκεύτηκε.');
      const saved:unknown=await response.json();
      if(!saved||typeof saved!=='object'||Array.isArray(saved)||!('kind' in saved)||saved.kind!==kind||
        !('organization_id' in saved)||saved.organization_id!==owner||!('id' in saved)||typeof saved.id!=='string')throw Error('Η αποθήκευση δεν επαληθεύτηκε.');
      const savedId=saved.id;
      const check=await fetch(url,{credentials:'same-origin',cache:'no-store'});
      if(!current())return;
      if(check.status===401){auth.invalidateSession();return;}
      if(check.status===403){void auth.bootstrap();throw Error('Η πρόσβαση στον κατάλογο άλλαξε.');}
      if(!check.ok)throw Error('Η καταχώριση αποθηκεύτηκε αλλά ο κατάλογος δεν επαληθεύτηκε. Ανανεώστε πριν προσπαθήσετε ξανά.');
      const raw:unknown=await check.json();
      if(!current()||!validDirectory(raw,owner))return;
      const record=(kind==='opponent'?raw.opponents:raw.playing_fields).find(row=>row.id===savedId&&row.scope_id===selectedScope&&row.is_active);
      if(!record)throw Error('Η νέα καταχώριση δεν είναι διαθέσιμη στον επιλεγμένο κατάλογο.');
      directory=raw;
      if(kind==='opponent')opponentId=savedId;
      else {fieldId=savedId;mapUrl=record.google_maps_url??'';}
      newCatalog=null;catalogName='';message='Η καταχώριση προστέθηκε στον κοινό κατάλογο.';
    }catch(e){if(current())error=e instanceof Error?e.message:'Αποτυχία αποθήκευσης.';}
    finally{catalogBusy=false;}
  }

  // Do not carry a confirmation into another group's protected workspace.
  $effect(()=>{void groupId;void actorId;void organization;message='';queue=[];confirmed=false;bulkProgress='';});
  const queueConflicts=$derived(queue.filter(row=>matchQueueConflict(row,drafts)));
  const currentRow=$derived({opponent_id:opponentId,playing_field_id:fieldId,match_date:matchDate,
    kickoff_local:matchTime,competition:competition.trim(),home_game:homeGame,
    arrival_local:arrivalTime,match_type:matchType,google_maps_url:mapUrl.trim()});
  function addToQueue(){
    if(!mayWrite||saving||bulkBusy||catalogBusy||newCatalog||queue.length>=30||!validMatchQueueRow(currentRow)||
      !opponents.some(x=>x.id===opponentId)||!fields.some(x=>x.id===fieldId)||
      matchQueueConflict(currentRow,queue)||matchQueueConflict(currentRow,drafts)){
      error='Ελέγξτε την ημερομηνία, ώρα, αντίπαλο και γήπεδο. Δεν επιτρέπονται δύο αγώνες του τμήματος την ίδια ώρα.';return;
    }
    queue=[...queue,{...currentRow}];confirmed=false;error='';message='';bulkProgress='';
    matchDate='';
  }
  function removeQueued(index:number){
    if(bulkBusy||saving)return;
    queue=queue.filter((_,i)=>i!==index);confirmed=false;
  }
  async function saveQueue(){
    if(!browser||!mayWrite||!scope||saving||bulkBusy||!confirmed||!queue.length||queueConflicts.length)return;
    const owner=organization,actor=actorId,id=groupId,scopeId=scope.id,locationId=assignment?.location_id;
    const planned=queue.map(row=>({...row}));
    const controller=new AbortController();bulkController=controller;
    const signal=controller.signal;
    const stillAllowed=()=>!signal.aborted&&mayWrite&&owner===organization&&actor===actorId&&
      id===groupId&&scopeId===scope?.id&&$auth.status==='authenticated'&&$auth.session?.user.id===actor;
    let count=0;let attempted='';
    bulkBusy=true;confirmed=false;error='';message='';bulkProgress='0 / '+planned.length;
    try{
      for(const row of planned){
        if(!stillAllowed())return;
        // Re-read the current authorized catalog before every independent write.
        // Never retry an ambiguous POST automatically.
        const url='/api/admin/football/territories?organization_id='+encodeURIComponent(owner);
        const check=await fetch(url,{credentials:'same-origin',cache:'no-store',signal});
        if(check.status===401){auth.invalidateSession();throw Error('Η σύνδεση έληξε.');}
        if(check.status===403){void auth.bootstrap();throw Error('Η πρόσβαση άλλαξε.');}
        if(!check.ok)throw Error('Δεν επαληθεύτηκε ο τρέχων κατάλογος.');
        const raw:unknown=await check.json();
        if(!validDirectory(raw,owner))throw Error('Μη επαληθευμένος κατάλογος.');
        if(!stillAllowed())return;
        const freshScope=raw.scopes.find(s=>s.id===scopeId);
        const freshAssignment=raw.groups.find(g=>g.id===id&&g.scope_id===scopeId&&g.location_id===locationId);
        if(!freshScope||(owner==='lefteria_fc'?freshScope.team_id!==id||!freshScope.can_write_catalog:
          !freshAssignment||!raw.locations.some(l=>l.id===locationId&&l.can_manage)))
          throw Error('Η άδεια ή η ανάθεση του τμήματος άλλαξε.');
        const eligible=(items:Catalog[],key:string)=>items.some(x=>x.id===key&&x.scope_id===scopeId&&x.is_active);
        if(!eligible(raw.opponents,row.opponent_id)||!eligible(raw.playing_fields,row.playing_field_id))
          throw Error('Ο αντίπαλος ή το γήπεδο δεν είναι πλέον διαθέσιμο.');
        const existing=raw.match_drafts.filter(d=>d.scope_id===scopeId&&
          (owner==='lefteria_fc_academy'?d.academy_group_id===id:d.club_team_id===id));
        if(matchQueueConflict(row,existing))throw Error('Υπάρχει ήδη πρόχειρος αγώνας την ίδια ώρα.');
        attempted=row.match_date+' '+row.kickoff_local;
        const response=await fetch(url,{method:'POST',credentials:'same-origin',cache:'no-store',signal,
          headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
          body:JSON.stringify({kind:'match_draft',data:{scope_id:scopeId,
            ...(owner==='lefteria_fc_academy'?{location_id:locationId,group_id:id}:{}),...row}})});
        if(response.status===401){auth.invalidateSession();throw Error('Η σύνδεση έληξε.');}
        if(response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση άλλαξε.');}
        if(response.status===409){attempted='';throw Error('Η ώρα ή το γήπεδο συγκρούεται με υπάρχουσα καταχώριση. Επιλέξτε άλλη ώρα ή γήπεδο.');}
        if(!response.ok)throw Error('Η αποθήκευση δεν επιβεβαιώθηκε.');
        const saved:unknown=await response.json();
        if(!saved||typeof saved!=='object'||Array.isArray(saved)||!('kind' in saved)||saved.kind!=='match_draft'||
          !('organization_id' in saved)||saved.organization_id!==owner||!('id' in saved)||typeof saved.id!=='string'||!saved.id)
          throw Error('Μη επαληθευμένη αποθήκευση.');
        if(!stillAllowed())return;
        count++;attempted='';queue=queue.slice(1);bulkProgress=count+' / '+planned.length;
      }
      message='Αποθηκεύτηκαν '+count+' ιδιωτικά πρόχειρα αγώνων.';
    }catch(e){
      if(!signal.aborted&&owner===organization&&actor===actorId&&id===groupId)
        error=count+' επιβεβαιωμένες αποθηκεύσεις. '+(attempted?'Ελέγξτε τον αγώνα '+attempted+' πριν από νέα προσπάθεια. ':'')+
          (e instanceof Error?e.message:'Αποτυχία.');
    }finally{
      if(!signal.aborted&&owner===organization&&actor===actorId&&id===groupId){
        bulkBusy=false;confirmed=false;revision++;
      }
      if(bulkController===controller)bulkController=null;
    }
  }

  async function submitDraft(){
    if(!browser||saving||bulkBusy||catalogBusy||newCatalog||!mayWrite||!scope||!directory)return;
    if(!opponents.some(x=>x.id===opponentId)||!fields.some(x=>x.id===fieldId)||
      !validMatchQueueRow(currentRow)||matchQueueConflict(currentRow,drafts)||matchQueueConflict(currentRow,queue)||
      !/^\d{4}-\d\d-\d\d$/.test(matchDate)||!/^\d\d:\d\d$/.test(matchTime)||
      competition.length>160){
      error='Επιλέξτε αντίπαλο και γήπεδο της ίδιας πόλης και έγκυρη ημερομηνία/ώρα.';
      return;
    }
    const owner=organization,actor=actorId,id=groupId;
    const body={kind:'match_draft',data:{
      scope_id:scope.id,
      ...(owner==='lefteria_fc_academy'
        ?{location_id:assignment?.location_id,group_id:id}:{}),
      opponent_id:opponentId,playing_field_id:fieldId,
      match_date:matchDate,kickoff_local:matchTime,
      home_game:homeGame,competition:competition.trim(),arrival_local:arrivalTime,match_type:matchType,google_maps_url:mapUrl.trim()
    }};
    saving=true;error='';message='';
    try{
      const response=await fetch('/api/admin/football/territories?organization_id='+encodeURIComponent(owner),{
        method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify(body)
      });
      if(owner!==organization||id!==groupId||actor!==actorId)return;
      if(response.status===401){auth.invalidateSession();return;}
      if(response.status===403){void auth.bootstrap();throw Error('Το δικαίωμα δημιουργίας αγώνα άλλαξε.');}
      if(!response.ok)throw Error(response.status===409?
        'Η καταχώριση συγκρούεται με τα τρέχοντα στοιχεία. Ανανεώστε τον κατάλογο.':
        'Η δημιουργία του προχείρου απέτυχε.');
      const saved:unknown=await response.json();
      if(!saved||typeof saved!=='object'||Array.isArray(saved)||
        !('kind' in saved)||saved.kind!=='match_draft'||
        !('organization_id' in saved)||saved.organization_id!==owner||
        !('id' in saved)||typeof saved.id!=='string')
        throw Error('Η αποθήκευση δεν επαληθεύτηκε.');
      message='Ο αγώνας αποθηκεύτηκε ως ιδιωτικό πρόχειρο του τμήματος. Η δημοσίευση και η επεξεργασία σκορ είναι ξεχωριστές ενέργειες.';
      formOpen=false;opponentId='';fieldId='';matchDate='';competition='';arrivalTime='';matchType='friendly';mapUrl='';
      // Refresh private, owner-scoped data after server confirmation.
      revision++;
    }catch(e){error=e instanceof Error?e.message:'Η αποθήκευση απέτυχε.';}
    finally{saving=false;}
  }
</script>

<section class="admin-group-matches" data-testid="admin-group-match-drafts" aria-labelledby="admin-group-match-heading">
  <header class="admin-group-matches-head">
    <h4 id="admin-group-match-heading">Αγώνες & αποτελέσματα τμήματος</h4>
    {#if mayWrite}
      <button class="admin-secondary" type="button" disabled={saving||bulkBusy}
        onclick={()=>formOpen=!formOpen} aria-expanded={formOpen}
        data-testid="admin-group-new-match">Νέος αγώνας</button>
    {/if}
  </header>
  {#if loading}<p role="status" class="admin-muted">Φόρτωση αγώνων και καταλόγων…</p>
  {:else if directory}
    {#if !scope}
      <p class="admin-muted">Απαιτείται ανάθεση του τμήματος σε πόλη και τοποθεσία
        ή δημιουργία του αντίστοιχου αγωνιστικού πεδίου για την πρώτη ομάδα.</p>
      <a href="/admin/territories">Ρυθμίσεις πόλεων και ομάδων ↗</a>
    {:else}
      {#if drafts.length}
        <ul class="admin-group-drafts" data-testid="admin-group-private-drafts">
          {#each drafts as draft (draft.id)}
            <li><strong>{draft.match_date} · {draft.kickoff_local}</strong>
              <span>{opponents.find(item=>item.id===draft.opponent_id)?.name||'Επιβεβαιωμένος αντίπαλος'}</span>
              <small>Πρόχειρο · {draft.match_type?matchTypeLabels[draft.match_type]??'Αγώνας':'Αγώνας'}{draft.competition?' · '+draft.competition:''}{draft.arrival_local?' · Άφιξη '+draft.arrival_local.slice(0,5):''}</small>
              {#if validPrivateMatchResult(draft)}
                <small>{draft.result_status==='completed'?'Ιδιωτικό σκορ: '+draft.home_score+' – '+draft.away_score:'Χωρίς αποτέλεσμα'}</small>
                {#if mayWrite}<button type="button" class="admin-secondary" disabled={saving||bulkBusy||catalogBusy} onclick={()=>beginResult(draft)}>{draft.result_status==='completed'?'Διόρθωση σκορ':'Καταχώριση σκορ'}</button>{/if}
              {/if}
            </li>
          {/each}
        </ul>
      {:else}
        <p class="admin-muted">Δεν υπάρχουν ιδιωτικά πρόχειρα αγώνων για αυτό το τμήμα.</p>
      {/if}
      {#if mayWrite&&resultTarget&&validPrivateMatchResult(resultTarget)}
        <form class="admin-group-match-form" data-testid="private-match-result-editor" onsubmit={event=>{event.preventDefault();void saveResult();}}>
          <h4 style="grid-column:1/-1">Ιδιωτικό αποτέλεσμα · {resultTarget.match_date} · Έκδοση {resultTarget.result_version}</h4>
          <label>Κατάσταση <select bind:value={resultStatus} disabled={saving} onchange={()=>resultConfirmed=false}>
            <option value="completed">Ολοκληρωμένος (ιδιωτικό αποτέλεσμα)</option><option value="pending">Χωρίς αποτέλεσμα</option>
          </select></label>
          {#if resultStatus==='completed'}
            <label>{resultTarget.home_game?(groupName||'Ομάδα'):(opponents.find(item=>item.id===resultTarget?.opponent_id)?.name||'Αντίπαλος')} · Γηπεδούχος <input type="number" min="0" max="99" step="1" bind:value={resultHome} oninput={()=>resultConfirmed=false} required disabled={saving}/></label>
            <label>{resultTarget.home_game?(opponents.find(item=>item.id===resultTarget?.opponent_id)?.name||'Αντίπαλος'):(groupName||'Ομάδα')} · Φιλοξενούμενος <input type="number" min="0" max="99" step="1" bind:value={resultAway} oninput={()=>resultConfirmed=false} required disabled={saving}/></label>
          {/if}
          <label class="admin-group-home-toggle"><input type="checkbox" bind:checked={resultConfirmed} disabled={saving}/> Επιβεβαιώνω την ιδιωτική καταχώριση ή διόρθωση.</label>
          <button type="submit" class="admin-primary" disabled={saving||bulkBusy||!resultConfirmed||!validResultInput(resultStatus,resultStatus==='completed'?resultHome:null,resultStatus==='completed'?resultAway:null)}>Αποθήκευση αποτελέσματος</button>
          <button type="button" class="admin-secondary" disabled={saving} onclick={()=>{resultTarget=null;resultConfirmed=false;}}>Ακύρωση</button>
          <small class="admin-muted" style="grid-column:1/-1">Η αλλαγή δεν δημοσιεύει τον αγώνα ούτε ενημερώνει δημόσια στατιστικά.</small>
        </form>
      {/if}
      {#if canWrite&&!mayWrite}
        <p class="admin-muted">Δεν υπάρχει επαληθευμένη άδεια δημιουργίας
          σε αυτήν την πόλη, τοποθεσία ή πρώτη ομάδα.</p>
      {/if}
      {#if mayWrite && (opponents.length===0 || fields.length===0)}
        <p class="admin-muted">Προσθέστε αντίπαλο ή γήπεδο στον κοινό κατάλογο.</p>
        <a href={'/admin/territories?organization_id='+encodeURIComponent(organization)}
          data-testid="admin-match-manage-catalog">
          {organization==='lefteria_fc_academy'?'Κατάλογος αντιπάλων & γηπέδων της πόλης':'Κατάλογος Πρώτης Ομάδας'} ↗
        </a>
      {/if}
      {#if mayWrite && formOpen}
        <form class="admin-group-match-form" onsubmit={e=>{e.preventDefault();void submitDraft();}}
          data-testid="admin-group-match-form">
          {#if groupName}<label>Ομάδα<input value={groupName} readonly/></label>{/if}
          <label>Έδρα<select value={homeGame?'home':'away'} disabled={saving||bulkBusy} onchange={event=>homeGame=event.currentTarget.value==='home'}><option value="home">Εντός έδρας</option><option value="away">Εκτός έδρας</option></select></label>
          <label>{organization==='lefteria_fc_academy'?'Αντίπαλος πόλης':'Αντίπαλος Πρώτης Ομάδας'}
            <select bind:value={opponentId} required disabled={saving||bulkBusy}
              data-testid="admin-match-opponent-picker">
              <option value="">Επιλέξτε αντίπαλο</option>
              {#each opponents as row (row.id)}<option value={row.id}>{row.name}</option>{/each}
            </select>
          </label>
          <label>{organization==='lefteria_fc_academy'?'Γήπεδο αγώνα πόλης':'Γήπεδο Πρώτης Ομάδας'}
            <select bind:value={fieldId} required disabled={saving||bulkBusy}
              onchange={()=>mapUrl=fields.find(field=>field.id===fieldId)?.google_maps_url??''}
              data-testid="admin-match-field-picker">
              <option value="">Επιλέξτε γήπεδο</option>
              {#each fields as row (row.id)}<option value={row.id}>{row.name}</option>{/each}
            </select>
          </label>
          {#if canCreateCatalog}
            <div class="catalog-actions">
              <button type="button" class="admin-secondary" disabled={saving||bulkBusy||catalogBusy} onclick={()=>beginCatalog('opponent')}>+ Νέος αντίπαλος</button>
              <button type="button" class="admin-secondary" disabled={saving||bulkBusy||catalogBusy} onclick={()=>beginCatalog('playing_field')}>+ Νέο γήπεδο</button>
            </div>
            {#if newCatalog}
              <fieldset class="inline-catalog" disabled={catalogBusy||saving||bulkBusy}>
                <legend>{newCatalog==='opponent'?'Νέος αντίπαλος':'Νέο γήπεδο'}</legend>
                <label>Όνομα<input bind:value={catalogName} maxlength="160"/></label>
                {#if newCatalog==='opponent'}
                  <label>Λογότυπο (HTTPS URL)<input type="url" bind:value={catalogCrest} maxlength="2048"/></label>
                {:else}
                  <label>Διεύθυνση<input bind:value={catalogAddress} maxlength="300"/></label>
                  <label>Google Maps<input type="url" bind:value={catalogMap} maxlength="2048"/></label>
                {/if}
                <button type="button" class="admin-primary" disabled={!catalogName.trim()||catalogBusy} onclick={()=>void createCatalog()}>Αποθήκευση & επιλογή</button>
                <button type="button" class="admin-secondary" onclick={()=>newCatalog=null}>Ακύρωση</button>
              </fieldset>
            {/if}
          {/if}
          <label>Ημερομηνία<input type="date" bind:value={matchDate} required disabled={saving||bulkBusy}/></label>
          <label>Ώρα έναρξης<input type="time" bind:value={matchTime} required disabled={saving||bulkBusy}/></label>
          <label>Ώρα άφιξης<input type="time" bind:value={arrivalTime} max={matchTime} disabled={saving||bulkBusy}/></label>
          <label>Σύνδεσμος χάρτη<input type="url" bind:value={mapUrl} maxlength="2048" placeholder="https://maps.app.goo.gl/..." disabled={saving||bulkBusy}/></label>
          <label>Τύπος αγώνα<select bind:value={matchType} disabled={saving||bulkBusy}>{#each Object.entries(matchTypeLabels) as [id,label]}<option value={id}>{label}</option>{/each}</select></label>
          <label>Διοργάνωση<input type="text" bind:value={competition} maxlength="160" disabled={saving||bulkBusy}/></label>

          <button class="admin-secondary" type="submit" disabled={saving||bulkBusy||catalogBusy||!!newCatalog||!validMatchQueueRow(currentRow)}>
            {saving?'Αποθήκευση…':'Αποθήκευση ιδιωτικού προχείρου'}
          </button>
          <button type="button" class="admin-secondary" disabled={saving||bulkBusy||catalogBusy||!!newCatalog||queue.length>=30||!validMatchQueueRow(currentRow)} onclick={addToQueue}>Προσθήκη στη λίστα αγώνων</button>
        </form>
      {/if}
    {/if}
  {/if}
  {#if mayWrite&&queue.length}
    <section class="bulk-match-queue" data-testid="admin-bulk-match-queue">
      <h4>Μαζική δημιουργία αγώνων ({queue.length}/30)</h4>
      <ul class="admin-group-drafts">{#each queue as row,index (row.match_date+' '+row.kickoff_local)}
        <li><strong>{row.match_date} · {row.kickoff_local}</strong>
          <span>{opponents.find(x=>x.id===row.opponent_id)?.name||'Μη διαθέσιμος αντίπαλος'}</span>
          <small>{fields.find(x=>x.id===row.playing_field_id)?.name||'Μη διαθέσιμο γήπεδο'} · {row.home_game?'Εντός':'Εκτός'} · {row.competition}</small>
          <button class="admin-secondary" type="button" disabled={saving||bulkBusy} onclick={()=>removeQueued(index)}>Αφαίρεση</button>
        </li>
      {/each}</ul>
      {#if queueConflicts.length}<p role="alert">Υπάρχουν ήδη πρόχειροι αγώνες την ίδια ώρα. Αφαιρέστε τις συγκρούσεις.</p>{/if}
      <label><input type="checkbox" bind:checked={confirmed} disabled={saving||bulkBusy||!!queueConflicts.length}/> Επιβεβαιώνω τη δημιουργία ιδιωτικών προχείρων.</label>
      <button class="admin-primary" type="button" disabled={!confirmed||saving||bulkBusy||!!queueConflicts.length} onclick={()=>void saveQueue()}>Δημιουργία {queue.length} αγώνων</button>
      <p class="admin-muted">Οι αγώνες αποθηκεύονται ένας-ένας. Ο διακομιστής αποτρέπει πρόχειρους αγώνες του ίδιου τμήματος ή του ίδιου γηπέδου στην ίδια ώρα έναρξης. Δεν ελέγχονται ακόμη διάρκεια, προπονήσεις ή δημοσιευμένοι αγώνες.</p>
    </section>
  {/if}
  {#if bulkProgress}<p role="status">Επιβεβαιωμένες αποθηκεύσεις: {bulkProgress}</p>{/if}
  {#if error}<p class="admin-group-match-error" role="alert">{error}</p>{/if}
  {#if message}<p class="admin-group-match-success" role="status">{message}</p>{/if}
  <p class="admin-muted admin-group-match-disclaimer">Τα ιδιωτικά πρόχειρα δεν είναι δημοσιευμένοι αγώνες.
    Αποτελέσματα και βαθμολογία εμφανίζονται μόνο μετά από ξεχωριστή επαλήθευση.</p>
</section>
<style>
  .catalog-actions,.inline-catalog{grid-column:1/-1;display:flex;flex-wrap:wrap;gap:8px;align-items:end;min-width:0}
  .inline-catalog{border:1px solid var(--admin-line);padding:12px;border-radius:6px}
  .inline-catalog label{flex:1 1 200px;min-width:0}
  .admin-group-matches{display:grid;gap:12px;padding:17px;margin-top:19px;
    background:#101314;border:1px solid #6e5932}
  .admin-group-matches-head{display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:14px}
  .admin-group-matches-head h4{font:italic 850 24px/1.1 'Fira Sans Extra Condensed',sans-serif;margin:0}
  .admin-group-matches a{color:#ffcc62;text-decoration:underline}
  .admin-group-drafts{list-style:none;margin:0;padding:0;display:grid;gap:9px}
  .admin-group-drafts li{display:flex;gap:12px;align-items:center;flex-wrap:wrap;
    border:1px solid #494332;padding:11px;background:#191a18;font-size:13px}
  .admin-group-drafts small{color:#ffcb61}
  .admin-group-match-form{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:13px}
  .admin-group-match-form>label{display:grid;gap:6px;font-size:13px;font-weight:700}
  .admin-group-match-form :is(input,select){background:#080909;color:white;border:1px solid #82785f;
    padding:10px;min-height:44px;border-radius:4px}
  .admin-group-home-toggle{display:flex!important;align-items:center;gap:9px}
  .admin-group-home-toggle input{min-height:20px;width:20px}
  .admin-group-match-form>button{justify-self:start}
  .admin-group-match-error{color:#ffb5a9;border-left:3px solid #ee8271;padding:10px}
  .admin-group-match-success{color:#d4ffc6;border-left:3px solid #93c277;padding:10px}
  .admin-group-match-disclaimer{font-size:12px}
  .bulk-match-queue{display:grid;gap:12px;border:1px solid var(--admin-line);padding:12px;border-radius:8px}
  .bulk-match-queue h4{margin:0}
  .bulk-match-queue>button{justify-self:start}
  @media(max-width:650px){.admin-group-match-form{grid-template-columns:1fr}}
</style>
