import test from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { registerHooks } from 'node:module';
import { fileURLToPath } from 'node:url';
import { createServer } from 'node:http';
import { compile } from 'svelte/compiler';
import { render } from 'svelte/server';

test('Academy directory and detail use real scoped DTOs, preserve opaque IDs and distinguish unavailable from missing', async () => {
  const group = { id:'Group--Legacy', organization_id:'lefteria_fc_academy', name:'U12 Λεμεσού', age_range:'10–12 ετών',
    banner_url:null, city:'Λεμεσός', location_name:'Καταχωρισμένο γήπεδο', description:'Το τμήμα μας <script>unsafe</script>', season:'2026/27',
    training_schedule:'Δευτέρα 17:00–18:00\nΠέμπτη 17:00–18:00', display_order:1, medical_notes:'sentinel-private', coach_phone:'sentinel-private' };
  group.public_slug = 'u12-lemesou';
  group.public_slug_aliases = ['u12-palia'];
  const match = { id:'match', organization_id:'lefteria_fc_academy', academy_group_id:group.id, team_id:null,
    home_team:'U12 Λευτεριά', away_team:'Πραγματικός αντίπαλος', home_score:null, away_score:null,
    home_team_logo:null, away_team_logo:null, match_date:'2026-11-12', match_time:'10:00',
    competition:'Πρωτάθλημα U12', status:'Scheduled', venue:'Δημοτικό γήπεδο' };
  const fc = { organization_id:'lefteria_fc', club:null, academy_groups:[], teams:[], fixtures:[], news:[] };
  const academy = { ...fc, organization_id:'lefteria_fc_academy', academy_groups:[group], fixtures:[
    match, { ...match,id:'earlier',match_date:'2026-11-05' },
    { ...match,id:'completed',status:'Completed',home_score:2,away_score:1,match_date:'2026-10-20' },
    { ...match,id:'other-group',academy_group_id:'other',away_team:'Other group sentinel' },
    { ...match,id:'no-group',academy_group_id:null,away_team:'Unassigned fixture sentinel' },
    { ...match,id:'wrong-org',organization_id:'lefteria_fc',away_team:'First-team fixture sentinel' }
  ] };
  const sections = {
    organization_id:'lefteria_fc_academy',academy_stats:{
      id:'academy',organization_id:'lefteria_fc_academy',age_groups:1,athletes:2,trainings_per_week:3,dedication_pct:95
    },
    players:[
      {id:'academy-public-player',public_slug:'akadimia-paiktis',organization_id:'lefteria_fc_academy',team_type:'Academy',name:'Ανδρέας Πα.',
        academy_group_ids:[group.id],number:7,position:'Defender',image_url:null,
        statistics:{appearances:3,goals:0,assists:1,minutes_played:120},medical_notes:'sentinel-private'},
      {id:'wrong-group-player',organization_id:'lefteria_fc_academy',team_type:'Academy',name:'Different group sentinel',
        academy_group_ids:['other'],number:8,position:'Forward',image_url:null},
      {id:'wrong-org-player',organization_id:'lefteria_fc',team_type:'First Team',name:'Club player sentinel',
        academy_group_ids:[group.id],number:10,position:'Forward',image_url:null}
    ],
    staff:[
      {id:'academy-coach',organization_id:group.organization_id,name:'Verified Academy Coach',academy_group_ids:[group.id],
        public_slug:'verified-academy-coach',bio:'Details confined to the profile'},
      {id:'no-public-route',organization_id:group.organization_id,name:'Verified Academy Coach',academy_group_ids:[group.id]},
      {id:'legacy-coach',organization_id:group.organization_id,name:'Legacy Coach',academy_group_ids:[group.id],public_legacy_id_available:true},
      {id:'other-group-coach',organization_id:group.organization_id,name:'Other group coach sentinel',academy_group_ids:['other']},
      {id:'other-owner-coach',organization_id:'lefteria_fc',name:'Other owner coach sentinel',academy_group_ids:[group.id]}
    ],
    gallery:[
      {id:'group-gallery',organization_id:'lefteria_fc_academy',academy_group_id:group.id,
        title:'Επιβεβαιωμένη φωτογραφία',image_url:'https://example.test/academy.jpg'},
      {id:'foreign-gallery',organization_id:'lefteria_fc_academy',academy_group_id:'other',
        title:'Unrelated photo sentinel',image_url:'https://example.test/other.jpg'}
    ],fixtures:[
      ...academy.fixtures.map(row => ({ ...row, team_type: 'Academy' })),
      { ...match, team_type:'Academy', id:'full-schedule', match_date:'2027-06-20', away_team:'Προσεχής αντίπαλος εκτός αρχικής' },
      { ...match, team_type:'Academy', id:'full-result', status:'Completed', match_date:'2025-04-20', away_team:'Παλαιότερο αποτέλεσμα',
        recorded_season:'2024/25', home_score:4, away_score:3, public_slug:'palaioteros-agonas', public_slug_aliases:['old-match-alias'] },
      { ...match, team_type:'First Team', id:'wrong-team', away_team:'First-team fixture sentinel' }
    ],sponsors:[],modules:['fixture','player','gallery','season'].map(id=>({id,organization_id:group.organization_id,status:'ready'})),
    events:[],partners:[],seasons:[],reviews:[
      {id:'approved-review-1',organization_id:'lefteria_fc_academy',author_name:'Published Guardian',
        author_role:'Γονέας',rating:5,title:'Πολύ καλή συνεργασία',
        body:'Αληθινό δημοσιευμένο σχόλιο',response:'Ευχαριστούμε',published_at:'2026-11-01T12:00:00Z'},
      {id:'approved-review-2',organization_id:'lefteria_fc_academy',author_name:'Published Athlete',
        author_role:'Αθλητής',rating:3,title:null,body:'Δημοσιευμένη εμπειρία',
        response:null,published_at:'2026-10-11T12:00:00Z'},
      {id:'wrong-org-review',organization_id:'lefteria_fc',author_name:'Other organization review sentinel',
        author_role:'Fan',rating:5,title:'Club review',body:'Sentinel from First Team',
        response:null,published_at:'2026-11-12T12:00:00Z'}
    ],venues:[]
  };
  // A window entry may disappear from the full publication while the two public reads refresh.
  academy.fixtures.push({ ...match, id:'window-only', away_team:'Εφεδρική εγγραφή' });
  // The summary and full feed have the same fixture ID. The full published version wins when both exist.
  academy.fixtures[0] = { ...match, away_team:'Παλαιό όνομα αντιπάλου' };
  const moved = academy.fixtures.find(row => row.id === 'other-group');
  Object.assign(moved, { academy_group_id: group.id, away_team:'Εγγραφή που μετακινήθηκε' });
  let unavailable = false;
  let sectionsUnavailable = false;
  const requests=[];
  const server=createServer((request,response)=>{
    // Synchronous SSR compilation can outlive an idle loopback socket under load.
    // Use a fresh connection per request without changing the loader's deadlines.
    response.setHeader('Connection','close');
    const url=new URL(request.url,'http://fixture.test');
    requests.push({url,cookie:request.headers.cookie,authorization:request.headers.authorization});
    response.setHeader('content-type','application/json');
    if(url.pathname==='/api/public/sections'){
      response.statusCode = sectionsUnavailable ? 503 : 200;
      response.end(JSON.stringify(sectionsUnavailable ? {} : sections));return;
    }
    if(url.pathname!=='/api/public/site'){response.statusCode=404;response.end('{}');return;}
    if(url.searchParams.get('organization_id')==='lefteria_fc_academy') {
      response.statusCode=unavailable?503:200; response.end(JSON.stringify(unavailable?{}:academy));
    } else response.end(JSON.stringify(fc));
  });
  await new Promise(resolve=>server.listen(0,'127.0.0.1',resolve));
  const origin='http://127.0.0.1:'+server.address().port;
  const hooks=registerHooks({
    resolve(specifier,context,nextResolve){
      if(specifier==='$app/state') return {url:'data:text/javascript,'+encodeURIComponent('export const page={url:new URL("https://fixture.test/academy")};'),shortCircuit:true};
      if(specifier==='$app/env/private') return {url:'data:text/javascript,'+encodeURIComponent('export const INTERNAL_API_ORIGIN='+JSON.stringify(origin)),shortCircuit:true};
      if(specifier.startsWith('.')&&/\/src\//.test(context.parentURL??'')&&!/\.[a-z]+$/i.test(specifier)) {
        const candidate=new URL(specifier+'.ts',context.parentURL); if(existsSync(candidate))return nextResolve(candidate.href,context);
      }
      return nextResolve(specifier,context);
    },
    load(url,context,nextLoad){
      if(url.endsWith('.css'))return {format:'module',source:'export {};',shortCircuit:true};
      if(url.endsWith('.svelte')){const filename=fileURLToPath(url);return {format:'module',source:compile(readFileSync(filename,'utf8'),{filename,generate:'server'}).js.code,shortCircuit:true};}
      return nextLoad(url,context);
    }
  });
  try {
    const {load:listLoad}=await import('../src/routes/academy/groups/+page.server.ts');
    const {load:layoutLoad}=await import('../src/routes/+layout.server.ts');
    const loadDirectory=url=>{
      const layout=layoutLoad({url});
      return listLoad({url,parent:()=>layout});
    };
    const {load:detailLoad}=await import('../src/routes/academy/[slug]/+page.server.ts');
    const {academyGroupLink}=await import('../src/lib/public/navigation.ts');
    const list=await loadDirectory(new URL('https://fixture.test/academy/groups?organization_id=lefteria_fc'));
    assert.equal(list.organization,'lefteria_fc_academy');
    const {default:ListPage}=await import('../src/routes/academy/groups/+page.svelte');
    const listHtml=render(ListPage,{props:{data:list}}).body;
    assert.match(listHtml,/Ηλικιακές κατηγορίες/);
    assert.ok(listHtml.includes(academyGroupLink(group)));
    assert.match(listHtml,/Καταχωρισμένο γήπεδο/);
    assert.equal(list.sectionsAvailable,true);
    assert.match(listHtml,/academy-groups-philosophy/);
    assert.match(listHtml,/academy-groups-registration/);
    assert.match(listHtml,/academy-registration-cta-btn/);
    assert.match(listHtml,/Δευτέρα 17:00–18:00/);
    assert.match(listHtml,/Verified Academy Coach/);
    assert.match(listHtml,/data-testid="academy-published-player"/);
    assert.match(listHtml,/Ανδρέας Πα\./);
    assert.match(listHtml,/href="\/player\/akadimia-paiktis"/);
    assert.doesNotMatch(listHtml,/Different group sentinel|Club player sentinel|sentinel-private/);
    const directoryNoProjection=render(ListPage,{props:{data:{...list,
      sections:null,sectionsAvailable:false}}}).body;
    assert.match(directoryNoProjection,/Τα δημοσιευμένα στοιχεία αθλητών δεν είναι προσωρινά διαθέσιμα/);
    assert.doesNotMatch(directoryNoProjection,/Verified Academy Coach|Ανδρέας Πα\.|academy-published-player/);
    assert.ok(directoryNoProjection.includes(academyGroupLink(group)),
      'Approved group directory must survive public roster service downtime');

    assert.doesNotMatch(listHtml,/sentinel-private|<script>unsafe/);
    const path=academyGroupLink(group);
    const {groupPagePath}=await import('../src/lib/public/group-pages.ts');
    const loadSection=section=>detailLoad({url:new URL('https://fixture.test'+groupPagePath(group,section)),
      params:{slug:decodeURIComponent(path.slice('/academy/'.length)),section}});
    const pages=[];
    for (const section of ['roster','training','matches','results','statistics','gallery']) {
      const start=requests.length;
      pages.push(await loadSection(section));
      const feeds=requests.slice(start).map(row=>row.url).filter(url=>url.pathname==='/api/public/sections');
      assert.deepEqual(feeds.map(url=>url.searchParams.get('organization_id')), ['lefteria_fc_academy'], section);
    }
    const [detail,training,matches,results,statistics,gallery]=pages;
    assert.equal(detail.group.id,group.id);
    assert.deepEqual(detail.groupFixtures,[]);
    assert.deepEqual(matches.groupFixtures.map(item=>item.id),['earlier','match','full-schedule']);
    assert.deepEqual(results.groupFixtures.map(item=>item.id),['completed','full-result']);
    assert.deepEqual(statistics.groupPlayers.map(item=>item.id),['academy-public-player']);
    for (const page of [detail, training, matches, results, statistics, gallery]) {
      assert.deepEqual(page.groupCounts, {roster:1, matches:3, results:2, gallery:1});
      assert.doesNotMatch(JSON.stringify(page), /Other group sentinel|Unassigned fixture sentinel|First-team fixture sentinel|Εφεδρική εγγραφή/);
    }
    for (const page of [detail,training,statistics,gallery]) assert.deepEqual(page.groupFixtures,[]);
    for (const page of [training, matches, results]) {
      assert.deepEqual(page.groupPlayers, []);
      assert.deepEqual(page.groupGallery, []);
    }
    assert.deepEqual(gallery.groupPlayers, []);
    assert.deepEqual(statistics.groupGallery, []);
    assert.equal(detail.groupSectionsAvailable,true);
    assert.deepEqual(detail.groupPlayers.map(item=>item.id),['academy-public-player']);
    assert.deepEqual(detail.groupGallery,[]);
    assert.deepEqual(gallery.groupGallery.map(item=>item.id),['group-gallery']);
    for (const page of pages) {
      assert.deepEqual(page.groupCoaches.map(coach => [coach.name, coach.href ?? null]), [
        ['Verified Academy Coach', '/staff/verified-academy-coach'],
        ['Verified Academy Coach', null],
        ['Legacy Coach', '/staff/legacy-coach']
      ], page.section);
      for (const coach of page.groupCoaches) {
        assert.ok(Object.keys(coach).every(key => ['name', 'href'].includes(key)), page.section);
      }
    }
    await assert.rejects(
      detailLoad({url:new URL('https://fixture.test/academy/'+group.id),params:{slug:group.id}}),
      error => error.status === 301 && error.location === path,
      'Original opaque-ID links must redirect permanently to the verified readable group URL.');
    for (const former of ['u12-palia','previous-name--'+group.id]) {
      await assert.rejects(
        detailLoad({url:new URL('https://fixture.test/academy/'+encodeURIComponent(former)+'/training'),
          params:{slug:former,section:'training'}}),
        error => error.status === 301 && error.location === '/academy/u12-lemesou/training');
    }
    // An older API still returns a working readable URL in the middle of a rollout.
    const oldProjection = { ...group };
    delete oldProjection.public_slug;
    delete oldProjection.public_slug_aliases;
    academy.academy_groups = [oldProjection];
    const temporaryPath = academyGroupLink(oldProjection);
    await assert.rejects(detailLoad({url:new URL('https://fixture.test/academy/'+encodeURIComponent(group.id)+'/training'),
      params:{slug:group.id,section:'training'}}), error=>error.status===307 && error.location===temporaryPath+'/training');
    const temporaryGroup = await detailLoad({url:new URL('https://fixture.test'+temporaryPath),params:{slug:temporaryPath.split('/').pop()}});
    assert.equal(temporaryGroup.group.id,group.id);
    academy.academy_groups = [group];
    const {default:DetailPage}=await import('../src/routes/academy/[slug]/+page.svelte');
    const detailHtml=render(DetailPage,{props:{data:detail}}).body;
    const sectionHtml=[training,matches,results,statistics,gallery].map(data=>render(DetailPage,{props:{data}}).body);
    const allHtml=[detailHtml,...sectionHtml].join('\n');
    assert.match(sectionHtml[1], /Προσεχής αντίπαλος εκτός αρχικής/);
    assert.match(sectionHtml[2], /Παλαιότερο αποτέλεσμα/);
    assert.match(sectionHtml[2], /href="\/match\/palaioteros-agonas"/);
    assert.doesNotMatch(allHtml, /Παλαιό όνομα αντιπάλου|Εφεδρική εγγραφή|href="\/match\/(?:full-result|old-match-alias|completed|full-schedule)"/);
    assert.doesNotMatch(detailHtml,/Πραγματικός αντίπαλος|Επιβεβαιωμένη φωτογραφία/);
    for(const actual of ['Δευτέρα 17:00–18:00','Πέμπτη 17:00–18:00','Καταχωρισμένο γήπεδο','Πραγματικός αντίπαλος','2 : 1','10–12 ετών']) assert.ok(allHtml.includes(actual),actual);
    assert.doesNotMatch(allHtml,/sentinel-private|Other group sentinel|Unassigned fixture sentinel|First-team fixture sentinel|<script>unsafe/);
    assert.match(detailHtml,/&lt;script>unsafe/);
    for(const actual of ['Ανδρέας Πα.','Verified Academy Coach','Επιβεβαιωμένη φωτογραφία','ΡΟΣΤΕΡ','ΣΤΑΤΙΣΤΙΚΑ','ΓΚΑΛΕΡΙ'])
      assert.ok(allHtml.includes(actual),actual);
    assert.doesNotMatch(allHtml,/Different group sentinel|Club player sentinel|Unrelated photo sentinel|sentinel-private/);
    for(const slug of ['missing','group--legacy','u12--group--legacy'])
      await assert.rejects(detailLoad({url:new URL('https://fixture.test/academy/'+slug),params:{slug}}),error=>error.status===404);
    const {default:Landing}=await import('../src/routes/academy/+page.svelte');
    const landingHtml=render(Landing,{props:{data:list}}).body;
    assert.ok(landingHtml.includes(academyGroupLink(group)));
    assert.match(landingHtml,/href="\/academy\/groups"/);

    // Legacy free-text city and location names are not verified geographic
    // assignments; retain the published group while labelling it unassigned.
    assert.match(landingHtml,/data-testid="academy-landing-unassigned-groups"/);
    assert.match(landingHtml,/data-organization="lefteria_fc_academy"/);
    assert.match(landingHtml,/href="\/academy\/groups"/);
    assert.match(landingHtml,/Ηλικιακά τμήματα|ΗΛΙΚΙΑΚΑ ΤΜΗΜΑΤΑ|ΔΕΙΤΕ ΟΛΑ ΤΑ ΤΜΗΜΑΤΑ/i);
    assert.match(landingHtml,/footer-nav-groups/);
    assert.match(landingHtml,/footer-nav-sponsors/);
    assert.doesNotMatch(landingHtml,/footer-nav-team/);
    assert.doesNotMatch(landingHtml,/data-testid="academy-landing-verified-city"/);
    assert.doesNotMatch(landingHtml,/Άλλη περιοχή/);
    assert.doesNotMatch(landingHtml,/Other group sentinel|Unassigned fixture sentinel|First-team fixture sentinel/);

    const cityGroup={...group,id:'verified-lemesos',name:'U10 Λεμεσός',
      city_id:'verified-city-lemesos',city:'Λεμεσός',city_slug:'lemesos',
      location_id:'verified-location-limassol',location_name:'Πολεμίδια',location_slug:'polemidia'};
    const secondCityGroup={...group,id:'verified-pafos',name:'U14 Πάφος',
      city_id:'verified-city-pafos',city:'Πάφος',city_slug:'pafos',
      location_id:'verified-location-pafos',location_name:'Κέντρο Πάφου',location_slug:'kentron'};
    const legacyUnassigned={...group,id:'legacy-pafos',name:'Legacy Pafos U12',
      city:'Πάφος',location_name:'Κέντρο Πάφου'};
    const mixedHtml=render(Landing,{props:{data:{...list,
      site:{...list.site,academy_groups:[cityGroup,secondCityGroup,legacyUnassigned]}}}}).body;
    assert.equal((mixedHtml.match(/data-testid="academy-landing-verified-city"/g)??[]).length,2);
    assert.equal((mixedHtml.match(/data-testid="academy-landing-verified-location"/g)??[]).length,2);
    assert.match(mixedHtml,/href="#academy-landing-city-lemesos"/);
    assert.match(mixedHtml,/href="#academy-landing-city-pafos"/);
    assert.match(mixedHtml,/href="\/academy\/groups#academy-city-lemesos"/);
    assert.match(mixedHtml,/id="academy-landing-location-lemesos-polemidia"/);
    assert.match(mixedHtml,/Legacy Pafos U12/);
    assert.match(mixedHtml,/data-testid="academy-landing-unassigned-groups"/);
    assert.match(mixedHtml,/2 πόλεις · 2 τοποθεσίες/);
    assert.doesNotMatch(mixedHtml,/Άλλη περιοχή|Other group sentinel|Unassigned fixture sentinel|First-team fixture sentinel/);

    const {load:landingLoad}=await import('../src/routes/academy/+page.server.ts');
    const landingUrl=new URL('https://fixture.test/academy');
    const layoutData=layoutLoad({url:landingUrl});
    const withStats=await landingLoad({url:landingUrl,parent:()=>layoutData});
    const withStatsHtml=render(Landing,{props:{data:withStats}}).body;
    assert.match(withStatsHtml,/Η ΑΚΑΔΗΜΙΑ ΣΕ ΑΡΙΘΜΟΥΣ/);
    assert.match(withStatsHtml,/>95%<\/strong>/);
    assert.match(withStatsHtml,/academy-development-philosophy/);
    assert.match(withStatsHtml,/academy-registration-cta-btn/);
    assert.match(withStatsHtml,/data-testid="academy-public-reviews"/);
    assert.match(withStatsHtml,/Published Guardian/);
    assert.match(withStatsHtml,/Published Athlete/);
    assert.match(withStatsHtml,/Γονέας/);
    assert.match(withStatsHtml,/Αθλητής/);
    assert.match(withStatsHtml,/4\/5/);
    assert.match(withStatsHtml,/Ευχαριστούμε/);
    assert.doesNotMatch(withStatsHtml,/Other organization review sentinel|Sentinel from First Team/);
    const withoutReviews = render(Landing,{props:{data:{
      ...withStats, sections:{...withStats.sections,reviews:[]}
    }}}).body;
    assert.doesNotMatch(withoutReviews,/academy-public-reviews|academy-published-rating-summary/);
    const [guardian,,clubReview]=withStats.sections.reviews;
    const oneReview={...guardian,author_role:'unlisted-role',author_email:'private-review@example.test'};
    const singular=render(Landing,{props:{data:{...withStats,sections:{...withStats.sections,
      reviews:[oneReview,oneReview,clubReview,{...oneReview,id:'invalid',rating:9,body:'Invalid rating sentinel'}]}}}}).body;
    assert.match(singular,/1 δημοσιευμένη αξιολόγηση/);
    assert.doesNotMatch(singular,/unlisted-role|private-review@example\.test|Invalid rating sentinel|Other organization review sentinel/);

    assert.ok(requests.every(row=>row.cookie===undefined&&row.authorization===undefined));
    assert.ok(requests.every(row=>['lefteria_fc_academy','lefteria_fc'].includes(row.url.searchParams.get('organization_id'))));
    const modules = sections.modules;
    const fixtureHtml = (data, tab) => {
      const html = render(DetailPage,{props:{data}}).body;
      return html.slice(html.indexOf('id="'+tab+'"')).split('</section>')[0];
    };
    for (const withoutFixtureMetadata of [false, true]) {
      sections.modules = withoutFixtureMetadata ? modules.filter(row=>row.id!=='fixture')
        : modules.map(row=>row.id==='fixture'?{...row,status:'partial'}:row);
      const partial = await loadSection('matches');
      assert.equal(partial.groupCounts.matches,null);
      assert.equal(partial.groupCounts.results,null);
      assert.deepEqual(partial.groupFixtures.map(row=>row.id), ['earlier','match','window-only','full-schedule']);
      const partialHtml = fixtureHtml(partial,'matches');
      assert.match(partialHtml,/role="status"/);
      assert.match(partialHtml,/Προσεχής αντίπαλος εκτός αρχικής/);
      assert.match(partialHtml,/Εφεδρική εγγραφή/);
      assert.doesNotMatch(partialHtml,/Παλαιό όνομα αντιπάλου|Εγγραφή που μετακινήθηκε/);
    }
    sections.modules = modules;
    sectionsUnavailable = true;
    const partial = await loadSection('roster');
    assert.equal(partial.groupSectionsAvailable, false);
    assert.deepEqual(partial.groupCoaches, []);
    assert.deepEqual(partial.groupCounts, {roster:null, matches:null, results:null, gallery:null});
    const windowResult = await loadSection('results');
    assert.deepEqual(windowResult.groupCoaches, []);
    assert.deepEqual(windowResult.groupFixtures.map(row=>row.id),['completed']);
    assert.match(fixtureHtml(windowResult,'results'),/role="status"/);
    academy.fixtures = [];
    const noWindowResult = fixtureHtml(await loadSection('results'),'results');
    assert.match(noWindowResult,/role="status"/);
    assert.doesNotMatch(noWindowResult,/Δεν έχουν καταχωριστεί αποτελέσματα/);
    sectionsUnavailable = false;
    sections.players = [];
    sections.staff = sections.staff.filter(coach => !coach.academy_group_ids.includes(group.id));
    sections.gallery = [];
    sections.fixtures = [];
    academy.fixtures = [match];
    sections.modules = modules.map(row=>({...row,status:'empty'}));
    const empty = await loadSection('roster');
    assert.deepEqual(empty.groupCoaches, []);
    assert.doesNotMatch(render(DetailPage,{props:{data:empty}}).body, /Προπονητικό επιτελείο/);
    assert.equal(empty.groupSectionsAvailable, true);
    assert.deepEqual(empty.groupCounts, {roster:0, matches:0, results:0, gallery:0});
    assert.match(fixtureHtml(await loadSection('results'),'results'),/Δεν έχουν καταχωριστεί αποτελέσματα/);
    unavailable=true;
    await assert.rejects(loadDirectory(new URL('https://fixture.test/academy/groups')),error=>error.status===503);
    await assert.rejects(detailLoad({url:new URL('https://fixture.test/academy/missing'),params:{slug:'missing'}}),error=>error.status===503,'Missing source must not be misreported as an unknown group.');
  } finally {hooks.deregister();await new Promise(resolve=>server.close(resolve));}
});
