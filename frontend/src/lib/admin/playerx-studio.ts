import type {components} from '../api/schema';
import {isPosition,type Position} from '../playerx/studio-positions.ts';

type S=components['schemas'];
export type Point={x:number;y:number};
export type Question={prompt:string;correct_index:number;choices:string[];explanation:string};
type Pack={unit:number;topic:string;age_min:number;age_max:number;lesson:string;questions:Question[]};
export type Material={title:string;objective:string;size:number;controlled:number;owner:number;players:Point[];pack:Pack|null};
export type Slot=Omit<S['StudioSlot'],'position'|'material'|'version'>&{position:Position;material:Material|null;version:number};
export type Board=Omit<S['StudioBoard'],'items'>&{items:Slot[]};
export const formats=[5,7,9,11];
export const dims:Record<number,number[]>={5:[40,20,1,2],7:[45,40,2,3],9:[60,40,3,3],11:[105,65,4,3]};
export const topics:Record<string,string>={decision_making:'Λήψη αποφάσεων',passing:'Πάσα',defending:'Άμυνα',
  attacking:'Επίθεση',positioning:'Τοποθέτηση',transition:'Μετάβαση',movement:'Κίνηση',teamwork:'Συνεργασία',goalkeeping:'Τερματοφύλακας'};
export const labels:Record<string,string>={draft:'Πρόχειρο',queued:'Σε αναμονή',working:'Γράφει το AI',failed:'Χρειάζεται έλεγχο',
  submitted:'Για έγκριση',approved:'Εγκεκριμένο',published:'Δημοσιευμένο',withdrawn:'Αποσύρθηκε'};
export const emptyQuestion=():Question=>({prompt:'',choices:['','','',''],correct_index:0,explanation:''});
export const blankPack=():Pack=>({unit:1,age_min:6,age_max:12,topic:'decision_making',lesson:'',questions:Array.from({length:3},emptyQuestion)});
export const shirt=(i:number,n:number)=>(i<n?'Ομάδα ':'Αντίπαλος ')+(i%n+1);
export function seats(role:Position,n:number){
  const [,,d,m]=dims[n];
  return Array.from({length:n},(_,i)=>i).filter(i=>role==='goalkeeper'?i===0:
    role==='defender'||role==='fullback'?i>0&&i<=d:role==='midfielder'?i>d&&i<=d+m:i>d+m);
}
export function arrange(role:Position,n:number):Material {
  const [,,d,m]=dims[n],players:Point[]=[];
  for(const away of [false,true]){
    players.push({x:away?96:4,y:50});
    [d,m,n-d-m-1].forEach((amount,row)=>{
      for(let j=1;j<=amount;j++)players.push({x:(away?[82,57,33]:[22,45,69])[row],y:Math.round(100*j/(amount+1))});
    });
  }
  const eligible=seats(role,n),controlled=role==='fullback'||role==='striker'?eligible[eligible.length-1]:eligible[0];
  return {title:'',objective:'',size:n,players,controlled,owner:controlled,pack:null};
}
export function move(m:Material,i:number,x:number,y:number){
  const clamp=(v:number,lo:number,hi:number)=>Math.min(hi,Math.max(lo,Math.round(v)));
  const keeper=i%m.size===0;
  m.players[i]={x:keeper?(i===0?4:96):clamp(x,4,96),y:keeper?clamp(y,45,55):clamp(y,4,96)};
}
const integer=(v:unknown,lo:number,hi:number)=>typeof v==='number'&&Number.isSafeInteger(v)&&v>=lo&&v<=hi;
const text=(v:unknown,min:number,max:number)=>typeof v==='string'&&v.trim()===v&&v.length>=min&&v.length<=max&&!/[<>\p{Cc}\p{Cf}\p{Zl}\p{Zp}]/u.test(v);
const keys=(v:string[])=>new Set(v.map(s=>s.trim().normalize().replace(/\s+/gu,' ').toUpperCase())).size;
export function problem(m:Material,role:Position){
  if(!formats.includes(m.size)||!seats(role,m.size).includes(m.controlled)||!integer(m.owner,0,2*m.size-1)||
    !Array.isArray(m.players)||m.players.length!==2*m.size)return 'Ελέγξτε τη διάταξη των ομάδων.';
  const [len,wid]=dims[m.size];
  for(const [i,p] of m.players.entries()){
    if(!p||!integer(p.x,4,96)||!integer(p.y,4,96)||i%m.size===0&&(p.x!==(i===0?4:96)||!integer(p.y,45,55)))
      return 'Ελέγξτε τις θέσεις των παικτών.';
    for(let j=0;j<i;j++){
      const q=m.players[j];
      if(((p.x-q.x)*len)**2+((p.y-q.y)*wid)**2<10000)
        return 'Αφήστε τουλάχιστον ένα μέτρο ανάμεσα στους παίκτες «'+shirt(j,m.size)+'» και «'+shirt(i,m.size)+'».';
    }
  }
  if(!text(m.title,5,96)||!text(m.objective,5,240))return 'Γράψτε τίτλο και στόχο με τουλάχιστον 5 χαρακτήρες, σε μία γραμμή.';
  const p=m.pack;
  if(p){
    if(!integer(p.unit,1,520)||!integer(p.age_min,6,18)||!integer(p.age_max,p.age_min,18)||!Object.hasOwn(topics,p.topic))
      return 'Ελέγξτε την ενότητα, το θέμα και τις ηλικίες.';
    if(!text(p.lesson,80,6000))return 'Γράψτε το μάθημα σε μία παράγραφο από 80 έως 6.000 χαρακτήρες.';
    if(!Array.isArray(p.questions)||!integer(p.questions.length,3,20))return 'Χρειάζονται 3 έως 20 ερωτήσεις.';
    for(const [idx,q] of p.questions.entries()){
      if(!q||!text(q.prompt,10,500)||!integer(q.correct_index,0,3)||!text(q.explanation,1,500)||
        !Array.isArray(q.choices)||q.choices.length!==4||!q.choices.every(c=>text(c,1,500))||keys(q.choices)!==4)
        return 'Ερώτηση '+(idx+1)+' · Γράψτε ερώτηση τουλάχιστον 10 χαρακτήρων, τέσσερις διαφορετικές απαντήσεις και εξήγηση.';
    }
    if(keys(p.questions.map(q=>q.prompt))!==p.questions.length)return 'Οι ερωτήσεις πρέπει να είναι διαφορετικές.';
  }
  return '';
}
export function board(value:S['StudioBoard']|undefined,owner:string,date:string|null):Board {
  if(!value||value.organization_id!==owner||value.week_start!==(date??value.current_week)||!Array.isArray(value.items)||
    [value.week_start,value.current_week].some(d=>!/^\d{4}-\d\d-\d\d$/.test(d)||new Date(d).getUTCDay()!==1||new Date(d).toISOString().slice(0,10)!==d)||
    !integer(value.added,0,24)||!integer(value.remaining,0,32)||typeof value.agent_enabled!=='boolean'||typeof value.ai_enabled!=='boolean'||
    value.items.length>6||new Set(value.items.map(s=>s.position)).size!==value.items.length||
    value.items.some(s=>!isPosition(s.position)||!Object.hasOwn(labels,s.status)||!integer(s.version,1,2147483647)||
      typeof s.can_approve!=='boolean'||typeof s.available!=='boolean'||s.can_approve&&s.status!=='submitted'||
      s.available&&s.status!=='published'||(s.material?!!problem(s.material as Material,s.position):!['queued','working','failed','withdrawn'].includes(s.status))))
    throw new Error('Invalid weekly plan');
  return value as Board;
}

