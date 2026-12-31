/** Entry affordance only. Existing APIs must still check every live session and record scope. */
export type ZevUser = {role:string;permissions:readonly string[];organizations:readonly {id:string}[]};

export function canOpenZev(user:ZevUser|null|undefined):boolean {
  return !!user && user.role==='super_admin' && user.permissions.includes('*:*') &&
    ['lefteria_fc','lefteria_fc_academy'].every(id=>user.organizations.some(org=>org.id===id));
}

export const zevProjects = [
  {id:'club',name:'ΛΕΥΤΕΡΙΑ FC OS',description:'Ομάδες, ημερολόγιο, οικογένειες και οικονομικά.',
    links:[{label:'Πρόγραμμα',href:'/admin/schedule'},{label:'Αγώνες',href:'/admin/matches?organization_id=lefteria_fc'},
      {label:'Χρεώσεις αθλητών',href:'/admin/finance?organization_id=lefteria_fc_academy#academy-fees'},
      {label:'Επικοινωνία',href:'/admin/communications'}]},
  {id:'playerx',name:'PlayerX',description:'Μαθήματα, εκπαιδευτικά προσχέδια AI και πρόοδος.',
    links:[{label:'Διαχείριση σχολής',href:'/admin/playerx?organization_id=lefteria_fc_academy'},
      {label:'Εβδομαδιαία κουίζ',href:'/admin/playerx/quizzes?organization_id=lefteria_fc_academy'},
      {label:'Συνδρομές',href:'/admin/hub/subscriptions?organization_id=lefteria_fc_academy'}]},
  {id:'footvers',name:'FootVers',description:'Μέλη, περιεχόμενο, ασφάλεια και εμπορική διαχείριση.',
    links:[{label:'Πίνακας FootVers',href:'/footvers-admin'},
      {label:'Ρυθμίσεις λειτουργιών',href:'/footvers-admin?section=settings'},
      {label:'Στατιστικά και πληρωμές',href:'/admin/footvers'}]}
] as const;

export const footVersFeatureKeys = ['registration','posts','stories','messages','paid_listings','ads',
  'meetups','presence','alerts'] as const;

export function enabledFootVersFeatures(value:unknown):number|null {
  if(!value||typeof value!=='object'||Array.isArray(value))return null;
  const row=value as Record<string,unknown>;
  if(typeof row.revision!=='number'||!Number.isSafeInteger(row.revision)||row.revision<1 ||
    !footVersFeatureKeys.every(key=>typeof row[key]==='boolean'))return null;
  return footVersFeatureKeys.filter(key=>row[key]===true).length;
}

export type ZevProbe = 'checking'|'verified'|'unavailable'|'unknown';
/** A failed request never proves a service outage. Only the documented 503 does. */
export function projectProbe(status:number,valid:boolean):ZevProbe {
  return status===200&&valid?'verified':status===503?'unavailable':'unknown';
}
