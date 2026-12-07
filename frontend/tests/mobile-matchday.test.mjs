import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {achievementDefinitions,validVerifiedMatchStatistics,validAchievementCelebrations,validCelebrationKeys,nextAchievement,validAchievementCollection,validAttendanceAchievements,validMatchdayAwards,validStaffMatchday,validMatchday,validMatchdayWindow,validMatchdayStats} from '../src/lib/mobile/matchday.ts';
const lockedCollection=Object.entries(achievementDefinitions).map(([code,def])=>({organization_id:'lefteria_fc_academy',player_id:'kid',player_name:'Child',code,target:def.target,progress:0,earned:false,match_evidence:null}));
const verifiedStats=[{organization_id:'lefteria_fc_academy',player_id:'kid',player_name:'Child',statistics:{verified_matches:1,appearances:1,minutes_played:30,goals:1,assists:0,first_match_date:'2026-11-29',last_match_date:'2026-11-29'}}];
const day={match_id:'m',organization_id:'lefteria_fc_academy',closes_at:'2026-12-01T10:00:00Z',open:true,duration_minutes:60,own_player_ids:['kid'],candidates:[{id:'kid',name:'Child',number:9},{id:'peer',name:'Peer',number:7}],reports:[],my_vote_player_id:null,winners:[]};
test('only exact match, owned attended players and bounded report data are accepted',()=>{
  assert.equal(validMatchday(day,'m','lefteria_fc_academy'),true);
  assert.equal(validMatchday({...day,own_player_ids:['other']},'m','lefteria_fc_academy'),false);
  assert.equal(validMatchday({...day,winners:[{player_id:'kid',votes:1}]},'m','lefteria_fc_academy'),false);
  assert.equal(validMatchday({...day,open:false,winners:[{player_id:'kid',votes:1}]},'m','lefteria_fc_academy'),true);
  assert.equal(validMatchdayStats(60,0,0,60),true);
  assert.equal(validMatchdayStats(61,0,0,60),false);
  assert.equal(validMatchdayStats(0,1,0,60),false);
  assert.equal(validMatchdayWindow({match_id:'m',finished_at:'2026-11-29T10:00:00Z',closes_at:day.closes_at},'m'),true);
});
test('member matchday component compiles and uses authenticated calendar controller',()=>{
  const read=name=>readFileSync(new URL('../src/lib/mobile/components/'+name+'.svelte',import.meta.url),'utf8');
  assert.match(read('MobileCalendar'),/<MobileMatchday controller=\{matchController\}/);
  assert.ok(compile(read('MobileMatchday'),{filename:'MobileMatchday.svelte',generate:'server'}).js.code.length>100);
});

test('closed game awards are exact, paginated and contain only verified own statistics',()=>{
  const award={match_id:'m',organization_id:'lefteria_fc_academy',player_id:'kid',player_name:'Child',match_date:'2026-11-29',finished_at:'2026-11-29T10:00:00Z',title:'Match',votes:2,shared_award:false,statistics:{minutes_played:30,goals:1,assists:0}};
  const page={offset:0,has_more:false,items:[award],attendance_achievements:[],collection:lockedCollection,celebrations:[],verified_statistics:verifiedStats};
  assert.equal(validMatchdayAwards(page,0),true);
  assert.equal(validMatchdayAwards({...page,items:[award,award]},0),false);
  assert.equal(validMatchdayAwards({...page,items:[{...award,votes:0}]},0),false);
  assert.equal(validMatchdayAwards({...page,items:[{...award,statistics:null}]},0),true);
  assert.equal(validMatchdayAwards({...page,items:[{...award,statistics:{minutes_played:0,goals:1,assists:0}}]},0),false);
  assert.equal(validMatchdayAwards(page,50),false);
  assert.equal(validStaffMatchday({match_id:'m',organization_id:'lefteria_fc_academy',host_id:'g',finished_at:null,closes_at:null,reports:[]},'m','lefteria_fc_academy'),true);
  const component=readFileSync(new URL('../src/lib/mobile/components/MobileMatchdayAwards.svelte',import.meta.url),'utf8');
  assert.match(component,/getMatchdayAwards/);
  assert.match(component,/data-testid="matchday-award-detail"/);
  assert.ok(compile(component,{filename:'MobileMatchdayAwards.svelte',generate:'server'}).js.code.length>100);
});

test('attendance awards require actual threshold, exact calendar period, unique owner and player scope',()=>{
  const week={organization_id:'lefteria_fc_academy',player_id:'kid',player_name:'Child',activity:'training',period:'week',start_date:'2026-11-23',end_date:'2026-11-29',attended:2,threshold:2,period_closed:true};
  const month={...week,period:'month',start_date:'2026-11-01',end_date:'2026-11-30',attended:8,threshold:8};
  const season={...week,period:'season',start_date:'2026-09-01',end_date:'2027-06-30',attended:40,threshold:40,period_closed:false};
  const match={...month,activity:'match',attended:3,threshold:3};
  assert.equal(validAttendanceAchievements([week,month,season,match]),true);
  for(const rows of [[week,week],[{...week,attended:1}],[{...week,threshold:1}],[{...week,start_date:'2026-11-22'}],[{...month,end_date:'2026-11-29'}],[{...season,end_date:'2027-08-31'}],[{...week,organization_id:'lefteria_fc'}],[{...week,activity:'match'}]])assert.equal(validAttendanceAchievements(rows),false);
  assert.equal(validMatchdayAwards({offset:0,has_more:false,items:[],attendance_achievements:[week],collection:lockedCollection,celebrations:[],verified_statistics:verifiedStats},0),true);
  assert.equal(validMatchdayAwards({offset:50,has_more:false,items:[],attendance_achievements:[week],collection:[],celebrations:[],verified_statistics:[]},50),false);
});

test('all achievement types remain visible, with earned state derived from confirmed progress',()=>{
  assert.equal(lockedCollection.length,12);
  assert.equal(validAchievementCollection(lockedCollection),true);
  assert.equal(validAchievementCollection(lockedCollection.slice(1)),false);
  const score={match_id:'m',match_date:'2026-11-29',title:'Match',statistics:{minutes_played:30,goals:4,assists:0}};
  const earned=lockedCollection.map(a=>['first_goal','brace','hat_trick','four_goals'].includes(a.code)?{...a,progress:4,earned:true,match_evidence:score}:a);
  assert.equal(validAchievementCollection(earned),true);
  assert.equal(validAchievementCollection(earned.map(a=>a.code==='four_goals'?{...a,earned:false}:a)),false);
  assert.equal(validAchievementCollection(earned.map(a=>a.code==='hat_trick'?{...a,match_evidence:null}:a)),false);
  const component=readFileSync(new URL('../src/lib/mobile/components/MobileMatchdayAwards.svelte',import.meta.url),'utf8');
  assert.match(component,/class:locked=/);
  assert.match(component,/class:earned=/);
  assert.match(component,/achievement-unlock-detail/);
  assert.match(component,/definition.instruction/);
  assert.ok(compile(component,{filename:'MobileMatchdayAwards.svelte',generate:'server'}).js.code.length>100);
});

test('celebrations require verified earned collection entries and unique opaque keys',()=>{
  const entry={...lockedCollection.find(a=>a.code==='mvp'),earned:true,progress:1};
  const collection=lockedCollection.map(a=>a.code==='mvp'?entry:a);
  const event={key:'a'.repeat(64),code:'mvp',player_id:'kid',player_name:'Child',event_date:'2026-11-29',context:'Match'};
  assert.equal(validAchievementCelebrations([event],collection),true);
  assert.equal(validAchievementCelebrations([event],lockedCollection),false);
  assert.equal(validAchievementCelebrations([event,event],collection),false);
  assert.equal(validAchievementCelebrations([{...event,player_id:'other'}],collection),false);
  assert.equal(validCelebrationKeys([event.key]),true);
  assert.equal(validCelebrationKeys([event.key,event.key]),false);
  assert.equal(validCelebrationKeys(['wrong']),false);
  assert.equal(achievementDefinitions[nextAchievement(collection).code].category,'attendance');
  for(const name of ['AchievementIcon','MobileAchievementCelebration']){
    const source=readFileSync(new URL('../src/lib/mobile/components/'+name+'.svelte',import.meta.url),'utf8');
    assert.ok(compile(source,{filename:name+'.svelte',generate:'server'}).js.code.length>100);
  }
});

test('verified statistics are bounded and tied to the same exact player collection',()=>{
  const page={offset:0,has_more:false,items:[],attendance_achievements:[],collection:lockedCollection,celebrations:[],verified_statistics:verifiedStats};
  assert.equal(validMatchdayAwards(page,0),true);
  assert.equal(validMatchdayAwards({...page,verified_statistics:[{...verifiedStats[0],player_id:'other'}]},0),false);
  assert.equal(validMatchdayAwards({...page,verified_statistics:[]},0),false);
  assert.equal(validVerifiedMatchStatistics({...verifiedStats[0].statistics,minutes_played:181}),false);
  assert.equal(validVerifiedMatchStatistics({...verifiedStats[0].statistics,appearances:0}),false);
  assert.equal(validVerifiedMatchStatistics({verified_matches:0,appearances:0,minutes_played:0,goals:0,assists:0,first_match_date:null,last_match_date:null}),true);
});

test('member and staff views distinguish proposed scores, approved draws and legacy scoreless reports',async()=>{
  const {validMatchdayScore,validStaffMatchday}=await import('../src/lib/mobile/matchday.ts');
  assert.equal(validMatchdayScore(0,0),true);
  assert.equal(validMatchdayScore(null,null),true);
  for(const pair of [[1,null],[null,2],[0,-1],[100,0],['1',2],[1.5,3]])assert.equal(validMatchdayScore(...pair),false);
  const staff={match_id:'match',organization_id:'lefteria_fc_academy',host_id:'group',finished_at:null,closes_at:null,
    approved_score:{home_score:0,away_score:0},reports:[{id:'r',name:'Player',player_id:'kid',minutes_played:10,goals:0,assists:0,
      review_reason:'',home_score:0,away_score:0,status:'approved'}]};
  assert.equal(validStaffMatchday(staff,'match','lefteria_fc_academy'),true);
  assert.equal(validStaffMatchday({...staff,approved_score:{home_score:0}},'match','lefteria_fc_academy'),false);
  assert.equal(validStaffMatchday({...staff,reports:[{...staff.reports[0],away_score:null}]},'match','lefteria_fc_academy'),false);
});
