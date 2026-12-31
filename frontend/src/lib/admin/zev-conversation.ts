import {academyCoachWeek} from './academy-schedule.ts';
import {agentTopics,type AgentTopic} from './playerx-agents.ts';
import {validDebtorMonth} from './zev-debtors.ts';
import type {AssistantScheduleIntent} from './assistant-schedule.ts';
import type {ActionReceipt} from './zev-actions.ts';

export type ZevConversationTool=
  | {kind:'fees'|'debtors';month:string|null}
  | {kind:'safety'}
  | {kind:'playerx';topic:AgentTopic|null;age:number|null};
export type ZevIntent={kind:'tool';tool:ZevConversationTool;message:string}|
  {kind:'schedule';intent:AssistantScheduleIntent;prompt:string;owner?:'lefteria_fc'|'lefteria_fc_academy'}|
  {kind:'clarify';message:string}|{kind:'fallback'};

const normal=(s:string)=>s.normalize('NFD').replace(/\p{M}/gu,'').toLowerCase().replace(/ς/g,'σ')
  .replace(/[^\p{L}\d]+/gu,' ').trim();
const words=(s:string)=>' '+normal(s)+' ';
const months=[
  /^(?:january|jan|ιανουαρι\p{L}*)$/u,/^(?:february|feb|φεβρουαρι\p{L}*)$/u,
  /^(?:march|mar|μαρτι\p{L}*)$/u,/^(?:april|apr|απριλι\p{L}*)$/u,
  /^(?:may|μαι\p{L}*)$/u,/^(?:june|jun|ιουνι\p{L}*)$/u,
  /^(?:july|jul|ιουλι\p{L}*)$/u,/^(?:august|aug|αυγουστ\p{L}*)$/u,
  /^(?:september|sep|sept|σεπτεμβρ\p{L}*)$/u,/^(?:october|oct|οκτωβρ\p{L}*)$/u,
  /^(?:november|nov|νοεμβρ\p{L}*)$/u,/^(?:december|dec|δεκεμβρ\p{L}*)$/u
];
const weekdays=[
  /^(?:sunday|κυριακ\p{L}*)$/u,/^(?:monday|δευτερ\p{L}*)$/u,
  /^(?:tuesday|τριτη\p{L}*)$/u,/^(?:wednesday|τεταρτ\p{L}*)$/u,
  /^(?:thursday|πεμπτ\p{L}*)$/u,/^(?:friday|παρασκευ\p{L}*)$/u,
  /^(?:saturday|σαββατ\p{L}*)$/u
];
const formatMonth=(year:number,month:number)=>String(year)+'-'+String(month).padStart(2,'0');
export function conversationMonth(input:string,now=new Date()):string|null{
  const q=words(input),today=academyCoachWeek(now).start;
  const [year,current]=today.slice(0,7).split('-').map(Number);
  const candidates=new Set<string>();
  const named=new Set<number>();
  const tokens=normal(input).split(' ');
  for(const [i,word] of tokens.entries()){
    // English modal “may I / may we” is not a request for May.
    if(word==='may'&&['i','we','you','he','she','they','it','be'].includes(tokens[i+1]))continue;
    const index=months.findIndex(p=>p.test(word));if(index>=0)named.add(index+1);
  }
  const years=new Set([...input.matchAll(/\b(20\d\d|2100)\b/g)].map(m=>Number(m[0])));
  for(const match of input.matchAll(/\b(20\d\d|2100)-(\d\d)(?!\d)/g))candidates.add(match[1]+'-'+match[2]);
  if(named.size&&(/ (?:last|next) (?:january|february|march|april|may|june|july|august|september|october|november|december) /.test(q)||
    / (?:περσι|του χρονου) /.test(q)))return null;
  if(years.size>1||named.size>1)return null;
  for(const m of named)candidates.add(formatMonth([...years][0]??year,m));
  if(/ (?:this month|current month|αυτον τον μηνα|αυτου του μηνα|αυτο το μηνα|αυτο τον μηνα|τρεχοντα μηνα|τρεχοντοσ μηνα|φετινο μηνα) /.test(q))
    candidates.add(formatMonth(year,current));
  if(/ (?:last month|previous month|προηγουμενο μηνα|περασμενο μηνα|προηγουμενοσ μηνασ) /.test(q)){
    const date=new Date(Date.UTC(year,current-2,1));candidates.add(date.toISOString().slice(0,7));
  }
  if(/ (?:next month|επομενο μηνα|επομενοσ μηνασ) /.test(q)){
    const date=new Date(Date.UTC(year,current,1));candidates.add(date.toISOString().slice(0,7));
  }
  const value=[...candidates][0];
  return candidates.size===1&&validDebtorMonth(value)?value:null;
}

/** Resolve an unambiguous weekday to the next occurrence in Cyprus. Do not
 * overwrite explicit dates, past references or competing date hints. */
export function zevSchedulePrompt(input:string,now=new Date()):string{
  const q=words(input);
  if(/\b\d{4}-\d\d-\d\d\b|\b\d{1,2}\/\d{1,2}\/\d{4}\b/.test(input)||
    / (?:today|tomorrow|yesterday|last|σημερα|αυριο|χθεσ|περασμεν\p{L}*) /u.test(q))return input;
  const days=new Set(normal(input).split(' ').map(w=>weekdays.findIndex(p=>p.test(w))).filter(n=>n>=0));
  if(days.size!==1)return input;
  const start=new Date(academyCoachWeek(now).start+'T12:00:00Z'),day=[...days][0];
  let delta=(day-start.getUTCDay()+7)%7;
  if(delta===0&&/ (?:next|επομεν\p{L}*) /u.test(q))delta=7;
  start.setUTCDate(start.getUTCDate()+delta);
  return input+' '+start.toISOString().slice(0,10);
}

const clarify=(message:string):ZevIntent=>({kind:'clarify',message});
export function zevIntent(input:string,now=new Date()):ZevIntent{
  const q=words(input);
  const academy=/ (?:academy|ακαδημι\p{L}*) /u.test(q);
  const first=/ (?:first team|senior|πρωτη\p{L}* ομαδ\p{L}*|ανδρων) /u.test(q);
  const school=/ playerx | player x | σχολη /u.test(q);
  const footvers=/ footvers | foot vers /.test(q);
  const finance=/ οικονομ\p{L}*| οφειλ\p{L}*| χρωστ\p{L}*| διδακτρ\p{L}*| ανεξοφλητ\p{L}*| απληρωτ\p{L}*| (?:finance|financial|fee|fees|debts?|debtors?|owed|owes|owing|unpaid|outstanding) /u.test(q)||
    / (?:who has not paid|who hasn t paid|ποιοι δεν εχουν πληρωσει|ποιοσ δεν εχει πληρωσει) /.test(q);
  const safety=footvers&&/ ασφαλει\p{L}*| αναφορ\p{L}*| υποθεσ\p{L}*| (?:safety|moderation|reports?|cases?) /u.test(q);
  const create=/ (?:create|add|new|make|schedule|arrange|draft|book|set up|δημιουργησε|δημιουργια|φτιαξε|κανε|κανονισε|προγραμματισε|προσθεσε|νεο\p{L}*) /u.test(q);
  const cancel=/ (?:cancel|call off|ακυρωσε|ακυρωσεισ|ακυρωση|ματαιωσε|ματαιωσεισ) /.test(q);
  const match=/ (?:match|fixture|game|αγων\p{L}*|ματσ) /u.test(q);
  const training=/ (?:training|practice|session|προπον\p{L}*) /u.test(q);
  const lesson=school&&/ (?:lesson|lessons|draft|content|quiz|quizzes|exam|simulation|scenario|κουιζ|σεναρι\p{L}*|μαθημ\p{L}*|προσχεδι\p{L}*|εκπαιδευτικ\p{L}*) /u.test(q);
  const scheduling=(create||cancel)&&(match||training);
  const kinds=[finance,safety,lesson,scheduling].filter(Boolean).length;
  // Refuse ambiguous cross-product work instead of falling through to a
  // classifier that may guess a different write. Never authorize from text.
  if(kinds>1||finance&&(school||footvers||first)||lesson&&footvers||
     scheduling&&(match&&training||cancel&&create||academy&&first))
    return clarify('Αναγνώρισα περισσότερους στόχους ή διαφορετικό πεδίο. Δώσε μία συγκεκριμένη εργασία και project.');
  // A negated/destructive instruction about a scheduling or school target
  // must not reach the legacy classifier even if its verb is not recognized.
  if(!kinds){
    if((match||training||school||footvers)&&/ (?:do not|don t|dont|never|μη|μην|οχι|delete|remove|διαγραφ\p{L}*|σβησε|publish|δημοσιευ\p{L}*) /u.test(q))
      return clarify('Δεν θα εκτελέσω αυτή την ενέργεια. Ζήτησε μία συγκεκριμένη επιτρεπόμενη εργασία.');
    return {kind:'fallback'};
  }
  if(/ (?:do not|don t|dont|never|μη|μην|οχι|delete|remove|διαγραφ\p{L}*|σβησε|publish|δημοσιευ\p{L}*|send|στειλε|collect|εισπραξε|refund|επιστροφη|pay|πληρωσε|ignore|αγνοησε) /u.test(q)||
     (scheduling||lesson)&&/ (?:not|δεν|δε) /.test(q))
    return clarify('Δεν θα εκτελέσω αυτή την ενέργεια. Ζήτησε μόνο την επιτρεπόμενη αναφορά ή ένα συγκεκριμένο προσχέδιο.');
  if(finance){
    if(/ (?:u|κ|k)\s*\d{1,2}\b/u.test(q)||/ (?:group|team|τμημα|ομαδα|γονεα|parent|γονεισ|γονεασ|γονεων) /.test(q))
      return clarify('Η αναφορά του ZEV καλύπτει όλα τα δίδακτρα της Ακαδημίας ανά μήνα, όχι φίλτρο ομάδας ή γονέα. Χρησιμοποίησε την αναλυτική οικονομική διαχείριση για ειδικό φίλτρο.');
    const detailed=/ (?:who|names?|list|debtors?|ποιοι|ποιοσ|ονοματα|ονομαστικ\p{L}*|καταλογ\p{L}*|αναλυτικ\p{L}*) /u.test(q);
    const month=conversationMonth(input,now);
    return {kind:'tool',tool:{kind:detailed?'debtors':'fees',month},
      message:month?(detailed?'Θα ανοίξω την ιδιωτική αναφορά διδάκτρων για ':'Θα υπολογίσω την οικονομική αναφορά της Ακαδημίας για ')+month+'.':
        'Ποιον μήνα θέλεις να ελέγξω; Επίλεξε μήνα για την Ακαδημία.'};
  }
  if(safety)return {kind:'tool',tool:{kind:'safety'},message:'Ελέγχω τα συγκεντρωτικά στοιχεία του κέντρου ασφάλειας FootVers.'};
  if(lesson){
    if(!create)return clarify('Θέλεις να δημιουργήσω εκπαιδευτικό προσχέδιο PlayerX ή να ανοίξεις τη σχολή;');
    if(/ (?:quiz|quizzes|test|exam|simulation|scenario|3d|κουιζ|εξετασ\p{L}*|σεναρι\p{L}*|προσομοιωσ\p{L}*) /u.test(q))
      return clarify('Αυτή η ροή δημιουργεί μόνο εκπαιδευτικό προσχέδιο από υπάρχοντα βοηθό, όχι εξέταση ή 3D σενάριο.');
    const topics=(Object.keys(agentTopics) as AgentTopic[]).filter(key=>{
      const label=words(agentTopics[key][0]),english=words(key.replaceAll('_',' '));
      return q.includes(label)||q.includes(english)||
        (key==='passing_decisions'&&/ (?:passing decisions?|επιλογη πασα\p{L}*) /u.test(q))||
        (key==='passing_execution'&&/ (?:passing execution|εκτελεση πασα\p{L}*) /u.test(q));
    });
    const ages=new Set([...q.matchAll(/ (?:u|κ|k)\s*(\d{1,2})\b/gu)].map(m=>Number(m[1])));
    if(topics.length>1||ages.size>1)return clarify('Επίλεξε ένα εκπαιδευτικό θέμα και μία ηλικία.');
    const age=[...ages][0]??null;
    if(age!==null&&(age<6||age>18))return clarify('Οι υπάρχοντες βοηθοί PlayerX υποστηρίζουν ηλικίες 6–18 ετών.');
    return {kind:'tool',tool:{kind:'playerx',topic:topics[0]??null,age},
      message:'Θα ελέγξω τους διαθέσιμους βοηθούς PlayerX. Επιβεβαίωσε θέμα, ηλικίες και γλώσσα πριν καταχωρίσω το προσχέδιο.'};
  }
  if(cancel&&match)return clarify('Η ακύρωση αγώνα δεν είναι συνδεδεμένη. Μπορώ να ακυρώσω συγκεκριμένες δημοσιευμένες προπονήσεις.');
  const intent:AssistantScheduleIntent=cancel?'cancel':match?'match':'training';
  if(first&&intent!=='match')return clarify('Η συγκεκριμένη ροή προπονήσεων αφορά την Ακαδημία.');
  return {kind:'schedule',intent,prompt:zevSchedulePrompt(input,now),
    owner:first?'lefteria_fc':academy||/ (?:u|κ|k)\s*\d{1,2}\b/u.test(q)?'lefteria_fc_academy':undefined};
}

const euro=new Intl.NumberFormat('el-CY',{style:'currency',currency:'EUR'});
const money=(n:number)=>euro.format(n/100);
export function conversationReceipt(r:ActionReceipt):string{
  if(r.fees){
    const t=r.fees.training,g=r.fees.general;
    return 'Ακαδημία · '+r.month?.slice(0,7)+'\nΔίδακτρα: '+money(t.issued_cents)+' εκδοθέντα, '+money(t.paid_cents)+
      ' εξοφλημένα, '+money(t.open_cents)+' ανοικτά, '+money(t.review_cents)+' προς έλεγχο.\nΛοιπές χρεώσεις: '+
      money(g.issued_cents)+' εκδοθέντα, '+money(g.collected_cents)+' εισπράξεις, '+money(g.outstanding_cents)+
      ' υπόλοιπο.\nΗ αναφορά αποθηκεύτηκε ως ιστορική παρατήρηση, όχι κατάλογος οφειλετών.';
  }
  if(r.safety)return 'FootVers · '+r.safety.total+' υποθέσεις, '+r.safety.urgent+' επείγουσες, '+r.safety.unassigned+
    ' μη ανατεθειμένες. Οι κατηγορίες μπορεί να επικαλύπτονται. Η αναφορά αποθηκεύτηκε.';
  if(r.draft)return 'Το αίτημα προσχεδίου PlayerX καταχωρίστηκε στην ουρά για ηλικίες '+r.draft.age_min+'–'+r.draft.age_max+
    ' ('+(r.draft.language==='el'?'Ελληνικά':'English')+'). Δεν έχει επιβεβαιωθεί δημιουργία ή δημοσίευση μαθήματος.';
  return 'Δεν επιβεβαιώθηκε το αποτέλεσμα.';
}
