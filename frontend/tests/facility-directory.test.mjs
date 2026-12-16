import test from 'node:test';
import assert from 'node:assert/strict';
import {buildFacilityDirectory} from '../src/lib/admin/facility-directory.ts';

const academy='lefteria_fc_academy';
const club='lefteria_fc';
const field=(id,changes={})=>({
  id,name:'Γήπεδο '+id,organization_id:academy,scope_id:'city-a-scope',
  is_active:true,address:null,google_maps_url:null,...changes
});
const base=(id,changes={})=>field(id,{
  academy_city_id:'city-a',academy_location_id:'site-a',
  playing_field_id:null,...changes
});
const selection=(records,changes={})=>({
  organizationId:academy,scopeId:'city-a-scope',cityId:'city-a',
  locationId:null,kind:'playing_field',records,playingFields:[],...changes
});
const ids=directory=>directory.entries.map(entry=>entry.id);

test('facility catalog projects only active records from the selected organization and scope',()=>{
  const records=Object.freeze([
    field('z'),field('other-city',{scope_id:'city-b-scope'}),
    field('first-team',{organization_id:club}),field('inactive',{is_active:false}),
    field('missing-status',{is_active:undefined}),field('a')
  ].map(Object.freeze));
  const before=JSON.stringify(records);
  const result=buildFacilityDirectory(selection(records));
  assert.deepEqual(ids(result),['z','a'],'Retain server order, not an invented ranking');
  assert.equal(result.total,2);
  assert.equal(result.filteredCount,2);
  assert.equal(JSON.stringify(records),before);
  assert.deepEqual(ids(buildFacilityDirectory(selection(records,{scopeId:''}))),[]);
  assert.deepEqual(ids(buildFacilityDirectory(selection(records,{cityId:null}))),[]);
  assert.deepEqual(ids(buildFacilityDirectory(selection(records,{organizationId:'unknown'}))),[]);
});

test('Academy bases require the exact city and location while city fields do not require a location',()=>{
  const records=[
    base('current'),base('sibling',{academy_location_id:'site-b'}),
    base('wrong-city',{academy_city_id:'city-b'}),
    base('missing-city',{academy_city_id:undefined}),
    base('missing-location',{academy_location_id:null}),
    base('other-scope',{scope_id:'city-b-scope'}),
    base('inactive',{is_active:false}),base('other-owner',{organization_id:club})
  ];
  assert.deepEqual(ids(buildFacilityDirectory(selection(records,{
    kind:'training_base',locationId:'site-a'
  }))),['current']);
  assert.deepEqual(ids(buildFacilityDirectory(selection(records,{kind:'training_base'}))),[]);
  assert.deepEqual(ids(buildFacilityDirectory(selection([field('shared')]))),['shared']);
});

test('First Team fields and bases remain independent of Academy locations and other teams',()=>{
  const teamField=field('first',{organization_id:club,scope_id:'team-scope'});
  const teamBase=base('team-base',{
    organization_id:club,scope_id:'team-scope',
    academy_city_id:null,academy_location_id:null,playing_field_id:'first'
  });
  const context={organizationId:club,scopeId:'team-scope',cityId:null,locationId:null};
  assert.deepEqual(ids(buildFacilityDirectory(selection([
    field('academy'),teamField,field('second-team',{organization_id:club,scope_id:'team-two'})
  ],context))),['first']);
  const result=buildFacilityDirectory(selection([
    teamBase,base('malformed-academy-base',{organization_id:club,scope_id:'team-scope'}),
    {...teamBase,id:'other-team-base',scope_id:'team-two'}
  ],{...context,kind:'training_base',playingFields:[field('first'),teamField]}));
  assert.deepEqual(ids(result),['team-base']);
  assert.deepEqual(result.entries[0].linkedField,{id:'first',name:'Γήπεδο first'});
});

test('linked fields resolve only from authorized active fields in the current scope',()=>{
  const records=[
    base('none'),base('empty',{playing_field_id:''}),
    base('known',{playing_field_id:'good'}),
    base('unknown',{playing_field_id:'missing'}),
    base('inactive',{playing_field_id:'closed'}),
    base('other-city',{playing_field_id:'elsewhere'}),
    base('other-owner',{playing_field_id:'club'}),
    base('id-whitespace',{playing_field_id:' good '}),
    base('invalid-id',{playing_field_id:0})
  ];
  const result=buildFacilityDirectory(selection(records,{
    kind:'training_base',locationId:'site-a',
    playingFields:[
      field('good',{address:'Field address',google_maps_url:'https://maps.app.goo.gl/good'}),
      field('closed',{is_active:false}),field('elsewhere',{scope_id:'city-b-scope'}),
      field('club',{organization_id:club})
    ]
  }));
  assert.deepEqual(result.entries.map(entry=>[entry.id,entry.linkedFieldStatus]),[
    ['none','none'],['empty','none'],['known','available'],['unknown','unavailable'],
    ['inactive','unavailable'],['other-city','unavailable'],['other-owner','unavailable'],
    ['id-whitespace','unavailable'],['invalid-id','unavailable']
  ]);
  assert.deepEqual(result.entries[2].linkedField,{id:'good',name:'Γήπεδο good'});
  assert.equal(result.entries[2].address,null,'Do not invent a base address from its linked field');
  assert.equal(result.entries[2].mapStatus,'missing','Do not inherit the linked field map');
  for(const entry of result.entries.filter(entry=>entry.linkedFieldStatus!=='available'))
    assert.equal(entry.linkedField,null);
});

test('map links use exact Google domain membership and distinguish missing from unavailable values',()=>{
  const valid=[
    'https://maps.app.goo.gl/example',
    'https://www.google.com/maps',
    'https://google.com/maps?query=Limassol',
    'https://www.google.com.cy/maps/place/Agios%20Stefanos',
    'https://google.co.uk/maps?query=London',
    'https://www.google.cat/maps/place/Barcelona',
    'https://google.gr/maps?query=Athens'
  ];
  const invalid=[
    'javascript:alert(1)','http://maps.app.goo.gl/example','//maps.app.goo.gl/example',
    'https://maps.app.goo.gl.evil.test/example','https://google.com.evil.test/',
    'https://google.com.evil.test/maps','https://google.evil.test/maps',
    'https://google.com.evil/maps','https://www.google.com.evil.test/maps',
    'https://google.com:444/maps','https://maps.app.goo.gl:444/example',
    'https://www.maps.app.goo.gl/example','https://gοogle.com/maps',
    'https://google.сom/maps','https://google.com。evil.test/maps',
    'https://www.google.com/maps/../url?x=1',
    'https://www.google.com/maps/%2e%2e/url?x=1',
    'https://example.com/maps','https://google.com/maps-bad',
    'https://user:password@maps.app.goo.gl/example',
    'https://maps.app.goo.gl/user name','https://maps.app.goo.gl/\nname',
    'https://maps.app.goo.gl/'+String.fromCharCode(0x7f),
    'https://maps.app.goo.gl/'+'a'.repeat(2048),42
  ];
  const values=[null,undefined,'','   ',...valid,...invalid];
  const result=buildFacilityDirectory(selection(values.map((value,index)=>
    field(String(index),{google_maps_url:value}))));
  for(const entry of result.entries.slice(0,4))
    assert.deepEqual([entry.mapUrl,entry.mapStatus],[null,'missing']);
  assert.deepEqual(result.entries.slice(4,4+valid.length).map(entry=>entry.mapUrl),valid);
  assert.ok(result.entries.slice(4,4+valid.length).every(entry=>entry.mapStatus==='available'));
  for(const entry of result.entries.slice(4+valid.length))
    assert.deepEqual([entry.mapUrl,entry.mapStatus],[null,'unavailable']);
});

test('name and address search is Greek-accent and case insensitive with truthful counts',()=>{
  const records=[
    field('school',{name:'  Γήπεδο Σχολείου  ',address:'Οδός Αγίου Στεφάνου, Λεμεσός'}),
    field('stadium',{name:'Στάδιο Πόλης',address:null}),
    field('blank-address',{name:'Προπονητήριο',address:'   '})
  ];
  const result=buildFacilityDirectory(selection(records),'  ΣΧΟΛΕΙΟΥ  ');
  assert.deepEqual(result.visibleEntries.map(entry=>entry.id),['school']);
  assert.equal(result.entries[0].name,'Γήπεδο Σχολείου');
  assert.equal(result.total,3);
  assert.equal(result.filteredCount,1);
  assert.deepEqual(buildFacilityDirectory(selection(records),'αγιου').visibleEntries.map(entry=>entry.id),['school']);
  assert.deepEqual(buildFacilityDirectory(selection(records),'ΛΕΜΕΣΟΣ').visibleEntries.map(entry=>entry.id),['school']);
  assert.deepEqual(buildFacilityDirectory(selection(records),'λεμεσοσ').visibleEntries.map(entry=>entry.id),['school']);
  const none=buildFacilityDirectory(selection(records),'not recorded');
  assert.equal(none.total,3);
  assert.equal(none.filteredCount,0);
  assert.deepEqual(none.visibleEntries,[]);
  assert.equal(none.entries[2].address,null);
  assert.deepEqual(buildFacilityDirectory(selection([])),{
    entries:[],visibleEntries:[],total:0,filteredCount:0
  });
});
