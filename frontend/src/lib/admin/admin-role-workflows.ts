import type {WebAdminSession} from './controller.ts';
import {adminSectionsFor} from './module-catalog.ts';
import {hasAdminPermission,isAdminRole,type AdminRole} from './permissions.ts';
import {academySchoolSettingsHref,hubEditorialOrganizations} from './hub-workspace-access.ts';
import {workspaceDirectoryFor} from './workspace-directory.ts';

type AdminUser=WebAdminSession['user'];
export type AdminRoleAction={
  id:string;title:string;description:string;href:string;
  area:'academy'|'finance'|'operations'|'marketing'|'education'|'app'|'team';
};

// This is an affordance list, never an authorization grant. We intersect
// role-specific advice with the current server-issued module catalog and
// organization permissions. Planned modules and orphan routes are excluded.
const ACTIONS:Readonly<Record<string,Omit<AdminRoleAction,'href'>>>={
  registrations:{id:'registrations',title:'Αιτήσεις & κηδεμόνες',
    description:'Έλεγχος αιτήσεων, εκκρεμοτήτων και επαλήθευσης πριν από ένταξη.',
    area:'academy'},
  groups:{id:'groups',title:'Αθλητές & τμήματα',
    description:'Άνοιγμα επαληθευμένων ομάδων, συμμετοχών και αναθέσεων.',
    area:'academy'},
  published_fixtures:{id:'published_fixtures',title:'Αγώνες & αποτελέσματα',
    description:'Δες το πρόγραμμα και τα αποτελέσματα της πρώτης ομάδας.',area:'team'},
  schedule:{id:'schedule',title:'Προπονήσεις',
    description:'Ημερολόγιο και πλάνα προπόνησης ανά τμήμα.',area:'academy'},
  drills:{id:'drills',title:'Ασκήσεις',
    description:'Αναζήτηση στη βιβλιοθήκη ασκήσεων της Ακαδημίας.',area:'academy'},
  assigned_groups:{id:'assigned_groups',title:'Τα τμήματά μου',
    description:'Δες το πρόγραμμα και οργάνωσε την επόμενη προπόνηση.',
    area:'team'},
  territories:{id:'territories',title:'Πόλεις & γήπεδα',
    description:'Κοινά γήπεδα και αντίπαλοι ανά πόλη, ομάδες ανά τοποθεσία.',
    area:'team'},
  staff:{id:'staff',title:'Προπονητές & αναθέσεις',
    description:'Ορατοί προπονητές και αναθέσεις εντός των εξουσιοδοτημένων οργανισμών.',
    area:'team'},
  payabl:{id:'payabl',title:'Οικονομική επισκόπηση',
    description:'Δες τα παραστατικά και τις οικονομικές αναφορές του συλλόγου.',
    area:'finance'},
  registers:{id:'registers',title:'Το ταμείο μου',
    description:'Επίλεξε ταμείο για να ξεκινήσεις ή να συνεχίσεις τη βάρδια σου.',
    area:'finance'},
  communications:{id:'communications',title:'Επικοινωνία μελών',
    description:'Καταστάσεις επικοινωνίας και επιτρεπόμενες ανακοινώσεις.',
    area:'app'},
  announcements:{id:'announcements',title:'Ανακοινώσεις',
    description:'Διαχείριση εσωτερικών ανακοινώσεων ανά επιτρεπόμενο οργανισμό.',
    area:'app'},
  leads:{id:'leads',title:'Αιτήματα ενδιαφέροντος',
    description:'Επαληθευμένες επαφές και κατάσταση παρακολούθησης.',
    area:'marketing'},
  pages:{id:'pages',title:'Σελίδες ιστοσελίδας',
    description:'Επεξεργασία του περιεχομένου με τα υφιστάμενα εργαλεία δημοσίευσης.',
    area:'marketing'},
  news:{id:'news',title:'Άρθρα & νέα',
    description:'Επεξεργασία άρθρων και πρόχειρων, ανά εξουσιοδοτημένο οργανισμό.',
    area:'marketing'},
  hub_editorial:{id:'hub_editorial',title:'Σχολή Ποδοσφαίρου',
    description:'Μαθήματα, εκπαιδευτικό υλικό και εβδομαδιαία κουίζ.',
    area:'education'},
  sponsors:{id:'sponsors',title:'Χορηγοί',
    description:'Διαχείριση περιεχομένου και εγκεκριμένων συνεργασιών.',
    area:'marketing'},
  footvers:{id:'footvers',title:'Οικονομικά FootVers',description:'Στατιστικά, κινήσεις και τρόποι πληρωμής.',area:'finance'},
  users:{id:'users',title:'Χρήστες & δικαιώματα',
    description:'Διαχείριση λογαριασμών με τις προστασίες του Super Admin.',
    area:'operations'},
  onboarding:{id:'onboarding',title:'Οδηγός εργασιών',
    description:'Οδηγίες ασφαλούς πρόσβασης και βήματα πρώτης χρήσης.',
    area:'operations'},
  club:{id:'club',title:'Στοιχεία συλλόγου',
    description:'Ενημέρωση επαληθευμένων στοιχείων οργανισμού.',
    area:'operations'},
};

const BY_ROLE:Readonly<Record<string,readonly string[]>>={
  super_admin:['registrations','groups','schedule','drills','hub_editorial','payabl','territories','staff',
    'users','footvers','communications','announcements','leads','pages','news','registers','onboarding'],
  manager:['registrations','groups','schedule','drills','hub_editorial','territories','staff','communications',
    'announcements','leads','registers','onboarding'],
  footvers_manager:[],
  accountant:['payabl','onboarding'],
  cashier:['registers'],
  editor:['news','pages','hub_editorial','sponsors','club'],
  marketing:['leads','news','pages','sponsors'],
  coach:['assigned_groups','drills','onboarding'],
  matchday_editor:['published_fixtures','groups','announcements','onboarding']
};

export function adminRoleActions(user:AdminUser):AdminRoleAction[]{
  if(!isAdminRole(user.role)||user.role==='school_manager')return [];
  const permitted=new Map(adminSectionsFor(user).flatMap(section=>section.modules)
    .filter(module=>module.status==='live'&&module.href)
    .map(module=>[module.id,module.href!] as const));
  const haveAcademy=user.organizations.some(org=>org.id==='lefteria_fc_academy');
  const actions:AdminRoleAction[]=[];
  const links=new Set<string>();
  for(const id of BY_ROLE[user.role]??[]){
    const href=permitted.get(id),item=ACTIONS[id];
    if(!href||!item)continue;
    // Group CRM endpoints are currently restricted to Manager/Super Admin.
    // Assigned-group schedule is a distinct, server-authorized coach module.
    if(id==='groups'&&!['manager','super_admin'].includes(user.role))continue;
    // Distinguish an organization-wide roster lookup from exact group read.
    // Player CRM only exists for managers with Academy write scope.
    const target=id==='groups'&&haveAcademy&&hasAdminPermission(user.permissions,'academy:read')&&
      ['manager','super_admin'].includes(user.role)&&
      hasAdminPermission(user.permissions,'academy:write')
      ?'/admin/groups?organization_id=lefteria_fc_academy&view=players':href;
    const settingsOnly=id==='hub_editorial'&&!hubEditorialOrganizations(user).length;
    // Only a verified Academy registration page accepts the review-queue hint.
    const finalHref=settingsOnly?academySchoolSettingsHref:id==='registrations'?'/admin/academy-office?queue=action':
      id==='published_fixtures'?href+'?organization_id=lefteria_fc':target;
    if(links.has(finalHref))continue;
    links.add(finalHref);
    actions.push({...item,href:finalHref,description:settingsOnly?'Ρυθμίσεις και πρόγραμμα παράδοσης μαθημάτων.':item.description});
    if(actions.length>=6)break;
  }
  // An unassigned coach, marketing or matchday account gets no manufactured
  // privileges: the profile/access page remains available separately.
  return actions;
}

type DashboardTask = Pick<AdminRoleAction, 'id'|'title'|'description'|'href'>;

// A task can be a specific destination within an authorized module. Keep its
// anchor, owner and filters identical to the sidebar and command search.
const taskHints:Readonly<Record<string,readonly [string,string]>>={
  'site-finance':['Οικονομικά τοποθεσίας','Επίλεξε πόλη και τοποθεσία για να δεις τα οικονομικά της.'],
  'supplier-bills':['Τιμολόγια προμηθευτών','Βρες τα τιμολόγια και τα ποσά που εκκρεμούν.'],
  'supplier-payments':['Εξοφλήσεις','Δες τις πληρωμές προμηθευτών και τον ανεξάρτητο έλεγχο.'],
  vat:['ΦΠΑ προϊόντων','Δες τους συντελεστές ΦΠΑ και τις προτεινόμενες αλλαγές.'],
  'pos-install':['Εφαρμογή ταμείου','Άνοιξε την εφαρμογή POS για χρήση ή εγκατάσταση στη συσκευή.'],
  attendance:['Παρουσίες','Επίλεξε τμήμα και προπόνηση για να ανοίξεις το παρουσιολόγιο.'],
  'family-reports':['Αναφορές προς οικογένειες','Βρες τις αναφορές για τις οικογένειες των παικτών σου.'],
  'academy-methodology':['Μεθοδολογία','Δες τις οδηγίες προπόνησης της Ακαδημίας.'],
  campaigns:['Καμπάνιες','Οργάνωσε στόχους, κανάλια και προϋπολογισμό.'],
  media:['Βιβλιοθήκη εικόνων','Βρες φωτογραφίες για το περιεχόμενο της ιστοσελίδας.'],
  'fan-reels':['Επίσημα Reels','Δες τα σύντομα βίντεο του συλλόγου.']
};

const taskOrder:Partial<Record<AdminRole,readonly string[]>>={
  super_admin:['registrations','groups','schedule','drills','hub_editorial','payabl'],
  manager:['registrations','groups','schedule','drills','hub_editorial','site-finance'],
  coach:['assigned_groups','attendance','drills','family-reports','academy-methodology'],
  accountant:['payabl','supplier-bills','supplier-payments','vat'],
  cashier:['registers','pos-install'],
  editor:['news','pages','media','hub_editorial','sponsors','club'],
  marketing:['campaigns','news','media','fan-reels','pages','sponsors']
};

export function dashboardTasks(user:AdminUser,primary:readonly AdminRoleAction[]):DashboardTask[]{
  if(!isAdminRole(user.role)||user.role==='school_manager')return [];
  const links=workspaceDirectoryFor(user).flatMap(area=>area.links);
  if(!links.length)return [];
  const choices=new Map<string,DashboardTask>(primary.map(action=>[action.id,action]));
  // The generic groups URL defaults to the first grant. Use the same exact
  // destination as the sidebar, including the read-only fallback for each owner.
  if(choices.has('groups')){
    const byId=new Map(links.map(link=>[link.id,link]));
    const academy=byId.get('academy-players')??byId.get('academy');
    const firstTeam=byId.get('first-team-players')??byId.get('first-team');
    choices.delete('groups');
    for(const link of [academy,firstTeam]){
      if(!link)continue;
      const id=link===firstTeam&&academy?'first-team':'groups';
      const description=link.id.endsWith('-players')?'Άνοιξε τον κατάλογο παικτών.':'Δες τις ομάδες και τα μέλη τους.';
      choices.set(id,{id,title:link.name,description,href:link.href});
    }
    if(choices.has('territories')){
      const venues=byId.get(academy?'academy-venues':'first-team-venues');
      if(venues)choices.set('territories',{...ACTIONS.territories,title:venues.name,href:venues.href});
      else choices.delete('territories');
    }
  }
  // Keep the finance shortcut within the six places when both squads are available.
  const order=choices.has('first-team')
    ?['registrations','groups','first-team','schedule','drills',user.role==='manager'?'site-finance':'payabl']
    :taskOrder[user.role]??[];
  for(const link of links){
    const hint=taskHints[link.id];
    if(!hint||!order.includes(link.id))continue;
    if(link.id==='pos-install'&&!choices.has('registers'))continue;
    choices.set(link.id,{id:link.id,title:hint[0],description:hint[1],href:link.href});
  }
  const tasks:DashboardTask[]=[];
  for(const id of [...order,...choices.keys()]){
    const task=choices.get(id);
    if(!task||tasks.some(item=>item.href===task.href))continue;
    tasks.push(task);
    if(tasks.length===6)break;
  }
  return tasks;
}

export function adminRoleIntro(role:string):string{
  switch(role){
    case 'super_admin':return 'Διοίκηση · έλεγχος πρόσβασης και λειτουργιών σε εξουσιοδοτημένους οργανισμούς.';
    case 'manager':return 'Διαχείριση μόνο των εξουσιοδοτημένων ομάδων, πόλεων και τοποθεσιών σου.';
    case 'accountant':return 'Οικονομική εποπτεία, χωρίς αυτόματη άδεια είσπραξης ή αλλαγής τιμολογίου.';
    case 'footvers_manager':return 'Διαχείριση του FootVers μόνο για τον εξουσιοδοτημένο σύλλογο.';
    case 'cashier':return 'Πωλήσεις και βάρδιες μόνο στα επιτρεπόμενα ταμεία.';
    case 'editor':return 'Περιεχόμενο και αναθεωρήσεις μόνο στα διαθέσιμα εργαλεία.';
    case 'marketing':return 'Εξουσιοδοτημένα εργαλεία περιεχομένου, χωρίς πρόσβαση σε δεδομένα παιδιών.';
    case 'coach':return 'Οι αναθέσεις προπονητή ελέγχονται ξεχωριστά από τον λογαριασμό διαχειριστή.';
    case 'matchday_editor':return 'Εργαλεία αγώνων μόνο μετά από επαληθευμένη ανάθεση.';
    default:return 'Οι διαθέσιμες ενέργειες προκύπτουν από τα τρέχοντα δικαιώματά σου.';
  }
}
