import {conversationMonth,zevIntent,type ZevIntent} from './zev-conversation.ts';
import {validDebtorMonth} from './zev-debtors.ts';
import {validActionCommand,type ActionCommand} from './zev-actions.ts';

export type FinanceContext={month:string;view:'fees'|'debtors'};
export type ReportTask={kind:'fees';month:string}|{kind:'safety'};
export type ConversationRoute=ZevIntent|{kind:'batch';tasks:ReportTask[];message:string};

const normalize=(s:string)=>s.normalize('NFD').replace(/\p{M}/gu,'').toLowerCase().replace(/ς/g,'σ')
  .replace(/[^\p{L}\d]+/gu,' ').trim();
const clarify=(message:string):ConversationRoute=>({kind:'clarify',message});
const followup=/^(?:and |also |what about |how about |και |επισησ |τι γινεται με )/u;
const details=/^(?:(?:show|list)(?: me)?(?: the)? (?:names|debtors)|(?:who|names|debtors)|(?:δειξε|δειξε μου|φερε|φερε μου)(?: τα)? ονοματα|ποιοι|ονοματα|αναλυτικα|ονομαστικα|καταλογοσ οφειλετων)(?: |$)/u;
const totals=/^(?:(?:show|give)(?: me)?(?: the)? (?:totals|summary)|totals|summary|συνολικα|συνολα|συγκεντρωτικα|δειξε μου τα συνολα)(?: |$)/u;
const same=/^(?:same month|the same month|τον ιδιο μηνα|ιδιο μηνα|του ιδιου μηνα)$/u;
const prev=/^(?:previous month|the previous month|last month|τον προηγουμενο μηνα|προηγουμενο μηνα|τον περασμενο μηνα|περασμενο μηνα)$/u;
const next=/^(?:next month|the next month|τον επομενο μηνα|επομενο μηνα)$/u;
const current=/^(?:this month|current month|αυτον τον μηνα|αυτου του μηνα|τον τρεχοντα μηνα)$/u;
const named=/^(?:january|jan|february|feb|march|mar|april|apr|may|june|jun|july|jul|august|aug|september|sept?|october|oct|november|nov|december|dec|ιανουαρι\p{L}*|φεβρουαρι\p{L}*|μαρτι\p{L}*|απριλι\p{L}*|μαι\p{L}*|ιουνι\p{L}*|ιουλι\p{L}*|αυγουστ\p{L}*|σεπτεμβρ\p{L}*|οκτωβρ\p{L}*|νοεμβρ\p{L}*|δεκεμβρ\p{L}*)(?: (?:20\d\d|2100))?$/u;

export function financeContext(month:string,view:'fees'|'debtors'):FinanceContext|null{
  return validDebtorMonth(month)?{month,view}:null;
}
function shifted(month:string,delta:number):string|null{
  const [year,m]=month.split('-').map(Number);
  const result=new Date(Date.UTC(year,m-1+delta,1)).toISOString().slice(0,7);
  return validDebtorMonth(result)?result:null;
}

/** Only an immediately preceding verified finance observation can supply an
 * implicit month. This never carries IDs, names, credentials or approvals. */
export function resolveFinanceFollowup(input:string,previous:FinanceContext|null,now=new Date()):ConversationRoute|null{
  let q=normalize(input);
  const continuation=followup.test(q);
  q=q.replace(followup,'');
  let view=previous?.view;
  let changedView=false;
  const detailMatch=q.match(details),totalMatch=q.match(totals);
  if(detailMatch){view='debtors';changedView=true;q=q.slice(detailMatch[0].length).trim();}
  else if(totalMatch){view='fees';changedView=true;q=q.slice(totalMatch[0].length).trim();}
  q=q.replace(/^(?:for |in |για )/u,'').trim();
  if(/^(?:τον|το|του) /u.test(q)&&named.test(q.replace(/^(?:τον|το|του) /u,'')))q=q.replace(/^(?:τον|το|του) /u,'');
  // Do not interpret the rest of an arbitrary sentence as a financial command.
  const iso=/^(?:20\d\d|2100) (?:0[1-9]|1[0-2])$/.test(q);
  const recognized=(changedView&&!q)||same.test(q)||prev.test(q)||next.test(q)||current.test(q)||named.test(q)||iso;
  if(!recognized)return null;
  if(!previous||!validDebtorMonth(previous.month)){
    if(continuation||changedView||same.test(q)||prev.test(q)||next.test(q))
      return clarify('Δεν υπάρχει επιβεβαιωμένη προηγούμενη οικονομική αναφορά. Δώσε τον μήνα και τον τύπο αναφοράς.');
    return null;
  }
  let month:string|null=null;
  if(!q||same.test(q))month=previous.month;
  else if(prev.test(q))month=shifted(previous.month,-1);
  else if(next.test(q))month=shifted(previous.month,1);
  else if(current.test(q))month=conversationMonth('this month',now);
  else if(iso)month=q.replace(' ','-');
  else if(named.test(q)){
    // An unqualified month belongs to the year of the report being discussed.
    const year=previous.month.slice(0,4);
    month=conversationMonth(/(?:20\d\d|2100)$/.test(q)?q:q+' '+year,now);
  }
  if(!month||!validDebtorMonth(month)||!view)return clarify('Επίλεξε έναν έγκυρο μήνα για την οικονομική αναφορά.');
  return {kind:'tool',tool:{kind:view,month},message:(view==='debtors'?'Θα ανοίξω την ιδιωτική αναφορά για ':'Θα υπολογίσω την οικονομική αναφορά για ')+month+
    '. Χρησιμοποιώ το πλαίσιο της προηγούμενης αναφοράς.'};
}
function asReport(route:ZevIntent):ReportTask|null{
  if(route.kind!=='tool')return null;
  if(route.tool.kind==='safety')return {kind:'safety'};
  if(route.tool.kind==='fees'&&route.tool.month)return {kind:'fees',month:route.tool.month};
  return null;
}

/** Compose two individually recognized aggregate reports, never a write,
 * named data, partial instruction or unsupported scope. Explicit review
 * precedes execution. An unrelated prompt is left to the existing assistant. */
export function routeConversation(input:string,previous:FinanceContext|null,now=new Date()):ConversationRoute{
  if(input.length>500)return clarify('Η εντολή είναι πολύ μεγάλη. Δώσε μία ή δύο σαφείς εργασίες.');
  const parts=input.split(/\s+(?:and then|και μετά|και μετα|and|και)\s+|\s*;\s*/iu).map(s=>s.trim()).filter(Boolean);
  const routes=parts.length>1?parts.map(part=>zevIntent(part,now)):[];
  if(parts.length===2){
    const tasks=routes.map(asReport);
    if(tasks[0]&&tasks[1]){
      const [a,b]=tasks as [ReportTask,ReportTask];
      if(a.kind===b.kind&&(a.kind==='safety'||b.kind==='fees'&&a.month===b.month))
        return clarify('Οι δύο αναφορές είναι ίδιες. Ζήτησε μία αναφορά.');
      return {kind:'batch',tasks:[a,b],message:'Αναγνώρισα δύο συγκεντρωτικές αναφορές. Έλεγξε τη σειρά και επίλεξε εκτέλεση. Δεν θα αλλάξω επιχειρησιακές εγγραφές.'};
    }
  }
  // Never run the supported half of a compound request while silently
  // ignoring a second unsupported or unresolved action.
  if(routes.some(route=>route.kind==='tool'&&route.tool.kind!=='playerx'))
    return clarify('Δεν μπορώ να συνδυάσω αυτές τις εργασίες με ασφάλεια. Δώσε δύο πλήρεις συγκεντρωτικές αναφορές ή μία εργασία κάθε φορά.');
  const contextual=resolveFinanceFollowup(input,previous,now);
  if(contextual)return contextual;
  return zevIntent(input,now);
}

export function reportCommand(task:ReportTask,requestId:string):ActionCommand{
  const command:ActionCommand={request_id:requestId,plan_id:null,
    action:task.kind==='fees'?'academy_fee_report':'footvers_safety_report',
    month:task.kind==='fees'?task.month+'-01':null,agent:null,expected_revision:null,confirmed:false};
  if(!validActionCommand(command))throw new Error('Invalid report task');
  return command;
}
export function batchFinanceContext(tasks:readonly ReportTask[]):FinanceContext|null{
  const fees=tasks.filter((task):task is Extract<ReportTask,{kind:'fees'}>=>task.kind==='fees');
  return fees.length===1?financeContext(fees[0].month,'fees'):null;
}
