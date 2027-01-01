import {brainBoard,knowledgeRow,validKnowledgeCommand,type Knowledge} from './zev-brain.ts';
import {zevMonitorBoard} from './zev-monitor.ts';
import {AccessChanged} from './assistant-knowledge.ts';
import {createApiClient} from '../api/client.ts';

const marker='[ZEV Task] ';
function read<T>(r:{data?:T;response:Response},signal:AbortSignal){
  signal.throwIfAborted();
  if([401,403].includes(r.response.status))throw new AccessChanged();
  if(document.hidden||!r.response.ok||!r.data)throw Error('Unconfirmed task response');
  return r.data;
}
function options(signal:AbortSignal){
  return {signal:AbortSignal.any([signal,AbortSignal.timeout(15000)]),cache:'no-store' as const,
    redirect:'error' as const,credentials:'same-origin' as const};
}
export function taskRows(rows:Knowledge[]){
  return rows.filter(r=>r.title.startsWith(marker)&&r.kind==='note'&&r.scope==='platform'&&
    r.source_url===null&&r.expires_on===null&&(r.state==='draft'||r.state==='archived'));
}
export async function tasks(signal:AbortSignal){
  const api=createApiClient({baseUrl:location.origin});
  const result=await api.GET('/api/admin/zev/brain',{...options(signal),params:{query:{scope:'platform',search:marker.trim()}}});
  const board=brainBoard(read(result,signal));
  if(!board)throw Error('Invalid task list');
  return {rows:taskRows(board.knowledge),limited:board.knowledge_total>board.knowledge.length};
}
export async function taskReport(el:boolean,signal:AbortSignal){
  const api=createApiClient({baseUrl:location.origin});
  const {rows,limited}=await tasks(signal);
  const open=rows.filter(r=>r.state==='draft');
  const monitor=zevMonitorBoard(read(await api.GET('/api/admin/zev/monitor',options(signal)),signal));
  const recent=monitor?.monitor.jobs.find(j=>j.state==='completed');
  const text=(el?`Στις τελευταίες αναθέσεις βρήκα ${open.length} ανοιχτές και ${rows.length-open.length} κλειστές. `:
    `Of the latest shared tasks, ${open.length} are open and ${rows.length-open.length} closed. `)+
    (open[0]?open[0].body+'. ':'')+
    (recent?(el?'Τελευταίος ολοκληρωμένος έλεγχος δομής δεδομένων. ':'Last completed schema check. ')+recent.finished_at:
      (el?'Δεν βρήκα επιβεβαιωμένο ολοκληρωμένο έλεγχο δομής.':'I found no verified completed schema check.'));
  return {text,details:rows.map(r=>(r.state==='draft'?'○ ':'✓ ')+r.body).join('\n')+
    (limited?'\n50 most recent matches only.':'')};
}
export async function saveTask(id:string,note:string,signal:AbortSignal,close?:Knowledge){
  const api=createApiClient({baseUrl:location.origin});
  const body={id,expected_revision:close?.revision??0,scope:'platform',kind:'note',
    title:close?.title??marker+note.replace(/\s+/gu,' ').slice(0,84).trim(),body:note,
    state:close?'archived':'draft',source_url:null,expires_on:null};
  if(close&&(close.id!==id||close.body!==note||close.state!=='draft'||!taskRows([close]).length))throw Error('Task changed');
  if(!validKnowledgeCommand(body))throw Error('Invalid task');
  const response=await api.PUT('/api/admin/zev/brain/knowledge',{...options(signal),body,headers:{'X-Lefteria-Admin':'1'}});
  const row=knowledgeRow(read(response,signal));
  if(!row||row.id!==id||row.title!==body.title||row.body!==note||row.revision!==body.expected_revision+1||
    row.state!==body.state||!taskRows([row]).length)throw Error('Unconfirmed task');
  return row;
}
