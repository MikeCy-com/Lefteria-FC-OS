import {adminOrganizationsFor,type AdminOrganizationId,type AdminOrganizationUser} from './admin-organization.ts';
import {hasAdminPermission} from './permissions.ts';
import {academyCoachWeek} from './academy-schedule.ts';
import {
  matchingTrainingPlanWrite,validTrainingPlanForm,validTrainingCancellationResult,
  validTrainingPlanPage,validTrainingPublicationsPage,type TrainingPlanDraft,type TrainingPlanForm
} from './academy-training-plans.ts';
import {validMatchQueueRow,matchQueueConflict,type MatchQueueRow} from './group-match-queue.ts';
import {matchTypeLabels} from './match-seasons.ts';

export type AssistantScheduleIntent='match'|'cancel'|'training';
export type ScheduleUser=AdminOrganizationUser & {permissions:readonly string[]};
type Owner=AdminOrganizationId;
type Choice={id:string;name:string};
export type ScheduleGroup=Choice & {owner:Owner};
export type ScheduleCatalog={
  scope:string;location:string|null;opponents:Choice[];fields:Choice[];
  existing:Pick<MatchQueueRow,'match_date'|'kickoff_local'>[];
};
const academy='lefteria_fc_academy';
const base='/api/admin/academy/training/plans/';
const ownerQuery='organization_id='+academy;
const territory=(owner:Owner)=>'/api/admin/football/territories?organization_id='+owner;
const uuid=/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const record=(v:unknown):v is Record<string,unknown>=>!!v&&typeof v==='object'&&!Array.isArray(v);
const text=(v:unknown,max=128):v is string=>typeof v==='string'&&!!v.trim()&&v.length<=max&&!/[\x00-\x1f\x7f]/.test(v);
const validDay=(v:string)=>/^\d{4}-\d\d-\d\d$/.test(v)&&Number.isFinite(Date.parse(v))&&new Date(v).toISOString().slice(0,10)===v;
const invalid='Τα στοιχεία δεν επαληθεύτηκαν. Άνοιξε ξανά την ενέργεια.';
const stale='Τα στοιχεία ή οι αναθέσεις άλλαξαν. Έλεγξε ξανά την επιλογή σου.';
const denied='Η πρόσβασή σου άλλαξε. Έλεγξε τη σύνδεσή σου.';
const uncertain='Δεν επιβεβαιώθηκε το αποτέλεσμα. Έλεγξε το πρόγραμμα πριν επαναλάβεις την ενέργεια.';

export class ScheduleError extends Error {
  denied=false;
  uncertain=false;
  completed=0;
  constructor(message:string,options:{denied?:boolean;uncertain?:boolean}={}){
    super(message);
    this.denied=!!options.denied;
    this.uncertain=!!options.uncertain;
  }
}

function owners(user:ScheduleUser,intent:AssistantScheduleIntent){
  const has=(p:string)=>hasAdminPermission(user.permissions,p);
  const manager=user.role==='super_admin'||user.role==='manager';
  return adminOrganizationsFor(user).filter(owner=>{
    const module=owner===academy?'academy':'teams';
    if(intent==='match')return manager&&has(module+':read')&&has(module+':write');
    if(owner!==academy)return false;
    if(user.role==='coach')return intent==='training'&&has('training:read_assigned')&&has('training:write_assigned');
    return manager&&has('academy:read')&&has('training:read')&&has('training:write');
  });
}

export function assistantScheduleIntents(user:ScheduleUser):AssistantScheduleIntent[]{
  return (['match','cancel','training'] as const).filter(intent=>owners(user,intent).length);
}
export function scheduleKey(user:ScheduleUser){
  return JSON.stringify([user.id,user.role,[...user.permissions].sort(),adminOrganizationsFor(user).sort()]);
}

// Only prefill from the user's own words and an exact, unambiguous directory match.
// The language provider never supplies an ID, URL, write body or approval.
const normalized=(value:string)=>value.normalize('NFD').replace(/\p{M}/gu,'').toLowerCase()
  .replace(/ς/g,'σ').replace(/[^\p{L}\d]+/gu,' ').trim();
export function promptChoice<T extends Choice>(prompt:string,items:T[]):T|undefined {
  const input=' '+normalized(prompt)+' ';
  const found=items.filter(item=>{
    const name=normalized(item.name);
    return name.length>1&&input.includes(' '+name+' ');
  });
  return found.length===1?found[0]:undefined;
}
export function promptGroup(prompt:string,groups:ScheduleGroup[]){
  const codes=(value:string)=>[...normalized(value).matchAll(/(?:^| )[uκk]\s*(\d{1,2})(?:\s*([a-zα-ω]))?(?= |$)/gu)]
    .map(match=>({age:match[1],suffix:match[2]?.replace('α','a').replace('β','b')}));
  const requested=codes(prompt);
  const ages=new Set(requested.map(item=>item.age));
  const suffixes=new Set(requested.flatMap(item=>item.suffix?[item.suffix]:[]));
  if(ages.size>1||suffixes.size>1)return;
  if(ages.size===1){
    // A reference to U12 A cannot fall back to U12 B (or an unspecified U12)
    // just because that is the only group this account can currently see.
    const matches=groups.filter(group=>codes(group.name).some(code=>ages.has(code.age)&&
      (!suffixes.size||!!code.suffix&&suffixes.has(code.suffix))));
    if(matches.length===1)return matches[0];
    return promptChoice(prompt,matches.filter(group=>!/^([uκk])\s*\d{1,2}$/u.test(normalized(group.name))));
  }
  const exact=promptChoice(prompt,groups);
  if(exact)return exact;
  const first=groups.filter(item=>item.owner==='lefteria_fc');
  if(first.length===1&&/ (first team|πρωτη ομαδα|πρωτησ ομαδασ) /.test(' '+normalized(prompt)+' '))return first[0];
}
export function scheduleHints(prompt:string,now=new Date()){
  const today=academyCoachWeek(now).start;
  const input=' '+normalized(prompt)+' ';
  const dates=new Set<string>();
  for(const match of prompt.matchAll(/\b(\d{4})-(\d{2})-(\d{2})\b/g))dates.add(match[0]);
  for(const match of prompt.matchAll(/\b(\d{1,2})\/(\d{1,2})\/(\d{4})\b/g))
    dates.add(match[3]+'-'+match[2].padStart(2,'0')+'-'+match[1].padStart(2,'0'));
  if(/ (today|σημερα|σημεριν\p{L}*) /u.test(input))dates.add(today);
  if(/ (tomorrow|αυριο|αυριαν\p{L}*) /u.test(input)){
    const tomorrow=new Date(today);
    tomorrow.setUTCDate(tomorrow.getUTCDate()+1);
    dates.add(tomorrow.toISOString().slice(0,10));
  }
  const times=[...prompt.matchAll(/\b([01]?\d|2[0-3])(?::([0-5]\d)(?:\s*(am|pm))?|\s*(am|pm))\b/gi)];
  let time='';
  if(times.length===1){
    const [,hour,minute,suffix,shortSuffix]=times[0];
    const period=(suffix||shortSuffix)?.toLowerCase();
    if(!period||Number(hour)>=1&&Number(hour)<=12){
      const local=period?Number(hour)%12+(period==='pm'?12:0):Number(hour);
      time=String(local).padStart(2,'0')+':'+(minute??'00');
    }
  }
  const duration=input.match(/ (\d{2,3}) (?:minutes?|mins?|λεπτα) /)?.[1];
  return {day:dates.size===1&&validDay([...dates][0])?[...dates][0]:'',
    time,
    away:/ (away|εκτοσ) /.test(input),duration:duration?Number(duration):60};
}

async function request(path:string,signal:AbortSignal,body?:object):Promise<unknown>{
  signal.throwIfAborted();
  try{
    const deadline=AbortSignal.any([signal,AbortSignal.timeout(15000)]);
    const response=await fetch(path,{credentials:'same-origin',cache:'no-store',redirect:'error',signal:deadline,
      ...(body?{method:'POST',headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},body:JSON.stringify(body)}:{})
    });
    if(response.status===401||response.status===403)throw new ScheduleError(denied,{denied:true});
    if(response.status===409)throw new ScheduleError('Η εγγραφή άλλαξε ή υπάρχει άλλη δραστηριότητα την ίδια ώρα.');
    if(body&&[400,422].includes(response.status))throw new ScheduleError('Η καταχώριση απορρίφθηκε. Έλεγξε τα στοιχεία.');
    if(!response.ok)throw Error();
    const result:unknown=await response.json();
    deadline.throwIfAborted();
    return result;
  }catch(error){
    if(error instanceof ScheduleError)throw error;
    if(body)throw new ScheduleError(uncertain,{uncertain:true});
    throw new ScheduleError('Δεν φορτώθηκαν τα στοιχεία. Δοκίμασε ξανά.');
  }
}
function rows(value:unknown,limit=3000):Record<string,unknown>[]{
  const ids=new Set<string>();
  if(!Array.isArray(value)||value.length>limit)throw new ScheduleError(invalid);
  for(const row of value){
    if(!record(row)||!text(row.id)||ids.has(row.id))throw new ScheduleError(invalid);
    ids.add(row.id);
  }
  return value;
}
async function groupList(user:ScheduleUser,owner:Owner,signal:AbortSignal):Promise<ScheduleGroup[]>{
  const route=user.role==='coach'?base+'assigned-groups':'/api/admin/football/audiences';
  const data=await request(route+'?organization_id='+owner,signal);
  if(!record(data)||data.organization_id!==owner||data.ready!==true)throw new ScheduleError(invalid);
  return rows(data.groups,150).map(group=>{
    if(!text(group.name,200)||group.kind!==(owner===academy?'academy_group':'team'))throw new ScheduleError(invalid);
    return {owner,id:group.id as string,name:group.name};
  });
}
export async function scheduleGroups(user:ScheduleUser,intent:AssistantScheduleIntent,signal:AbortSignal,owner?:Owner){
  const allowed=owners(user,intent).filter(id=>owner===undefined||id===owner);
  return (await Promise.all(allowed.map(id=>groupList(user,id,signal)))).flat();
}

export async function matchCatalog(group:ScheduleGroup,signal:AbortSignal):Promise<ScheduleCatalog>{
  const {owner,id}=group;
  const data=await request(territory(owner),signal);
  if(!record(data)||data.organization_id!==owner)throw new ScheduleError(invalid);
  const assignment=owner===academy?rows(data.groups).find(item=>item.id===id):null;
  const scopes=rows(data.scopes).filter(item=>item.organization_id===owner&&
    (owner===academy?item.id===assignment?.scope_id:item.team_id===id));
  const scope=scopes[0]?.id;
  const location=assignment?.location_id??null;
  if(scopes.length!==1||!text(scope)||(owner===academy
    ?!text(location)||!rows(data.locations).some(site=>site.id===location&&site.can_manage===true)
    :scopes[0].can_write_catalog!==true))throw new ScheduleError(stale);
  const catalog=(value:unknown)=>rows(value).filter(item=>item.scope_id===scope&&
    item.organization_id===owner&&item.is_active===true).map(item=>{
      if(!text(item.name,250))throw new ScheduleError(invalid);
      return {id:item.id as string,name:item.name};
    });
  const existing=rows(data.match_drafts).filter(item=>item.organization_id===owner&&item.scope_id===scope&&
    (owner===academy?item.academy_group_id:item.club_team_id)===id).map(item=>{
      if(!text(item.match_date)||!text(item.kickoff_local))throw new ScheduleError(invalid);
      return {match_date:item.match_date,kickoff_local:item.kickoff_local};
    });
  return {scope,location:location as string|null,opponents:catalog(data.opponents),fields:catalog(data.playing_fields),existing};
}

export async function cancellationChoices(group:ScheduleGroup,day:string,signal:AbortSignal){
  if(group.owner!==academy||!validDay(day))throw new ScheduleError(invalid);
  const params=new URLSearchParams({organization_id:academy,group_id:group.id,start:day,end:day});
  const [plans,published]=await Promise.all([request(base+'?'+params,signal),request(base+'publications?'+params,signal)]);
  if(!validTrainingPlanPage(plans,group.id,day,day)||
    !validTrainingPublicationsPage(published,group.id,day,day,plans.plans))throw new ScheduleError(invalid);
  const live=new Set(published.publications.filter(p=>!p.is_cancelled).map(p=>p.id));
  return plans.plans.filter(p=>p.status==='draft'&&live.has(p.id)).map(p=>({
    id:p.id,day:p.day,start_time:p.start_time,duration_minutes:p.duration_minutes,title:p.title,location:p.location,
    version:p.version,status:p.status,organization_id:p.organization_id,group_id:p.group_id,notes:''
  })).sort((a,b)=>a.start_time.localeCompare(b.start_time));
}

type MatchInput={intent:'match';opponent:string;field:string;home:boolean;type:string;time:string;catalog:ScheduleCatalog};
type CancelInput={intent:'cancel';plans:TrainingPlanDraft[];reason:string};
type TrainingInput={intent:'training';title:string;time:string;minutes:number;location:string};
type ReviewData=
  | {intent:'match';scope:string;location:string|null;opponent:Choice;field:Choice;row:MatchQueueRow}
  | CancelInput
  | {intent:'training';form:TrainingPlanForm};
export type ScheduleReview={actor:string;owner:Owner;group:ScheduleGroup;day:string;prepared:string}&ReviewData;
export function scheduleCheckLink(review:ScheduleReview){
  if(review.intent==='match')return {
    id:'assistant-check-match',name:'Έλεγχος αγώνων · '+review.group.name+' · '+review.day,
    href:'/admin/groups?'+new URLSearchParams({organization_id:review.owner,group_id:review.group.id})
  };
  return {id:'assistant-check-training',name:'Έλεγχος προπονήσεων · '+review.group.name+' · '+review.day,
    href:'/admin/schedule?'+new URLSearchParams({group_id:review.group.id,view:'plans'})};
}
const conflict='Υπάρχει ήδη αγώνας για αυτή την ώρα. Έλεγξε το πρόγραμμα.';

function approvedDay(role:string,day:string){
  const week=academyCoachWeek();
  if(!validDay(day)||day<week.start)throw new ScheduleError('Διάλεξε τη σημερινή ή μια μελλοντική ημερομηνία.');
  if(role==='coach'&&day>week.end)throw new ScheduleError('Διάλεξε ημέρα μέσα στο επταήμερο που αρχίζει σήμερα.');
  return week.start;
}

export function scheduleReview(user:ScheduleUser,group:ScheduleGroup,day:string,input:MatchInput|TrainingInput|CancelInput,owner:Owner=group.owner):ScheduleReview{
  if(owner!==group.owner||!owners(user,input.intent).includes(owner))throw new ScheduleError(denied,{denied:true});
  const prepared=approvedDay(user.role,day);
  const common={actor:scheduleKey(user),owner,group:{...group},day,prepared};
  if(input.intent==='match'){
    const {scope,location,opponents,fields,existing}=input.catalog;
    const opponent=opponents.find(item=>item.id===input.opponent);
    const field=fields.find(item=>item.id===input.field);
    const row={opponent_id:input.opponent,playing_field_id:input.field,match_date:day,kickoff_local:input.time,
      home_game:input.home,match_type:input.type,arrival_local:'',competition:'',google_maps_url:''};
    if(!opponent||!field||!Object.hasOwn(matchTypeLabels,input.type)||!validMatchQueueRow(row))
      throw new ScheduleError('Επίλεξε αντίπαλο, γήπεδο, τύπο αγώνα και ώρα.');
    if(matchQueueConflict(row,existing))throw new ScheduleError(conflict);
    return {...common,intent:'match',scope,location,opponent:{...opponent},field:{...field},row};
  }
  if(input.intent==='training'){
    const form={day,title:input.title.trim(),start_time:input.time,duration_minutes:input.minutes,
      location:input.location.trim(),notes:''};
    if(!validTrainingPlanForm(form))throw new ScheduleError('Συμπλήρωσε τίτλο, ώρα και διάρκεια 20–240 λεπτών.');
    return {...common,intent:'training',form};
  }
  const reason=input.reason.trim();
  if(!text(reason,500)||reason.length<8)throw new ScheduleError('Γράψε τον λόγο ακύρωσης σε 8–500 χαρακτήρες.');
  if(!input.plans.length||new Set(input.plans.map(p=>p.id)).size!==input.plans.length||
    input.plans.some(p=>p.day!==day||p.group_id!==group.id||p.organization_id!==academy))
    throw new ScheduleError('Επίλεξε τις δημοσιευμένες προπονήσεις που θα ακυρωθούν.');
  return {...common,intent:'cancel',reason,plans:input.plans.map(p=>({...p}))};
}

async function recheck(review:ScheduleReview,signal:AbortSignal){
  const session=await request('/api/admin/auth/me',signal);
  if(!record(session)||!record(session.user)||!Array.isArray(session.user.permissions)||
    !Array.isArray(session.user.organizations)||!session.user.organizations.every(record)||
    scheduleKey(session.user as ScheduleUser)!==review.actor||
    review.owner!==review.group.owner||!owners(session.user as ScheduleUser,review.intent).includes(review.owner))
    throw new ScheduleError(denied,{denied:true});
  if(approvedDay((session.user as ScheduleUser).role,review.day)!==review.prepared||
    (review.intent==='training'&&review.form.day!==review.day))throw new ScheduleError(stale);
  const groups=await groupList(session.user as ScheduleUser,review.owner,signal);
  if(!groups.some(group=>group.id===review.group.id&&group.name===review.group.name))throw new ScheduleError(stale);
}

// Each review is consumed once, even after an uncertain network outcome.
// The server checks authorization, current assignments and versions again.
const consumed=new WeakSet<ScheduleReview>();
export async function executeSchedule(review:ScheduleReview,signal:AbortSignal){
  if(consumed.has(review))throw new ScheduleError('Η ενέργεια έχει ήδη υποβληθεί.');
  consumed.add(review);
  const {group}=review;
  await recheck(review,signal);
  if(review.intent==='match'){
    const latest=await matchCatalog(group,signal);
    if(latest.scope!==review.scope||latest.location!==review.location||
      !latest.opponents.some(item=>item.id===review.opponent.id&&item.name===review.opponent.name)||
      !latest.fields.some(item=>item.id===review.field.id&&item.name===review.field.name))throw new ScheduleError(stale);
    if(matchQueueConflict(review.row,latest.existing))throw new ScheduleError(conflict);
    const result=await request(territory(group.owner),signal,{kind:'match_draft',data:{
      scope_id:review.scope,...(group.owner===academy?{location_id:review.location,group_id:group.id}:{}),...review.row
    }});
    if(!record(result)||result.kind!=='match_draft'||result.organization_id!==group.owner||
      !text(result.id)||!uuid.test(result.id)||result.id==='00000000-0000-0000-0000-000000000000')
      throw new ScheduleError(uncertain,{uncertain:true});
    try{
      const current=await request(territory(group.owner),signal);
      if(!record(current)||current.organization_id!==group.owner)throw new ScheduleError(invalid);
      const draft=rows(current.match_drafts).find(item=>item.id===result.id);
      if(!draft||draft.organization_id!==review.owner||draft.status!=='draft'||draft.scope_id!==review.scope||
        (review.owner===academy?draft.academy_group_id!==group.id||draft.academy_location_id!==review.location:
          draft.club_team_id!==group.id)||draft.opponent_id!==review.opponent.id||draft.playing_field_id!==review.field.id||
        draft.match_date!==review.day||!text(draft.kickoff_local)||draft.kickoff_local.slice(0,5)!==review.row.kickoff_local||
        draft.home_game!==review.row.home_game||draft.match_type!==review.row.match_type)throw new ScheduleError(invalid);
    }catch(cause){
      throw new ScheduleError(uncertain,{uncertain:true,denied:cause instanceof ScheduleError&&cause.denied});
    }
    return 'Αποθηκεύτηκε ιδιωτικό πρόχειρο αγώνα για '+group.name+' στις '+review.day+' · '+review.row.kickoff_local+'. Δεν δημοσιεύτηκε.';
  }
  if(review.intent==='training'){
    const result=await request(base+'?'+ownerQuery,signal,{group_id:group.id,...review.form,expected_version:0,archive:false});
    if(!matchingTrainingPlanWrite(result,group.id,undefined,1,'draft')||
      result.day!==review.day||result.start_time!==review.form.start_time||result.duration_minutes!==review.form.duration_minutes||
      result.title!==review.form.title||result.location!==review.form.location)
      throw new ScheduleError(uncertain,{uncertain:true});
    return 'Αποθηκεύτηκε ιδιωτικό πλάνο προπόνησης για '+group.name+' στις '+review.day+' · '+review.form.start_time+'. Δεν δημοσιεύτηκε.';
  }
  const latest=await cancellationChoices(group,review.day,signal);
  if(!review.plans.every(plan=>latest.some(item=>item.id===plan.id&&item.version===plan.version&&
    item.start_time===plan.start_time&&item.duration_minutes===plan.duration_minutes&&item.title===plan.title&&item.location===plan.location)))
    throw new ScheduleError(stale);
  const completed:string[]=[];
  try{
    for(const plan of review.plans){
      if(completed.length)await recheck(review,signal);
      const result=await request(base+encodeURIComponent(plan.id)+'/cancel?'+ownerQuery,signal,
        {expected_version:plan.version,reason:review.reason,confirm_cancellation:true});
      if(!validTrainingCancellationResult(result,plan,review.reason))throw new ScheduleError(uncertain,{uncertain:true});
      completed.push(plan.start_time);
    }
  }catch(error){
    const failure=error instanceof ScheduleError?error:new ScheduleError(uncertain,{uncertain:true});
    failure.completed=completed.length;
    failure.message='Επιβεβαιωμένες ακυρώσεις '+completed.length+'/'+review.plans.length+
      (completed.length?' ('+completed.join(', ')+')':'')+'. '+failure.message;
    throw failure;
  }
  return 'Ακυρώσεις για '+group.name+' στις '+review.day+' · '+completed.join(', ')+'. Δεν στάλθηκαν ειδοποιήσεις.';
}
