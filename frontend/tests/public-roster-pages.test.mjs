import test from 'node:test';
import assert from 'node:assert/strict';
import { createServer } from 'node:http';
import { existsSync, readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { registerHooks } from 'node:module';
import { compile } from 'svelte/compiler';
import { render } from 'svelte/server';

test('public roster routes use scoped recorded sections, preserve opaque IDs and distinguish unavailable from missing', async () => {
  const stableId='130d36bf-d0ae-4b6a-98f0-b29cbba629c5';
  const player = { id:stableId,public_slug:'paiktis',public_slug_aliases:['recorded-player'],public_legacy_id_available:true,organization_id:'lefteria_fc',name:'<script>Recorded Player</script>',number:9,image_url:null,team_type:'First Team',
    position:'Forward',age:null,nationality:'Cyprus',bio:'Recorded public biography',height:null,weight:null,preferred_foot:null,team_id:null,academy_group_name:null,academy_group_ids:[],
    statistics:{appearances:4,goals:0,assists:null,minutes_played:null,clean_sheets:null,yellow_cards:1,red_cards:null},previous_clubs:[],
    date_of_birth:'sentinel-private',medical_notes:'sentinel-private',parent_phone:'sentinel-private' };
  const staff = { id:'staff-ID',public_slug:'recorded-coach',public_legacy_id_available:true,organization_id:'lefteria_fc',name:'Recorded Coach',role:'Head Coach',image_url:null,team_type:'First Team',nationality:null,bio:'Public coaching biography',joined_date:null,
    qualifications:['Recorded qualification'],badges:[],coaching_philosophy:null,favorite_quote:null,team_ids:[],academy_group_ids:[],previous_experience:[] };
  const sections = { organization_id:'lefteria_fc',players:[player,{...player,id:'academy-child',organization_id:'lefteria_fc_academy',team_type:'Academy',name:'sentinel-academy'}],
    staff:[staff,{...staff,id:'academy-coach',organization_id:'lefteria_fc_academy',team_type:'Academy'}],
    gallery:[{id:'photo',organization_id:'lefteria_fc',title:'Recorded team photo',image_url:'https://example.test/team.jpg',category:'First Team'}],
    venues:[{id:'venue',organization_id:'lefteria_fc',name:'Recorded Stadium',address:null,city:'Limassol',country:'Cyprus',capacity:1000,surface:'Grass',image_url:null,map_url:null,is_home_ground:true}],
    standings:[{id:'standing',organization_id:'lefteria_fc',competition:'Recorded league',team_name:'Fixture Club',played:4,won:2,drawn:1,lost:1,goals_for:6,goals_against:4,points:7}],
    modules:[],fixtures:[],academy_groups:[],seasons:[],sponsors:[],partners:[],events:[],products:[],tickets:[],archived_seasons:[],reviews:[],academy_stats:null,trial_settings:null,branding:null };
  const academyPlayers = [{...player,id:'academy-child',public_slug:'akadimia-paiktis',public_legacy_id_available:false,organization_id:'lefteria_fc_academy',team_type:'Academy',name:'Ανδρέας Πα.',bio:null,nationality:null}];
  let unavailable = false; let firstTeamUnavailable = false; let wrongScope = false;
  let publishedTeams = [];
  let publishedFixtures = [];
  const officialRecord={organization_id:'lefteria_fc_academy',player_id:'academy-child',coverage:'verified_native_official_only',
    all_verified:{observed_matches:5,verified_matches:4,statistics_incomplete:true,appearances:3,minutes_played:100,
      goals:5,assists:2,average_minutes:33.3,hat_tricks:1,closed_award_matches:3,player_of_the_game:2},
    current_season:{id:'fixture-season',name:'2026/27',statistics:{observed_matches:2,verified_matches:2,
      statistics_incomplete:false,appearances:2,minutes_played:70,goals:3,assists:1,average_minutes:35,
      hat_tricks:1,closed_award_matches:2,player_of_the_game:1}}};
  let sportingStatus=503, sportingResponse=officialRecord, sportingHang=false, sportingClosed=false;
  const requests = [];
  const server = createServer((request,response) => {
    // Synchronous SSR compilation can outlive an idle loopback socket under load.
    // Use a fresh connection per request without changing the loader's deadlines.
    response.setHeader('Connection','close');
    const url = new URL(request.url,'http://fixture.test'); requests.push({url,cookie:request.headers.cookie,authorization:request.headers.authorization});
    response.setHeader('content-type','application/json');
    if(url.pathname==='/api/public/academy/player-statistics') {
      response.setHeader('cache-control','private, no-store');
      if(sportingHang){
        response.once('close',()=>{sportingClosed=true;});
        return; // Real nonresponding upstream: only the optional read times out.
      }
      response.statusCode=url.searchParams.get('player_id')==='academy-child'?sportingStatus:404;
      response.end(JSON.stringify(response.statusCode===200?sportingResponse:{code:'unavailable'}));
    } else if(url.pathname==='/api/public/sections') {
      if(unavailable || (firstTeamUnavailable && url.searchParams.get('organization_id')==='lefteria_fc')) {response.statusCode=503;response.end('{"code":"public_sections_unavailable"}');}
      else if(url.searchParams.get('organization_id')==='lefteria_fc_academy') response.end(JSON.stringify({...sections,organization_id:'lefteria_fc_academy',
        players:academyPlayers}));
      else response.end(JSON.stringify(wrongScope ? {...sections,organization_id:'lefteria_fc_academy'} : sections));
    } else if(url.pathname==='/api/public/site') response.end(JSON.stringify({organization_id:url.searchParams.get('organization_id'),club:null,teams:publishedTeams,academy_groups:[],fixtures:publishedFixtures,news:[]}));
    else {response.statusCode=404;response.end('{}');}
  });
  // The synchronous Svelte compilation between reads can exceed Node's
  // five-second idle socket timeout on busy workers. Keep only the test
  // listener alive across compiles. The application deadlines stay unchanged.
  server.keepAliveTimeout = 60_000;
  await new Promise(resolve=>server.listen(0,'127.0.0.1',resolve));
  const origin='http://127.0.0.1:'+server.address().port;
  const hooks = registerHooks({
    resolve(specifier,context,next) {
      if(specifier==='$app/state')return {url:'data:text/javascript,'+encodeURIComponent('export const page={url:new URL("https://fixture.test/team")};'),shortCircuit:true};
      if(specifier==='$app/env/private')return {url:'data:text/javascript,'+encodeURIComponent('export const INTERNAL_API_ORIGIN='+JSON.stringify(origin)+';export let ACADEMY_PUBLIC_SPORTING_PROFILE_ENABLED=false;export function setSportingRead(value){ACADEMY_PUBLIC_SPORTING_PROFILE_ENABLED=value;}'),shortCircuit:true};
      if(specifier.startsWith('.') && /\/src\//.test(context.parentURL??'') && !/\.[a-z]+$/i.test(specifier)) {
        const candidate=new URL(specifier+'.ts',context.parentURL);if(existsSync(candidate))return next(candidate.href,context);
      }
      return next(specifier,context);
    },
    load(url,context,next) {
      if(url.endsWith('.css'))return {format:'module',source:'export {};',shortCircuit:true};
      if(url.endsWith('.svelte')) {const filename=fileURLToPath(url);return {format:'module',source:compile(readFileSync(filename,'utf8'),{filename,generate:'server'}).js.code,shortCircuit:true};}
      return next(url,context);
    }
  });
  try {
    const {loadTeamPage,loadPlayerPage,loadStaffPage}=await import('../src/lib/server/public-sections.ts');
    const url=new URL('https://preview.test/player/paiktis?organization_id=lefteria_fc_academy');
    const loaded=await loadPlayerPage(url,'paiktis');
    assert.equal(loaded.player.id,stableId);
    assert.equal(loaded.organization,'lefteria_fc');
    assert.equal(loaded.sections,undefined,'A profile must not serialize unrelated collections.');
    assert.equal((await loadPlayerPage(url,stableId)).player.id,stableId);
    const originalPlayers=sections.players;
    for(const id of ['recorded-player','recorded-player--'+stableId,'Case--ID','unknown'])
      await assert.rejects(loadPlayerPage(url,id),error=>error.status===404);
    academyPlayers.push({...academyPlayers[0],id:stableId,public_slug:'akadimia-paiktis-2',public_legacy_id_available:true});
    await assert.rejects(loadPlayerPage(url,stableId),error=>error.status===404,'An ambiguous raw ID must not resolve.');
    academyPlayers.pop();
    assert.ok(!requests.some(request=>request.url.pathname==='/api/public/academy/player-statistics'),
      'Do not read Academy records for First Team or unresolved players.');
    const academy=await loadPlayerPage(url,'akadimia-paiktis');
    assert.equal(academy.sportingProfile,null);
    assert.equal(academy.player.name,'Ανδρέας Πα.','Academy players keep the original profile page with the API-abbreviated name.');
    assert.equal(academy.player.organization_id,'lefteria_fc_academy');
    const {load:loadPlayerRoute}=await import('../src/routes/player/[id]/+page.server.ts');
    const {personPublicLink}=await import('../src/lib/public/public-urls.ts');
    async function routeHeaders(record){
      const path=personPublicLink('player',record);
      const headers={};
      await loadPlayerRoute({url:new URL('https://lefteriafc.cy'+path),
        params:{id:decodeURIComponent(path.split('/').at(-1))},setHeaders:values=>Object.assign(headers,values)});
      return headers;
    }
    const blocked={'x-robots-tag':'noindex, nofollow, noarchive','cache-control':'private, no-store'};
    assert.deepEqual(await routeHeaders(academy.player),blocked);
    assert.deepEqual(await routeHeaders(loaded.player),blocked);
    sections.players=[{...player,age:18},...originalPlayers.filter(p=>p.id!==player.id)];
    assert.deepEqual(await routeHeaders({...player,age:18}),blocked);
    sections.players=originalPlayers;
    assert.equal((await loadStaffPage(url,'staff-ID')).staff.name,'Recorded Coach');
    await assert.rejects(loadStaffPage(url,'academy-coach'),error=>error.status===404);
    const playerPage = readFileSync(new URL('../src/routes/player/[id]/+page.svelte', import.meta.url), 'utf8');
    assert.ok(playerPage.includes('organization={data.organization}'),
      'Player page must use the resolved player organization, not force the first team.');
    const {default:Profile}=await import('../src/lib/public/PublicPersonProfile.svelte');
    const profile=render(Profile,{props:{player:loaded.player}}).body;
    assert.match(profile,/&lt;script>Recorded Player&lt;\/script>/);assert.doesNotMatch(profile,/<script>|sentinel-private|sentinel-academy/);
    assert.match(profile,/Recorded public biography/);assert.match(profile,/>0<\/dd>/);
    assert.doesNotMatch(profile,/>—<\/dd>|<dt[^>]*>Ασίστ<\/dt>|<dt[^>]*>Λεπτά<\/dt>/);
    assert.match(profile,/href="\/team\?tab=roster"/);
    const detailed=render(Profile,{props:{player:{
      ...loaded.player,statistics:{...loaded.player.statistics,minutes_played:270}
    },gallery:[{ id:'sample',title:'Προπόνηση',image_url:'/team.jpg' }]}}).body;
    assert.match(detailed,/Λεπτά ανά αγώνα/);
    assert.match(detailed,/>67,5<\/dd>/);
    assert.match(detailed,/Μεγέθυνση φωτογραφίας 1/);
    assert.doesNotMatch(profile,/Μεγέθυνση φωτογραφίας|Λεπτά ανά αγώνα/);
    assert.doesNotMatch(render(Profile,{props:{player:{
      ...loaded.player, statistics:{minutes_played:20, appearances:0, goals:0}
    }}}).body,/ανά αγώνα|Infinity|NaN/);
    const academyProfile=render(Profile,{props:{player:academy.player}}).body;
    assert.ok(academyProfile.includes('href="/academy/groups"'));
    assert.match(academyProfile,/Τα τμήματα της Ακαδημίας/);
    assert.ok(!academyProfile.includes('href="/team?tab=roster"'));
    assert.ok(!academyProfile.includes('href="/team?tab=statistics"'));
    assert.doesNotMatch(academyProfile,/Στατιστικά πρώτης ομάδας/);
    assert.equal(academy.organization,'lefteria_fc_academy');
    assert.doesNotMatch(academyProfile,/data-testid="academy-sporting-profile"/);
    const privateEnv=await import('$app/env/private');
    const sportingCount=()=>requests.filter(request=>request.url.pathname==='/api/public/academy/player-statistics').length;
    const canonicalAcademyUrl=new URL('https://preview.test/player/akadimia-paiktis');
    const actualAcademyRoute=(selected=canonicalAcademyUrl,id='akadimia-paiktis')=>loadPlayerRoute({
      url:selected,params:{id},setHeaders:()=>{}
    });
    sportingStatus=200;
    assert.equal(sportingCount(),0,'Disabled profile enrichment must not call its API.');
    assert.equal((await actualAcademyRoute()).sportingProfile,null);
    assert.equal(sportingCount(),0);
    privateEnv.setSportingRead('true');
    assert.equal((await actualAcademyRoute()).sportingProfile,null,'Nonboolean flag must fail closed.');
    assert.equal(sportingCount(),0);
    privateEnv.setSportingRead(true);
    // Canonical identity resolution alone never performs optional I/O.
    assert.equal((await loadPlayerPage(url,'akadimia-paiktis')).sportingProfile,null);
    assert.equal(sportingCount(),0);
    // Existing legacy redirect and invalid return context must be resolved first.
    const beforeRedirect=sportingCount();
    await assert.rejects(actualAcademyRoute(new URL(canonicalAcademyUrl.href+'?team_id=forged')),
      e=>e.status===301 && e.location==='/player/akadimia-paiktis');
    assert.equal(sportingCount(),beforeRedirect);
    const originalAcademy=academyPlayers[0];
    const legacyAcademyId='250d36bf-d0ae-4b6a-98f0-b29cbba629c6';
    academyPlayers[0]={...originalAcademy,id:legacyAcademyId,public_legacy_id_available:true};
    try{
      await assert.rejects(actualAcademyRoute(new URL('https://preview.test/player/'+legacyAcademyId),legacyAcademyId),
        e=>e.status===301 && e.location==='/player/akadimia-paiktis');
      assert.equal(sportingCount(),beforeRedirect);
    }finally{academyPlayers[0]=originalAcademy;}
    const verified=await actualAcademyRoute();
    assert.deepEqual(verified.sportingProfile,officialRecord);
    const verifiedHtml=render(Profile,{props:verified}).body;
    assert.match(verifiedHtml,/data-testid="academy-sporting-profile"/);
    assert.match(verifiedHtml,/Σεζόν 2026\/27/);
    assert.match(verifiedHtml,/Σύνολο επαληθευμένων αγώνων/);
    assert.match(verifiedHtml,/Παίκτης του Αγώνα/);
    assert.match(verifiedHtml,/Hat-trick/);
    assert.match(verifiedHtml,/Τα στοιχεία είναι μερικά/);
    for(const bad of [{...officialRecord,player_id:'sibling'},{...officialRecord,private_notes:'sentinel-private'}]){
      sportingResponse=bad;
      const denied=await actualAcademyRoute();
      assert.equal(denied.sportingProfile,null);
      assert.doesNotMatch(render(Profile,{props:denied}).body,/data-testid="academy-sporting-profile"|sentinel-private/);
    }
    sportingResponse=officialRecord; sportingStatus=404;
    assert.equal((await actualAcademyRoute()).sportingProfile,null);
    sportingStatus=503;
    sportingHang=true;
    const countBeforeTimeout=sportingCount();
    const started=performance.now();
    try{
      const partial=await actualAcademyRoute();
      const elapsed=performance.now()-started;
      assert.equal(partial.player.id,'academy-child');
      assert.equal(partial.sportingProfile,null);
      assert.equal(sportingCount(),countBeforeTimeout+1);
      // Include roster requests, but allow a generous CI margin while still
      // distinguishing this from the normal three-second API deadline.
      assert.ok(elapsed<2000,'Optional statistics request exceeded page budget: '+elapsed);
      const closeDeadline=performance.now()+1000;
      while(!sportingClosed&&performance.now()<closeDeadline)await new Promise(resolve=>setTimeout(resolve,20));
      assert.ok(sportingClosed,'Timed-out statistics connection was not closed.');
    }finally{sportingHang=false;privateEnv.setSportingRead(false);}
    const sportingRequests=requests.filter(request=>request.url.pathname==='/api/public/academy/player-statistics');
    assert.ok(sportingRequests.length>=4);
    assert.ok(sportingRequests.every(request=>request.url.searchParams.get('player_id')==='academy-child'&&!request.cookie&&!request.authorization));

    const {default:Team}=await import('../src/routes/team/+page.svelte');
    for(const [tab,text] of [['roster','Recorded Player'],['staff','Recorded Coach'],['gallery','Δεν έχουν δημοσιευτεί φωτογραφίες.'],['venues','Δεν έχουν δημοσιευτεί γήπεδα.'],['statistics','ΣΤΑΤΙΣΤΙΚΑ ΠΑΙΚΤΩΝ']]) {
      const data=await loadTeamPage(new URL('https://preview.test/team?tab='+tab));assert.equal(data.tab,tab);
      const html=render(Team,{props:{data}}).body;assert.match(html,new RegExp(text));assert.doesNotMatch(html,/sentinel-academy|sentinel-private|<script>Recorded Player/);
      if(tab==='roster')assert.match(html,/href="\/player\/paiktis"/);
      if(tab==='statistics')assert.match(html,/>0<\/td>/);
    }
    assert.equal((await loadTeamPage(new URL('https://preview.test/team?tab=unknown'))).tab,'overview');
    sections.seasons = [
      {id:'current',organization_id:'lefteria_fc',name:'2026/27',is_current:true,is_archived:false,competitions:[]},
      {id:'old',organization_id:'lefteria_fc',name:'2024/25',is_current:false,is_archived:true,competitions:[]},
      {id:'academy-season',organization_id:'lefteria_fc_academy',name:'Academy season sentinel',is_current:true,is_archived:false,competitions:[]}
    ];
    const seasonHtml=render(Team,{props:{data:await loadTeamPage(new URL('https://preview.test/team'))}}).body;
    assert.match(seasonHtml,/<button\b(?=[^>]*data-testid="public-search-open")(?=[^>]*\sdisabled\b)[^>]*>/,
      'SSR must not advertise an interactive search button before its click handler is bound');
    assert.match(seasonHtml,/data-testid="team-current-season"/);
    assert.match(seasonHtml,/Σεζόν 2026\/27/);
    assert.doesNotMatch(seasonHtml,/2024\/25|Academy season sentinel/);
    const rosterSeason=render(Team,{props:{data:await loadTeamPage(new URL('https://preview.test/team?tab=roster'))}}).body;
    assert.match(rosterSeason,/data-testid="team-roster-season"/);
    assert.match(rosterSeason,/Σεζόν 2026\/27/);
    sections.seasons = [
      {id:'one',organization_id:'lefteria_fc',name:'Ambiguous One',is_current:true,is_archived:false,competitions:[]},
      {id:'two',organization_id:'lefteria_fc',name:'Ambiguous Two',is_current:true,is_archived:false,competitions:[]}
    ];
    const ambiguousHtml=render(Team,{props:{data:await loadTeamPage(new URL('https://preview.test/team'))}}).body;
    assert.doesNotMatch(ambiguousHtml,/data-testid="team-current-season"/);
    assert.doesNotMatch(ambiguousHtml,/Ambiguous One|Ambiguous Two/);
    sections.seasons = [];
    // Two published Club teams: all roster links and profiles must preserve
    // their independently authorized team identity without cross-team data.
    publishedTeams = [
      {id:'first-team-id',public_slug:'first-team',public_slug_aliases:['women-id'],public_legacy_id_available:true,name:'First Team',organization_id:'lefteria_fc',level:'First Team',description:null,banner_url:null},
      {id:'women-id',public_slug:'women-team',public_legacy_id_available:false,name:'Women Team',organization_id:'lefteria_fc',level:'Women',description:null,banner_url:null},
      {id:'women-id',public_slug:'foreign-team',public_legacy_id_available:true,name:'Wrong organization sentinel',organization_id:'lefteria_fc_academy',level:'Academy',description:null,banner_url:null},
      {id:'partial-team',name:'Unresolved team sentinel',organization_id:'lefteria_fc',level:'Selected',description:null,banner_url:null}
    ];
    sections.players = [
      {...player,team_id:'first-team-id'},
      {...player,id:'women-player',public_slug:'paiktis-2',public_legacy_id_available:false,name:'Recorded Women Player',age:23,team_id:'women-id',team_type:'Women'}
    ];
    const baseGallery=sections.gallery[0], baseVenue=sections.venues[0];
    sections.gallery = [
      {...baseGallery,id:'first-photo',title:'First Team photo only',team_id:'first-team-id'},
      {...baseGallery,id:'women-photo',title:'Women Team photo only',team_id:'women-id'},
      {...baseGallery,id:'women-player-photo',title:'Women player photo',team_id:null,player_id:'women-player'},
      {...baseGallery,id:'first-imported',title:'First Team imported photo',team_id:null,player_id:null,category:'First Team'},
      {...baseGallery,id:'unscoped-photo',title:'Unassigned club photo',team_id:null,player_id:null,category:'Club'},
      {...baseGallery,id:'academy-photo',title:'Academy photo sentinel',team_id:'women-id',
        organization_id:'lefteria_fc_academy',academy_group_id:'u12'}
    ];
    sections.venues = [
      {...baseVenue,id:'first-venue',name:'First Team home ground',is_home_ground:true},
      {...baseVenue,id:'women-venue',name:'Women Ground',is_home_ground:false,
        map_url:'https://maps.example.test/women'},
      {...baseVenue,id:'other-venue',name:'Unrelated training pitch',is_home_ground:false}
    ];
    publishedFixtures=[
      {id:'w-game',organization_id:'lefteria_fc',team_id:'women-id',venue:'Women Ground',status:'Scheduled'},
      {id:'m-game',organization_id:'lefteria_fc',team_id:'first-team-id',venue:'First Team home ground',status:'Scheduled'},
      {id:'last-game',organization_id:'lefteria_fc',team_id:'first-team-id',home_team:'Recorded club',away_team:'Recorded opponent',home_score:2,away_score:1,match_date:'2026-10-02',status:'Completed',venue:null,competition:null}
    ];
    const lastHtml=render(Team,{props:{data:await loadTeamPage(new URL('https://preview.test/team?team_id=first-team-id'))}}).body;
    assert.match(lastHtml,/data-testid="team-last-match"/);
    assert.match(lastHtml,/Recorded club/);
    assert.match(lastHtml,/2 - 1/);
    const womenOverview=render(Team,{props:{data:await loadTeamPage(new URL('https://preview.test/team?team_id=women-id'))}}).body;
    assert.doesNotMatch(womenOverview,/team-last-match|Recorded opponent|Wrong organization sentinel|Unresolved team sentinel/);
    await assert.rejects(loadTeamPage(new URL('https://preview.test/team?team_id=partial-team')),error=>error.status===404);
    const womenPage=await loadTeamPage(new URL('https://preview.test/team?tab=roster&team_id=women-id'));
    assert.equal(womenPage.selectedTeamId,'women-id');
    assert.equal((await loadTeamPage(new URL('https://preview.test/team?team=women-id'))).selectedTeamId,'first-team-id');
    const womenHtml=render(Team,{props:{data:womenPage}}).body;
    assert.match(womenHtml,/Recorded Women Player/);
    const scopedWomenGallery=render(Team,{props:{data:await loadTeamPage(
      new URL('https://preview.test/team?tab=gallery&team_id=women-id'))}}).body;
    assert.match(scopedWomenGallery,/Women Team photo only|Women player photo/);
    assert.doesNotMatch(scopedWomenGallery,/First Team photo only|First Team imported photo|Unassigned club photo|Academy photo sentinel/);
    const scopedFirstGallery=render(Team,{props:{data:await loadTeamPage(
      new URL('https://preview.test/team?tab=gallery&team_id=first-team-id'))}}).body;
    assert.match(scopedFirstGallery,/First Team photo only|First Team imported photo/);
    assert.doesNotMatch(scopedFirstGallery,/Women Team photo only|Women player photo|Unassigned club photo|Academy photo sentinel/);
    const scopedWomenVenues=render(Team,{props:{data:await loadTeamPage(
      new URL('https://preview.test/team?tab=venues&team_id=women-id'))}}).body;
    assert.match(scopedWomenVenues,/Women Ground/);
    assert.match(scopedWomenVenues,/https:\/\/maps\.example\.test\/women/);
    assert.doesNotMatch(scopedWomenVenues,/First Team home ground|Unrelated training pitch/);
    const scopedFirstVenues=render(Team,{props:{data:await loadTeamPage(
      new URL('https://preview.test/team?tab=venues&team_id=first-team-id'))}}).body;
    assert.match(scopedFirstVenues,/First Team home ground/);
    assert.doesNotMatch(scopedFirstVenues,/Women Ground|Unrelated training pitch/);
    assert.doesNotMatch(womenHtml,/Recorded Player&lt;\/script>|href="\/player\/script-recorded-player-script--Case--ID"/);
    assert.match(womenHtml,/\/player\/paiktis-2\?team=women-team/);
    await assert.rejects(loadTeamPage(new URL('https://preview.test/team?team_id=not-published')),error=>error.status===404);
    const womenProfile=await loadPlayerPage(new URL('https://preview.test/player/paiktis-2?team_id=women-id'),'paiktis-2');
    assert.equal(womenProfile.returnTeamId,'women-id');
    const womenProfileHtml=render(Profile,{props:womenProfile}).body;
    assert.match(womenProfileHtml,/\/team\?tab=roster&amp;team=women-team/);
    assert.match(womenProfileHtml,/\/team\?tab=statistics&amp;team=women-team/);
    const directWomen = await loadPlayerPage(new URL('https://preview.test/player/paiktis-2'), 'paiktis-2');
    assert.equal(directWomen.returnTeamId, 'women-id');
    const directWomenHtml = render(Profile, { props:directWomen }).body;
    assert.match(directWomenHtml, /href="\/team\?tab=roster&amp;team=women-team"[^>]*>ΓΥΝΑΙΚΕΙΑ ΟΜΑΔΑ/);
    assert.match(directWomenHtml, /href="\/team\?tab=statistics&amp;team=women-team"/);
    const forgedProfile=await loadPlayerPage(new URL('https://preview.test/player/paiktis-2?team_id=first-team-id'),'paiktis-2');
    assert.equal(forgedProfile.returnTeamId,null);
    const academyForged=await loadPlayerPage(new URL('https://preview.test/player/akadimia-paiktis?team_id=women-id'),'akadimia-paiktis');
    assert.equal(academyForged.returnTeamId,null);
    // Staff backlinks are also scoped to actual assignments and published
    // teams. Never let a forged team_id redirect a Women's coach to the First Team.
    const originalStaff=sections.staff;
    sections.staff=[
      {...staff,public_slug_aliases:['women-coach'],team_ids:['first-team-id']},
      {...staff,id:'women-coach',public_slug:'recorded-women-coach',public_legacy_id_available:false,name:'Recorded Women Coach',team_type:'Women',team_ids:['women-id']}
    ];
    const womenStaffPage=await loadTeamPage(new URL('https://preview.test/team?tab=staff&team_id=women-id'));
    const womenStaffHtml=render(Team,{props:{data:womenStaffPage}}).body;
    assert.match(womenStaffHtml,/\/staff\/recorded-women-coach\?team=women-team/);
    assert.doesNotMatch(womenStaffHtml,/href="\/staff\/staff-ID"/);
    const womenCoach=await loadStaffPage(new URL('https://preview.test/staff/recorded-women-coach--women-coach?team_id=women-id'),'recorded-women-coach--women-coach');
    assert.equal(womenCoach.returnTeamId,'women-id');
    const womenCoachHtml=render(Profile,{props:womenCoach}).body;
    assert.match(womenCoachHtml,/\/team\?tab=staff&amp;team=women-team/);
    const withHistory=render(Profile,{props:{...womenCoach,staff:{
      ...womenCoach.staff, badges:['UEFA B'], previous_experience:[{ club:'Recorded experience', years:'2022' }]
    }}}).body;
    assert.match(withHistory,/href="#staff-training"/);
    assert.match(withHistory,/id="staff-training"/);
    assert.match(withHistory,/href="#staff-history"/);
    assert.match(withHistory,/id="staff-history"/);
    assert.match(withHistory,/Recorded experience/);
    const forgedCoach=await loadStaffPage(new URL('https://preview.test/staff/recorded-women-coach--women-coach?team_id=first-team-id'),'recorded-women-coach--women-coach');
    assert.equal(forgedCoach.returnTeamId,null);
    sections.staff=originalStaff;
    sections.players = originalPlayers;
    sections.gallery = [baseGallery];
    sections.venues = [baseVenue];
    publishedFixtures = [];
    publishedTeams = [];
    firstTeamUnavailable=true;
    await assert.rejects(loadPlayerPage(url,'akadimia-paiktis'),error=>error.status===503);
    await assert.rejects(loadPlayerPage(url,'unknown'),error=>error.status===503,
      'Unknown ID must not become a false 404 while First Team projection is unavailable.');
    firstTeamUnavailable=false;
    unavailable=true;
    await assert.rejects(loadPlayerPage(url,'unknown'),error=>error.status===503);
    await assert.rejects(loadTeamPage(new URL('https://preview.test/team?tab=roster')),error=>error.status===503);
    assert.equal((await loadTeamPage(new URL('https://preview.test/team?tab=schedule'))).available,true);
    unavailable=false;wrongScope=true;
    await assert.rejects(loadPlayerPage(url,stableId),error=>error.status===503);
    assert.ok(requests.filter(row=>row.url.pathname==='/api/public/sections').every(row=>['lefteria_fc','lefteria_fc_academy'].includes(row.url.searchParams.get('organization_id'))));
    assert.ok(requests.every(row=>!row.cookie&&!row.authorization));
  } finally {hooks.deregister();await new Promise(resolve=>server.close(resolve));}
});
