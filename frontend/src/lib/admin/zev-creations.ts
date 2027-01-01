import type {components} from '../api/schema';
import {validKnowledgeCommand,type KnowledgeCommand} from './zev-brain.ts';
import {publicSource} from './zev-web.ts';
import {zevIntent,zevSchedulePrompt} from './zev-conversation.ts';
import {scheduleHints} from './assistant-schedule.ts';

export const formats={
  lesson:['Lesson','Μάθημα'],quiz:['Quiz','Κουίζ'],game:['Game','Παιχνίδι'],
  session:['Training session','Προπόνηση'],drill:['Drill','Άσκηση'],
  improvement:['Improvement proposal','Πρόταση βελτίωσης'],custom:['Other draft','Άλλο προσχέδιο']
} as const;
export type Format=keyof typeof formats;
export const formatKeys=Object.keys(formats) as Format[];
const kinds={code:['Code proposal','Πρόταση κώδικα'],...formats};
const states={
  off:['Automatic research is off.','Η αυτόματη έρευνα είναι ανενεργή.'],
  running:['Research in progress.','Η έρευνα είναι σε εξέλιξη.'],
  ready:['Research complete.','Η έρευνα ολοκληρώθηκε.'],
  partial:['Some drafts could not be verified.','Μερικά προσχέδια δεν επαληθεύτηκαν.'],
  failed:['The last run failed.','Η τελευταία προσπάθεια απέτυχε.']
} as const;
const phases={
  testing:['Testing','Δοκιμές'],researching:['Searching public sources','Αναζήτηση δημόσιων πηγών'],
  verifying:['Checking evidence','Έλεγχος στοιχείων'],retrying:['Follow-up search scheduled','Προγραμματισμένη νέα αναζήτηση'],
  waiting:['Waiting for the next step','Αναμονή για το επόμενο βήμα'],
  backoff:['Waiting before retry','Αναμονή πριν από νέα προσπάθεια']
} as const;
const profiles={
  opening:['Opening paragraphs','Αρχικές παράγραφοι'],
  focused:['Passages relevant to the question','Αποσπάσματα σχετικά με την ερώτηση']
} as const;
type Creation=components['schemas']['ZevCreation'];
export type Creations=components['schemas']['ZevCreations'];
const recentLimit=20;
export const creationLabel=(kind:string,el:boolean)=>kinds[kind as keyof typeof kinds][el?1:0];
export const readingMethod=(profile:string,el:boolean)=>profiles[profile as keyof typeof profiles][el?1:0];

// While a stage is in progress, next_run is a recovery deadline, not the next scheduled step.
export function nextStep(board:Creations){
  return board.activity&&!['waiting','backoff','retrying'].includes(board.activity.phase)?null:board.next_run;
}

export function cycleHeadline(board:Creations,el:boolean){
  const a=board.activity;
  if(!a||board.status==='off')return states[board.status as keyof typeof states][el?1:0];
  return phases[a.phase as keyof typeof phases][el?1:0]+' · '+creationLabel(a.stage,el);
}

type Writing=components['schemas']['ZevWriting'];
export function writingStatus(w:Writing,el:boolean){
  const active=w.active.map(kind=>creationLabel(kind,el)).join(', ')||(el?'καμία':'none');
  return el?
    `Επαληθευμένες διορθώσεις ${w.corrected}. Ενεργές μέθοδοι σύνταξης · ${active}. Αποσύρθηκαν ${w.withdrawn}.`:
    `Verified corrections ${w.corrected}. Active writing methods · ${active}. Methods withdrawn ${w.withdrawn}.`;
}

// The feed reports the archive count independently of the rotating board.
export function recentCreations(items:Creation[],el:boolean){
  if(!items.length)return '';
  const lines=[el?`Η λίστα δείχνει έως ${recentLimit} πρόσφατες δημιουργίες. Οι νέες αντικαθιστούν τις παλιότερες.`:
    `The board shows up to ${recentLimit} recent creations. New items replace older ones.`];
  if(items.some(item=>creationDraft(item)))lines.push(el?
    'Για υλικό που θέλεις να κρατήσεις, επίλεξε «Αποθήκευση κοινού προσχεδίου».':
    'Save material you want to keep as a shared draft in the knowledge library.');
  if(items.some(item=>item.kind==='code'))lines.push(el?
    'Κατέβασε τις προτάσεις κώδικα ως αρχεία .patch για έλεγχο.':
    'Download code proposals as .patch files for review.');
  return lines.join(' ');
}

type Lab=components['schemas']['ZevLab'];
const symptoms={
  none:['',''],slow:['slow step','αργό βήμα'],research:['missing evidence','ελλιπή στοιχεία'],
  conflict:['conflicting evidence','αντικρουόμενα στοιχεία'],unavailable:['unavailable','μη διαθεσιμότητα'],
  interrupted:['interruption','διακοπή']
} as const;
export function labStatus(l:Lab,el:boolean){
  const issue=symptoms[l.issue as keyof typeof symptoms][el?1:0];
  const timing=(l.average_ms/1000).toLocaleString(el?'el-GR':'en-US',{maximumFractionDigits:2});
  const score=l.verified+'/'+l.attempts;
  return (l.attempts?(el?
    `Επαληθευμένα βήματα ${score} · μέσος χρόνος ${timing} δ. · ${l.slow} με διάρκεια τουλάχιστον 30 δ.`:
    `Verified steps ${score} · average ${timing} s · ${l.slow} lasting at least 30 s.`):
    (el?'Δεν υπάρχουν ακόμη μετρήσεις.':'No steps measured yet.'))+
    (issue?' '+creationLabel(l.issue_stage,el)+' · '+issue+'.':'');
}

export function cycleStatus(board:Creations,el:boolean){
  const heading=cycleHeadline(board,el),a=board.activity;
  if(!a||board.status==='off')return heading;
  const method=readingMethod(a.profile,el);
  const incomplete=board.failed.length?(el?' Εκκρεμότητες · ':' Incomplete · ')+board.failed.map(kind=>creationLabel(kind,el)).join(', ')+'.':'';
  return heading+'. '+(el?
    `Ανάγνωση πηγών · ${method}. Κύκλοι έρευνας ${a.rounds}, αρχειοθετημένα αποτελέσματα ${a.archived}, χρήσεις προηγούμενης έρευνας ${a.reused}. Ενεργοποιήσεις δοκιμασμένων ρυθμίσεων ${a.deployments}, επαναφορές ${a.rollbacks}.`:
    `Source reading · ${method}. Research rounds ${a.rounds}, archived results ${a.archived}, uses of prior research ${a.reused}. Activations of tested reader settings ${a.deployments}, rollbacks ${a.rollbacks}.`)+
    (a.writing?' '+writingStatus(a.writing,el):'')+(a.lab?' '+labStatus(a.lab,el):'')+
    incomplete+(board.items.length?' '+recentCreations(board.items,el):'');
}

// Scheduling and PlayerX have their own flows. Only explicit requests for new material open a preview.
export function creationIntent(input:string){
  const article=input.trim().match(/^(?:(?:hey |ok )?(?:zev|ζεβ|ζευ|ζεφ)[ ,:]+)?(?:(?:can|could) you )?(?:please )?(?:(?:write|create|draft) (?:an? )?(?:(?:website|news|web) )?article (?:about|on|for)|(?:γρ[αά]ψε|δημιο[υύ]ργησε) (?:[εέ]να )?[αά]ρθρο για) (.+)$/iu);
  if(article&&!/player\s*x|foot\s*vers/iu.test(input)){
    const prefix=/\p{Script=Greek}/u.test(input)?'Άρθρο ιστοσελίδας για ':'Website article about ';
    return {format:'custom' as const,query:prefix+article[1].trim()};
  }
  const match=input.trim().match(/^(?:(?:hey |ok )?(?:zev|ζεβ|ζευ|ζεφ)[ ,:]+)?(?:please )?(?:create|build|make|write|φτι[αά]ξε|δημιο[υύ]ργησε|γρ[αά]ψε) (?:a |an |[εέ]να |μ[ιί]α )?(lesson|quiz|game|training session|drill|proposal|draft|μ[αά]θημα|κου[ιί]ζ|παιχν[ιί]δι|προπ[οό]νηση|[αά]σκηση|πρ[οό]ταση|προσχ[εέ]διο)(?: (?:on|about|for|για|σχετικ[αά] με) |[: ]+)(.+)$/iu);
  if(!match||/player\s*x|foot\s*vers/iu.test(input))return null;
  const local=zevIntent(input);
  if(local.kind==='tool'||local.kind==='clarify')return null;
  const hints=scheduleHints(zevSchedulePrompt(input));
  if(hints.day||hints.time||hints.away)return null;
  if(local.kind==='schedule'){
    const words=' '+input.normalize('NFD').replace(/\p{M}/gu,'').toLowerCase().replace(/ς/g,'σ').replace(/[^\p{L}\d]+/gu,' ')+' ';
    if(local.owner||/ (?:weekend|next|week|home|vs|against|pitch|stadium|σπιτι|εντοσ|γηπεδ\p{L}*|αντιπαλ\p{L}*|εβδομαδ\p{L}*|επομεν\p{L}*) /u.test(words)||
      !/ (?:about|on|for|για|σχετικα με) /.test(words))return null;
  }
  const name=match[1].normalize('NFD').replace(/\p{M}/gu,'').toLowerCase();
  const names:Record<string,Format>={lesson:'lesson',μαθημα:'lesson',quiz:'quiz',κουιζ:'quiz',game:'game',παιχνιδι:'game',
    'training session':'session',προπονηση:'session',drill:'drill',ασκηση:'drill',proposal:'improvement',προταση:'improvement',
    draft:'custom',προσχεδιο:'custom'};
  return {format:names[name],query:match[2].trim()};
}

const time=(s:unknown)=>typeof s==='string'&&Number.isFinite(Date.parse(s))&&/(?:Z|\+00:00)$/.test(s);
const validKind=(v:unknown)=>typeof v==='string'&&Object.hasOwn(kinds,v);
const counter=(n:unknown)=>typeof n==='number'&&Number.isInteger(n)&&n>=0&&n<=2147483647;
function validWriting(w:Writing){
  return w&&typeof w==='object'&&Object.keys(w).length===3&&counter(w.corrected)&&counter(w.withdrawn)&&
    Array.isArray(w.active)&&w.active.length<=6&&new Set(w.active).size===w.active.length&&
    w.active.every(k=>validKind(k)&&k!=='custom'&&k!=='code')&&w.corrected>=2*(w.withdrawn+w.active.length);
}
function validLab(l:Lab){
  return l&&typeof l==='object'&&Object.keys(l).length===21&&
    [l.modules,l.pages,l.operations,l.tables].every(n=>counter(n)&&n>0)&&
    [l.relationships,l.findings,l.attempts,l.verified,l.average_ms,l.slow,l.examples,l.evaluations,
      l.baseline,l.candidate,l.trials,l.activations,l.withdrawals].every(counter)&&
    typeof l.focus==='string'&&/^[A-Za-z0-9_-]{1,72}$/.test(l.focus)&&
    typeof l.issue==='string'&&Object.hasOwn(symptoms,l.issue)&&validKind(l.issue_stage)&&l.issue_stage!=='custom'&&
    l.attempts<=32&&l.verified<=l.attempts&&l.slow<=l.attempts&&l.baseline<=l.trials&&l.candidate<=l.trials&&
    typeof l.active==='boolean'&&(!l.active||l.activations>0);
}
function validActivity(a:Creations['activity']){
  return a==null||typeof a==='object'&&!Array.isArray(a)&&
    Object.keys(a).length===8+Number(Object.hasOwn(a,'writing'))+Number(Object.hasOwn(a,'lab'))&&
    (!Object.hasOwn(a,'writing')||a.writing!=null&&validWriting(a.writing))&&
    (!Object.hasOwn(a,'lab')||a.lab!=null&&validLab(a.lab))&&
    validKind(a.stage)&&a.stage!=='custom'&&typeof a.phase==='string'&&Object.hasOwn(phases,a.phase)&&
    typeof a.profile==='string'&&Object.hasOwn(profiles,a.profile)&&
    [a.deployments,a.rollbacks,a.archived,a.reused,a.rounds].every(counter);
}
function validCreation(c:Creation){
  if(!c||typeof c.id!=='string'||!/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(c.id)||
    !validKind(c.kind)||!time(c.created_at)||typeof c.title!=='string'||!c.title.trim()||c.title.length>100||
    typeof c.body!=='string'||!c.body.trim()||c.body.length>1000||!Array.isArray(c.sources))return false;
  if(c.kind==='code')return !c.sources.length&&typeof c.source_sha256==='string'&&/^[0-9a-f]{64}$/i.test(c.source_sha256)&&
    typeof c.patch==='string'&&c.patch.startsWith('--- a/ops/zev/local-agent/agent/brain.py\n')&&c.patch.length<=12000;
  return c.patch===null&&c.source_sha256===null&&c.sources.length>=1&&c.sources.length<=3&&
    c.sources.every(s=>publicSource(s)&&s.length<=500)&&new Set(c.sources).size===c.sources.length;
}

export function creationBoard(board:Creations){
  return board&&typeof board.status==='string'&&Object.hasOwn(states,board.status)&&(board.next_run===null||time(board.next_run))&&
    validActivity(board.activity)&&Array.isArray(board.items)&&board.items.length<=recentLimit&&board.items.every(validCreation)&&
    new Set(board.items.map(i=>i.id)).size===board.items.length&&Array.isArray(board.failed)&&board.failed.length<=8&&
    board.failed.every(validKind)&&new Set(board.failed).size===board.failed.length?board:null;
}

export function creationDraft(item:Creation):KnowledgeCommand|null{
  if(!validCreation(item)||item.kind==='code')return null;
  const [source_url,...others]=item.sources;
  const draft={id:item.id,expected_revision:0,scope:'general',kind:'research',state:'draft',source_url,
    title:item.title,body:[item.body,...others].join('\n'),expires_on:new Date(Date.parse(item.created_at)+30*86400000).toISOString().slice(0,10)};
  return validKnowledgeCommand(draft)?draft:null;
}
