import type {WorkspaceArea,WorkspaceLink} from './workspace-directory.ts';
import {canOpenZev,type ZevUser} from './zev-access.ts';

type Location=string|Pick<URL,'href'>;
export type WorkspaceCurrent='page'|'location'|undefined;

// The phone's voice bridge is restricted to /admin. Keep explicit dashboard
// views and bookmarks out of the microphone-enabled home.
export function adminLanding(user:ZevUser,url:Pick<URL,'pathname'|'search'|'hash'>):'zaevrox'|'account' {
  return canOpenZev(user) && /^\/admin\/?$/.test(url.pathname) && !url.search &&
    ['', '#overview-assistant', '#admin-main'].includes(url.hash) ? 'zaevrox' : 'account';
}

export function normalizeWorkspaceSearch(value:string):string {
  return value.normalize('NFD').replace(/\p{M}/gu,'').toLocaleLowerCase('el-GR')
    .replace(/ς/g,'σ').trim();
}

// Greeklish is a second spelling for visible Greek labels. Never index a URL,
// an internal ID, or a destination outside the caller's directory.
const letters:Readonly<Record<string,string>>={
  α:'a',β:'v',γ:'g',δ:'d',ε:'e',ζ:'z',η:'i',θ:'th',ι:'i',κ:'k',λ:'l',μ:'m',
  ν:'n',ξ:'ks',ο:'o',π:'p',ρ:'r',σ:'s',τ:'t',υ:'i',φ:'f',χ:'x',ψ:'ps',ω:'o'
};
function greeklishLabels(value:string) {
  return (value.match(/[α-ω]+/gu)??[]).map(word=>word.replace(/ου/g,'ou')
    .replace(/αι/g,'e').replace(/ει|οι/g,'i').replace(/[α-ω]/gu,c=>letters[c]??c)).join(' ');
}
function greeklishQuery(word:string) {
  if(!/^[a-z]{3,}$/u.test(word))return '';
  return word.replace(/ch/g,'x').replace(/ph/g,'f').replace(/w/g,'o')
    .replace(/ai/g,'e').replace(/ei|oi/g,'i').replace(/(?<!t)h|y/g,'i');
}

/** Local discovery over the already-authorized directory. No result grants access. */
export function searchWorkspaceDirectory(areas:readonly WorkspaceArea[],query:string):WorkspaceArea[] {
  const words=normalizeWorkspaceSearch(query).split(/\s+/u).filter(Boolean)
    .map(word=>({word,alternate:greeklishQuery(word)}));
  const aliases:Readonly<Record<string,string>>={crm:'CRM',football:'Ποδόσφαιρο',marketing:'Web website ιστοσελίδα προώθηση',education:'HUB Training Hub School εκπαίδευση μαθήματα',app:'App application επικοινωνία μελών',pos:'Shop κατάστημα',finance:'Finance'};
  const toolAliases:Readonly<Record<string,string>>={
    published_fixtures:'αγώνες πρόγραμμα αποτελέσματα παιχνίδια matches fixtures results',
    drills:'ασκήσεις άσκηση drills προπόνηση βιβλιοθήκη',
    schedule:'προπόνηση προπονήσεις πλάνα συνεδρίες ημερολόγιο sessions training plans schedule',
    assigned_groups:'τμήματα προπονήσεις πρόγραμμα πλάνα συνεδρίες ημερολόγιο sessions training plans schedule',
    hub_editorial:'βιβλιοθήκη εκπαίδευση μαθήματα ύλη training hub curriculum',
    'academy-players':'παίκτης αθλητές αθλητής','first-team-players':'παίκτης αθλητές αθλητής',
    'supplier-bills':'τιμολόγιο προμηθευτές έξοδα','academy-fees':'δίδακτρα χρέωση πληρωμή',
    announcements:'ανακοίνωση ανακοινώσεις',communications:'μηνύματα μήνυμα γονείς παίκτες ομάδες',registrations:'εγγραφή',
    attendance:'συμμετοχές παρουσίες',pos:'ταμείο',news:'άρθρα νέα',campaigns:'campaign προώθηση καμπάνιες',
    website_contact:'φόρμα αιτήματα επικοινωνία ιστοσελίδας',
    staff:'προπονητής προπονητές',users:'χρήστης λογαριασμοί'
  };
  return areas.map(area=>({...area,links:area.links.filter(link=>{
    const text=normalizeWorkspaceSearch(area.name+' '+link.name+' '+(aliases[area.id]??'')+' '+(toolAliases[link.id]??''));
    let latin:string|undefined;
    return words.every(({word,alternate})=>text.includes(word)||
      (!!alternate&&(latin??=greeklishLabels(text)).includes(alternate)));
  })})).filter(area=>area.links.length>0);
}

function parse(value:Location):URL {
  const url=new URL(typeof value==='string'?value:value.href,'https://workspace.invalid');
  if(url.pathname.length>1)url.pathname=url.pathname.replace(/\/+$/u,'');
  // Finance's canonical root and its Overview tab identify the same section.
  if(url.pathname==='/admin/finance'&&url.hash==='#finance-overview')url.hash='';
  return url;
}

function candidate(href:string,location:Location) {
  if(!href.startsWith('/admin')||href.startsWith('//'))return null;
  const target=parse(href),current=parse(location);
  if(target.pathname!=='/admin'&&!target.pathname.startsWith('/admin/'))return null;
  const samePath=target.pathname===current.pathname;
  if(!samePath&&(target.pathname==='/admin'||!current.pathname.startsWith(target.pathname+'/')))return null;
  for(const [key,value] of target.searchParams) {
    const values=current.searchParams.getAll(key);
    if(values.length!==1||values[0]!==value)return null;
  }
  if(target.hash&&target.hash!==current.hash)return null;
  const nestedRecord=['player_id','group_id','receipt_id'].some(key=>
    current.searchParams.has(key)&&!target.searchParams.has(key));
  const additionalSection=['view','tab'].some(key=>
    current.searchParams.has(key)&&!target.searchParams.has(key));
  const currentState:WorkspaceCurrent=samePath&&!nestedRecord&&!additionalSection&&target.hash===current.hash?'page':'location';
  const score=(samePath?1000:0)+target.pathname.length+(target.hash?100:0)+[...target.searchParams].length*10;
  return {score,currentState};
}

/** Most-specific authorized destination, including owner, tab and native fragment. */
export function currentWorkspaceDestination(areas:readonly WorkspaceArea[],location:Location):
  {area:WorkspaceArea;link:WorkspaceLink;current:WorkspaceCurrent}|null {
  let best:{area:WorkspaceArea;link:WorkspaceLink;current:WorkspaceCurrent;score:number}|null=null;
  for(const area of areas)for(const link of area.links) {
    const match=candidate(link.href,location);
    if(match&&(!best||match.score>best.score))best={area,link,current:match.currentState,score:match.score};
  }
  return best?{area:best.area,link:best.link,current:best.current}:null;
}

/** A parent may mark its location; only the most-specific destination is a page. */
export function workspaceLinkCurrent(href:string,location:Location,areas:readonly WorkspaceArea[]=[]):WorkspaceCurrent {
  const match=candidate(href,location);
  if(!match)return undefined;
  const best=currentWorkspaceDestination(areas,location);
  if(best) {
    const selected=candidate(best.link.href,location);
    if(selected&&selected.score>match.score)return 'location';
  }
  return match.currentState;
}

export function workspaceLinkReload(href:string):boolean {
  // Existing organization workspaces deliberately remount on owner changes.
  return /^\/admin\/(?:groups|territories)(?:\?|$)/u.test(href);
}
