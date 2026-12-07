export type MatchdayWindow={match_id:string;finished_at:string;closes_at:string};
export type MatchdayCandidate={id:string;name:string;number:number|null};
export type MatchdayScore={home_score:number;away_score:number};
type ProposedScore={home_score?:number|null;away_score?:number|null};
export type MatchdayReport=ProposedScore&{id:string;request_id:string;player_id:string;minutes_played:number;goals:number;assists:number;status:'pending'|'approved'|'rejected'};
export type Matchday={approved_score?:MatchdayScore|null;match_id:string;organization_id:string;closes_at:string;open:boolean;duration_minutes:number;
  own_player_ids:string[];candidates:MatchdayCandidate[];reports:MatchdayReport[];my_vote_player_id:string|null;winners:{player_id:string;votes:number}[]};
export type MatchdayCommand=ProposedScore&{action:'vote'|'submit';player_id:string;request_id:string|null;minutes_played:number|null;goals:number|null;assists:number|null};
const rec=(v:unknown):v is Record<string,unknown>=>!!v&&typeof v==='object'&&!Array.isArray(v);
const id=(v:unknown):v is string=>typeof v==='string'&&v.length>0&&v.length<=128&&v===v.trim()&&!/[\x00-\x1f\x7f]/.test(v);
const number=(v:unknown,min:number,max:number):v is number=>typeof v==='number'&&Number.isSafeInteger(v)&&v>=min&&v<=max;
const timestamp=(v:unknown):v is string=>typeof v==='string'&&Number.isFinite(Date.parse(v))&&/(Z|[+-]\d\d:\d\d)$/.test(v);
export function validMatchdayScore(home:unknown,away:unknown):boolean{
  return (home==null&&away==null)||(number(home,0,99)&&number(away,0,99));
}
function validConfirmedScore(score:unknown):boolean{
  return score==null||(rec(score)&&number(score.home_score,0,99)&&number(score.away_score,0,99));
}
export function validMatchdayWindow(v:unknown,match:string):v is MatchdayWindow{
  return rec(v)&&v.match_id===match&&timestamp(v.finished_at)&&timestamp(v.closes_at)&&Date.parse(v.closes_at)-Date.parse(v.finished_at)===48*60*60*1000;
}
export function validMatchday(v:unknown,match:string,owner:string):v is Matchday{
  if(!rec(v)||v.match_id!==match||v.organization_id!==owner||!validConfirmedScore(v.approved_score)||!timestamp(v.closes_at)||typeof v.open!=='boolean'||
    !number(v.duration_minutes,1,180)||!Array.isArray(v.candidates)||v.candidates.length>60||
    !Array.isArray(v.own_player_ids)||v.own_player_ids.length<1||v.own_player_ids.length>60||
    !Array.isArray(v.reports)||v.reports.length>500||!Array.isArray(v.winners)||v.winners.length>60)return false;
  const ids=new Set<string>();
  if(!v.candidates.every(x=>{if(!rec(x)||!id(x.id)||ids.has(x.id)||typeof x.name!=='string'||!x.name||x.name.length>200||
      !(x.number===null||number(x.number,-1,100000)))return false;ids.add(x.id);return true;}))return false;
  const own=new Set(v.own_player_ids);
  if(own.size!==v.own_player_ids.length||!v.own_player_ids.every(x=>id(x)&&ids.has(x))||
    !(v.my_vote_player_id===null||id(v.my_vote_player_id)&&ids.has(v.my_vote_player_id)))return false;
  const reports=new Set<string>();
  const duration=v.duration_minutes;
  return v.reports.every(x=>{if(!rec(x)||!id(x.id)||!id(x.request_id)||reports.has(x.id)||!id(x.player_id)||!own.has(x.player_id)||
      !validMatchdayScore(x.home_score,x.away_score)||!number(x.minutes_played,0,duration)||!number(x.goals,0,50)||!number(x.assists,0,50)||
      (x.minutes_played===0&&(x.goals!==0||x.assists!==0))||!['pending','approved','rejected'].includes(String(x.status)))return false;reports.add(x.id);return true;})&&
    (!v.open||v.winners.length===0)&&new Set(v.winners.map(x=>rec(x)?x.player_id:null)).size===v.winners.length&&
    v.winners.every(x=>rec(x)&&id(x.player_id)&&ids.has(x.player_id)&&number(x.votes,1,1000000));
}
export function validMatchdayStats(minutes:unknown,goals:unknown,assists:unknown,duration:number):boolean{
  return number(minutes,0,duration)&&number(goals,0,50)&&number(assists,0,50)&&(minutes>0||(goals===0&&assists===0));
}

export type StaffMatchdayReport=Omit<MatchdayReport,'request_id'>&{name:string;review_reason:string};
export type StaffMatchday={approved_score?:MatchdayScore|null;match_id:string;organization_id:string;host_id:string;finished_at:string|null;closes_at:string|null;reports:StaffMatchdayReport[]};
export type MatchdayReview={report_id:string;action:'approve'|'reject';reason:string};
export function validStaffMatchday(v:unknown,match:string,owner:string):v is StaffMatchday{
  if(!rec(v)||v.match_id!==match||v.organization_id!==owner||!validConfirmedScore(v.approved_score)||!id(v.host_id)||
    !((v.finished_at===null&&v.closes_at===null)||(timestamp(v.finished_at)&&timestamp(v.closes_at)&&Date.parse(v.closes_at)-Date.parse(v.finished_at)===48*60*60*1000))||
    !Array.isArray(v.reports)||v.reports.length>500)return false;
  const ids=new Set<string>();
  return v.reports.every(x=>{
    if(!rec(x)||!id(x.id)||ids.has(x.id)||!id(x.player_id)||typeof x.name!=='string'||!x.name||x.name.length>200||
      !validMatchdayScore(x.home_score,x.away_score)||!validMatchdayStats(x.minutes_played,x.goals,x.assists,180)||!['pending','approved','rejected'].includes(String(x.status))||
      typeof x.review_reason!=='string'||x.review_reason.length>500)return false;
    ids.add(x.id);return true;
  });
}

export type MatchdayAward={match_id:string;organization_id:'lefteria_fc'|'lefteria_fc_academy';player_id:string;player_name:string;match_date:string;finished_at:string;title:string;votes:number;shared_award:boolean;statistics:{minutes_played:number;goals:number;assists:number}|null};
export type AttendanceAchievement={organization_id:'lefteria_fc'|'lefteria_fc_academy';player_id:string;player_name:string;activity:'training'|'match';period:'week'|'month'|'season';start_date:string;end_date:string;attended:number;threshold:number;period_closed:boolean};
export const attendanceAchievementKey=(a:AttendanceAchievement)=>JSON.stringify([a.organization_id,a.player_id,a.activity,a.period,a.start_date]);
export const attendanceAchievementTitle=(a:AttendanceAchievement)=>a.activity==='training'
  ?({week:'Training consistency',month:'Monthly commitment',season:'Season dedication'})[a.period]
  :({week:'Match attendance',month:'Matchday commitment',season:'Season match presence'})[a.period];
function localDate(value:unknown):value is string {
  if(typeof value!=='string'||!/^\d{4}-\d{2}-\d{2}$/.test(value))return false;
  const parsed=new Date(value+'T00:00:00Z');
  return Number.isFinite(parsed.getTime())&&parsed.toISOString().slice(0,10)===value;
}
export function validAttendanceAchievements(raw:unknown):raw is AttendanceAchievement[]{
  if(!Array.isArray(raw)||raw.length>1000)return false;
  const keys=new Set<string>();
  return raw.every(x=>{
    if(!rec(x)||!id(x.player_id)||!['lefteria_fc','lefteria_fc_academy'].includes(String(x.organization_id))||
      typeof x.player_name!=='string'||!x.player_name||x.player_name.length>200||
      (x.activity!=='training'&&x.activity!=='match')||!['week','month','season'].includes(String(x.period))||
      !localDate(x.start_date)||!localDate(x.end_date)||x.start_date>x.end_date||typeof x.period_closed!=='boolean')return false;
    const days=(Date.parse(x.end_date)-Date.parse(x.start_date))/86400000+1;
    const start=new Date(x.start_date+'T00:00:00Z'),end=new Date(x.end_date+'T00:00:00Z');
    let expected:number;
    if(x.period==='week'){
      if(x.activity!=='training'||days!==7||start.getUTCDay()!==1)return false;
      expected=2;
    }else if(x.period==='month'){
      if(start.getUTCDate()!==1||start.getUTCMonth()!==end.getUTCMonth()||start.getUTCFullYear()!==end.getUTCFullYear()||
        new Date(end.getTime()+86400000).getUTCDate()!==1)return false;
      expected=x.activity==='training'?8:3;
    }else{
      if(x.organization_id!=='lefteria_fc_academy'||!x.start_date.endsWith('-09-01')||!x.end_date.endsWith('-06-30')||
        end.getUTCFullYear()!==start.getUTCFullYear()+1)return false;
      expected=x.activity==='training'?40:10;
    }
    if(x.activity==='training'&&x.organization_id!=='lefteria_fc_academy'||x.threshold!==expected||!number(x.attended,expected,10000))return false;
    const key=JSON.stringify([x.organization_id,x.player_id,x.activity,x.period,x.start_date]);
    if(keys.has(key))return false;keys.add(key);return true;
  });
}
export const achievementDefinitions={
  mvp:{title:'Player of the Game',target:1,category:'match',instruction:'Κέρδισε τη διάκριση Player of the Game μετά τη λήξη της ψηφοφορίας των επιβεβαιωμένων συμμετεχόντων.',unit:'βραβεία'},
  first_goal:{title:'First Goal',target:1,category:'goals',instruction:'Σκόραρε τουλάχιστον ένα γκολ σε αγώνα. Η καταχώριση πρέπει να εγκριθεί από το τεχνικό επιτελείο.',unit:'γκολ σε έναν αγώνα'},
  brace:{title:'Double Strike',target:2,category:'goals',instruction:'Σκόραρε δύο γκολ στον ίδιο αγώνα και περίμενε την έγκριση των στατιστικών.',unit:'γκολ σε έναν αγώνα'},
  hat_trick:{title:'Hat-trick',target:3,category:'goals',instruction:'Σκόραρε τρία γκολ στον ίδιο αγώνα, με εγκεκριμένα στατιστικά.',unit:'γκολ σε έναν αγώνα'},
  four_goals:{title:'Four Goals',target:4,category:'goals',instruction:'Σκόραρε τέσσερα ή περισσότερα γκολ στον ίδιο αγώνα, με εγκεκριμένα στατιστικά.',unit:'γκολ σε έναν αγώνα'},
  first_assist:{title:'First Assist',target:1,category:'assists',instruction:'Βοήθησε συμπαίκτη να σκοράρει με μία εγκεκριμένη ασίστ σε αγώνα.',unit:'ασίστ σε έναν αγώνα'},
  playmaker:{title:'Playmaker',target:3,category:'assists',instruction:'Δώσε τουλάχιστον τρεις ασίστ στον ίδιο αγώνα, με εγκεκριμένα στατιστικά.',unit:'ασίστ σε έναν αγώνα'},
  training_week:{title:'Training Consistency',target:2,category:'attendance',instruction:'Ολοκλήρωσε δύο καταγεγραμμένες προπονήσεις μέσα στην ίδια εβδομάδα, Δευτέρα έως Κυριακή.',unit:'προπονήσεις σε μία εβδομάδα'},
  training_month:{title:'Monthly Commitment',target:8,category:'attendance',instruction:'Παρακολούθησε οκτώ καταγεγραμμένες προπονήσεις μέσα στον ίδιο ημερολογιακό μήνα.',unit:'προπονήσεις σε έναν μήνα'},
  training_season:{title:'Season Dedication',target:40,category:'attendance',instruction:'Συμπλήρωσε 40 καταγεγραμμένες προπονήσεις στην ίδια ακαδημαϊκή περίοδο Σεπτεμβρίου–Ιουνίου.',unit:'προπονήσεις σε μία σεζόν'},
  match_month:{title:'Matchday Commitment',target:3,category:'attendance',instruction:'Παρευρέσου σε τρεις ολοκληρωμένους αγώνες στον ίδιο μήνα με επιβεβαιωμένη παρουσία.',unit:'αγώνες σε έναν μήνα'},
  match_season:{title:'Season Match Presence',target:10,category:'attendance',instruction:'Παρευρέσου σε δέκα ολοκληρωμένους αγώνες στην ίδια ακαδημαϊκή περίοδο Σεπτεμβρίου–Ιουνίου.',unit:'αγώνες σε μία σεζόν'}
} as const;
export type AchievementCode=keyof typeof achievementDefinitions;
export type AchievementCollectionEntry={organization_id:MatchdayAward['organization_id'];player_id:string;player_name:string;code:AchievementCode;target:number;progress:number;earned:boolean;match_evidence:{match_id:string;match_date:string;title:string;statistics:NonNullable<MatchdayAward['statistics']>}|null};
export const collectionKey=(a:AchievementCollectionEntry)=>JSON.stringify([a.organization_id,a.player_id,a.code]);
export function validAchievementCollection(raw:unknown):raw is AchievementCollectionEntry[]{
  if(!Array.isArray(raw)||raw.length>1000)return false;
  const groups=new Map<string,Set<string>>();
  for(const x of raw){
    if(!rec(x)||!id(x.player_id)||!['lefteria_fc','lefteria_fc_academy'].includes(String(x.organization_id))||
      typeof x.player_name!=='string'||!x.player_name||x.player_name.length>200||typeof x.code!=='string'||!Object.hasOwn(achievementDefinitions,x.code))return false;
    const def=achievementDefinitions[x.code as AchievementCode];
    if(x.target!==def.target||!number(x.progress,0,1000000)||x.earned!==(x.progress>=def.target))return false;
    const isMatchStat=def.category==='goals'||def.category==='assists';
    if(x.match_evidence!==null){
      const e=x.match_evidence;
      if(!isMatchStat||!rec(e)||!id(e.match_id)||!localDate(e.match_date)||typeof e.title!=='string'||!e.title||e.title.length>200||
        !rec(e.statistics)||!validMatchdayStats(e.statistics.minutes_played,e.statistics.goals,e.statistics.assists,180)||
        e.statistics[def.category]!==x.progress)return false;
    }else if(isMatchStat&&x.progress>0)return false;
    const key=JSON.stringify([x.organization_id,x.player_id]);
    const codes=groups.get(key)??new Set<string>();
    if(codes.has(x.code))return false;codes.add(x.code);groups.set(key,codes);
  }
  for(const [key,codes] of groups){
    const owner=JSON.parse(key)[0];
    const expected=Object.keys(achievementDefinitions).filter(code=>owner==='lefteria_fc_academy'||!['training_week','training_month','training_season','match_season'].includes(code));
    if(codes.size!==expected.length||expected.some(code=>!codes.has(code)))return false;
  }
  return true;
}
export type AchievementCelebration={key:string;code:AchievementCode;player_id:string;player_name:string;event_date:string;context:string};
export function validCelebrationKeys(value:unknown):value is string[]{
  return Array.isArray(value)&&value.length>=1&&value.length<=20&&
    value.every(k=>typeof k==='string'&&/^[0-9a-f]{64}$/.test(k))&&new Set(value).size===value.length;
}
export function validAchievementCelebrations(value:unknown,collection:AchievementCollectionEntry[]):value is AchievementCelebration[]{
  if(!Array.isArray(value)||value.length>20)return false;
  const keys=new Set<string>();
  return value.every(x=>{
    if(!rec(x)||typeof x.key!=='string'||!/^[0-9a-f]{64}$/.test(x.key)||keys.has(x.key)||
      typeof x.code!=='string'||!Object.hasOwn(achievementDefinitions,x.code)||!id(x.player_id)||
      typeof x.player_name!=='string'||!x.player_name||x.player_name.length>200||!localDate(x.event_date)||
      typeof x.context!=='string'||!x.context||x.context.length>200||
      !collection.some(a=>a.player_id===x.player_id&&a.player_name===x.player_name&&a.code===x.code&&a.earned))return false;
    keys.add(x.key);return true;
  });
}
export function nextAchievement(collection:AchievementCollectionEntry[]):AchievementCollectionEntry|null{
  // Encourage participation first. Scoring milestones are optional, not
  // a reason to compare children or pressure them to play while injured.
  return [...collection].filter(a=>!a.earned).sort((a,b)=>
    Number(achievementDefinitions[b.code].category==='attendance')-Number(achievementDefinitions[a.code].category==='attendance')||
    b.progress/b.target-a.progress/a.target||a.target-b.target||a.code.localeCompare(b.code))[0]??null;
}
export type VerifiedMatchStatistics={verified_matches:number;appearances:number;minutes_played:number;goals:number;assists:number;first_match_date:string|null;last_match_date:string|null};
export type PlayerVerifiedMatchStatistics={organization_id:MatchdayAward['organization_id'];player_id:string;player_name:string;statistics:VerifiedMatchStatistics};
export function validVerifiedMatchStatistics(v:unknown):v is VerifiedMatchStatistics{
  if(!rec(v)||!number(v.verified_matches,0,1000000)||!number(v.appearances,0,v.verified_matches)||
    !number(v.minutes_played,0,v.appearances*180)||v.minutes_played<v.appearances||
    !number(v.goals,0,v.appearances*50)||!number(v.assists,0,v.appearances*50))return false;
  return v.verified_matches===0?v.first_match_date===null&&v.last_match_date===null:
    localDate(v.first_match_date)&&localDate(v.last_match_date)&&v.first_match_date<=v.last_match_date;
}
function validPlayerVerifiedStatistics(v:unknown,collection:AchievementCollectionEntry[],offset:number):v is PlayerVerifiedMatchStatistics[]{
  if(!Array.isArray(v)||v.length>100)return false;
  if(offset!==0)return v.length===0;
  const expected=new Map(collection.map(a=>[JSON.stringify([a.organization_id,a.player_id]),a.player_name]));
  if(v.length!==expected.size)return false;
  for(const a of v){
    if(!rec(a)||!id(a.player_id)||!validVerifiedMatchStatistics(a.statistics))return false;
    const key=JSON.stringify([a.organization_id,a.player_id]);
    if(!expected.has(key)||expected.get(key)!==a.player_name)return false;
    expected.delete(key);
  }
  return expected.size===0;
}
export type MatchdayAwardsPage={offset:number;has_more:boolean;items:MatchdayAward[];attendance_achievements:AttendanceAchievement[];collection:AchievementCollectionEntry[];celebrations:AchievementCelebration[];verified_statistics:PlayerVerifiedMatchStatistics[]};
export function validMatchdayAwards(v:unknown,offset:number):v is MatchdayAwardsPage{
  if(!rec(v)||v.offset!==offset||typeof v.has_more!=='boolean'||!Array.isArray(v.items)||v.items.length>50||(v.has_more&&v.items.length!==50)||
    !validAttendanceAchievements(v.attendance_achievements)||!validAchievementCollection(v.collection)||
    !validAchievementCelebrations(v.celebrations,v.collection)||!validPlayerVerifiedStatistics(v.verified_statistics,v.collection,offset)||
    (offset!==0&&(v.attendance_achievements.length!==0||v.collection.length!==0||v.celebrations.length!==0))||(offset===0&&v.collection.length===0))return false;
  const keys=new Set<string>();
  return v.items.every(x=>{
    if(!rec(x)||!id(x.match_id)||!id(x.player_id)||!['lefteria_fc','lefteria_fc_academy'].includes(String(x.organization_id))||
      typeof x.player_name!=='string'||!x.player_name||x.player_name.length>200||typeof x.title!=='string'||!x.title||x.title.length>200||
      typeof x.match_date!=='string'||!/^\d{4}-\d{2}-\d{2}$/.test(x.match_date)||!timestamp(x.finished_at)||
      !number(x.votes,1,1000000)||typeof x.shared_award!=='boolean'||
      !(x.statistics===null||(rec(x.statistics)&&validMatchdayStats(x.statistics.minutes_played,x.statistics.goals,x.statistics.assists,180))))return false;
    const key=x.organization_id+':'+x.match_id+':'+x.player_id;
    if(keys.has(key))return false;keys.add(key);return true;
  });
}
