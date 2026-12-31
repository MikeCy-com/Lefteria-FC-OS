<script lang="ts">
  import ChoiceSearch from '../ui/ChoiceSearch.svelte';
  import {browser} from '$app/env';
  import RecordActions from '../public/RecordActions.svelte';
  import {getContext,untrack,onDestroy} from 'svelte';
  import MatchSeasonOptions from './MatchSeasonOptions.svelte';
  import { matchSeasonChoices, matchTypeLabels, type MatchSeason } from './match-seasons';
  import {validMatchQueueRow,matchQueueConflict,type MatchQueueRow} from './group-match-queue.ts';
  import {validMatchPublication,validMatchScore,editsMatchScore,allowedMatchPublicationAction,matchesPublicationWrite,type MatchPublication,type MatchPublicationAction} from './match-publication.ts';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from './controller.ts';

  type Owner='lefteria_fc'|'lefteria_fc_academy';
  type Catalog={id:string;name:string;scope_id:string;organization_id:Owner;is_active:boolean;google_maps_url?:string|null};
  type Scope={id:string;organization_id:Owner;team_id:string|null;can_write_catalog:boolean};
  type Location={id:string;can_manage:boolean};
  type Assigned={id:string;scope_id:string;location_id:string};
  type MatchDraft={id:string;scope_id:string;organization_id:Owner;
    academy_group_id:string|null;club_team_id:string|null;
    opponent_id:string;playing_field_id:string;
    match_date:string;kickoff_local:string;status:'draft';competition:string;arrival_local?:string|null;match_type?:string|null;google_maps_url?:string|null;home_game?:boolean;season_id?:string|null;season_name?:string|null;publication?:MatchPublication|null};
  type Directory={organization_id:Owner;match_seasons?:MatchSeason[];groups:Assigned[];scopes:Scope[];
    locations:Location[];opponents:Catalog[];playing_fields:Catalog[];match_drafts:MatchDraft[]};

  let {groupId,organization,actorId,canWrite=false,groupName='',onPublished=()=>{}}:{
    groupId:string;organization:Owner;actorId:string;canWrite:boolean;groupName?:string;onPublished?:()=>void
  }=$props();
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  let directory=$state<Directory|null>(null);
  let loading=$state(false),saving=$state(false),revision=$state(0);
  let error=$state(''),message=$state('');
  let formOpen=$state(false);
  const publicationLabels: Record<MatchPublicationAction,string> = {
    publish:'Δημοσίευση αγώνα',score:'Αποθήκευση τελικού σκορ',cancel:'Ακύρωση αγώνα',
    stage_score:'Αποθήκευση ιδιωτικού σκορ',clear_private:'Αφαίρεση ιδιωτικού σκορ',publish_result:'Δημοσίευση αποτελέσματος'
  };
  let publicationAction=$state<{id:string;version:number;action:MatchPublicationAction}|null>(null);
  let homeScore=$state<number|undefined>(undefined),awayScore=$state<number|undefined>(undefined),publicationConfirmed=$state(false),publicationBusy=$state(false);
  let publicationController:AbortController|null=null;
  let queue=$state<MatchQueueRow[]>([]),confirmed=$state(false),bulkBusy=$state(false);
  let bulkProgress=$state('');
  let bulkController:AbortController|null=null;
  onDestroy(()=>{bulkController?.abort();publicationController?.abort();});
  let opponentId=$state(''),fieldId=$state(''),matchDate=$state(''),
    matchTime=$state('17:00'),competition=$state(''),homeGame=$state(true);
  let arrivalTime=$state(''),matchType=$state('friendly'),mapUrl=$state('');
  let newCatalog=$state<'opponent'|'playing_field'|null>(null),catalogName=$state(''),catalogAddress=$state(''),catalogMap=$state(''),catalogCrest=$state(''),catalogBusy=$state(false);
  let seasonId = $state('');
  const seasons = $derived(matchSeasonChoices(directory?.match_seasons));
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
        row.organization_id===owner&&row.status==='draft'&&(row.publication===undefined||row.publication===null||validMatchPublication(row.publication,row.id)));
  }

  $effect(()=>{
    const owner=organization,actor=actorId,id=groupId;
    void revision;
    directory=null;loading=false;formOpen=false;publicationAction=null;publicationConfirmed=false;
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

  const publicationTarget=$derived(drafts.find(row=>row.id===publicationAction?.id));
  const publicationWritable=$derived(mayWrite&&$auth.status==='authenticated'&&$auth.session?.user.id===actorId);
  function openPublication(draft:MatchDraft,action:MatchPublicationAction){
    if(!publicationWritable||saving||bulkBusy||catalogBusy||publicationBusy||!allowedMatchPublicationAction(draft.publication,action))return;
    publicationAction={id:draft.id,version:draft.publication?.version??0,action};
    publicationConfirmed=false;homeScore=draft.publication?.home_score??undefined;awayScore=draft.publication?.away_score??undefined;error='';message='';
  }
  async function savePublication(){
    const target=publicationTarget,request=publicationAction;
    if(!browser||!publicationWritable||!target||!request||!publicationConfirmed||saving||bulkBusy||catalogBusy||publicationBusy||
      request.version!==(target.publication?.version??0)||!allowedMatchPublicationAction(target.publication,request.action))return;
    if(editsMatchScore(request.action)&&(!validMatchScore(homeScore)||!validMatchScore(awayScore)))return;
    const owner=organization,actor=actorId,id=groupId,scopeId=scope?.id;
    const home=editsMatchScore(request.action)?homeScore??null:null,away=editsMatchScore(request.action)?awayScore??null:null;
    const expectedHome=request.action==='publish_result'?target.publication?.home_score??null:home;
    const expectedAway=request.action==='publish_result'?target.publication?.away_score??null:away;
    const controller=new AbortController();publicationController=controller;
    const current=()=>!controller.signal.aborted&&owner===organization&&actor===actorId&&id===groupId&&scopeId===scope?.id&&publicationWritable;
    publicationBusy=true;publicationConfirmed=false;error='';message='';
    try{
      const response=await fetch('/api/admin/football/territories?organization_id='+encodeURIComponent(owner),{
        method:'POST',credentials:'same-origin',cache:'no-store',signal:controller.signal,
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({kind:'match_publication',data:{draft_id:request.id,expected_version:request.version,action:request.action,home_score:home,away_score:away,confirm:true}})
      });
      if(!current())return;
      if(response.status===401){auth.invalidateSession();return;}
      if(response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση ή η δημόσια προβολή του τμήματος δεν επιτρέπεται.');}
      if(response.status===409){revision++;throw Error('Ο αγώνας άλλαξε ή υπάρχει σύγκρουση. Ανανεώστε και ελέγξτε την έκδοση.');}
      if(response.status===422)throw Error('Ελέγξτε την επιβεβαίωση, το σκορ και την ώρα έναρξης.');
      if(!response.ok)throw Error('Η αλλαγή δεν επιβεβαιώθηκε.');
      const raw:unknown=await response.json();
      if(!current())return;
      if(!matchesPublicationWrite(raw,owner,request.id,request.version,request.action,expectedHome,expectedAway))throw Error('Μη επαληθευμένη έκδοση. Ανανεώστε πριν προσπαθήσετε ξανά.');
      publicationAction=null;message=request.action==='stage_score'||request.action==='clear_private'?'Το ιδιωτικό αποτέλεσμα ενημερώθηκε. Δεν δημοσιεύτηκε.':'Η δημοσίευση ενημερώθηκε. Δεν στάλθηκαν ειδοποιήσεις.';revision++;
      if(request.action!=='stage_score'&&request.action!=='clear_private')onPublished();
    }catch(e){if(current())error=e instanceof Error?e.message:'Αποτυχία ενημέρωσης.';}
    finally{if(publicationController===controller){publicationController=null;publicationBusy=false;}}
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
  $effect(()=>{void groupId;void actorId;void organization;error='';message='';queue=[];confirmed=false;bulkProgress='';seasonId='';});
  const queueConflicts=$derived(queue.filter(row=>matchQueueConflict(row,drafts)));
  const currentRow=$derived({opponent_id:opponentId,playing_field_id:fieldId,match_date:matchDate,
    kickoff_local:matchTime,competition:competition.trim(),home_game:homeGame,
    arrival_local:arrivalTime,match_type:matchType,google_maps_url:mapUrl.trim(),
    ...(organization === 'lefteria_fc_academy' && seasonId ? {season_id:seasonId} : {})});
  function seasonAvailable() {
    if (!seasonId || organization !== 'lefteria_fc_academy' || seasons.some(season => season.id === seasonId)) return true;
    error = 'Επιλέξτε διαθέσιμη σεζόν ή συνεχίστε χωρίς επιλογή.';
    return false;
  }
  function addToQueue(){
    if (!seasonAvailable()) return;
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
        if (row.season_id && (owner !== 'lefteria_fc_academy' || !matchSeasonChoices(raw.match_seasons).some(season => season.id === row.season_id)))
          throw Error('Η σεζόν αγώνα δεν είναι πλέον διαθέσιμη. Ελέγξτε την καταχώριση στη λίστα.');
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
    if (!seasonAvailable()) return;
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
      home_game:homeGame,competition:competition.trim(),arrival_local:arrivalTime,match_type:matchType,google_maps_url:mapUrl.trim(),
      ...(owner === 'lefteria_fc_academy' && seasonId ? {season_id:seasonId} : {})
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
      formOpen=false;opponentId='';fieldId='';matchDate='';competition='';seasonId='';arrivalTime='';matchType='friendly';mapUrl='';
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
              {#if draft.season_name}<small>Σεζόν {draft.season_name}</small>{/if}
              <small>{draft.publication?.status==='PrivateResult'?'Ιδιωτικό αποτέλεσμα':draft.publication?.status==='Scheduled'?'Δημοσιευμένος':draft.publication?.status==='Completed'?'Τελικό αποτέλεσμα':draft.publication?.status==='Cancelled'?'Ακυρωμένος':'Πρόχειρο'} · {draft.match_type?matchTypeLabels[draft.match_type]??'Αγώνας':'Αγώνας'}{draft.competition?' · '+draft.competition:''}{draft.arrival_local?' · Άφιξη '+draft.arrival_local.slice(0,5):''}</small>
              {#if draft.publication?.status==='Completed'||draft.publication?.status==='PrivateResult'}<strong>{draft.publication.home_score} : {draft.publication.away_score}</strong>{/if}
              {#if publicationWritable&&draft.publication!==undefined}
                <div class="publication-actions">
                  <RecordActions label={'Ενέργειες αγώνα: '+draft.match_date+' · '+draft.kickoff_local} context={JSON.stringify([actorId,organization,groupId,draft.id,publicationWritable,draft.publication])}>
                    {#snippet more()}
                  {#if allowedMatchPublicationAction(draft.publication,'publish')}<button type="button" class="admin-secondary" disabled={saving||bulkBusy||publicationBusy} onclick={()=>openPublication(draft,'publish')}>Δημοσίευση</button>{/if}
                  {#if allowedMatchPublicationAction(draft.publication,'stage_score')}<button type="button" class="admin-secondary" disabled={saving||bulkBusy||publicationBusy} onclick={()=>openPublication(draft,'stage_score')}>{draft.publication?.status==='PrivateResult'?'Διόρθωση ιδιωτικού σκορ':'Ιδιωτικό σκορ'}</button>{/if}
                  {#if allowedMatchPublicationAction(draft.publication,'publish_result')}<button type="button" class="admin-primary" disabled={saving||bulkBusy||publicationBusy} onclick={()=>openPublication(draft,'publish_result')}>Δημοσίευση αποτελέσματος</button>{/if}
                  {#if allowedMatchPublicationAction(draft.publication,'clear_private')}<button type="button" data-danger disabled={saving||bulkBusy||publicationBusy} onclick={()=>openPublication(draft,'clear_private')}>Αφαίρεση ιδιωτικού σκορ</button>{/if}
                  {#if allowedMatchPublicationAction(draft.publication,'score')}<button type="button" class="admin-secondary" disabled={saving||bulkBusy||publicationBusy} onclick={()=>openPublication(draft,'score')}>{draft.publication?.status==='Completed'?'Διόρθωση σκορ':'Καταχώριση σκορ'}</button>{/if}
                  {#if allowedMatchPublicationAction(draft.publication,'cancel')}<button type="button" data-danger disabled={saving||bulkBusy||publicationBusy} onclick={()=>openPublication(draft,'cancel')}>Ακύρωση αγώνα</button>{/if}
                    {/snippet}
                  </RecordActions>
                </div>
              {/if}
              {#if publicationAction&&publicationTarget?.id===draft.id}
                <fieldset class="publication-editor" disabled={publicationBusy||!publicationWritable} data-testid="admin-match-publication-editor">
                  <legend>{({publish:'Δημοσίευση στην ιστοσελίδα',score:'Τελικό σκορ',cancel:'Ακύρωση δημοσιευμένου αγώνα',stage_score:'Ιδιωτικό σκορ',clear_private:'Αφαίρεση ιδιωτικού σκορ',publish_result:'Δημοσίευση αποθηκευμένου αποτελέσματος'})[publicationAction.action]}</legend>
                  {#if editsMatchScore(publicationAction.action)}
                    <label>Εντός έδρας<input type="number" min="0" max="99" step="1" bind:value={homeScore} oninput={()=>publicationConfirmed=false}/></label>
                    <label>Εκτός έδρας<input type="number" min="0" max="99" step="1" bind:value={awayScore} oninput={()=>publicationConfirmed=false}/></label>
                    <small>Λευτεριά: {draft.home_game===true?'εντός έδρας':draft.home_game===false?'εκτός έδρας':'ελέγξτε την έδρα'}</small>
                  {/if}
                  {#if publicationAction.action==='publish_result'}<p>Τελικό σκορ προς δημοσίευση: {draft.publication?.home_score} : {draft.publication?.away_score}</p>{/if}
                  <label class="publication-confirm"><input type="checkbox" bind:checked={publicationConfirmed}/> {publicationAction.action==='stage_score'||publicationAction.action==='clear_private'?'Επιβεβαιώνω την ιδιωτική αλλαγή.':'Επιβεβαιώνω την αλλαγή του συγκεκριμένου αγώνα στην ιστοσελίδα.'}</label>
                  <p class="admin-muted">Η ενέργεια δεν ενημερώνει ακόμη το ημερολόγιο μελών και δεν στέλνει ειδοποιήσεις.</p>
                  <button type="button" class="admin-primary" disabled={!publicationConfirmed||publicationBusy||(editsMatchScore(publicationAction.action)&&(!validMatchScore(homeScore)||!validMatchScore(awayScore)))} onclick={()=>void savePublication()}>{publicationBusy?'Αποθήκευση…':publicationLabels[publicationAction.action]}</button>
                  <button type="button" class="admin-secondary" onclick={()=>publicationAction=null}>Κλείσιμο</button>
                </fieldset>
              {/if}</li>
          {/each}
        </ul>
      {:else}
        <p class="admin-muted">Δεν υπάρχουν ιδιωτικά πρόχειρα αγώνων για αυτό το τμήμα.</p>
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
          <ChoiceSearch title="Αντίπαλος">
            <label>{organization==='lefteria_fc_academy'?'Αντίπαλος πόλης':'Αντίπαλος Πρώτης Ομάδας'}
              <select bind:value={opponentId} required disabled={saving||bulkBusy}
                data-testid="admin-match-opponent-picker">
                <option value="">Επιλέξτε αντίπαλο</option>
                {#each opponents as row (row.id)}<option value={row.id}>{row.name}</option>{/each}
              </select>
            </label>
          </ChoiceSearch>
          <ChoiceSearch title="Γήπεδο αγώνα">
            <label>{organization==='lefteria_fc_academy'?'Γήπεδο αγώνα πόλης':'Γήπεδο Πρώτης Ομάδας'}
              <select bind:value={fieldId} required disabled={saving||bulkBusy}
                onchange={()=>mapUrl=fields.find(field=>field.id===fieldId)?.google_maps_url??''}
                data-testid="admin-match-field-picker">
                <option value="">Επιλέξτε γήπεδο</option>
                {#each fields as row (row.id)}<option value={row.id}>{row.name}</option>{/each}
              </select>
            </label>
          </ChoiceSearch>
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
          {#if organization === 'lefteria_fc_academy'}
            <label>Σεζόν αγώνα
              <select bind:value={seasonId} disabled={saving || bulkBusy} data-testid="match-season-select">
                <MatchSeasonOptions options={seasons} selected={seasonId} />
              </select>
            </label>
          {/if}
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
          <small>{fields.find(x=>x.id===row.playing_field_id)?.name||'Μη διαθέσιμο γήπεδο'} · {row.home_game?'Εντός':'Εκτός'} · {row.competition}{#if row.season_id} · {seasons.find(season => season.id === row.season_id)?.name ?? 'Μη διαθέσιμη σεζόν'}{/if}</small>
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
  <p class="admin-muted admin-group-match-disclaimer">Δημοσίευση και σκορ αφορούν τους νέους αγώνες που καταχωρίζονται εδώ. Το ημερολόγιο μελών και οι εισαγόμενοι αγώνες δεν αλλάζουν από εδώ.</p>
</section>
<style>
  .publication-actions{display:flex;flex-wrap:wrap;gap:6px}
  .publication-editor{flex:1 0 100%;min-width:0;display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,160px),1fr));gap:10px;border:1px solid var(--admin-line);padding:12px;border-radius:6px}
  .publication-editor label{display:grid;gap:5px}.publication-editor input[type=number]{width:100%;min-height:44px}.publication-editor .publication-confirm,.publication-editor p{grid-column:1/-1}.publication-editor .publication-confirm{display:flex;align-items:center}
  .catalog-actions,.inline-catalog{grid-column:1/-1;display:flex;flex-wrap:wrap;gap:8px;align-items:end;min-width:0}
  .inline-catalog{border:1px solid var(--admin-line);padding:12px;border-radius:6px}
  .inline-catalog label{flex:1 1 200px;min-width:0}
  .admin-group-matches{display:grid;gap:12px;padding:17px;margin-top:19px;
    background:var(--admin-surface);border:1px solid var(--admin-line)}
  .admin-group-matches-head{display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:14px}
  .admin-group-matches-head h4{font:italic 850 24px/1.1 'Fira Sans Extra Condensed',sans-serif;margin:0}
  .admin-group-matches a{color:var(--admin-accent);text-decoration:underline}
  .admin-group-drafts{list-style:none;margin:0;padding:0;display:grid;gap:9px}
  .admin-group-drafts li{display:flex;gap:12px;align-items:center;flex-wrap:wrap;
    border:1px solid var(--admin-line);padding:11px;background:var(--admin-soft);font-size:13px}
  .admin-group-drafts small{color:var(--admin-accent)}
  .admin-group-match-form{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:13px}
  .admin-group-match-form>label,.admin-group-match-form>:global(.choice-search > label){display:grid;gap:6px;font-size:13px;font-weight:700}
  .admin-group-match-form :is(input,select){background:var(--admin-surface);color:white;border:1px solid var(--admin-accent-border);
    padding:10px;min-height:44px;border-radius:4px}
  .admin-group-home-toggle{display:flex!important;align-items:center;gap:9px}
  .admin-group-home-toggle input{min-height:20px;width:20px}
  .admin-group-match-form>button{justify-self:start}
  .admin-group-match-error{color:var(--admin-error-ink);border-left:3px solid var(--admin-error-border);padding:10px}
  .admin-group-match-success{color:var(--admin-success-ink);border-left:3px solid var(--admin-success-border);padding:10px}
  .admin-group-match-disclaimer{font-size:12px}
  .bulk-match-queue{display:grid;gap:12px;border:1px solid var(--admin-line);padding:12px;border-radius:8px}
  .bulk-match-queue h4{margin:0}
  .bulk-match-queue>button{justify-self:start}
  @media(max-width:650px){.admin-group-match-form{grid-template-columns:1fr}}
</style>
