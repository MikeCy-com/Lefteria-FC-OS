import {saveTask,taskReport} from './zev-tasks.ts';
import {reviewPatch} from './zev-proposal.ts';
import {createApiClient} from '../api/client.ts';
import {AccessChanged,type AssistantReply} from './assistant-knowledge.ts';
import {brainBoard,knowledgeRow,planView,validKnowledgeCommand} from './zev-brain.ts';
import {researchBoard,researchSearch,type ResearchTopic} from './zev-research.ts';
import {engineeringBoard} from './zev-engineering.ts';
import {relevantNote,type Request} from './zev-connected.ts';

export type Review={el:boolean;id:string}&(
  {kind:'teach'|'assign';note:string}|{kind:'improve'}|{kind:'research';topic:ResearchTopic});
export type ConnectedReply=AssistantReply&{review?:Review;details?:string;patch?:ReturnType<typeof reviewPatch>};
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

export async function recall(question:string,el:boolean,signal:AbortSignal,explicit=false):Promise<ConnectedReply|null>{
  const r=await client().GET('/api/admin/zev/brain',{...options(signal),
    params:{query:explicit&&question?{search:question}:{}}});
  const board=brainBoard(verified(r,signal));
  if(!board)throw Error('Invalid memory');
  const note=relevantNote(board.knowledge,question,new Date().toISOString().slice(0,10),explicit);
  const links=link('brain',el?'Βιβλιοθήκη γνώσεων':'Knowledge library');
  if(note)return {text:(el?'Από την ελεγμένη βιβλιοθήκη του συλλόγου. ':'From the reviewed club library. ')+note.body,links};
  if(!explicit)return null;
  return {text:el?'Δεν βρήκα σχετική ελεγμένη σημείωση. Πες «Να θυμάσαι» και μετά τη σημείωσή σου. Θα ζητήσω επιβεβαίωση.':
    'I found no matching reviewed note. Say “Remember that” followed by a fact. I’ll ask before saving it in the shared club library.',links};
}

export async function runConnection(request:Request,signal:AbortSignal):Promise<ConnectedReply>{
  const {kind,el}=request,api=client(),opts=options(signal);
  const say=(en:string,gr:string)=>el?gr:en;
  if(kind==='hello')return {text:say('Hi, I’m ZEV. What should we work on for the club?', 'Γεια σου, είμαι ο Ζεβ. Τι θέλεις να κάνουμε για τον σύλλογο;')};
  if(kind==='report')return {...await taskReport(el,signal),links:link('tasks',say('Tasks','Αναθέσεις'))};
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
    if(!board.enabled)return {text:say('Online research is disabled on this server.','Η έρευνα στο διαδίκτυο είναι απενεργοποιημένη.'),links};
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
  if(kind==='capabilities'){
    return {text:say(
      'I’m ZEV. I can check my backend, suggest code changes, check the club API, show fees and schedules, prepare training, record tasks and save confirmed facts. '+
      (report.research_enabled?'I can find football studies on Europe PMC. ':'Online research is off. ')+
      'Try “Check your backend code” or “What do you remember?” Changes need review.',
      'Είμαι ο Ζεβ. Ελέγχω τον κώδικά μου και το API, προτείνω βελτιώσεις, βρίσκω οφειλές και πρόγραμμα, ετοιμάζω προπονήσεις, καταγράφω αναθέσεις και θυμάμαι όσα επιβεβαιώνεις. '+
      (report.research_enabled?'Βρίσκω και ποδοσφαιρικές μελέτες στο Europe PMC. ':'Η διαδικτυακή έρευνα είναι κλειστή. ')+
      'Πες «έλεγξε τον κώδικά σου» ή «τι θυμάσαι;». Οι αλλαγές θέλουν έγκριση.'),links};
  }
  const rev=/^[0-9a-f]{40}$/.test(report.revision)?report.revision.slice(0,8):say('unidentified build','άγνωστη έκδοση');
  const passed=report.checks.filter(c=>c.passed).length,n=report.checks.length;
  const details=[...report.checks.map(c=>`${c.passed?'✓':'?'} ${c.code} · ${c.file}:${c.line}`),
    ...report.proposals.map(p=>`${p.file}:${p.line}\n${p.suggestion}`)].join('\n');
  const summary=say(`I checked ${report.file_count} ZEV backend source files from build ${rev}. ${passed} of ${n} static checks passed. `,
    `Έλεγξα ${report.file_count} αρχεία του κώδικα ZEV στην έκδοση ${rev}. Πέρασαν ${passed} από ${n} στατικούς ελέγχους. `);
  const patch=reviewPatch(report.revision,report.proposals);
  const proposal=report.proposals.some(p=>p.code==='voice_busy_retry_after')?
    say('When voice requests hit the limit, I suggest returning a retry time. ','Προτείνω να επιστρέφω χρόνο αναμονής όταν φτάνω το όριο φωνητικών αιτημάτων. '):'';
  const review=kind==='improve'?{kind,el,id:crypto.randomUUID()} as const:undefined;
  return {patch,text:summary+proposal+(patch?say('I prepared a downloadable patch for review. ','Ετοίμασα αρχείο αλλαγών για έλεγχο. '):'')+say(review?'Confirm to save an engineering review plan. No code has been changed.':
    'Ask me to prepare an improvement plan. I have not edited any code.',
    review?'Επιβεβαίωσε για αποθήκευση σχεδίου τεχνικού ελέγχου. Δεν άλλαξα κώδικα.':'Ζήτησε σχέδιο βελτίωσης. Δεν άλλαξα κώδικα.'),links,details,review};
}

export async function confirmConnection(review:Review,signal:AbortSignal):Promise<ConnectedReply>{
  const api=client(),opts={...options(signal),headers:{'X-Lefteria-Admin':'1'}};
  const {id,el}=review;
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
