import {saveTask,taskReport} from './zev-tasks.ts';
import {createApiClient} from '../api/client.ts';
import {AccessChanged,type AssistantReply} from './assistant-knowledge.ts';
import {brainBoard,knowledgeRow,planView,validKnowledgeCommand,type KnowledgeCommand} from './zev-brain.ts';
import {publicSource,webResult,type WebResult} from './zev-web.ts';
import {creationBoard,cycleStatus,type Format} from './zev-creations.ts';
import {researchBoard,researchSearch,type ResearchTopic} from './zev-research.ts';
import {engineeringBoard} from './zev-engineering.ts';
import type {WebAdminSession} from './controller.ts';
import {lookupPlayers} from './zev-player-lookup.ts';
import {requestedArticle,type ArticleSource} from './zev-news.ts';
import {agentBoard} from './playerx-agents.ts';
import {enabledFootVersFeatures} from './zev-access.ts';
import {zevMonitorBoard} from './zev-monitor.ts';
import {relevantNote,type Request} from './zev-connected.ts';
import {capabilityStatus} from './zev-capability-status.ts';

export type Review={el:boolean;id:string}&(
  {kind:'teach'|'assign';note:string}|{kind:'improve'}|{kind:'research';topic:ResearchTopic}|
  {kind:'web';query:string;format?:Format}|{kind:'saveDraft';draft:KnowledgeCommand});
export type ConnectedReply=AssistantReply&{review?:Review;details?:string;
  web?:WebResult;source?:string;lesson?:string;article?:ArticleSource};
const link=(anchor:string,name:string)=>[{id:anchor,name,href:'/admin/zev#zev-'+anchor+'-title'}];
function options(signal:AbortSignal){
  return {signal:AbortSignal.any([signal,AbortSignal.timeout(20000)]),cache:'no-store' as const,
    redirect:'error' as const,credentials:'same-origin' as const};
}
function verified<T>(r:{data?:T;response:Response},signal:AbortSignal){
  signal.throwIfAborted();
  if([401,403].includes(r.response.status))throw new AccessChanged();
  if(!r.response.ok||!r.data||document.hidden)throw Error('Unconfirmed result');
  return r.data;
}
function client(){return createApiClient({baseUrl:location.origin});}

export async function readCreations(signal:AbortSignal){
  const result=await client().GET('/api/admin/zev/brain/creations',options(signal));
  const board=creationBoard(verified(result,signal));
  if(!board)throw Error('Invalid creations');
  return board;
}

async function lookup(question:string,signal:AbortSignal,explicit=false,draft=false){
  const search=async(query:{scope?:string;search?:string})=>{
    const r=await client().GET('/api/admin/zev/brain',{...options(signal),params:{query}});
    const board=brainBoard(verified(r,signal));
    if(!board)throw Error('Invalid memory');
    return board;
  };
  const today=new Date().toISOString().slice(0,10);
  const board=await search(explicit&&question?{search:question}:{});
  const match=(rows:typeof board.knowledge)=>{
    if(!draft)return relevantNote(rows,question,today,explicit);
    const lessons=rows.filter(n=>n.scope==='general'||n.scope==='football');
    const exact=lessons.filter(n=>n.title.toLowerCase()===question.toLowerCase());
    return relevantNote(exact,question,today,true)??relevantNote(lessons,question,today);
  };
  const note=match(board.knowledge);
  if(note||explicit||board.knowledge_total===board.knowledge.length)return note;
  // An influx of tasks can bury older lessons. Never put private chat terms into automatic GET URLs.
  return match((await search({scope:'general'})).knowledge);
}

export async function recall(question:string,el:boolean,signal:AbortSignal,explicit=false):Promise<ConnectedReply|null>{
  const note=await lookup(question,signal,explicit);
  const links=link('brain',el?'Βιβλιοθήκη γνώσεων':'Knowledge library');
  if(note)return {text:(el?'Από την ελεγμένη βιβλιοθήκη του συλλόγου. ':'From the reviewed club library. ')+note.body,
    links,source:publicSource(note.source_url)?.href};
  if(!explicit)return null;
  return {text:el?'Δεν βρήκα σχετική ελεγμένη σημείωση. Πες «Να θυμάσαι» και μετά τη σημείωσή σου. Θα ζητήσω επιβεβαίωση.':
    'I found no matching reviewed note. Say “Remember that” followed by a fact. I’ll ask before saving it in the shared club library.',links};
}

async function optionalRead<T>(work:Promise<T>,signal:AbortSignal){
  try{return await work;}
  catch(error){
    if(error instanceof AccessChanged||signal.aborted||document.hidden)throw error;
    return null;
  }
}

// Each measurement uses its existing authenticated read endpoint. Private
// response bodies and user questions never go to the conversational model.
async function inspectInstallation(kind:'platform'|'sites'|'evolution',el:boolean,signal:AbortSignal){
  const api=client(),opts={...options(signal),signal:AbortSignal.any([signal,AbortSignal.timeout(6000)])};
  const say=(en:string,gr:string)=>el?gr:en;
  const read=async<T>(result:Promise<{response:Response;data?:T}>)=>verified(await result,signal);
  const [report,board,health,monitor,playerx,footvers]=await Promise.all([
    optionalRead(read(api.GET('/api/admin/zev/self-check',opts)),signal),
    optionalRead(readCreations(opts.signal),signal),
    kind==='evolution'?null:optionalRead(read(api.GET('/api/admin/health',opts)),signal),
    kind==='evolution'?null:optionalRead(read(api.GET('/api/admin/zev/monitor',opts)),signal),
    kind!=='sites'?null:optionalRead(read(api.GET('/api/admin/playerx/agents',
      {...opts,params:{query:{organization_id:'lefteria_fc_academy'}}})),signal),
    kind!=='sites'?null:optionalRead(read(api.GET('/api/admin/footvers/settings',
      {...opts,params:{query:{organization_id:'lefteria_fc'}}})),signal)
  ]);
  signal.throwIfAborted();
  const checks=report?.checks;
  const inspected=report&&Array.isArray(checks)&&checks.length&&checks.every(c=>typeof c?.passed==='boolean')&&
    typeof report.file_count==='number'&&Number.isSafeInteger(report.file_count)&&report.file_count>0;
  const state=zevMonitorBoard(monitor),m=state?.monitor;
  const monitoring=!state?say('Monitor unavailable.','Δεν επιβεβαιώθηκε το πρόγραμμα ελέγχων.'):
    m?.enabled&&state.worker_configured?say(`Schema checks scheduled every ${m.interval_minutes} minutes.`,
      `Έλεγχος δομής κάθε ${m.interval_minutes} λεπτά.`):say('Scheduled schema checks are off.','Ο προγραμματισμένος έλεγχος είναι κλειστός.');
  const ready=(value:boolean)=>value?say('verified','επιβεβαιώθηκε'):say('unconfirmed','χωρίς επιβεβαίωση');
  const details=[board?cycleStatus(board,el):say('Research worker unavailable.','Μη διαθέσιμη υπηρεσία έρευνας.')];
  const links=link('creations',say('Review creations','Δημιουργίες για έλεγχο'));
  let text:string;
  if(kind==='evolution'){
    const passed=checks?.filter(c=>c.passed).length;
    text=inspected?say(`I checked ${report.file_count} backend files. ${passed} of ${checks.length} checks passed. `,
      `Έλεγξα ${report.file_count} αρχεία. Πέρασαν ${passed} από ${checks.length} ελέγχους. `):
      say('I could not verify the installed code. ','Δεν επιβεβαιώθηκε ο έλεγχος κώδικα. ');
    const lab=board?.activity?.lab;
    if(lab)text+=say(`The worker verified ${lab.verified} of ${lab.attempts} recent steps. `,
      `Επαληθεύτηκαν ${lab.verified} από ${lab.attempts} πρόσφατα βήματα. `);
    const patch=board?.items.some(item=>item.kind==='code');
    text+=patch?say('A tested code proposal is ready for review. ','Υπάρχει δοκιμασμένη πρόταση για έλεγχο. '):
      say('I found no verified patch on the current board. ','Δεν βρήκα επιβεβαιωμένη αλλαγή στον πίνακα. ');
    text+=say('Installing code requires a reviewed release.','Η εγκατάσταση κώδικα απαιτεί ελεγμένη έκδοση.');
    links.push(...link('engineering',say('Engineering review','Τεχνικός έλεγχος')));
  }else{
    const os='Lefteria FC OS · '+ready(health?.status==='ready');
    if(kind==='sites'){
      const px=!!agentBoard(playerx,'lefteria_fc_academy'),fv=enabledFootVersFeatures(footvers)!==null;
      text=os+' · PlayerX · '+ready(px)+' · FootVers · '+ready(fv)+'. '+monitoring;
      details.unshift(say('Checked API readiness, the academy agent board and club feature settings.',
        'Έλεγχος ετοιμότητας API, βοηθών Ακαδημίας και ρυθμίσεων συλλόγου.'));
      for(const row of board?.items.filter(row=>row.kind==='improvement').slice(0,3)??[])details.push(row.title);
    }else{
      text=os+'. '+say('I use the club API and authorized workers on the VPS. I cannot control the VPN or run arbitrary server commands. ',
        'Χρησιμοποιώ το API και τις εξουσιοδοτημένες υπηρεσίες του VPS. Δεν ελέγχω το VPN ούτε εκτελώ αυθαίρετες εντολές. ')+monitoring;
    }
    links.push(...link('monitor',say('Background jobs','Αυτόνομες εργασίες')));
  }
  if(inspected&&/^[a-f0-9]{40}$/.test(report.revision))details.push(say('Build ','Έκδοση ')+report.revision.slice(0,8));
  const capabilities=capabilityStatus(report,el);
  if(capabilities)details.push(capabilities.summary,capabilities.details);
  if(board?.status==='off')details.push(say('Automatic work is disabled on this server.','Η αυτόματη εργασία είναι κλειστή στον διακομιστή.'));
  return {text,links,details:details.join('\n')};
}

export async function runConnection(request:Request,signal:AbortSignal,user?:WebAdminSession['user'],
    isCurrent:()=>boolean=()=>false):Promise<ConnectedReply>{
  const {kind,el}=request,api=client(),opts=options(signal);
  const say=(en:string,gr:string)=>el?gr:en;
  if(kind==='player'){
    if(!user||!request.lookup||!isCurrent())throw new AccessChanged();
    return lookupPlayers(request.lookup,user,signal,isCurrent);
  }
  if(kind==='evolution'||kind==='platform'||kind==='sites')return inspectInstallation(kind,el,signal);
  if(kind==='hello'){
    signal.throwIfAborted();
    if(user&&!isCurrent())throw new AccessChanged();
    const name=user?[user.name.trim().split(/\s+/u)[0],user.username.trim()]
      .find(value=>/^[\p{L}\p{N}][\p{L}\p{M}\p{N}_.’'-]{0,39}$/u.test(value))??'':'';
    return {text:say(`Hello${name?' '+name:''}. I’m Catreen. What should we work on?`,
      `Γεια σου${name?' '+name:''}. Είμαι η Catreen. Τι θέλεις να κάνουμε;`)};
  }
  if(kind==='report')return {...await taskReport(el,signal),links:link('tasks',say('Tasks','Αναθέσεις'))};
  if(kind==='creations'){
    const board=await readCreations(signal);
    const titles=board.items.slice(0,3).map(item=>item.title).join('\n');
    return {text:cycleStatus(board,el)+(titles?'\n'+titles:''),
      links:link('creations',say('Review creations','Δημιουργίες για έλεγχο'))};
  }
  if(kind==='assign'&&request.note)return {
    text:say('Review what, why and when. I can record this as an open task shared with authorized administrators. It will not run automatically.',
      'Έλεγξε τι, γιατί και πότε. Θα καταγράψω την ανάθεση για τους εξουσιοδοτημένους διαχειριστές. Δεν θα εκτελεστεί αυτόματα.'),
    review:{kind,el,note:request.note,id:crypto.randomUUID()}};
  if(kind==='memory')return (await recall(request.query??'',el,signal,true))!;
  if(kind==='teach'&&request.note)return {
    text:say('Review this note before sharing it with other authorized club administrators. Leave out personal data and passwords.',
      'Έλεγξε τη σημείωση πριν την κοινοποιήσεις στους εξουσιοδοτημένους διαχειριστές. Μην προσθέσεις προσωπικά στοιχεία ή κωδικούς.'),
    review:{kind,el,note:request.note,id:crypto.randomUUID()}};
  if(kind==='health'){
    const health=verified(await api.GET('/api/admin/health',opts),signal);
    if(health.status!=='ready')throw Error('Unconfirmed health');
    return {text:say('The signed-in club API answered and reports ready.','Το API του συλλόγου απάντησε και δηλώνει έτοιμο.')};
  }
  if(kind==='research'){
    const board=researchBoard(verified(await api.GET('/api/admin/zev/research',opts),signal));
    if(!board)throw Error('Invalid research');
    const links=link('research',say('Review sources','Αξιολόγηση πηγών'));
    if(!board.enabled)return {text:say('Europe PMC research is disabled on this server.','Η έρευνα Europe PMC είναι απενεργοποιημένη.'),links};
    if(!request.topic)return {text:say('I can search Europe PMC for youth training, decision making, injury prevention, motivation or goalkeeping. Which topic should I research?',
      'Μπορώ να αναζητήσω πηγές στο Europe PMC για προπόνηση νέων, λήψη αποφάσεων, πρόληψη τραυματισμών, κίνητρα ή τερματοφύλακες. Ποιο θέμα θέλεις;'),links};
    return {text:say('Confirm the fixed public topic on screen. Only that search is sent to Europe PMC.','Επιβεβαίωσε το θέμα στην οθόνη. Μόνο η προκαθορισμένη αναζήτηση θα σταλεί στο Europe PMC.'),
      links,review:{kind,el,id:crypto.randomUUID(),topic:request.topic}};
  }
  const links=link('engineering',say('Engineering review','Τεχνικός έλεγχος'));
  if(kind==='engineering'){
    const board=engineeringBoard(verified(await api.GET('/api/admin/zev/engineering',opts),signal));
    if(!board)throw Error('Invalid engineering history');
    return {text:say(`I found ${board.total} saved inspections. `+(board.enabled?'GitHub inspection is configured.':'Live GitHub inspection is off. I can still check the backend files in this build.'),
      `Βρήκα ${board.total} αποθηκευμένους ελέγχους. `+(board.enabled?'Ο έλεγχος GitHub έχει ρυθμιστεί.':'Ο ζωντανός έλεγχος GitHub είναι κλειστός. Μπορώ να ελέγξω τον ενσωματωμένο κώδικα της έκδοσης.')),links};
  }
  const report=verified(await api.GET('/api/admin/zev/self-check',opts),signal);
  if(!report.checks?.length||!report.file_count||!report.line_count||!Array.isArray(report.proposals)||
    typeof report.research_enabled!=='boolean'||typeof report.repair_enabled!=='boolean'||
    report.checks.some(c=>typeof c.passed!=='boolean'||!c.file||!c.code))throw Error('Incomplete inspection');
  if(kind==='web'||kind==='internet'){
    const build=/^[0-9a-f]{40}$/.test(report.revision)?' · '+report.revision.slice(0,8):'';
    const settings=say('The VPS needs the web reader, local model and search service. Both the API and reader need matching settings.',
      'Ο διακομιστής χρειάζεται αναγνώστη ιστού, τοπικό μοντέλο και μηχανή αναζήτησης. Το API και ο αναγνώστης χρειάζονται κοινές ρυθμίσεις.')+build;
    if(typeof report.web_search_enabled!=='boolean')return {text:say(
      'This build does not report public web access. No search was sent.',
      'Η έκδοση δεν αναφέρει αν υπάρχει πρόσβαση στον ιστό. Δεν στάλθηκε αναζήτηση.'),details:settings};
    if(!report.web_search_enabled)return {text:say(
      'Public web search is off or missing its configuration on this server. No question was sent.',
      'Η αναζήτηση ιστού είναι κλειστή ή δεν έχει ρυθμιστεί στον διακομιστή. Δεν στάλθηκε ερώτηση.'),details:settings};
    if(kind==='internet'){
      const board=await readCreations(signal).catch(error=>{
        if(error instanceof AccessChanged||signal.aborted||document.hidden)throw error;
        return null;
      });
      if(!board)return {text:say('Web search is configured, but I could not reach and verify the research worker. No public question was sent.',
        'Η αναζήτηση ιστού έχει ρυθμιστεί, αλλά δεν επιβεβαιώθηκε σύνδεση με την υπηρεσία έρευνας. Δεν στάλθηκε δημόσια ερώτηση.'),details:settings};
      const cited=board.items.filter(item=>item.sources.length).sort((a,b)=>Date.parse(b.created_at)-Date.parse(a.created_at))[0];
      const date=cited&&new Date(cited.created_at).toISOString().slice(0,10);
      return {text:say('The web research service responded. ','Η υπηρεσία έρευνας ιστού απάντησε. ')+cycleStatus(board,el)+' '+
        (date?say('Most recent cited result shown here · ','Τελευταίο διαθέσιμο αποτέλεσμα με πηγές · ')+date+'. ':'')+
        say('To check internet access now, open Web search and confirm a public question.',
          'Για έλεγχο πρόσβασης τώρα, άνοιξε την «Αναζήτηση ιστού» και επιβεβαίωσε μια δημόσια ερώτηση.'),
        details:settings,links:link('creations',say('View results and code proposals','Αποτελέσματα και προτάσεις κώδικα'))};
    }
    return {text:say('Check the public question on screen. Edit out private details before you confirm.',
      'Έλεγξε τη δημόσια ερώτηση στην οθόνη. Αφαίρεσε ιδιωτικά στοιχεία πριν επιβεβαιώσεις.'),
      review:{kind,el,id:crypto.randomUUID(),query:request.query??'',format:request.format}};
  }
  if(kind==='capabilities'){
    const status=capabilityStatus(report,el);
    return {text:say(
      'I’m Catreen, powered by ZEV. I can check my backend, suggest code changes, check the club API, show fees and schedules, prepare training, record tasks and save confirmed facts. '+
      (report.private_voice_enabled?'Private chat is configured; its runtime still needs verification. ':'Private chat is off. ')+
      (report.web_search_enabled?'Try “Create a quiz about passing”, “Search the web for” a public question or “What have you created?” ':'Public web search is off. ')+
      (report.research_enabled?'I can find football studies on Europe PMC. ':'')+
      'Try “Check your backend code” or “What do you remember?” Changes need review.',
      'Είμαι η Catreen, με τον ZEV. Ελέγχω τον κώδικά μου και το API, προτείνω βελτιώσεις, βρίσκω οφειλές και πρόγραμμα, ετοιμάζω προπονήσεις, καταγράφω αναθέσεις και θυμάμαι όσα επιβεβαιώνεις. '+
      (report.private_voice_enabled?'Η ιδιωτική συνομιλία έχει ρυθμιστεί· η λειτουργία της χρειάζεται επαλήθευση. ':'Η ιδιωτική συνομιλία είναι κλειστή. ')+
      (report.web_search_enabled?'Πες «Φτιάξε ένα κουίζ για πάσες», «Ψάξε στο διαδίκτυο» ή «Τι έφτιαξες;» ':'Η αναζήτηση ιστού είναι κλειστή. ')+
      (report.research_enabled?'Βρίσκω και ποδοσφαιρικές μελέτες στο Europe PMC. ':'')+
      'Πες «έλεγξε τον κώδικά σου» ή «τι θυμάσαι;». Οι αλλαγές θέλουν έγκριση.'),links,
      details:status?status.summary+'\n'+status.details:
        say('Capability configuration could not be verified.','Δεν επιβεβαιώθηκαν οι ρυθμίσεις δυνατοτήτων.')};
  }
  const rev=/^[0-9a-f]{40}$/.test(report.revision)?report.revision.slice(0,8):say('unidentified build','άγνωστη έκδοση');
  const passed=report.checks.filter(c=>c.passed).length,n=report.checks.length;
  const details=[...report.checks.map(c=>`${c.passed?'✓':'?'} ${c.code} · ${c.file}:${c.line}`),
    ...report.proposals.filter(p=>p.code!=='voice_busy_retry_after').map(p=>`${p.file}:${p.line}\n${p.suggestion}`)].join('\n');
  const summary=say(`I checked ${report.file_count} ZEV backend source files from build ${rev}. ${passed} of ${n} static checks passed. `,
    `Έλεγξα ${report.file_count} αρχεία του κώδικα ZEV στην έκδοση ${rev}. Πέρασαν ${passed} από ${n} στατικούς ελέγχους. `);
  if(report.web_search_enabled===true)links.push(...link('creations',say('View results and code proposals','Αποτελέσματα και προτάσεις κώδικα')));
  const review=kind==='improve'?{kind,el,id:crypto.randomUUID()} as const:undefined;
  return {text:summary+say(review?'Confirm to save an engineering review plan. No code has been changed.':
    'Ask me to prepare an improvement plan. I have not edited any code.',
    review?'Επιβεβαίωσε για αποθήκευση σχεδίου τεχνικού ελέγχου. Δεν άλλαξα κώδικα.':'Ζήτησε σχέδιο βελτίωσης. Δεν άλλαξα κώδικα.'),links,details,review};
}

export async function confirmConnection(review:Review,signal:AbortSignal):Promise<ConnectedReply>{
  const api=client(),opts={...options(signal),headers:{'X-Lefteria-Admin':'1'}};
  const {id,el}=review;
  if(review.kind==='web'){
    const body={request_id:id,question:review.query,language:el?'el-GR':'en-US',confirm_public:true,
      ...(review.format?{format:review.format}:{})};
    const r=await api.POST('/api/admin/zev/brain/web',{...opts,body,signal:AbortSignal.any([signal,AbortSignal.timeout(85000)])});
    signal.throwIfAborted();
    if(r.response.status===503)return {text:r.error?.code==='zev_web_disabled'?
      (el?'Η αναζήτηση ιστού είναι κλειστή στον διακομιστή.':'Public web search is off on this server.'):
      (el?'Δεν επιβεβαιώθηκαν πηγές από την υπηρεσία έρευνας. Έλεγξε τη σύνδεση και τις δημιουργίες του ZEV.':
        'The research service could not verify sources. Check the connection and ZEV activity.')};
    if(r.response.status===422)return {text:el?'Γράψε μια δημόσια ερώτηση χωρίς στοιχεία επικοινωνίας, κωδικούς ή συνδέσμους.':
      'Use a public question without contact details, credentials or URLs.'};
    if(r.response.status===429)return {text:el?'Έφτασες το όριο αναζητήσεων. Δοκίμασε αργότερα.':'Web search limit reached. Try later.'};
    const web=webResult(verified(r,signal),id,review.query,el);
    if(!web)throw Error('Missing evidence');
    const article=review.format==='custom'?requestedArticle(review.query,web):undefined;
    if(article)return {web,text:web.spoken,article};
    // Retrieve only after public research returns. Keep club guidance out of requests, speech and citations.
    const note=review.format?await lookup(review.query,signal,false,true).catch(error=>{
      if(error instanceof AccessChanged||signal.aborted||document.hidden)throw error;
      return null;
    }):null;
    return {web,text:web.spoken,lesson:note?.body,
      links:note?link('brain',el?'Βιβλιοθήκη γνώσεων':'Knowledge library'):undefined};
  }
  if(review.kind==='saveDraft'){
    const body=review.draft;
    if(!validKnowledgeCommand(body)||body.state!=='draft'||body.scope!=='general'||body.expected_revision!==0||
      !body.expires_on||body.id!==id||(body.kind==='research'?!publicSource(body.source_url):body.source_url!==null))
      throw Error('Invalid draft');
    const saved=knowledgeRow(verified(await api.PUT('/api/admin/zev/brain/knowledge',{...opts,body}),signal));
    if(!saved||saved.id!==id||saved.revision!==1||saved.state!=='draft'||saved.kind!==body.kind||saved.scope!==body.scope||
      saved.title!==body.title||saved.body!==body.body||saved.source_url!==body.source_url||saved.expires_on!==body.expires_on)
      throw Error('Unconfirmed draft');
    return {text:el?'Αποθηκεύτηκε προσχέδιο. Έλεγξέ το στη βιβλιοθήκη πριν το χρησιμοποιήσω.':
      'Draft saved. Review it in the knowledge library before I can reuse it.',links:link('brain',el?'Βιβλιοθήκη':'Knowledge library')};
  }
  if(review.kind==='assign'){
    await saveTask(id,review.note,signal);
    return {text:el?'Η ανάθεση είναι ανοιχτή. Πες «Αναφορά εργασιών» για ενημέρωση.':'Task recorded for review. Ask for a task report to check it.',
      links:link('tasks',el?'Αναθέσεις':'Tasks')};
  }
  if(review.kind==='teach'){
    const body={id,expected_revision:0,scope:'general',kind:'note',title:review.note.replace(/\s+/gu,' ').slice(0,95).trim(),
      body:review.note,state:'reviewed',source_url:null,expires_on:null};
    if(!validKnowledgeCommand(body))throw Error('Invalid note');
    const saved=knowledgeRow(verified(await api.PUT('/api/admin/zev/brain/knowledge',{...opts,body}),signal));
    if(!saved||saved.id!==id||saved.revision!==1||saved.state!=='reviewed'||saved.body!==body.body||saved.title!==body.title||saved.scope!==body.scope||saved.kind!==body.kind)throw Error('Unconfirmed note');
    return {text:el?'Η σημείωση αποθηκεύτηκε στη βιβλιοθήκη.':'I saved the reviewed note to the club library.',links:link('brain',el?'Βιβλιοθήκη':'Library')};
  }
  if(review.kind==='research'){
    const body={request_id:id,topic:review.topic};
    const search=researchSearch(verified(await api.POST('/api/admin/zev/research/search',{...opts,body}),signal));
    if(!search||search.topic!==review.topic||search.id!==id||search.state!=='completed')throw Error('No verified results');
    const count=search.articles.length;
    return {text:(el?`Έλαβα ${count} βιβλιογραφικές αναφορές. `:`I received ${count} citations. `)+(search.articles[0]?.title??''),
      details:search.articles.map(a=>`PMID ${a.pmid} · ${a.title}`).join('\n'),
      links:link('research',el?'Έλεγχος και εισαγωγή πηγών':'Review and import citations')};
  }
  if(review.kind!=='improve')throw Error('Unknown command');
  const body={request_id:id,goal:'engineering_review',priority:'quality',mode:'local'};
  const view=planView(verified(await api.POST('/api/admin/zev/brain/plans',{...opts,body}),signal));
  if(!view||view.plan.id!==id||view.plan.goal!==body.goal||view.plan.requested_mode!=='local'||view.plan.priority!==body.priority)throw Error('Unconfirmed plan');
  return {text:el?'Αποθήκευσα σχέδιο ελέγχου. Δεν άλλαξα κώδικα.':'I saved an engineering review plan. No code changed.',
    details:view.steps.map(s=>s.title+' — '+s.detail).join('\n'),links:link('brain',el?'Σχέδια':'Plans')};
}
