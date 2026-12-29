import test from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { registerHooks } from 'node:module';
import { fileURLToPath } from 'node:url';
import { createServer } from 'node:http';
import { compile } from 'svelte/compiler';
import { render } from 'svelte/server';

function installHooks(origin) {
  return registerHooks({
    resolve(specifier, context, nextResolve) {
      if (specifier === '$app/state') return { url:'data:text/javascript,'+encodeURIComponent('export const page={url:new URL("https://fixture.test/events")};'),shortCircuit:true };
      if (specifier === '$app/env/private') return { url:'data:text/javascript,'+encodeURIComponent('export const INTERNAL_API_ORIGIN='+JSON.stringify(origin)),shortCircuit:true };
      if (specifier.startsWith('.') && /\/src\/(?:lib|routes)\//.test(context.parentURL ?? '') && !/\.[a-z]+$/i.test(specifier)) {
        const candidate = new URL(specifier+'.ts',context.parentURL);
        if (existsSync(candidate)) return nextResolve(candidate.href,context);
      }
      return nextResolve(specifier,context);
    },
    load(url, context, nextLoad) {
      if (url.endsWith('.css')) return {format:'module',source:'export {};',shortCircuit:true};
      if (url.endsWith('.svelte')) {
        const filename=fileURLToPath(url);
        return {format:'module',source:compile(readFileSync(filename,'utf8'),{filename,generate:'server'}).js.code,shortCircuit:true};
      }
      return nextLoad(url,context);
    }
  });
}

test('public catalogs preserve real filters, legacy selectors, shared records, safe source content and unavailable/unknown distinctions',async()=>{
  const club='lefteria_fc',academy='lefteria_fc_academy';
  const event={id:'Event--Case',organization_id:club,title:'Recorded community day',description:'## Recorded details\n\n<script>unsafe()</script> **Together**',event_type:'community',start_at:'2026-11-08T13:00:00Z',end_at:'2026-11-08T15:00:00Z',location:'Recorded ground',cover_image_url:null,capacity:0,price_eur:0,registration_url:'https://example.test/event',status:'live',is_featured:false};
  const past={...event,id:'past',title:'Recorded past event',start_at:'2026-10-08T13:00:00Z',end_at:null,event_type:'social'};
  const partner={id:'Partner-ID',organization_id:club,slug:'real-partner',name:'Recorded partner',partner_type:'technical',tagline:'Recorded partnership',hero_image_url:null,headshot_url:null,executive_name:'Public executive',executive_role:'Director',bio:'Recorded biography',bio_bullets:['Recorded achievement'],staff_members:[{name:'Public colleague',role:'Coach',photo_url:null,bio:'Recorded public biography'}],benefits:[{title:'Training',description:'Recorded benefit',icon:null}],website_url:'https://example.test/partner',socials:[{platform:'Unsafe',url:'javascript:alert(1)'}],cta_title:'Recorded contact',cta_text:'Ask our partner',cta_button1_label:'Contact',cta_button1_url:'https://example.test/contact',cta_button2_label:'Unsafe CTA',cta_button2_url:'javascript:alert(1)',display_order:1};
  const sponsor={id:'Sponsor/ID',organization_id:club,name:'Recorded sponsor',description:'Sponsor **description**',logo_url:null,banner_url:null,website:'https://example.test/sponsor',facebook:null,instagram:null,twitter:null,youtube:null,linkedin:null,level:'gold',sponsor_type:'first_team',display_order:1,content_blocks:[{id:'block',type:'text',title:'Recorded block',content:'<img src=x onerror=unsafe()>',image_url:null,link_url:'javascript:alert(1)',link_text:'Unsafe source link',images:[],items:[{label:'Established',value:'2024'}]}]};
  const stats={appearances:0,goals:0,assists:null,minutes_played:null,clean_sheets:null,yellow_cards:null,red_cards:null};
  const fixture={id:'match',organization_id:club,home_team:'Recorded club',away_team:'Recorded opponent',home_team_logo:null,away_team_logo:null,home_score:0,away_score:0,match_date:'2026-10-10',match_time:null,venue:null,competition:'Recorded competition',status:'Completed',team_id:null,academy_group_id:null,season:'2025/26',team_type:'First Team'};
  const archive={id:'Archive--ID',organization_id:club,season_id:'season',season_name:'2025/26',archived_at:'2026-10-31T10:00:00Z',team_type:'First Team',fixtures:[fixture],standings:[],player_stats:[{player_id:'player',name:'Public Player',number:9,image_url:null,statistics:stats}],top_scorer_name:null,top_scorer_goals:0};
  const empty={organization_id:club,players:[],staff:[],academy_groups:[],standings:[],venues:[],seasons:[],gallery:[],sponsors:[],partners:[],events:[],products:[],trial_settings:null,fixtures:[],tickets:[],archived_seasons:[],reviews:[],academy_stats:null,potm:{id:'month',organization_id:club,month_key:'2026-11',total_votes:0,results:[]},branding:null,modules:[],snapshot_at:'2026-10-31T00:00:00Z',generated_at:'2026-11-02T12:00:00Z',time_zone:'Asia/Nicosia'};
  const sections={
    [club]:{...empty,events:[event,past],partners:[partner],sponsors:[sponsor],archived_seasons:[archive]},
    [academy]:{...empty,organization_id:academy,events:[{...event,organization_id:academy}],partners:[{...partner,organization_id:academy}],sponsors:[{...sponsor,id:'academy-sponsor',organization_id:academy,sponsor_type:'academy'}],archived_seasons:[{...archive,organization_id:academy,team_type:'Academy',player_stats:[{...archive.player_stats[0],name:'Ανδρέας Πα.'}]}]}
  };
  let unavailable=false;
  const requests=[];
  const server=createServer((request,response)=>{
    const url=new URL(request.url,'http://fixture.test');const organization=url.searchParams.get('organization_id');
    requests.push({path:url.pathname,organization,cookie:request.headers.cookie,authorization:request.headers.authorization});
    response.setHeader('content-type','application/json');
    if(url.pathname==='/api/public/site'){response.end(JSON.stringify({organization_id:organization,club:null,teams:[],academy_groups:[],news:[],fixtures:[]}));return;}
    if(url.pathname==='/api/public/academy/navigation'){response.end(JSON.stringify({organization_id:'lefteria_fc_academy',academy_groups:[]}));return;}
    if(unavailable && organization===academy){response.statusCode=503;response.end('{}');return;}
    response.end(JSON.stringify(sections[organization]));
  });
  // Keep the fixture connection alive while Svelte compiles between catalog reads.
  server.keepAliveTimeout = 60_000;
  await new Promise(resolve=>server.listen(0,'127.0.0.1',resolve));
  const installed=installHooks('http://127.0.0.1:'+server.address().port);
  try{
    const {loadPublicCatalog:list,loadPublicCatalogDetail:detail}=await import('../src/lib/server/public-catalog.ts');
    const url=path=>new URL(path,'https://preview.test');
    const events=await list(url('/events'),'events');
    assert.equal(events.cards.length,1);assert.equal(events.cards[0].title,event.title);assert.equal(events.cards[0].scopeLabel,'ΣΥΛΛΟΓΟΣ & ΑΚΑΔΗΜΙΑ');
    assert.equal((await list(url('/events?when=past&type=social'),'events')).cards[0].id,'past');
    assert.equal((await list(url('/events?when=all'),'events')).cards.length,2);
    assert.equal((await list(url('/events?scope=academy&when=all'),'events')).cards.length,1);
    await assert.rejects(list(url('/events?scope=other'),'events'),error=>error.status===400);
    await assert.rejects(list(url('/events?when=unknown'),'events'),error=>error.status===400);
    const pastList=await list(url('/events?scope=first_team&when=past&type=social'),'events');
    const pastLink=new URL(pastList.cards[0].href,'https://preview.test');
    assert.equal(pastLink.searchParams.get('scope'),'first_team');
    const pastDetail=await detail(pastLink,'events','past');
    assert.equal(pastDetail.backHref,'/events?scope=first_team&when=past&type=social');
    const globalLink=new URL(events.cards[0].href,'https://preview.test');
    assert.equal(globalLink.searchParams.get('scope'),'academy');
    assert.equal(globalLink.searchParams.get('list_scope'),'all');
    assert.equal((await detail(globalLink,'events',event.id)).backHref,'/events?when=upcoming');
    assert.equal((await detail(url('/events/detail?scope=first_team'),'events',event.id)).backHref,'/events?scope=first_team&when=all');
    await assert.rejects(detail(url('/events/detail?list_scope=https://evil.test'),'events',event.id),error=>error.status===400);
    await assert.rejects(detail(url('/events/detail?when=unknown'),'events',event.id),error=>error.status===400);
    await assert.rejects(detail(url('/events/detail?type=%00'),'events',event.id),error=>error.status===400);
    const partnerList=await list(url('/partners'),'partners');assert.equal(partnerList.cards.length,1);assert.match(partnerList.cards[0].href,/\/partners\/real-partner/);
    assert.equal((await detail(url('/partners/real-partner'),'partners','real-partner')).partner.id,partner.id);
    assert.equal((await detail(url('/partners/legacy'),'partners','recorded--Partner-ID')).partner.id,partner.id);
    assert.equal((await detail(url('/events/event'),'events',event.id)).event.id,event.id);
    await assert.rejects(detail(url('/events/event'),'events','event--case'),error=>error.status===404);
    const sponsors=await list(url('/sponsors/first-team?scope=academy'),'sponsors','first_team');assert.equal(sponsors.cards.length,1);assert.equal(sponsors.cards[0].organization,club);
    assert.equal(new URL(sponsors.cards[0].href,url('/')).pathname,'/sponsors/recorded-sponsor');
    assert.equal(sponsors.fixedScope,'first_team');
    const firstTeamSponsorLink=new URL(sponsors.cards[0].href,'https://preview.test');
    assert.equal(firstTeamSponsorLink.searchParams.get('scope'),'first_team');
    assert.equal(firstTeamSponsorLink.searchParams.get('list_scope'),'first_team');
    const firstTeamSponsor=await detail(firstTeamSponsorLink,'sponsors',sponsor.id);
    assert.equal(firstTeamSponsor.sponsor?.organization_id,club);
    assert.equal(firstTeamSponsor.backHref,'/sponsors/first-team');
    const academySponsors=await list(url('/sponsors/academy?scope=first_team'),'sponsors','academy');
    assert.equal(academySponsors.fixedScope,'academy');
    assert.deepEqual(academySponsors.cards.map(x=>x.id),['academy-sponsor']);
    const academySponsorLink=new URL(academySponsors.cards[0].href,'https://preview.test');
    assert.equal(academySponsorLink.searchParams.get('scope'),'academy');
    assert.equal(academySponsorLink.searchParams.get('list_scope'),'academy');
    const academySponsor=await detail(academySponsorLink,'sponsors','academy-sponsor');
    assert.equal(academySponsor.sponsor?.organization_id,academy);
    assert.equal(academySponsor.backHref,'/sponsors/academy');
    await assert.rejects(detail(url('/sponsors/forged?scope=academy&list_scope=academy'),'sponsors',sponsor.id),error=>error.status===404);
    await assert.rejects(detail(url('/sponsors/forged?scope=first_team&list_scope=academy'),'sponsors',sponsor.id),error=>error.status===404);

    const seasonList=await list(url('/seasons'),'seasons');assert.equal(seasonList.cards.length,2);
    const season=await detail(url('/seasons/Archive--ID'),'seasons','Archive--ID');assert.equal(season.archives.length,2);
    assert.equal((await detail(url('/seasons/Archive--ID?scope=academy'),'seasons','Archive--ID')).archives[0].organization_id,academy);
    await assert.rejects(detail(url('/seasons/missing'),'seasons','missing'),error=>error.status===404);
    const {default:List}=await import('../src/lib/public/PublicCatalogList.svelte');
    const partnersHtml=render(List,{props:{data:partnerList}}).body;
    assert.match(partnersHtml,/ΛΕΥΤΕΡΙΑ FC <em[^>]*>PARTNERS<\/em>/);
    assert.match(partnersHtml,/ΣΥΛΛΟΓΟΣ &amp; ΑΚΑΔΗΜΙΑ/);
    assert.match(partnersHtml,/href="\/contact\?topic=partnership"/);
    const academyPartnersHtml=render(List,{props:{data:await list(url('/partners?scope=academy'),'partners')}}).body;
    assert.match(academyPartnersHtml,/href="\/contact\?topic=partnership(?:&amp;|&)team=academy"/);
    const academySponsorHtml=render(List,{props:{data:academySponsors}}).body;
    assert.match(academySponsorHtml.replaceAll(/<!--.*?-->/gs,''),/<h1[^>]*>Χορηγοί <em[^>]*>Ακαδημίας<\/em>/);
    assert.match(academySponsorHtml,/href="\/contact\?topic=partnership(?:&amp;|&)team=academy"/);
    assert.match(academySponsorHtml,/data-testid="catalog-locked-organization"/);
    assert.doesNotMatch(academySponsorHtml,/Sponsor%2FID|<select name="scope"/);
    const firstTeamSponsorHtml=render(List,{props:{data:sponsors}}).body;
    assert.match(firstTeamSponsorHtml.replaceAll(/<!--.*?-->/gs,''),/<h1[^>]*>Χορηγοί <em[^>]*>Ομάδας<\/em>/);
    assert.match(firstTeamSponsorHtml,/data-level="gold"/);
    assert.doesNotMatch(firstTeamSponsorHtml,/Εφαρμογή φίλτρων/);
    assert.doesNotMatch(firstTeamSponsorHtml,/academy-sponsor|<select name="scope"/);
    const {default:Detail}=await import('../src/lib/public/PublicCatalogDetail.svelte');
    const html=render(List,{props:{data:events}}).body;assert.match(html,/Recorded community day/);assert.match(html,/name="when"/);assert.match(html,/action="\/events"/);assert.doesNotMatch(html,/Recorded past event/);
    assert.match(html,/Recorded ground/);assert.match(html,/15:00/);assert.match(html,/Δωρεάν/);
    // The date on the cover and the full local time must agree across midnight in Cyprus.
    const late={...events,cards:events.cards.map(card=>({...card,meta:'2026-12-07T22:30:00Z',image:'/events-published-cover.jpg'}))};
    const lateHtml=render(List,{props:{data:late}}).body;
    assert.match(lateHtml,/src="\/events-published-cover\.jpg"/);
    assert.match(lateHtml,/<strong[^>]*>8<\/strong>/);
    assert.match(lateHtml,/00:30/);
    assert.match(html,/published-event-capacity/);
    assert.match(html,/Θέσεις συνολικά/);
    assert.equal(events.cards[0].event.capacity,0,'Only the published total capacity is shown, never an invented remaining count.');
    assert.equal(events.cards[0].event.is_featured,false);
    const featured={...events,cards:events.cards.map(card=>({...card,event:{...card.event,is_featured:true}}))};
    assert.match(render(List,{props:{data:featured}}).body,/published-featured-event/);
    assert.match(render(List,{props:{data:featured}}).body,/Επιλεγμένη εκδήλωση/);
    const undisclosedCapacity={...events,cards:events.cards.map(card=>({...card,event:{...card.event,capacity:null}}))};
    assert.doesNotMatch(render(List,{props:{data:undisclosedCapacity}}).body,/Θέσεις συνολικά/);
    const pastHtml=render(List,{props:{data:pastList}}).body;
    assert.match(html,/Κοινότητα/);
    assert.match(html,/date-strip/);
    assert.doesNotMatch(html,/data-testid="directory-reset"/);
    assert.match(pastHtml,/data-testid="directory-reset"/);
    const archiveListHtml=render(List,{props:{data:seasonList}}).body;
    assert.equal(seasonList.cards[0].archive.players, 1);
    assert.match(archiveListHtml,/data-testid="catalog-finder"/);
    assert.match(archiveListHtml,/Αρχειοθέτηση/);
    assert.match(archiveListHtml,/href="\/seasons\?scope=first_team"/);
    assert.match(archiveListHtml,/href="\/seasons\?scope=academy"/);
    assert.doesNotMatch(archiveListHtml,/name="when"/);
    assert.match(pastHtml,/Κοινωνική/);
    const returnedHtml=render(Detail,{props:{data:pastDetail}}).body;
    assert.match(returnedHtml,/Αντιγραφή συνδέσμου/);
    assert.equal(returnedHtml.split('href="/events?scope=first_team&amp;when=past&amp;type=social"').length-1,2,
      'Both return links keep the same event scope, date range and category');
    assert.match(returnedHtml,/href="\/events\?scope=first_team&amp;when=past&amp;type=social"/);
    const unknownPrice={...events,cards:events.cards.map(item=>({...item,event:{...item.event,price_eur:null}}))};
    assert.doesNotMatch(render(List,{props:{data:unknownPrice}}).body,/Δωρεάν/);
    const eventHtml=render(Detail,{props:{data:await detail(url('/events/detail'),'events',event.id)}}).body;
    const recordedEventData=await detail(url('/events/detail'),'events',event.id);
    const scheduled = { ...recordedEventData,
      site: { ...recordedEventData.site, organization_id: recordedEventData.event.organization_id, generated_at: '2026-11-02T12:00:00Z', time_zone: 'Asia/Nicosia' },
      event: { ...recordedEventData.event, public_slug: 'community-day', status: 'live' }
    };
    const downloadHtml = render(Detail,{props:{data:scheduled}}).body;
    assert.match(downloadHtml,/download="lefteria-event\.ics"/);
    assert.match(downloadHtml,/data:text\/calendar/);
    const closed = { ...scheduled, event: { ...scheduled.event, status: 'cancelled' } };
    assert.doesNotMatch(render(Detail,{props:{data:closed}}).body,/data-testid="save-event"/);
    // A real published poster uses the event-specific detail image, while no
    // cover must not create an empty masthead image slot.
    assert.doesNotMatch(eventHtml,/class="catalog-detail-image\b/);
    const posterHtml=render(Detail,{props:{data:{...recordedEventData,event:{
      ...recordedEventData.event,cover_image_url:'/events-published-cover.jpg'
    }}}}).body;
    assert.match(posterHtml,/data-kind="events"/);
    assert.match(posterHtml,/class="catalog-detail-image\b/);
    assert.match(posterHtml,/<img[^>]*src="\/events-published-cover\.jpg"/);
    const noRsvp={...recordedEventData,event:{...recordedEventData.event,registration_url:null}};
    const noRsvpHtml=render(Detail,{props:{data:noRsvp}}).body;
    assert.match(noRsvpHtml,/data-testid="event-no-rsvp-backend"/);
    assert.match(noRsvpHtml,/\/contact\?organization_id=lefteria_fc/);
    assert.doesNotMatch(noRsvpHtml,/event-external-registration|href="https:\/\/example.test\/event"/);
    assert.doesNotMatch(eventHtml,/event-no-rsvp-backend/);
    const academyInquiry=render(Detail,{props:{data:{
      ...noRsvp,event:{...noRsvp.event,organization_id:'lefteria_fc_academy'}
    }}}).body;
    assert.match(academyInquiry,/\/contact\?organization_id=lefteria_fc_academy/);
    const cancelled=render(Detail,{props:{data:{...noRsvp,event:{...noRsvp.event,status:'cancelled'}}}}).body;
    assert.doesNotMatch(cancelled,/event-contact-inquiry/);
    assert.match(cancelled,/Ακυρώθηκε/);
    assert.match(eventHtml,/15:00/);assert.match(eventHtml,/Asia\/Nicosia/);assert.match(eventHtml,/Δωρεάν/);assert.match(eventHtml,/&lt;script>/);assert.doesNotMatch(eventHtml,/<script>unsafe/);
    const partnerHtml=render(Detail,{props:{data:await detail(url('/partners/real-partner'),'partners','real-partner')}}).body;
    assert.match(partnerHtml,/Public colleague/);assert.match(partnerHtml,/Recorded benefit/);assert.match(partnerHtml,/href="https:\/\/example.test\/contact"/);assert.doesNotMatch(partnerHtml,/href="javascript:|Unsafe CTA/);
    const sponsorHtml=render(Detail,{props:{data:await detail(url('/sponsors/detail?scope=first_team'),'sponsors',sponsor.id)}}).body;
    assert.match(sponsorHtml,/Recorded block/);assert.match(sponsorHtml,/&lt;img/);assert.doesNotMatch(sponsorHtml,/<img src=x|href="javascript:/);
    const archiveHtml=render(Detail,{props:{data:season}}).body;assert.match(archiveHtml,/0 : 0/);assert.match(archiveHtml,/Ανδρέας Πα\./);assert.match(archiveHtml,/>—<\/td>/);assert.doesNotMatch(archiveHtml,/null|Παπαδόπουλος|medical|parent_phone/);
    assert.match(archiveHtml,/href="#players-0"/);
    assert.match(archiveHtml,/id="players-0"/);
    assert.ok(requests.every(row=>(row.path==='/api/public/academy/navigation'?row.organization===null:['/api/public/site','/api/public/sections'].includes(row.path)&&[club,academy].includes(row.organization))&&row.cookie===undefined&&row.authorization===undefined));
    // Real /vote server loader + SSR, not a component-only synthetic count.
    sections[club].players=[
      {id:'public-first',organization_id:club,team_type:'First Team',name:'Published First Team Player',number:8,position:'Midfielder',image_url:null},
      {id:'public-youth',organization_id:academy,team_type:'Academy',name:'Excluded Youth Sentinel',number:9,position:null,image_url:null}];
    sections[club].snapshot_at='2026-11-01T10:00:00Z';
    sections[club].modules=[{id:'potm',organization_id:club,status:'ready',published_count:1,quarantined_count:0}];
    sections[club].potm={id:'2026-11',organization_id:club,month_key:'2026-11',total_votes:3,
      results:[{player_id:'public-first',votes:3,voter_phone:'Excluded Voter Sentinel'}]};
    const {load:loadVote}=await import('../src/routes/vote/+page.server.ts');
    const {default:VotePage}=await import('../src/routes/vote/+page.svelte');
    const voteData=await loadVote({url:url('/vote?organization_id=lefteria_fc_academy')});
    assert.equal(voteData.organization,club);
    assert.equal(voteData.potm.totalVotes,3);
    const voteHtml=render(VotePage,{props:{data:voteData}}).body;
    assert.match(voteHtml,/Published First Team Player/);
    assert.match(voteHtml,/data-testid="potm-total-votes"/);
    assert.match(voteHtml,/data-testid="potm-voting-disabled"/);
    assert.doesNotMatch(voteHtml,/Excluded Youth Sentinel|Excluded Voter Sentinel|type="submit"/);
    assert.doesNotMatch(JSON.stringify(voteData),/Excluded Voter Sentinel|Excluded Youth Sentinel/);
    sections[club].potm.total_votes=999;
    const invalidVote=await loadVote({url:url('/vote')});
    const invalidHtml=render(VotePage,{props:{data:invalidVote}}).body;
    assert.match(invalidHtml,/data-testid="potm-results-unavailable"/);
    assert.doesNotMatch(invalidHtml,/data-testid="potm-total-votes"|data-testid="potm-candidate-votes"/);

    sections[club].events=[];sections[academy].events=[];
    const noEvents=await list(url('/events'),'events');assert.equal(noEvents.cards.length,0);assert.match(render(List,{props:{data:noEvents}}).body,/ΔΕΝ ΥΠΑΡΧΟΥΝ ΚΑΤΑΧΩΡΙΣΕΙΣ/);
    unavailable=true;
    await assert.rejects(list(url('/events'),'events'),error=>error.status===503);
    await assert.rejects(detail(url('/partners/missing'),'partners','missing'),error=>error.status===503);
    assert.equal((await list(url('/partners?scope=first_team'),'partners')).cards.length,1);
  }finally{installed.deregister();await new Promise(resolve=>server.close(resolve));}
});

test('event detail artwork is contained at all widths without changing partner or sponsor image rules',()=>{
  const source=readFileSync(new URL('../src/lib/public/PublicCatalogDetail.svelte',import.meta.url),'utf8');
  const rule=selector=>{
    const anchor=selector+' {';
    const offset=source.indexOf(anchor);
    assert.notEqual(offset,-1,'Missing '+selector);
    return source.slice(offset+anchor.length,source.indexOf('}',offset+anchor.length));
  };
  const event='.club-directory-profile[data-kind="events"] .catalog-detail-image';
  const frame=rule(event);
  const image=rule(event+' :global(img)');
  assert.match(frame,/min-block-size:\s*0\s*;/);
  assert.match(image,/position:\s*static\s*;/);
  assert.match(image,/height:\s*auto\s*;/);
  assert.match(image,/max-height:\s*min\(680px,\s*85svh\)\s*;/);
  assert.match(image,/object-fit:\s*contain\s*;/);
  assert.match(rule(event+' :global(img[data-fallback="true"])'),/width:\s*min\(144px,\s*100%\)\s*;/);
  assert.match(rule('.club-directory-profile .catalog-detail-image :global(img)'),/object-fit:\s*cover\s*;/);
  assert.match(rule('.club-directory-profile:is([data-kind="sponsors"],[data-kind="partners"]) .catalog-detail-image :global(img)'),/object-fit:\s*contain\s*;/);
  assert.match(rule('.club-directory-profile[data-kind="partners"] .partner-cover :global(img)'),/object-fit:\s*cover\s*;/);
});
