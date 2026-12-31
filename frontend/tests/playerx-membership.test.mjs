import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {phoneNumber,prepareChallenge,waitSeconds} from '../src/lib/playerx/registration.ts';
import {intent,parseEuro,readBoard,readCenter,validLabel} from '../src/lib/playerx/membership.ts';

const code='PX-000000000001',date='2026-03-19T15:22:02.113+00:00';
const offer={id:'21ce6120-8414-4cfd-8280-29fb870e7eff',state:'published',version:4,label:'Σχολή',price_cents:1490};
const request={id:'6cec658b-7496-4d0c-9a15-f29c9ea0cd67',school_code:code,state:'submitted',revision:1,created_at:date,
  current_offer:true,label:offer.label,price_cents:offer.price_cents};
const notice={id:100,occurred_at:date,kind:'submitted',seen:false};
const center={school_code:code,needs_review:false,offer,request,notices:[notice,{...notice,id:92,kind:'welcome'}]};
const board={revision:4,offers:[offer],requests:[request],queue_size:1};

test('a signup retains the full challenge across a resend without changing a login',()=>{
  const data={first:'  Μαρία ',last:' Κ. ',birthday:'2016-02-29'};
  const a=prepareChallenge('99 000-001',data);
  assert.deepEqual(a,{kind:'signup',body:{first_name:'Μαρία',last_name:'Κ.',birthday:data.birthday,phone:'+35799000001'}});
  assert.deepEqual(prepareChallenge('00357 (99) 000001'),{kind:'phone',body:{phone:a.body.phone}});
  assert.equal(phoneNumber('+44 7000 000 111'),'+447000000111');
  assert.equal(phoneNumber('0044 7000 000 111'),'+447000000111');
  for(const s of ['+12345678','0012345678','+357 00000','+0035799000001','555','++35799000001','+357🍎00000000','001234567890123456'])assert.equal(phoneNumber(s),null);
  for(const bad of [{birthday:'2017-02-29'},{birthday:'2090-10-19'},{first:' '},{last:'a\u0000b'}])
    assert.equal(typeof prepareChallenge('99000001',{...data,...bad},'2026-12-29'),'string');
  const source=readFileSync(new URL('../src/lib/playerx/PlayerXSignIn.svelte',import.meta.url),'utf8');
  assert.match(source,/mode==='verify'\?challenge:prepareChallenge/);
  assert.match(source,/target.kind==='signup'\s*\?await api.POST\('\/api\/mobile\/auth\/register-fan'/);
  assert.doesNotMatch(source,/(sessionStorage|localStorage)\.setItem/);
});

test('retry delay honours seconds and HTTP dates without an indefinite lock',()=>{
  assert.equal(waitSeconds('93'),93);
  assert.equal(waitSeconds('Thu, 01 Jan 1970 00:01:15 GMT',0),75);
  assert.equal(waitSeconds(null),60);
  assert.equal(waitSeconds('unavailable'),60);
});

test('EUR draft parsing keeps integer cents and rejects ambiguous or invalid prices',()=>{
  for(const [text,value] of [['1',100],['12,5',1250],['9.99',999],['10000,00',1000000],['16.04',1604]])
    assert.equal(parseEuro(text),value);
  for(const text of ['','1e3','1.001','0.99','10,00.1','10000.01','-10','01,50','1 000,00'])assert.equal(parseEuro(text),null);
  for(const text of ['','x','⚽','🎯','<bad>','two\nlines','ab\u202ecd','x'.repeat(65)])assert.equal(validLabel(text),false);
  for(const change of [{price_cents:1491},{version:6},{label:'New'},{id:request.id}])
    assert.notEqual(intent(offer),intent({...offer,...change}));
});

test('the queue shows only valid scoped open requests and a single publication',()=>{
  assert.deepEqual(readBoard(board),board);
  assert.deepEqual(readBoard({...board,offers:[]}),{...board,offers:[]});
  for(const change of [{revision:3},{queue_size:0},{offers:[offer,{...offer,id:request.id}]},{offers:[{...offer,price_cents:1}]},
    {requests:[{...request,school_code:'12345'}]},{requests:[{...request,state:'reviewing'}]},{requests:[{...request,created_at:'bad'}]}])
    assert.equal(readBoard({...board,...change}),null);
});

test('the private inbox rejects another school account, stale price, unmanaged states and invalid cursors',()=>{
  assert.deepEqual(readCenter(center,code),center);
  assert.equal(readCenter(center,'PX-000000000002'),null);
  assert.ok(readCenter({...center,offer:null,request:{...request,current_offer:false}},code));
  for(const change of [{needs_review:true},{offer:{...offer,state:'draft'}},{request:{...request,price_cents:1500}},
    {request:{...request,school_code:'PX-000000000002'}},{notices:[notice,notice]},{notices:[{...notice,kind:'__proto__'}]},
    {notices:[{...notice,id:2**53}]},{notices:[{...notice,seen:'false'}]},{notices:[...center.notices].reverse()}])
    assert.equal(readCenter({...center,...change},code),null);
});

test('member and staff requests stay inside their own credentials and do not route to a payment site',()=>{
  const read=p=>readFileSync(new URL('../src/lib/'+p+'.svelte',import.meta.url),'utf8');
  const member=read('playerx/MembershipCenter'),staff=read('admin/PlayerXPlans');
  assert.match(member,/credentials:'omit'/);assert.match(member,/Authorization:'Bearer '\+session/);
  assert.match(staff,/credentials:'same-origin'/);assert.match(staff,/'X-Lefteria-Admin':'1'/);
  assert.doesNotMatch(staff,/Authorization:/);assert.doesNotMatch(member,/X-Lefteria-Admin/);
  for(const source of [member,staff]){
    assert.match(source,/redirect:'error'/);assert.match(source,/response.status===409/);
    assert.doesNotMatch(source,/window\.open|location\.(?:href|assign)|localStorage|innerHTML|@html/);
  }
});
