import type {WebAdminSession} from './controller.ts';
import {hasAdminPermission} from './permissions.ts';

export const methodologyHref='/admin/academy/methodology';
export const methodologyVersion='ΛΕΥΤΕΡΙΑ v1';
export const methodologyAges=['U6','U8','U10','U12','U14','U16','U18'] as const;
export type MethodologyAge=typeof methodologyAges[number];
type PhaseMinutes=readonly [number,number,number];
export type CoachingMethod={age:MethodologyAge;method:string;source:string;duration:PhaseMinutes|null;drillBand:string;purpose:string;opening:string;practice:string;final:string;question:string;observe:string};
export const coachingMethods:readonly CoachingMethod[]=[
 {age:'U6',method:'Play–Practice–Play (PPP)',source:'FIFA 4–8 · προσαρμογή Ακαδημίας',duration:[20,15,25],drillBand:'u6-u8',
  purpose:'Χαρά, βασικός έλεγχος μπάλας, προσανατολισμός στον χώρο και εμπιστοσύνη.',
  opening:'2v2 ή 3v3 σε μικρό, ασφαλή χώρο. Ήπια ενεργοποίηση με μπάλα. Παρατηρούμε χωρίς συνεχείς οδηγίες.',
  practice:'Ένα απλό θέμα, σύντομη επίδειξη, πολλές δοκιμές και επιλογές. Μεγαλώνουμε τον χώρο ή μειώνουμε την πίεση αν χρειάζεται.',
  final:'Ελεύθερο μικρό παιχνίδι, όλοι συμμετέχουν και εναλλάσσονται. Λίγες διακοπές, ενθάρρυνση και νερό.',
  question:'Πού υπάρχει χώρος για να πας με την μπάλα;',observe:'Ελέγχει την μπάλα, δοκιμάζει λύσεις, απολαμβάνει τη συμμετοχή.'},
 {age:'U8',method:'Play–Practice–Play (PPP)',source:'FIFA 4–8 · προσαρμογή Ακαδημίας',duration:[15,20,25],drillBand:'u6-u8',
  purpose:'Ανακάλυψη, οδήγηση, υποδοχή, πάσα και τελείωμα με αυξανόμενη αυτονομία.',
  opening:'2v2, 3v3 ή κατάλληλο μικρό παιχνίδι. Προοδευτικός ρυθμός, μία ερώτηση παρατήρησης.',
  practice:'Σύνδεσε το πρόβλημα του παιχνιδιού με μία συγκεκριμένη δεξιότητα. Απλές ασκήσεις με μπάλα και ήπια πίεση μόνο όταν βοηθά.',
  final:'Ελεύθερο παιχνίδι με ίσο χρόνο συμμετοχής. Παρατήρησε την αυθόρμητη εφαρμογή αντί να επιβάλλεις κάθε απόφαση.',
  question:'Πότε σε βοηθά η μικρή επαφή και πότε η πάσα;',observe:'Αναγνωρίζει ελεύθερη διαδρομή και επιχειρεί ελεγχόμενη ενέργεια.'},
 {age:'U10',method:'Global–Analytical–Global (GAG)',source:'FIFA 8–12 · προσαρμογή Ακαδημίας',duration:[15,20,25],drillBand:'u9-u11',
  purpose:'Τεχνική ποιότητα, σάρωση, πρώτη επαφή, στήριξη και βασικές αποφάσεις.',
  opening:'Παιχνίδι 3v3 έως 5v5 ανάλογα με τους αριθμούς. Εντόπισε μία επαναλαμβανόμενη δυσκολία.',
  practice:'Απομόνωσε τη δεξιότητα αρχικά χωρίς ενεργό αντίπαλο, με πολλές ποιοτικές επαναλήψεις. Πρόσθεσε επιλογή και ήπια πίεση σταδιακά.',
  final:'Επιστροφή στο παιχνίδι. Έλεγξε αν η τεχνική μεταφέρεται αυθόρμητα σε πραγματική φάση.',
  question:'Τι είδες πριν από την υποδοχή και πώς άλλαξε η πρώτη επαφή;',observe:'Προετοιμάζει επόμενη ενέργεια και προσφέρει νέα γωνία πάσας.'},
 {age:'U12',method:'GAG + Progressive',source:'FIFA 8–12 και 12–15 · γέφυρα Ακαδημίας',duration:[15,30,25],drillBand:'u12-u14',
  purpose:'Σταθερή τεχνική υπό πίεση, αντίληψη χώρου, αριθμητικές σχέσεις, μετάβαση και συνεργασία.',
  opening:'Μικρό παιχνίδι με σχετικό ποδοσφαιρικό πρόβλημα. Παρατήρησε θέσεις, χρόνο και αποφάσεις.',
  practice:'Τεχνική βάση, έπειτα 1v1/2v1 ή συνεργασία, και εφαρμογή με μεγαλύτερη πίεση. Προχωράμε μόνο όταν υπάρχει κατανόηση.',
  final:'Παιχνίδι με φυσικούς κανόνες και κατάλληλο μέγεθος. Άφησε τους παίκτες να αποφασίσουν, μετά σύντομος αναστοχασμός.',
  question:'Πότε η διατήρηση είναι καλύτερη από την προώθηση;',observe:'Συνδέει πληροφορία, τεχνική και επιλογή· αντιδρά στην αλλαγή κατοχής.'},
 {age:'U14',method:'Progressive Methodology',source:'FIFA 12–15 · προσαρμογή Ακαδημίας',duration:null,drillBand:'u12-u14',
  purpose:'Ατομική και συλλογική τακτική, πίεση/κάλυψη, πλάτος/βάθος και δημιουργία πλεονεκτήματος.',
  opening:'Σχετική τεχνική ή αγωνιστική ενεργοποίηση με σαφή στόχο. Παρατήρησε την αρχική κατάσταση.',
  practice:'Από απλή τεχνική σε συνεργασία, αντίπαλο, αριθμητικές σχέσεις και φάση παιχνιδιού. Ρύθμισε πολυπλοκότητα και χώρο.',
  final:'Αγωνιστική εφαρμογή με ομαδική οργάνωση και σύντομη ανάλυση επιλεγμένων φάσεων.',
  question:'Ποια κίνηση χωρίς μπάλα αλλάζει την επόμενη επιλογή;',observe:'Διαβάζει τον αντίπαλο, συντονίζεται με συμπαίκτες και μεταφέρει τη λύση σε νέα συνθήκη.'},
 {age:'U16',method:'Advanced Progressive',source:'Επέκταση ΛΕΥΤΕΡΙΑ για μεγαλύτερες ηλικίες',duration:null,drillBand:'u15-u18',
  purpose:'Ρόλοι, αγωνιστικές αρχές, μεταβάσεις, ρυθμός και απόφαση υπό μεταβαλλόμενη πίεση.',
  opening:'Στοχευμένη ενεργοποίηση σε συνθήκη που σχετίζεται με τον αγωνιστικό στόχο.',
  practice:'Προοδευτική αύξηση πολυπλοκότητας, ρεαλιστικές επιλογές αντιπάλου, σύνδεση μονάδων και δεύτερη φάση.',
  final:'Αγωνιστικό περιβάλλον με προσαρμοσμένο φορτίο και αυτοαξιολόγηση. Η απόφαση αξιολογείται και ανεξάρτητα από το αποτέλεσμα.',
  question:'Πώς επηρεάζει η θέση σου τη μετάβαση της ομάδας;',observe:'Εξηγεί εναλλακτικές και προσαρμόζει ρυθμό, ρίσκο και ρόλο.'},
 {age:'U18',method:'Performance-oriented game-based',source:'Επέκταση ΛΕΥΤΕΡΙΑ για μεγαλύτερες ηλικίες',duration:null,drillBand:'u15-u18',
  purpose:'Αγωνιστική κατανόηση, διαχείριση φάσεων, ειδικές απαιτήσεις ρόλων και υπεύθυνη αυτονομία.',
  opening:'Προοδευτική, ασφαλής ενεργοποίηση συνδεδεμένη με το αγωνιστικό πρόβλημα και τις ανάγκες του γκρουπ.',
  practice:'Από ποιότητα εκτέλεσης σε πραγματικές τακτικές επιλογές, εναλλαγές ρόλων και σύνδεση φάσεων· διαχείριση επιβάρυνσης.',
  final:'Ρεαλιστική εφαρμογή, επιλογή ρυθμού και αναστοχασμός βάσει παρατήρησης ή εγκεκριμένου βίντεο.',
  question:'Ποια είναι η συνέπεια της επιλογής σου για την επόμενη φάση;',observe:'Αιτιολογεί αποφάσεις, συνεργάζεται και προσαρμόζει την απόδοσή του.'}
];

export const coachingPrinciples=[
 {title:'Χαρά',body:'Σχεδίασε παιχνίδι με νόημα και επιλογές. Μην τιμωρείς το λάθος.'},
 {title:'Ασφάλεια',body:'Έλεγξε γήπεδο, εξοπλισμό, αποστάσεις, καιρό και ετοιμότητα. Η ασφάλεια προηγείται του χρονομέτρου.'},
 {title:'Αποτελεσματικότητα',body:'Ένας σαφής μαθησιακός στόχος, σχετικές δραστηριότητες και παρατήρηση εφαρμογής.'},
 {title:'Συμπερίληψη',body:'Προσαρμόζουμε χώρο, κανόνες και επίπεδο πίεσης· κανείς δεν αποκλείεται λόγω ικανότητας.'},
 {title:'Μάθηση μέσω παιχνιδιού',body:'Δίνουμε πραγματικές επιλογές και σύντομες ερωτήσεις αντί για συνεχή εξωτερική καθοδήγηση.'},
 {title:'Ενεργή συμμετοχή',body:'Μικρές ομάδες, αρκετές μπάλες, σύντομες οδηγίες, ισότιμες αλλαγές και κατάλληλη ανάπαυση.'}
] as const;
const sourceRoot='https://www.fifatrainingcentre.com/en/practice/grassroots/grassroots-and-youth-football-essentials/grassroots-coaching-essentials/';
export const methodologySources=[
 {title:'FIFA · Play–Practice–Play (4–8)',path:'an-introduction-to-play-practice-play.php'},
 {title:'FIFA · Global–Analytical–Global (8–12)',path:'coaching-with-the-global-analytical-global-model.php'},
 {title:'FIFA · Progressive Methodology (12–15)',path:'introduction-to-the-progressive-methodology.php'},
 {title:'FIFA · General Principles 1–3',path:'jene-general-principles-1.php'},
 {title:'FIFA · General Principles 4–6',path:'jene-general-principles-2.php'}
].map(x=>({title:x.title,href:sourceRoot+x.path}));

type User=Pick<WebAdminSession['user'],'role'|'permissions'|'organizations'>;
export function canReadCoachingMethodology(user:User|null|undefined):boolean{
 if(!user?.organizations.some(o=>o.id==='lefteria_fc_academy'))return false;
 const has=(p:string)=>hasAdminPermission(user.permissions,p);
 return user.role==='coach'?has('training:read_assigned')||has('training:read'):
   ['super_admin','manager'].includes(user.role)&&(has('academy:read')||has('training:read'));
}
export function coachingMethod(age:unknown):CoachingMethod|undefined{return coachingMethods.find(x=>x.age===age)}
export function groupMethodologyAge(name:string):MethodologyAge|null{
 // A name only offers a suggestion. Ambiguous or unrecognized groups require a selection.
 const matches=[...new Set(name.toUpperCase().match(/(?<![A-Z0-9])U(?:6|8|10|12|14|16|18)(?![A-Z0-9])/g)??[])];
 return matches.length===1&&coachingMethod(matches[0])?matches[0] as MethodologyAge:null;
}
export function methodTheme(age:MethodologyAge):string{return methodologyVersion+' · '+age;}
export function selectedMethodology(themes:readonly string[]|undefined):MethodologyAge|null{
 const matches=methodologyAges.filter(age=>themes?.includes(methodTheme(age)));
 return matches.length===1?matches[0]:null;
}
export function applyMethodTheme(themes:readonly string[],age:MethodologyAge):string[]|null{
 const rest=themes.filter(theme=>!methodologyAges.some(a=>methodTheme(a)===theme));
 return rest.length<12?[...rest,methodTheme(age)]:null;
}
export function recommendedMinutes(age:MethodologyAge):number|null{
 const time=coachingMethod(age)?.duration;return time?time.reduce((a,b)=>a+b,0):null;
}
type SequenceRow={category:string;age_band:string;duration_minutes:number};
export function inspectMethodologySequence(age:MethodologyAge,planned:number,rows:readonly SequenceRow[]){
 const method=coachingMethod(age)!;
 const issues:string[]=[];
 if(!rows.length)return {matches:false,total:0,issues:['Προσθέστε ασκήσεις για έλεγχο της ροής.']};
 if(!Number.isSafeInteger(planned)||planned<1||rows.some(r=>!Number.isSafeInteger(r.duration_minutes)||r.duration_minutes<1)){
   return {matches:false,total:0,issues:['Ελέγξτε πρώτα τις διάρκειες.']};
 }
 const total=rows.reduce((n,r)=>n+r.duration_minutes,0);
 if(total!==planned)issues.push('Η σειρά δεν καλύπτει ακριβώς τον χρόνο της προπόνησης.');
 if(rows.some(r=>r.age_band!=='all'&&r.age_band!==method.drillBand))issues.push('Υπάρχουν ασκήσεις άλλης ηλικιακής ζώνης· ελέγξτε την καταλληλότητα.');
 if(method.duration){
   const [opening,practice,final]=method.duration,end=opening+practice+final;
   if(planned!==end)issues.push('Η προτεινόμενη συνολική διάρκεια για '+age+' είναι '+end+'′.');
   const boundaries=new Set([0]);let cursor=0;let openingGame=true,finalGame=true,practiceRows=0;
   for(const row of rows){
     const start=cursor;cursor+=row.duration_minutes;boundaries.add(cursor);
     if(start<opening&&cursor>0&&row.category!=='game')openingGame=false;
     if(start<end&&cursor>opening+practice&&row.category!=='game')finalGame=false;
     if(start>=opening&&cursor<=opening+practice)practiceRows++;
   }
   if(!boundaries.has(opening)||!openingGame)issues.push('Η έναρξη χρειάζεται '+opening+'′ παιχνιδιού με σαφές όριο φάσης.');
   if(!boundaries.has(opening+practice)||!practiceRows)issues.push('Οργανώστε το στοχευμένο μέρος σε '+practice+'′ και ξεχωριστές ασκήσεις.');
   if(!boundaries.has(opening+practice)||!finalGame||total!==end)issues.push('Το τελευταίο μέρος χρειάζεται '+final+'′ παιχνιδιού εφαρμογής.');
 }else if(rows.at(-1)?.category!=='game')issues.push('Προβλέψτε αγωνιστική εφαρμογή στο τέλος.');
 return {matches:issues.length===0,total,issues};
}
