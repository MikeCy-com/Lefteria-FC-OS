import type {HubOrganization} from './hub-editorial.ts';

export const agentTopics = {
  confidence: ['Αυτοπεποίθηση', 'Πώς ο παίκτης δοκιμάζει ξανά μετά από ένα λάθος.'],
  teamwork: ['Συνεργασία', 'Επικοινωνία και στήριξη των συμπαικτών στο γήπεδο.'],
  resilience: ['Ανθεκτικότητα', 'Διαχείριση μιας δύσκολης στιγμής στον αγώνα.'],
  learning: ['Μαθαίνω να μαθαίνω', 'Μικροί στόχοι και αναστοχασμός μετά την προπόνηση.'],
  wellbeing: ['Ευεξία', 'Ισορροπία ανάμεσα στην προπόνηση, την ξεκούραση και την καθημερινότητα.'],
  passing_decisions: ['Επιλογή πάσας', 'Πότε και σε ποιον συμπαίκτη δίνω την μπάλα.'],
  passing_execution: ['Εκτέλεση πάσας', 'Γωνία πάσας και κίνηση του αντιπάλου.']
} as const;

export const runLabels = {
  pending: 'Σε αναμονή', processing: 'Σε επεξεργασία', completed: 'Δημιουργήθηκε προσχέδιο', failed: 'Αποτυχία δημιουργίας'
} as const;

export type AgentTopic = keyof typeof agentTopics;
type Settings = {age_min:number; age_max:number; language:'el'|'en'};
export type AgentRun = Settings & {
  run_id:string; status:keyof typeof runLabels; attempts:number;
  requested_at:string; completed_at:string|null; draft_id:string|null;
};
export type SchoolAgent = Settings & {agent:AgentTopic; enabled:boolean; revision:number; runs:AgentRun[]};
export type AgentBoard = {organization_id:HubOrganization; provider_enabled:boolean; agents:SchoolAgent[]};

function record(value:unknown, keys:string[]):value is Record<string,unknown> {
  return !!value && typeof value==='object' && !Array.isArray(value) &&
    Object.keys(value).length===keys.length && keys.every(key=>Object.hasOwn(value,key));
}

export function validAges(min:unknown,max:unknown):boolean {
  return typeof min==='number' && typeof max==='number' && Number.isInteger(min) &&
    Number.isInteger(max) && min>=6 && min<=max && max<=18;
}

function validSettings(row:Record<string,unknown>):boolean {
  return validAges(row.age_min,row.age_max) && (row.language==='el'||row.language==='en');
}

const id = (v:unknown):v is string => typeof v==='string' && /^[a-f\d]{8}-(?:[a-f\d]{4}-){3}[a-f\d]{12}$/i.test(v);
const time = (v:unknown):boolean => typeof v==='string' && Number.isFinite(Date.parse(v));

function validRun(run:unknown):run is AgentRun {
  if(!record(run,['run_id','status','age_min','age_max','language','attempts','requested_at','completed_at','draft_id']) ||
      !validSettings(run) || !id(run.run_id) || !time(run.requested_at) ||
      typeof run.attempts!=='number' || !Number.isInteger(run.attempts) || run.attempts<0 || run.attempts>3 ||
      typeof run.status!=='string' || !Object.hasOwn(runLabels,run.status)) return false;
  return run.status==='completed' ? time(run.completed_at) && (run.draft_id===null || id(run.draft_id))
    : run.completed_at===null && run.draft_id===null;
}

export function agentBoard(input:unknown,owner:HubOrganization):AgentBoard|null {
  if(!record(input,['organization_id','provider_enabled','agents']) || input.organization_id!==owner ||
      typeof input.provider_enabled!=='boolean' || !Array.isArray(input.agents)) return null;
  const allowed = new Set(Object.keys(agentTopics).filter(key=>owner==='lefteria_fc_academy'||!key.startsWith('passing_')));
  if(input.agents.length!==allowed.size)return null;
  for(const entry of input.agents) {
    if(!record(entry,['agent','revision','enabled','age_min','age_max','language','runs']) || !validSettings(entry) ||
        typeof entry.agent!=='string' || !allowed.delete(entry.agent) || typeof entry.enabled!=='boolean' ||
        typeof entry.revision!=='number' || !Number.isSafeInteger(entry.revision) || entry.revision<0 ||
        !Array.isArray(entry.runs) || entry.runs.length>5 || !entry.runs.every(validRun)) return null;
  }
  return input as AgentBoard;
}

export const pendingRun = (agent:SchoolAgent):boolean =>
  agent.runs.some(run=>run.status==='pending'||run.status==='processing');

export function draftHref(owner:HubOrganization,run:AgentRun):string|null {
  return run.status==='completed' && id(run.draft_id)
    ? '/admin/playerx?organization_id='+owner+'&draft_id='+run.draft_id+'#hub-library' : null;
}
