import test from 'node:test';
import assert from 'node:assert/strict';
import { buildAcademyTerritoryDirectory, filterAcademyDirectory } from '../src/lib/public/academy-territory-directory.ts';
import { groupChoices, selectGroups } from '../src/lib/public/academy-group-finder.ts';
import { academyTrialHref, contactRoute, enquiryMessage, publishedReference, recipientHref } from '../src/lib/public/enquiry.ts';

const academy = 'lefteria_fc_academy', club = 'lefteria_fc';
const group = { id:'g-1', name:'U11', organization_id:academy, public_slug:'north-u11', public_slug_aliases:['old-u11'],
  age_range:'10–11', season:'2026/27', city_id:'a', city_slug:'limassol', city:'Λεμεσός',
  location_id:'n', location_slug:'north', location_name:'Βόρειο' };
const params = query => new URLSearchParams(query);
const hrefParams = href => new URL(href,'https://fixture.invalid').searchParams;

test('legacy contact links and topic-only routes preserve owner and subject, switches carry no draft or item', () => {
  assert.deepEqual(contactRoute(params('team=first_team')), { organization:club, initialSubject:'' });
  assert.equal(contactRoute(params('team=academy')).organization,academy);
  assert.deepEqual(contactRoute(params('topic=academy')), {organization:academy,initialSubject:'Εγγραφή Ακαδημίας'});
  assert.equal(contactRoute(params('topic=partnership')).initialSubject,'Συνεργασία/Χορηγία');
  assert.equal(contactRoute(params('topic=tickets')).initialSubject,'Πληροφορίες Εισιτηρίων');
  assert.deepEqual(contactRoute(hrefParams(recipientHref(club,'academy'))),{organization:club,initialSubject:'Εγγραφή Ακαδημίας'});
  assert.equal(recipientHref(academy,'private text'),'/contact?organization_id=lefteria_fc_academy#contact-compose');
});

test('finder combines published age and season labels with search, using only verified territory', () => {
  const legacy = {...group,id:'g-2', season:'2025/26', age_range:null, city_id:null, city:'Unverified'};
  const directory = buildAcademyTerritoryDirectory([group,legacy,{...group,id:'other',organization_id:club,age_range:'14'}]);
  assert.deepEqual(groupChoices(directory), {ages:['10–11'],birthYears:[],seasons:['2026/27','2025/26'],
    locations:[{value:'limassol/north',label:'Λεμεσός · Βόρειο'}]});
  const found = selectGroups(filterAcademyDirectory(directory,'λεμεσος'), '2026/27','10–11','limassol/north');
  assert.deepEqual(found.cities[0].locations[0].groups,[group]);
  assert.deepEqual(selectGroups(directory,'2025/26','','limassol/north'),{cities:[],unassigned:[]});
  assert.deepEqual(selectGroups(directory,'2025/26','','').unassigned,[legacy]);
  assert.equal(selectGroups(directory,'','',''),directory);
});

test('trial enquiries use one current scoped group and never append raw URL labels or legacy place data', () => {
  const link = hrefParams(academyTrialHref(group));
  link.set('name','injected');
  const current = publishedReference(link,academy,[group],null);
  assert.match(current,/Δοκιμαστικά.*U11.*2026\/27.*Λεμεσός.*Βόρειο.*\/academy\/north-u11/);
  assert.doesNotMatch(current,/injected/);
  assert.equal(publishedReference(params('group=old-u11'),academy,[group],null),current);
  assert.equal(publishedReference(params('group='+group.id),academy,[group],null),null);
  assert.equal(publishedReference(link,club,[group],null),null);
  assert.equal(publishedReference(link,academy,[{...group,organization_id:club}],null),null);
  assert.equal(publishedReference(link,academy,[],null),null);
  assert.doesNotMatch(publishedReference(link,academy,[{...group,city_id:null}],null),/Βόρειο|Λεμεσός/);
  link.append('group','north-u11');
  assert.equal(publishedReference(link,academy,[group],null),null);
});

test('shop context requires the matching published ID, owner and item kind, reserving room in the inbox body', () => {
  const item = {organization_id:club, id:'shirt/1', name:'Official shirt'};
  const catalog = {products:[item],tickets:[{...item,id:'t1',name:'Home match'}]};
  const query = params('product_id=shirt%2F1&title=injected');
  const reference = publishedReference(query,club,[],catalog);
  assert.equal(reference,'Προϊόν — Official shirt (shirt/1)');
  assert.equal(publishedReference(params('ticket_id=t1'),club,[],catalog),'Εισιτήριο — Home match (t1)');
  assert.equal(publishedReference(params('ticket_id=shirt%2F1'),club,[],catalog),null);
  assert.equal(publishedReference(params('product_id=shirt%2F1&ticket_id=t1'),club,[],catalog),null);
  assert.equal(publishedReference(params('organization_id='+academy+'&product_id=shirt%2F1'),academy,[],catalog),null);
  assert.equal(publishedReference(query,club,[],null),null);
  assert.equal(publishedReference(query,club,[],{...catalog,products:[item,item]}),null);
  assert.equal(publishedReference(query,club,[],{...catalog,products:[{...item,name:'Bad\nvalue'}]}),null);
  assert.deepEqual(enquiryMessage(null,' draft '),{body:'draft',limit:2000});
  const draft = enquiryMessage(reference,' question ');
  assert.equal(draft.body,reference+'\n\nquestion');
  assert.equal(enquiryMessage(reference,'a'.repeat(draft.limit)).body.length,2000);
});

test('birth year choices require a published full year or closed year range in the age label', () => {
  const rows = ['2014–2016','Έτος γέννησης 2013','U11','11–12','2026/27','2026-2027','2011–09',null]
    .map((age_range,i) => ({...group, id:String(i), name:'U11 2018',age_range,season:'2026/2027'}));
  const directory = buildAcademyTerritoryDirectory(rows);
  assert.deepEqual(groupChoices(directory).birthYears,['2013','2014','2015','2016']);
  assert.deepEqual(selectGroups(directory,'','','','2015').cities[0].locations[0].groups,[rows[0]]);
  assert.deepEqual(selectGroups(directory,'','','','2018'),{cities:[],unassigned:[]});
});
