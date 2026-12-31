import {readBoard,type Lesson,type Topic} from '../playerx/reading.ts';
import type {components} from '../api/schema';

export const hintLabels={
  goalkeeper:'Τερματοφύλακας',defender:'Αμυντικός',midfielder:'Μέσος',forward:'Επιθετικός',
  question:'Ερώτηση παρατήρησης',challenge:'Δοκιμή στο γήπεδο',video:'Τι να προσέξει στο βίντεο'
};
export type Hint=keyof typeof hintLabels;
export type Material={
  scene:Pick<Lesson,'topic'|'category'|'title'|'objective'|'position'|'term'|'definition'|'scene'|'question'|'markers'|'ball'> &
    {choices:Topic['outcomes']};
  hints:Record<Hint,string>;
};
export const labels={submitted:'Για έλεγχο',approved:'Εγκεκριμένη',published:'Δημοσιευμένη',withdrawn:'Αποσύρθηκε'};
export type Slot={status:keyof typeof labels;version:number;material:Material;available:boolean;can_approve:boolean};
export type Week={week_start:string;current_week:string;items:Slot[];scheduled_topics:string[]};
export type Action='read'|'submit'|'approve'|'publish'|'withdraw';

export function draftFrom(item:Topic):Material {
  const {topic,category,title,position,objective,term,definition,scene,question,markers,ball}=item.preview;
  return structuredClone({scene:{topic,category,title,position,objective,term,definition,scene,question,markers,ball,choices:item.outcomes},
    hints:{goalkeeper:'',defender:'',midfielder:'',forward:'',question:'',challenge:'',video:''}});
}
export function calendarDay(iso:string,days:number){
  return new Date(Date.parse(iso+'T00:00:00Z')+days*86400000).toISOString().slice(0,10);
}
const fmt=new Intl.DateTimeFormat('el-GR',{day:'numeric',month:'short',year:'numeric',timeZone:'UTC'});
export function range(iso:string){
  return fmt.formatRange(new Date(iso),new Date(calendarDay(iso,6)));
}
const monday=(iso:string)=>/^\d{4}-\d\d-\d\d$/.test(iso)&&new Date(iso).getUTCDay()===1&&calendarDay(iso,0)===iso;
export function preview(m:Material):Lesson {
  return {...m.scene,choices:m.scene.choices.map(({id,label})=>({id,label})),attempts:0,version:1,
    revision:0,review_due:false,review_at:null,last_correct:null,reminder:null};
}

// Validate identity, returned week and the same scene invariants as the native catalogue.
export function readWeek(raw:components['schemas']['PlayerXReadingWeek']|undefined,owner:string,date:string|null,templates:Topic[]):Week|null{
  if(!raw||raw.organization_id!==owner||!monday(raw.week_start)||!monday(raw.current_week)||
    raw.week_start!==(date??raw.current_week)||!Array.isArray(raw.items)||raw.items.length>templates.length||
    !Array.isArray(raw.scheduled_topics)||!raw.scheduled_topics.every(t=>templates.some(x=>x.topic===t)))return null;
  const seen=new Set<string>();
  for(const slot of raw.items){
    const material=slot?.material as Material;
    const s=material?.scene;
    if(!s||!Array.isArray(s.choices)||!templates.some(t=>t.topic===s.topic&&t.preview.category===s.category)||seen.has(s.topic)||
      !Number.isInteger(slot.version)||Number(slot.version)<2||!Object.hasOwn(labels,slot.status)||
      typeof slot.available!=='boolean'||typeof slot.can_approve!=='boolean'||
      (slot.can_approve&&slot.status!=='submitted')||(slot.available&&slot.status!=='published')||
      !Object.keys(hintLabels).every(k=>{const v=material.hints?.[k as Hint];return typeof v==='string'&&v.trim()&&v.length<=240;}))return null;
    const item={topic:s.topic,title:s.title,objective:s.objective,enabled:false,revision:0,attempts:null,learners:null,
      preview:preview(material),outcomes:s.choices};
    if(!readBoard({organization_id:owner,topics:[item]},owner))return null;
    seen.add(s.topic);
  }
  return raw as Week;
}
export function nextStepError(draft:Material,source:Topic,step:number){
  const s=draft.scene;
  const good=(v:string)=>typeof v==='string'&&v.length&&v===v.trim()&&!/[\x00-\x1f\x7f]/.test(v);
  if(step===0&&![s.title,s.position,s.objective,s.scene,s.term,s.definition,s.question].every(good))
    return 'Συμπληρώστε τα στοιχεία της φάσης χωρίς κενά στην αρχή ή στο τέλος.';
  if(step===1&&(!s.markers.every(m=>good(m.label)&&good(m.cue))||
    new Set(s.markers.map(m=>m.x+','+m.y)).size!==s.markers.length))return 'Ελέγξτε τις περιγραφές και δώστε ξεχωριστή θέση σε κάθε σημείο.';
  if(step===2&&(!s.choices.every(c=>[c.label,c.explanation,c.reminder,c.reflection].every(good))||
    new Set(s.choices.map(c=>c.label.toLowerCase())).size!==3||s.choices.filter(c=>c.correct).length!==1))
    return 'Χρειάζονται τρεις διαφορετικές επιλογές με εξήγηση και μία σωστή απάντηση.';
  if(step===3&&!Object.values(draft.hints).every(good))return 'Προσθέστε μία οδηγία για κάθε θέση και συμπληρώστε τις ερωτήσεις.';
  const normalize=(text:string)=>text.normalize().trim().replace(/\s+/gu,' ').toUpperCase();
  const options=(scene:Lesson|Material['scene'])=>scene.choices.map(c=>normalize(c.label)).sort();
  const layout=(scene:Lesson|Material['scene'])=>scene.markers.map(m=>[m.number,m.kind,m.x,m.y].join('/')).sort();
  if(step===4&&normalize(s.scene)===normalize(source.preview.scene)&&normalize(s.question)===normalize(source.preview.question)&&
    s.ball===source.preview.ball&&JSON.stringify(layout(s))===JSON.stringify(layout(source.preview))&&
    JSON.stringify(options(s))===JSON.stringify(options(source.preview)))return 'Αλλάξτε τη φάση, τη διάταξη, την ερώτηση ή τις επιλογές του προτύπου.';
  return '';
}
