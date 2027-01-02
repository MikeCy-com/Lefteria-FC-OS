import type {Knowledge} from './zev-brain.ts';
import type {ResearchTopic} from './zev-research.ts';
import {webIntent} from './zev-web.ts';
import {creationIntent,type Format} from './zev-creations.ts';
import {playerLookupRequest} from './zev-player-lookup.ts';

export type Connection='capabilities'|'check'|'improve'|'engineering'|'research'|'web'|'internet'|'creations'|'memory'|'teach'|'health'|'assign'|'report'|'hello'|'player'|'platform'|'evolution'|'sites';
export type Request={kind:Connection;el:boolean;note?:string;topic?:ResearchTopic;query?:string;format?:Format;
  lookup?:NonNullable<ReturnType<typeof playerLookupRequest>>};
const clean=(s:string)=>s.normalize('NFD').replace(/\p{M}/gu,'').toLowerCase().replace(/ς/g,'σ')
  .replace(/[^\p{L}\d]+/gu,' ').trim();
const topicOf=(q:string):ResearchTopic|undefined=>{
  if(/goalkeep|τερματοφυλακ/.test(q))return 'goalkeeping';
  if(/decisions?|decision making|αποφασε|αποφασ/.test(q))return 'decision_making';
  if(/injur|τραυματισ/.test(q))return 'injury_prevention';
  if(/motiv|confidence|κινητρ|αυτοπεποιθησ/.test(q))return 'motivation';
  if(/youth|academy|προπον|ακαδημ|παιδικ/.test(q))return 'youth_training';
};

// Routes describe intent only. No generated answer or stored note ever enters this function.
export function connectedRequest(input:string,last?:Connection):Request|null{
  const el=/\p{Script=Greek}/u.test(input);
  // Catreen is the conversational identity of the same tools. Strip only a
  // leading address, never a name embedded in a task, note or search query.
  input=input.trim().replace(/^(?:(?:hey|ok)\s+)?(?:catreen|κατρ[ιίηή]ν)[\s,:]+/iu,'');
  const q=clean(input).replace(/^(?:hey |ok )?(?:zev|ζεβ|ζευ|ζεφ) /,'');
  const lookup=playerLookupRequest(input);
  if(lookup)return {kind:'player',el,lookup};
  // Connectivity and self-improvement requests inspect the OS. They must
  // never turn private instructions into a prefilled public query.
  if(/^(?:(?:please|can you|could you) )?(?:(?:connect(?: yourself)? to|access|check|enable|use|turn on|do you have access to|are you connected to) (?:the )?(?:internet|web)|are you online|(?:internet|web) (?:access|connection|status)|(?:start|check) (?:your )?(?:continuous|automatic) research)(?: |$)/.test(q)||
     /^(?:(?:please|can you) )?(?:improve|evolve|upgrade|teach) (?:yourself|your self).*(?:internet|online|web)/.test(q)||
     /^(?:συνδεσου στο|εισαι συνδεδεμενοσ στο|εχεισ προσβαση στο|ενεργοποιησε το|ελεγξε το) (?:διαδικτυο|ιντερνετ)(?: |$)/.test(q)||
     /^(?:ελεγχοσ συνδεσησ|κατασταση ερευνασ|εισαι online)$/.test(q))return {kind:'internet',el};
  const query=webIntent(input);
  if(query!==null)return {kind:'web',el,query};
  if(/^(?:what (?:have you|did you) (?:create|build|make|produce|created|built|made|produced)(?: today)?|show (?:me )?(?:your )?creations|τι (?:εφτιαξεσ|δημιουργησεσ)(?: σημερα)?|δειξε (?:μου )?τισ δημιουργιεσ σου)$/.test(q))return {kind:'creations',el};
  const creation=creationIntent(input);
  if(creation)return {kind:'web',el,...creation};
  if(/^(?:hey|hi|hello|hello zev|hello catreen|γεια|γεια σου|γεια σου κατριν|γεια σου κατρην|καλημερα|καλησπερα)$/.test(q))return {kind:'hello',el};
  const assignment=input.trim().match(/^(?:(?:hey |ok )?(?:zev|ζεβ|ζευ|ζεφ)[ ,:]+)?(?:assign (?:you )?(?:a )?task|new task|your task|remind me|add (?:a )?task|νέα εργασία|νέα ανάθεση|σου αναθέτω|θύμισέ μου|υπενθύμισέ μου)[: ,]+(.+)$/iu);
  if(assignment)return {kind:'assign',el,note:assignment[1].trim()};
  if(/task report|(?:my|your|pending|assigned|open) tasks|report (?:on |my )?tasks|αναφορα εργασιων|αναθεσεισ|εργασιεσ (?:μου|σου)|τι σου ανεθεσα/.test(q))return {kind:'report',el};
  if(last==='research'&&topicOf(q)&&q.length<60)return {kind:'research',el,topic:topicOf(q)};
  const teach=input.trim().match(/^(?:(?:hey |ok )?(?:zev|ζεβ|ζευ|ζεφ)[ ,:]+)?(?:please )?(?:remember (?:that |this[: ,]+)?|learn that |save (?:a |this )?note[: ,]+|να θυμάσαι |θυμήσου |μάθε ότι |αποθήκευσε σημείωση[: ,]+)(.+)$/iu);
  if(teach&&(!/^(?:me|what|when|who|how|where|why|our|the|my|τι|ποιοσ|ποτε|που) /.test(clean(teach[1])) ||
      /remember that |μάθε ότι |να θυμάσαι |note[: ,]|σημείωση/iu.test(input))){
    return {kind:'teach',el,note:teach[1].trim()};
  }
  // Answer capability questions from authenticated measurements. A model
  // cannot know what is configured, running or deployed on this installation.
  if(/\b(?:vpn|vps)\b/.test(q)&&/access|control|connect|server|work|check|status|προσβαση|ελεγ|συνδε/.test(q))
    return {kind:'platform',el};
  if(/^(?:(?:please|can you|could you) )?(?:check|show|monitor|improve|optimi[sz]e|audit|review|what is the status of|ελεγξε|βελτιωσε|δειξε|παρακολουθησε) /.test(q)&&
      /(?:three|3|all) (?:projects|products|sites)|player ?x.*foot ?vers|foot ?vers.*player ?x|seo|system speed|site speed|site performance|marketing strateg|ιστοσελιδ|τρια εργα|3 εργα/.test(q))
    return {kind:'sites',el};
  if(/(?:have you|did you|are you|what have you|what did you|εχεισ|εκανεσ|τι εχεισ|τι εκανεσ)/.test(q)&&
      /(?:\b(?:code|backend|evolv\w*|self improvement)\b|εξελι|κωδικ)/.test(q)&&
      /inspect|check|improv|fix|evolv|change|updat|repair|ελεγ|βελτι|διορθ|εξελι/.test(q))return {kind:'evolution',el};
  if(/who are you|ποιοσ εισαι|what (?:else )?can you do|what you can do|your capabilities|what are your (?:skills|capabilities|abilities)|what do you do|how can you help|τι (?:αλλο )?μπορεισ να κανεισ|τι δυνατοτητεσ|πωσ μπορεισ να (?:με )?βοηθησεισ|^help$|^βοηθεια$/.test(q))return {kind:'capabilities',el};
  if(/(?:git ?hub|pull request|continuous integration|ελεγχοσ pr|ελεγξε τα pr|open prs|failed checks)/.test(q))return {kind:'engineering',el};
  if(/(?:research|search online|look up online|learn online|learn from (?:the )?(?:internet|web)|pubmed|europe pmc|μελετεσ|ερευν|ψαξε στο διαδικτυο|μαθε απο το διαδικτυο)/.test(q))return {kind:'research',el,topic:topicOf(q)};
  if(/what (?:do you (?:know|remember)|have you (?:learnt|learned))|recall|your memory|my notes|knowledge library|can you learn|τι (?:θυμασαι|ξερεισ|εμαθεσ|γνωριζεισ)|μνημη σου|μπορεισ να μαθεισ|σημειωσεισ/.test(q)){
    const query=q.split(/ (?:about|regarding|για|σχετικα με) /)[1]?.slice(0,80);
    return {kind:'memory',el,query};
  }
  if(/system health|server status|check (?:the |your )?(?:server|api|services)|κατασταση συστηματοσ|υγεια συστηματοσ|ελεγξε τον διακομιστη/.test(q))return {kind:'health',el};
  const source=/back ?end|source code|you(?:r)? (?:own )?code|yourself|own software|κωδικ|μπακ εντ|εαυτο σου|self check|self audit/.test(q);
  const follow=last==='check'||last==='improve'||last==='engineering'||last==='evolution';
  if(/(?:prepare|create|make|save) (?:an? )?(?:engineering|improvement|repair) plan|σχεδιο βελτιωσησ/.test(q))return {kind:'improve',el};
  if((source||follow||/self improvement|self repair/.test(q))&&/fix|change|improv|evolve|upgrade|repair|proposal|patch|διορθ|βελτι|αλλαξε|εξελι|προτειν/.test(q))return {kind:'improve',el};
  if(source&&(!/yourself|εαυτο σου/.test(q)||/check|audit|ελεγ/.test(q))||follow&&/^(?:check it|run it|do it|ελεγξε το|κανε το)$/.test(q))return {kind:'check',el};
  return null;
}

export function relevantNote(notes:Knowledge[],question:string,today:string,explicit=false){
  const words=new Set(clean(question).split(' ').filter(x=>x.length>2&&!/^(what|the|are|how|who|does|και|στο|στη|την|του|των|ειναι|ποιο|για|που|μια|μασ|σου)$/.test(x)));
  return notes.filter(n=>n.state==='reviewed'&&(!n.expires_on||n.expires_on>=today))
    .map(note=>({note,score:new Set(clean(note.title+' '+note.body).split(' ').filter(x=>words.has(x))).size}))
    .filter(x=>explicit?(!question||x.score>0):x.score>=2)
    .sort((a,b)=>b.score-a.score)[0]?.note;
}
