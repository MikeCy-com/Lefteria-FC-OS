import type {WebAdminSession} from './controller.ts';
import {createApiClient} from '../api/client.ts';
import {adminOrganizationsFor,type AdminOrganizationId} from './admin-organization.ts';
import {academyCoachWeek} from './academy-schedule.ts';
import {calendarLabels,dashboardCalendarOwners,moveMonth,ownerNames,readDashboardMonth,
  type DashboardEvent} from './dashboard-calendar.ts';
import {hasAdminPermission} from './permissions.ts';
import {canReadClub,readProfile} from './club-controller.ts';
import {verifiedAdminAudiences,verifiedAdminNewLeads,verifiedAdminPublishedNews} from './admin-overview-data.ts';
import {workspaceDirectoryFor,type WorkspaceLink} from './workspace-directory.ts';
import {normalizeWorkspaceSearch,searchWorkspaceDirectory} from './workspace-navigation.ts';
import {inboxDestination,inboxOwner,inboxScopes,inboxSummaries,type InboxGroup} from './admin-inbox.ts';
import {assistantScheduleIntents,scheduleHints,type AssistantScheduleIntent} from './assistant-schedule.ts';
import {assistantTokens} from './assistant-vocabulary.ts';

type User=WebAdminSession['user'];
type Owner=AdminOrganizationId;
type Intent=AssistantScheduleIntent|'today'|'next_training'|'next_match'|'orders'|'messages'|'inbox'|'teams'|'club'|'news'|'leads'|'help'|'unknown';
export type AssistantContext={owner?:Owner; group?:string; day?:string};
export type AssistantReply={
  text:string;
  links?:WorkspaceLink[];
  action?:AssistantScheduleIntent;
  context?:AssistantContext;
};
export class AccessChanged extends Error {}
type Client=ReturnType<typeof createApiClient>;
const denied='Αυτή η ενέργεια δεν είναι διαθέσιμη για τον λογαριασμό σου.';
const unavailable='Δεν μπόρεσα να επαληθεύσω τα στοιχεία. Δοκίμασε ξανά.';
const formatDay=new Intl.DateTimeFormat('el-GR',{day:'numeric',month:'short',timeZone:'UTC'});
const normal=(s:string)=>normalizeWorkspaceSearch(s).replace(/[^\p{L}\d]+/gu,' ').trim();
const groupCode=(s:string)=>{
  const found=normal(s).match(/(?:^| )[uκk]\s*(\d{1,2})(?:\s*([a-dαβγδ]))?(?= |$)/u);
  if(!found)return undefined;
  const suffix=found[2]?.replace(/[αβγδ]/gu,letter=>'abcd'['αβγδ'.indexOf(letter)]);
  return found[1]+(suffix?' '+suffix.toUpperCase():'');
};
const groupLabel=(s:string)=>groupCode(s)?'Κ'+groupCode(s):undefined;
const writes=new Set<Intent>(['match','training','cancel']);

// Direct instructions, read-only questions and navigation work with the provider disabled.
// A provider answer cannot choose a target, authorize a write or set a destination.
export function localIntent(input:string):Intent {
  const q=' '+normal(input)+' ';
  const training=/ προπον| training | session| practice/.test(q);
  const match=/ αγων| παιχνιδ| ματσ | match| fixture| game/.test(q);
  const cancel=/ (ακυρωσε|ακυρωστε|ακυρωση|ακυρωσεισ|cancel|cansec|ματαιωσε) /.test(q);
  const create=/ (δημιουργησε|δημιουργηστε|δημιουργια|φτιαξε|φτιαξτε|κανονισε|προσθεσε|προγραμματισε|νεοσ?|νεα|καινουργιο|καινουργια|new|create|book|add|make|set up) | schedule (a |the |my |next )/.test(q);
  if(/ μη | μην | οχι | δεν | δε | διαγραφ| σβησ| αφαιρεσ| do not | don t | not | no | delete | remove | never | undo | publish | δημοσιευ/.test(q)||cancel&&create)return 'unknown';
  if(/ cancelled | canceled | scheduled | ακυρωθηκε | ακυρωθηκαν | ακυρωμεν| προγραμματισμεν/.test(q))return 'today';
  if(cancel)return training&&!match?'cancel':'unknown';
  if(create&&match!==training)return training?'training':'match';
  if(/ leads? | αιτηματα ενδιαφεροντοσ | ενδιαφερομεν/.test(q))return 'leads';
  if(/ news | articles? | αρθρ| δημοσιευμεν| ειδησεισ /.test(q))return 'news';
  if(/ εκκρεμ| pending | inbox /.test(q)&&!/ παραγγελ| order| μηνυμα| message/.test(q))return 'inbox';
  if(/ παραγγελ| order| πωλησ| pos /.test(q))return 'orders';
  if(/ μηνυμα| message| επικοινωνιασ | inquiries /.test(q))return 'messages';
  if(/ επομεν| προσεχ| next | ποτε | when /.test(q)&&match!==training)return match?'next_match':'next_training';
  if(/ σημερα | αυριο | today | tomorrow | ημερολογ| προγραμμα | calendar | schedule | τι εχω | δραστηριοτ/.test(q))return 'today';
  if(/ ομαδεσ | τμημα| ποσο[ιυ] (παικ|αθλητ)| παικτεσ | teams | players | groups /.test(q))return 'teams';
  if(/ συλλογ| λευτερια | ιδρυ| ιστορια | συνθημα | εδρα | επιχειρησ| business | club | founded | motto | history /.test(q))return 'club';
  if(/ βοηθεια | τι μπορεισ | help | hello | γεια /.test(q))return 'help';
  return 'unknown';
}

function ownerFrom(input:string) {
  const q=' '+normal(input)+' ';
  const fc=/ πρωτησ? ομαδ| ανδρων | first team | senior /.test(q);
  const academy=/ ακαδημι| academy /.test(q)||!!groupCode(q);
  if(fc===academy)return undefined;
  return fc?'lefteria_fc' as const:'lefteria_fc_academy' as const;
}

function check(response:Response) {
  if(response.status===401||response.status===403)throw new AccessChanged();
  if(!response.ok)throw Error('unavailable');
}

async function classify(api:Client,input:string,signal:AbortSignal):Promise<Intent> {
  const local=localIntent(input);
  if(local!=='unknown')return local;
  const tokens=assistantTokens(input);
  if(!tokens.length)return 'unknown';
  // Only fixed dictionary terms may reach the optional classifier. No conversation or club rows.
  try{
    const {data,response}=await api.POST('/api/admin/assistant/intent',{
      credentials:'same-origin',headers:{'X-Lefteria-Admin':'1'},signal,
      body:{tokens,language:/\p{Script=Greek}/u.test(input)?'el':'en'}
    });
    check(response);
    if(data&&['today','next_match','next_training','inbox','orders','messages','teams','club','help'].includes(data.intent))
      return data.intent as Intent;
    // A suggestion can only open the corresponding review for an explicit, single action.
    const has=(word:string)=>tokens.includes(word);
    if(data&&!['not','or','and','delete','postpone','publish','cancelled'].some(has)){
      if(data.intent==='cancel'&&has('cancel')&&has('training')&&!has('match'))return 'cancel';
      if(['arrange','draft','new','add','create'].some(has)&&!has('cancel')&&has('match')!==has('training')){
        if(data.intent==='match'&&has('match'))return 'match';
        if(data.intent==='training'&&has('training'))return 'training';
      }
    }
  }catch(error){if(error instanceof AccessChanged||signal.aborted)throw error;}
  return 'unknown';
}

function asLink(user:User,ids:string[]) {
  return workspaceDirectoryFor(user).flatMap(area=>area.links).filter(link=>ids.includes(link.id));
}
function guidance(user:User,input:string):AssistantReply {
  const areas=workspaceDirectoryFor(user);
  const query=normal(input).split(' ').filter(x=>x.length>2&&!['που','βρω','θελω','ειναι','ανοιξε','για','μου','την','τουσ','στο','την','show','the','where','open','please','find','how','can'].includes(x));
  const links=new Map<string,WorkspaceLink>();
  for(const key of [query.join(' '),...query].filter(Boolean)){
    for(const area of searchWorkspaceDirectory(areas,key))
      for(const link of area.links)links.set(link.href,link);
  }
  return links.size?{text:'Μπορείς να συνεχίσεις εδώ.',links:[...links.values()].slice(0,4)}:
    {text:'Δεν κατάλαβα την εντολή. Γράψε το όνομα μιας εργασίας ή επίλεξε μια πρόταση. Δεν έγινε καμία αλλαγή.'};
}

async function calendarAnswer(api:Client,user:User,intent:Intent,input:string,context:AssistantContext,signal:AbortSignal):Promise<AssistantReply>{
  const owners=dashboardCalendarOwners(user).filter(id=>!context.owner||id===context.owner);
  if(!owners.length)return {text:denied};
  const day=context.day??academyCoachWeek().start;
  const next=intent!=='today';
  const q=normal(input);
  const kind=intent==='next_match'?'match':intent==='next_training'?'training':
    /προπον|training|practice/.test(q)?'training':/αγων|παιχνιδ|game|match/.test(q)?'match':null;
  const now=new Intl.DateTimeFormat('en-GB',{timeZone:'Asia/Nicosia',hour:'2-digit',minute:'2-digit',hourCycle:'h23'}).format(new Date());
  let matches:DashboardEvent[]=[];
  for(let i=0;i<=(next?1:0)&&!matches.length;i++){
    const month=moveMonth(day.slice(0,7),i);
    const pages=await Promise.all(owners.map(async organization_id=>{
      const {data,response}=await api.GET('/api/admin/football/calendar',{
        params:{query:{month,organization_id}},credentials:'same-origin',signal
      });
      check(response);
      const rows=readDashboardMonth(data,organization_id,month,user.role==='coach');
      if(!rows)throw Error('invalid');
      return rows;
    }));
    matches=pages.flat().filter(event=>
      (!kind||kind===event.kind)&&(!context.group||event.groups.some(g=>groupLabel(g.name)===context.group))&&
      (next?!event.is_cancelled&&(event.day>day||event.day===day&&(!event.time||day!==academyCoachWeek().start||event.time>=now)):
        event.day<=day&&event.end_day>=day))
      .sort((a,b)=>a.day.localeCompare(b.day)||(a.time??'99:99').localeCompare(b.time??'99:99'));
  }
  const heading=(context.group?context.group+' · ':'')+formatDay.format(new Date(day));
  if(!matches.length)return {text:heading+' · '+(next?'Δεν βρήκα επόμενη δραστηριότητα έως το τέλος του επόμενου μήνα.':'Δεν υπάρχει δραστηριότητα για την επιλεγμένη ημέρα.'),context};
  const labels=calendarLabels(matches);
  const rows=matches.slice(0,next?1:6).map(event=>[
    formatDay.format(new Date(event.day)),event.time,event.title,labels(event).map(item=>item.name).join(', '),
    event.location,event.is_cancelled?'Ακυρώθηκε':''
  ].filter(Boolean).join(' · '));
  if(!next&&matches.length>rows.length)rows.push('Άλλες '+(matches.length-rows.length)+' δραστηριότητες στο ημερολόγιο.');
  const first=matches[0];
  const single=next||matches.length===1;
  return {text:rows.join('\n'),context:single?{owner:first.owner,day:first.day,
    group:first.groups.length===1?groupLabel(first.groups[0].name):context.group}:context};
}

export async function answerAssistant(user:User,input:string,previous:AssistantContext,signal:AbortSignal,
  inbox:()=>Promise<InboxGroup[]|null>,api:Client=createApiClient({baseUrl:location.origin})):Promise<AssistantReply>{
  const requested=ownerFrom(input);
  const followUp=/^(και |and |what about |αυριο|tomorrow)|αυτ[ηο]|this team|that team|same team/.test(normal(input));
  const context:AssistantContext={owner:requested??(followUp?previous.owner:undefined),
    group:groupLabel(input)??(followUp&&!requested?previous.group:undefined)};
  const owners=adminOrganizationsFor(user).filter(id=>!context.owner||context.owner===id);
  if(!owners.length)return {text:denied};
  const intent=await classify(api,input,signal);
  signal.throwIfAborted();
  if(writes.has(intent)){
    const action=intent as AssistantScheduleIntent;
    if(!assistantScheduleIntents(user).includes(action)||action!=='match'&&context.owner==='lefteria_fc')return {text:denied};
    return {action,text:'Έλεγξε τα στοιχεία πριν επιβεβαιώσεις.',context};
  }
  if(intent==='today'||intent==='next_match'||intent==='next_training'){
    context.day=scheduleHints(input).day||academyCoachWeek().start;
    return calendarAnswer(api,user,intent,input,context,signal);
  }
  if(['messages','orders','inbox'].includes(intent)){
    const scopes=inboxScopes(user).filter(s=>owners.includes(s.owner)&&(intent==='inbox'||(intent==='orders'?'orders':'contact')===s.source));
    if(!scopes.length)return {text:denied};
    const groups=await inbox();
    if(!groups)return {text:unavailable};
    const links:WorkspaceLink[]=[];
    const visible=scopes.map(scope=>groups.find(g=>g.owner===scope.owner&&g.source===scope.source)??
      {...scope,unavailable:true,limited:false,entries:[]});
    const lines=inboxSummaries(visible).map(row=>{
      const owner=row.owner??context.owner;
      const name=(row.source==='orders'?'Παραγγελίες POS':'Μηνύματα ιστοσελίδας')+(owner?' · '+inboxOwner(owner):'');
      if(row.unavailable)return name+' — μη διαθέσιμα στοιχεία';
      if(row.unassigned)return name+' — δεν έχει ανατεθεί σημείο πώλησης';
      const href=row.source==='contact'&&owner?inboxDestination({owner,source:'contact'}):row.href;
      links.push({id:row.id,name,href});
      if(row.partial&&!row.count)return name+' — δεν επαληθεύτηκαν όλοι οι παραλήπτες';
      if(row.limited&&!row.count)return name+' — καμία εκκρεμότητα στις πρόσφατες εγγραφές';
      return name+' — '+(row.limited||row.partial?'τουλάχιστον ':'')+row.count+
        (row.partial?' (μερικά στοιχεία δεν είναι διαθέσιμα)':'');
    });
    return {text:lines.join('\n'),links,context};
  }
  if(intent==='club'){
    if(!canReadClub(user))return {text:denied};
    const profiles=await Promise.all(owners.map(async organization_id=>{
      const {data,response}=await api.GET('/api/admin/club',{params:{query:{organization_id}},credentials:'same-origin',signal});
      check(response);
      const club=readProfile(data,organization_id).club;
      const details=/ιστορια|history/.test(normal(input))?club.history:club.description;
      return [club.greek_name||club.name,club.founded,club.city,club.country,club.motto,details?.slice(0,300)].filter(Boolean).join(' · ');
    }));
    return {text:profiles.join('\n'),links:asLink(user,['club']),context};
  }
  if(intent==='leads'){
    const organization_id='lefteria_fc_academy';
    if(!['manager','super_admin'].includes(user.role)||!owners.includes(organization_id)||
      !hasAdminPermission(user.permissions,'marketing:read'))return {text:denied};
    const {data,response}=await api.GET('/api/admin/crm/academy/leads',{
      params:{query:{organization_id,status:'new',offset:0,limit:1}},credentials:'same-origin',signal
    });
    check(response);
    const count=verifiedAdminNewLeads(data,organization_id,1);
    if(count===null)throw Error('invalid');
    return {text:'Νέα αιτήματα ενδιαφέροντος στην Ακαδημία · '+count,links:asLink(user,['leads'])};
  }
  if(intent==='news'){
    if(!hasAdminPermission(user.permissions,'news:read'))return {text:denied};
    const counts=await Promise.all(owners.map(async organization_id=>{
      const {data,response}=await api.GET('/api/admin/website/news',{
        params:{query:{organization_id,offset:0,limit:1}},credentials:'same-origin',signal
      });
      check(response);
      const current=verifiedAdminPublishedNews(data,1);
      if(!current)throw Error('invalid');
      return ownerNames[organization_id]+' · '+current.publishedArticles;
    }));
    return {text:'Δημοσιευμένα άρθρα\n'+counts.join('\n'),links:asLink(user,['news'])};
  }
  if(intent==='teams'){
    if(!['manager','super_admin'].includes(user.role))return {text:denied,links:asLink(user,['assigned_groups'])};
    const allowed=owners.filter(id=>hasAdminPermission(user.permissions,id==='lefteria_fc'?'teams:read':'academy:read'));
    if(!allowed.length)return {text:denied};
    const rows=await Promise.all(allowed.map(async organization_id=>{
      const {data,response}=await api.GET('/api/admin/football/audiences',{params:{query:{organization_id}},credentials:'same-origin',signal});
      check(response);
      const totals=verifiedAdminAudiences(data,organization_id);
      if(!totals||!data)throw Error('invalid');
      const groups=data.groups.filter(g=>!context.group||groupLabel(g.name)===context.group);
      const names=groups.slice(0,10).map(g=>g.name+' ('+g.active_players+')');
      return ownerNames[organization_id]+' · '+groups.length+' τμήματα\n'+(names.join(', ')+(groups.length>10?' …':''));
    }));
    return {text:rows.join('\n'),links:asLink(user,['first-team','academy']),context};
  }
  if(intent==='help')return {text:'Ρώτησέ με για την ομάδα σου ή γράψε το όνομα μιας εργασίας. Για κάθε αλλαγή θα σου ζητήσω επιβεβαίωση.'};
  return guidance(user,input);
}
