import type {WebAdminSession} from './controller.ts';
import {adminSectionsFor} from './module-catalog.ts';
import {hasAdminPermission} from './permissions.ts';
import {canOpenZev} from './zev-access.ts';
import {footballNavigationFor} from './football-navigation.ts';
import {canReadCoachingMethodology,methodologyHref} from './coaching-methodology.ts';
import {academyArchiveHref,canOpenAcademyArchive} from './crm-archive-navigation.ts';
import {academySchoolSettingsHref,grantedHubOrganizations,hubEditorialOrganizations,hubOrganizationHint,schoolManagementOrganizations} from './hub-workspace-access.ts';
type User=WebAdminSession['user'];
export type WorkspaceLink={id:string;name:string;href:string};
export type WorkspaceArea={id:string;name:string;links:WorkspaceLink[]};
type Link=WorkspaceLink;
type Area=WorkspaceArea;
export function workspaceDirectoryFor(user:User,hubQuery?:Pick<URLSearchParams,'getAll'>):Area[]{
  if(user.role==='school_manager'){
    const owners=hubEditorialOrganizations(user);
    if(!owners.length)return [];
    const scope=hubQuery?hubOrganizationHint(hubQuery,owners):null;
    const suffix=scope?'?organization_id='+scope:'';
    return [{id:'education',name:'PlayerX',links:[
      {id:'hub_editorial',name:'Εκπαιδευτικό υλικό',href:'/admin/playerx'+suffix},
      {id:'hub-quizzes',name:'Κουίζ',href:'/admin/hub/player-quizzes'+suffix},
      ...(schoolManagementOrganizations(user).length?[{id:'school-settings',name:'Ρυθμίσεις σχολής',href:academySchoolSettingsHref}]:[])
    ]}];
  }
  if(user.role==='footvers_manager')return [];
  const catalog=adminSectionsFor(user);
  const links=new Map(catalog.flatMap(s=>s.modules).filter(m=>m.status==='live'&&m.href).map(m=>[m.id,m]));
  const has=(p:string)=>hasAdminPermission(user.permissions,p);
  const academy=user.organizations.some(o=>o.id==='lefteria_fc_academy');
  const football=footballNavigationFor(user);
  const admin=user.role==='super_admin';
  const manager=user.role==='manager'||admin;
  const finance=links.has('payabl');
  const shop=links.has('registers')||links.has('products');
  const areas:Area[]=[];
  const section=(id:string,name:string,entries:(Link|null)[])=>{
    const visible=entries.filter((l):l is Link=>l!==null);
    if(visible.length)areas.push({id,name,links:visible});
  };
  const entry=(id:string,name?:string,href?:string):Link|null=>{
    const module=links.get(id);return module&&module.href?{id,name:name??module.name,href:href??module.href}:null;
  };
  const custom=(allowed:boolean,id:string,name:string,href:string):Link|null=>allowed?{id,name,href}:null;
  section('crm','Παίκτες & εγγραφές',[
    custom(football.academyGroups&&has('academy:write'),'academy-players','Παίκτες Ακαδημίας','/admin/groups?organization_id=lefteria_fc_academy&view=players'),
    custom(football.firstTeamGroups&&admin&&has('teams:write'),'first-team-players','Παίκτες Πρώτης Ομάδας','/admin/groups?organization_id=lefteria_fc&view=players'),
    entry('registrations'),
    custom(football.academyGroups&&canOpenAcademyArchive(user,'lefteria_fc_academy'),'archive','Αρχείο & επανενεργοποίηση αθλητών',academyArchiveHref)
  ]);
  section('football','Ομάδες & Ακαδημία',[
    custom(football.firstTeamGroups,'first-team','Πρώτη ομάδα','/admin/groups?organization_id=lefteria_fc'),
    custom(football.academyGroups,'academy','Τμήματα Ακαδημίας','/admin/groups?organization_id=lefteria_fc_academy'),
    custom(football.firstTeamGroups,'first-team-venues','Αντίπαλοι & γήπεδα πρώτης ομάδας','/admin/territories?organization_id=lefteria_fc'),
    custom(football.academyGroups,'academy-venues','Πόλεις, τοποθεσίες & γήπεδα','/admin/territories?organization_id=lefteria_fc_academy'),
    entry('published_fixtures',undefined,'/admin/matches?organization_id=lefteria_fc'),
    entry('trials'),entry('schedule'),entry('assigned_groups'),custom(football.academyCoachTools&&has('attendance:read_assigned'),'attendance','Παρουσίες τμημάτων','/admin/attendance'),entry('drills'),
    custom(canReadCoachingMethodology(user),'academy-methodology','Προπονητική μεθοδολογία',methodologyHref)
  ]);
  section('finance','Οικονομικά',[
    custom(finance,'finance-overview','Οικονομική επισκόπηση','/admin/finance#finance-overview'),
    custom(finance&&admin&&academy,'academy-fees','Χρεώσεις, PDF & πληρωμές αθλητών','/admin/finance?organization_id=lefteria_fc_academy#academy-fees'),
    custom(finance,'supplier-bills','Τιμολόγια προμηθευτών','/admin/finance#finance-supplier-bills'),
    custom(finance,'supplier-payments','Εξοφλήσεις & ανεξάρτητος έλεγχος','/admin/finance#finance-supplier-payments'),
    custom(finance,'vat','ΦΠΑ προϊόντων','/admin/settings/pos-vat'),
    custom(finance&&admin,'provider','Payabl · sandbox','/admin/finance#finance-provider'),
    entry('footvers'),
    custom(football.academyGroups&&user.role==='manager'&&has('finance:read'),'site-finance','Οικονομικά τοποθεσίας','/admin/territories?organization_id=lefteria_fc_academy&tab=finance')
  ]);
  section('pos','POS & Κατάστημα',[
    custom(shop,'pos',user.role==='cashier'?'Το ταμείο μου':'POS','/admin/pos'),
    custom(shop&&(admin||user.role==='cashier'),'pos-install','Εγκατάσταση εφαρμογής POS','/admin/pos/terminal'),
    custom(shop&&manager,'pos-catalog','Κατηγορίες & προϊόντα','/admin/pos#pos-products-heading'),
    custom(shop&&manager&&has('shop:read')&&has('shop:write')&&user.organizations.some(o=>o.id==='lefteria_fc'||o.id==='lefteria_fc_academy'),
      'shop-images','Εικόνες ηλεκτρονικού καταστήματος','/admin/shop-images'),
    custom(links.has('orders'),'pos-sites','Σημεία πώλησης & ταμεία',
      admin?'/admin/pos#pos-sites':'/admin/pos?organization_id=lefteria_fc_academy#pos-sites'),
    custom(shop&&manager&&has('shop:write'),'pos-shifts','Βάρδιες ταμείων','/admin/pos#pos-shifts'),
    custom(shop&&admin,'pos-stock','Απόθεμα ανά τοποθεσία','/admin/pos#pos-stock')
  ]);
  section('marketing','Marketing',[entry('pages'),entry('news'),
    custom(links.has('news'),'fan-reels','Επίσημα Reels','/admin/fan-reels'),entry('media'),entry('sponsors'),
    entry('campaigns'),entry('leads'),entry('referrals'),entry('website_contact')]);
  // The School rail and search follow the current School page only. Settings
  // always target the Academy, even when the editor is viewing the first team.
  const editorial=hubEditorialOrganizations(user).length>0;
  const owner=hubQuery?hubOrganizationHint(hubQuery,grantedHubOrganizations(user)):null;
  const scope=owner?'?organization_id='+owner:'';
  section('education','Σχολή Ποδοσφαίρου',[
    editorial?entry('hub_editorial','Εκπαιδευτικό υλικό','/admin/hub'+scope):null,
    custom(schoolManagementOrganizations(user).length>0,'school-settings','Ρυθμίσεις σχολής & παράδοσης μαθημάτων',academySchoolSettingsHref),
    custom(editorial,'hub-quizzes','Εβδομαδιαία κουίζ ποδοσφαίρου','/admin/hub/player-quizzes'+scope),
    entry('hub_subscriptions','Συνδρομές φιλάθλων','/admin/hub/subscriptions'+scope)]);
  section('app','Εφαρμογή & Επικοινωνία',[entry('communications'),entry('announcements'),entry('polls'),
    custom(user.role==='coach'&&has('messages:write_assigned')&&user.organizations.some(org=>org.id==='lefteria_fc'||org.id==='lefteria_fc_academy'),
      'family-reports','Αναφορές προς οικογένειες','/admin/family-reports')]);
  section('management','Διοίκηση συλλόγου',[custom(canOpenZev(user),'zev','ZÆVROX (ZEV) · Κεντρική νοημοσύνη','/admin/zev'),entry('staff'),entry('users'),entry('club'),
    custom(admin&&user.organizations.length>0,'providers','SMS / OTP & πάροχοι','/admin/settings/providers'),entry('onboarding')]);
  const order=['crm','football','marketing','education','app','finance','pos','management'];
  return areas.sort((left,right)=>order.indexOf(left.id)-order.indexOf(right.id));
}
