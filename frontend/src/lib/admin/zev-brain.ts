import type {components} from '../api/schema';

type S=components['schemas'];
export type Knowledge=Omit<S['ZevKnowledge'],'revision'>&{revision:number};
export type KnowledgeCommand=S['ZevKnowledgeCommand'];
export type PlanCommand=S['ZevPlanCommand'];
export type PlanView=S['ZevPlanView'];
export type BrainBoard=Omit<S['ZevBrainBoard'],'knowledge_total'|'plan_total'|'knowledge'>&{
  knowledge_total:number;plan_total:number;knowledge:Knowledge[];
};

export const scopes={
  general:'Γενικές γνώσεις',platform:'Υποδομή & ZEV',club:'ΛΕΥΤΕΡΙΑ FC OS',
  playerx:'PlayerX',footvers:'FootVers',engineering:'Ανάπτυξη λογισμικού',football:'Ποδοσφαιρική έρευνα'
} as const;
export const goals={
  platform_health:'Έλεγχος συστημάτων',club_match:'Οργάνωση αγώνα',club_finance:'Αναφορά οφειλών',
  playerx_content:'Εκπαιδευτικό υλικό PlayerX',footvers_review:'Έλεγχος FootVers',
  engineering_review:'Βελτίωση κώδικα',football_research:'Ποδοσφαιρική έρευνα'
} as const;
const goalScope:Record<keyof typeof goals,keyof typeof scopes>={
  platform_health:'platform',club_match:'club',club_finance:'club',playerx_content:'playerx',
  footvers_review:'footvers',engineering_review:'engineering',football_research:'football'
};
export const knowledgeStates={draft:'Προσχέδιο',reviewed:'Ελεγμένη γνώση',archived:'Αρχειοθετημένη'} as const;
export const planStates={local:'Τοπικός σχεδιασμός',reserved:'AI χωρίς επιβεβαίωση · τοπικό σχέδιο',
  completed:'Συνδρομή AI',fallback:'Τοπική εναλλακτική'} as const;
const allowed=(obj:object,key:unknown):key is string=>typeof key==='string'&&Object.hasOwn(obj,key);
const one=(v:unknown,values:readonly string[]):v is string=>typeof v==='string'&&values.includes(v);
const rec=(v:unknown,keys:readonly string[]):v is Record<string,unknown>=>!!v&&typeof v==='object'&&
  !Array.isArray(v)&&Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const number=(v:unknown,min:number,max:number):v is number=>typeof v==='number'&&Number.isSafeInteger(v)&&v>=min&&v<=max;
const time=(v:unknown):v is string=>typeof v==='string'&&Number.isFinite(Date.parse(v));
const id=(v:unknown):v is string=>typeof v==='string'&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
const text=(v:unknown,max:number):v is string=>typeof v==='string'&&v.length>0&&v.length<=max&&v===v.trim();
function source(v:unknown):boolean{
  if(v===null)return true;
  if(typeof v!=='string'||v.length>500||!v.startsWith('https://')||/[\s\u0000-\u001f\u007f@?#]/u.test(v))return false;
  try{const u=new URL(v);return u.protocol==='https:'&&!!u.hostname&&!u.username&&!u.password&&!u.port;}catch{return false;}
}
const expiry=(v:unknown)=>v===null||(typeof v==='string'&&/^\d{4}-\d{2}-\d{2}$/.test(v)&&v>='2000-01-01'&&v<='2100-12-31'&&
  time(v)&&new Date(v+'T00:00:00Z').toISOString().slice(0,10)===v);
function fields(v:Record<string,unknown>):boolean{
  return allowed(scopes,v.scope)&&one(v.kind,['note','research'])&&text(v.title,100)&&
    !/[\u0000-\u001f\u007f]/u.test(v.title)&&text(v.body,1200)&&source(v.source_url)&&
    (v.kind!=='research'||v.source_url!==null)&&allowed(knowledgeStates,v.state)&&expiry(v.expires_on);
}
export function validKnowledgeCommand(v:unknown):v is KnowledgeCommand{
  return rec(v,['id','expected_revision','scope','kind','title','body','source_url','state','expires_on'])&&
    id(v.id)&&number(v.expected_revision,0,999)&&fields(v);
}
export function knowledgeRow(v:unknown):Knowledge|null{
  return rec(v,['id','revision','scope','kind','title','body','source_url','state','expires_on','created_at','updated_at'])&&
    id(v.id)&&number(v.revision,1,1000)&&fields(v)&&time(v.created_at)&&time(v.updated_at)&&
    Date.parse(v.updated_at)>=Date.parse(v.created_at)?v as unknown as Knowledge:null;
}

export function assistedAvailable(goal:string,priority:string,board:Pick<BrainBoard,'economy_available'|'advanced_available'>):boolean{
  if(!allowed(goals,goal))return false;
  const scope=goalScope[goal as keyof typeof goals];
  if(scope==='platform'||scope==='club')return false;
  return board.economy_available||(priority==='quality'&&(scope==='engineering'||scope==='football')&&board.advanced_available);
}
const localApproach=(goal:keyof typeof goals,priority:unknown)=>
  priority==='quality'||(priority==='balanced'&&['engineering','football'].includes(goalScope[goal]))?'thorough':'focused';
const stepRoutes:Record<string,readonly [string,string|null]>={
  review_context:['review',null],monitor_schema:['operator','/admin/zev#zev-monitor-title'],monitor_results:['review',null],
  match_schedule:['operator','/admin/schedule'],match_review:['operator','/admin/zev#zev-conversation'],
  finance_read:['operator','/admin/finance?organization_id=lefteria_fc_academy#academy-fees'],finance_verify:['review',null],
  playerx_draft:['operator','/admin/playerx?organization_id=lefteria_fc_academy'],playerx_approve:['review',null],
  footvers_report:['operator','/footvers-admin?section=reports'],footvers_approve:['review',null],
  engineering_inspect:['operator','/admin/zev#zev-engineering-title'],engineering_test:['planned',null],engineering_release:['review',null],
  research_sources:['planned',null],research_memory:['operator','/admin/zev#zev-brain-title'],research_review:['review',null]
};
const goalSteps:Record<keyof typeof goals,readonly string[]>={
  platform_health:['monitor_schema','monitor_results'],club_match:['match_schedule','match_review'],
  club_finance:['finance_read','finance_verify'],playerx_content:['playerx_draft','playerx_approve'],
  footvers_review:['footvers_report','footvers_approve'],
  engineering_review:['engineering_inspect','engineering_test','engineering_release'],
  football_research:['research_sources','research_memory','research_review']
};

export function planView(v:unknown):PlanView|null{
  if(!rec(v,['plan','steps']))return null;
  const p=v.plan;
  if(!rec(p,['id','goal','priority','requested_mode','approach','model_tier','model_state','created_at','policy_version','knowledge_refs'])||
    !id(p.id)||!allowed(goals,p.goal)||!one(p.priority,['fast','balanced','quality'])||
    !one(p.requested_mode,['local','assisted'])||!one(p.approach,['focused','thorough'])||
    !allowed(planStates,p.model_state)||!time(p.created_at)||p.policy_version!==1||
    !Array.isArray(p.knowledge_refs)||p.knowledge_refs.length>3)return null;
  const refs=new Set<string>();
  for(const r of p.knowledge_refs){
    if(!rec(r,['id','revision','current','title'])||!id(r.id)||refs.has(r.id)||!number(r.revision,1,1000)||
      typeof r.current!=='boolean'||!(r.current?text(r.title,100):r.title===null))return null;
    refs.add(r.id);
  }
  const goal=p.goal as keyof typeof goals,scope=goalScope[goal];
  if(p.model_state==='local'){
    if(p.model_tier!=='none'||p.approach!==localApproach(goal,p.priority))return null;
  }else if(p.requested_mode!=='assisted'||scope==='platform'||scope==='club'||
    !one(p.model_tier,['economy','advanced'])||
    (p.model_tier==='advanced'&&(p.priority!=='quality'||!['engineering','football'].includes(scope)))||
    (p.model_state!=='completed'&&p.approach!==localApproach(goal,p.priority)))return null;
  const expected=p.approach==='thorough'?['review_context',...goalSteps[goal]]:goalSteps[goal];
  if(!Array.isArray(v.steps)||v.steps.length!==expected.length)return null;
  for(let i=0;i<expected.length;i++){
    const step:unknown=v.steps[i],code=expected[i],rule=stepRoutes[code];
    if(!rec(step,['code','title','detail','authority','href'])||step.code!==code||
      !text(step.title,160)||!text(step.detail,600)||step.authority!==rule[0]||step.href!==rule[1])return null;
  }
  return v as unknown as PlanView;
}
export function brainBoard(v:unknown):BrainBoard|null{
  if(!rec(v,['economy_available','advanced_available','knowledge_total','plan_total','knowledge','plans'])||
    typeof v.economy_available!=='boolean'||typeof v.advanced_available!=='boolean'||
    !number(v.knowledge_total,0,500)||!number(v.plan_total,0,5000)||
    !Array.isArray(v.knowledge)||v.knowledge.length!==Math.min(v.knowledge_total,50)||
    !Array.isArray(v.plans)||v.plans.length!==Math.min(v.plan_total,20))return null;
  const knowledge=v.knowledge.map(knowledgeRow),plans=v.plans.map(planView);
  if(knowledge.some(k=>!k)||plans.some(p=>!p)||
    new Set(knowledge.map(k=>k?.id)).size!==knowledge.length||
    new Set(plans.map(p=>p?.plan.id)).size!==plans.length)return null;
  return v as unknown as BrainBoard;
}
