import test from 'node:test';
import assert from 'node:assert/strict';
import {existsSync,readFileSync} from 'node:fs';
import {registerHooks} from 'node:module';
import {fileURLToPath} from 'node:url';
import {compile} from 'svelte/compiler';
import {render} from 'svelte/server';

registerHooks({
  resolve(specifier,context,next) {
    if(specifier.endsWith('.css'))return {url:'data:text/javascript,export default {}',shortCircuit:true};
    if(specifier==='$app/state')return {url:'data:text/javascript,export const page={url:new URL("https://fixture.test/app"),data:{isFootVers:true}}',shortCircuit:true};
    if (specifier.startsWith('.') && context.parentURL?.startsWith('file:') && !/\.[a-z0-9]+$/i.test(specifier)) {
      const path = new URL(specifier + '.ts', context.parentURL);
      if (existsSync(path)) return next(path.href, context);
    }
    return next(specifier,context);
  },
  load(url,context,next) {
    if(!url.endsWith('.svelte'))return next(url,context);
    const filename=fileURLToPath(url);
    return {format:'module',source:compile(readFileSync(filename,'utf8'),{filename,generate:'server'}).js.code,shortCircuit:true};
  }
});

const {default:Home}=await import('../src/lib/mobile/components/MobileRoleHome.svelte');
const organization='lefteria_fc_academy';
const calendar={
  identity_id:'account',role:'player',organization_id:organization,month:'2026-12',selected_player_id:'self',
  items:[],players:[{id:'self',name:'Παίκτης Α',organization_id:organization}],next_offset:null
};
const statistics={goals:13,assists:7,appearances:15,minutes_played:437};
const summary={organization_id:organization,player_id:'self',statistics};
const props={role:'player',identityId:'account',userName:'Αλέξης',today:'2026-12-07',calendar,
  calendarStatus:'ready',calendarError:null,playerStatistics:[summary],onLoadCalendar:()=>true,onNavigate:()=>{}};
const home=overrides=>render(Home,{props:{...props,...overrides}}).body;

test('player portrait and four verified totals belong to the currently scoped player',()=>{
  const own=home({});
  assert.match(own,/data-testid="player-hero-card"/);
  assert.match(own,/Παίκτης Α/);
  for(const value of Object.values(statistics))assert.ok(own.includes('>'+value+'</dd>'));
  for(const change of [
    {identityId:'another-account'}, {calendarStatus:'loading'}, {calendar:null}, {playerStatistics:null},
    {playerStatistics:[{...summary,player_id:'sibling'}]}, {playerStatistics:[{...summary,organization_id:'lefteria_fc'}]},
    {role:'coach'}, {role:'management'}
  ])assert.doesNotMatch(home(change),/class="player-statistics/);
});

test('coach match photography is attached to a verified fixture and other schedule states remain visible',()=>{
  const coachCalendar={...calendar,role:'coach',selected_player_id:null,players:[],organization_id:null};
  const empty=home({role:'coach',calendar:coachCalendar});
  assert.match(empty,/role-home-schedule/);
  assert.doesNotMatch(empty,/role-home-matchday/);
  const match={id:'fixture',kind:'match',title:'Λευτεριά – Αγώνας',date:'2026-12-08',end_date:'2026-12-08',organization_id:organization,is_cancelled:false,responses:[]};
  assert.match(home({role:'coach',calendar:{...coachCalendar,items:[match]}}),/class="[^"]*coach-match/);
  assert.doesNotMatch(home({role:'coach',identityId:'switched',calendar:{...coachCalendar,items:[match]}}),/Λευτεριά – Αγώνας/);
});

test('only FootVers fan home routes search into the member directory and exposes publishing channels',()=>{
  const route=readFileSync(new URL('../src/routes/app/[...path]/+page.svelte',import.meta.url),'utf8');
  const clubHome=route.match(/\{:else if !footVers && activeTab==='home' && role==='fan'\}([\s\S]*?)\{:else if /)?.[1];
  assert.match(clubHome,/προσκλήσεις οικογενειακής πρόσβασης/);
  assert.doesNotMatch(clubHome,/MobileFan|MobileRoleHome|channel=/);
  assert.match(route,/footVers && activeTab==='home' && role==='fan' && user\.current_role_available && page\.url\.searchParams\.get\('channel'\)==='members'/);
  const fan=home({role:'fan'});
  assert.match(fan,/role="search"/);
  assert.match(fan,/name="channel" value="members"/);
  assert.match(fan,/Για εσένα/);
  assert.match(fan,/channel=mine/);
  assert.doesNotMatch(fan,/player-statistics|Παίκτης Α/);
});

test('management alerts precede quick actions and the schedule while preserving the selected organization',()=>{
  const cancelled={id:'cancelled',kind:'match',title:'Ακυρωμένος αγώνας',date:'2026-12-10',end_date:'2026-12-10',
    organization_id:organization,is_cancelled:true};
  const member={role:'management',organizationId:organization,
    calendar:{...calendar,role:'management',players:[],selected_player_id:null,items:[cancelled]}};
  for(const hasBottomNavigation of [true,false]){
    const body=home({...member,hasBottomNavigation});
    assert.match(body,/role-home-cancellations[\s\S]*member-home-shortcuts[\s\S]*management-home-matches[\s\S]*role-home-schedule/);
    assert.equal(body.match(/data-testid="member-home-shortcuts"/g)?.length,1);
    assert.doesNotMatch(home({...member,hasBottomNavigation,organizationId:null}),/Ακυρωμένος αγώνας|management-home-matches|management-home-report-toggle/);
  }
});

test('phone shortcuts retain one actionable route per task even when monthly totals are unavailable',()=>{
  const coach={role:'coach',hasBottomNavigation:true,calendar:{...calendar,role:'coach',organization_id:null,players:[],selected_player_id:null}};
  for(const body of [home(coach),home({...coach,calendar:null,calendarStatus:'error'})]){
    assert.equal(body.match(/data-testid="coach-home-training-filter"/g)?.length,1);
    assert.match(body,/member-home-shortcuts[\s\S]*coach-home-training-filter[\s\S]*coach-home-reports/);
    assert.doesNotMatch(body,/data-testid="coach-roster-shortcut"|management-home-matches/);
  }
  const management=home({role:'management',organizationId:organization,hasBottomNavigation:true,
    calendar:{...calendar,role:'management',players:[],selected_player_id:null}});
  assert.equal(management.match(/data-testid="management-home-matches"/g)?.length,1);
  assert.match(management,/class="shortcuts\b[^"]*"[\s\S]*href="\/app\?tab=matches"[^>]*data-testid="management-home-matches"/);
  assert.doesNotMatch(management,/data-testid="coach-home-training-filter"/);
});

test('a compact management home shows the organization select whenever a choice or recovery is needed',async()=>{
  const {default:Switcher}=await import('../src/lib/mobile/components/OrganizationSwitcher.svelte');
  const orgs=[{id:'lefteria_fc',name:'Πρώτη ομάδα'},{id:'lefteria_fc_academy',name:'Ακαδημία'}];
  const picker=overrides=>render(Switcher,{props:{compact:true,organizations:orgs.slice(0,1),selectedId:orgs[0].id,onSelect:()=>{},...overrides}}).body;
  assert.doesNotMatch(picker({}),/<select/);
  assert.match(picker({organizations:orgs}),/<select/);
  assert.match(picker({organizations:orgs}),/Ακαδημία/);
  assert.match(picker({selectedId:null,requiresSelection:true}),/<select/);
  assert.match(picker({error:'Αποτυχία επιλογής'}),/role="alert"/);
  assert.match(picker({compact:false}),/Πρώτη ομάδα/);
});
