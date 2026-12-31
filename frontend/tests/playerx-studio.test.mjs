import test from 'node:test';
import assert from 'node:assert/strict';
import {arrange,blankPack,board,formats,move,problem,seats} from '../src/lib/admin/playerx-studio.ts';
import {roles,isPosition} from '../src/lib/playerx/studio-positions.ts';

const current='2026-12-28',next='2027-01-04',owner='lefteria_fc_academy';
const layout=(position='midfielder',n=7)=>({...arrange(position,n),title:'Κενό στον άξονα',objective:'Βρες την πρώτη πάσα.'});
test('all weekly roles have a legal seat for each format, including both keepers and every ball owner',()=>{
  assert.equal(roles.length,6);
  assert.deepEqual(formats,[5,7,9,11]);
  assert.equal(isPosition('constructor'),false);
  for(const n of formats)for(const role of roles){
    const m=layout(role,n);
    assert.equal(m.players.length,2*n);
    assert.ok(seats(role,n).includes(m.controlled));
    for(let i=0;i<2*n;i++)assert.equal(problem({...m,owner:i},role),'');
    for(const bad of [{owner:2*n},{controlled:n},{players:m.players.slice(1)},{title:' '},{objective:'<link>'},
      ...['\u00ad','\u200b','\u2028','\u2029'].map(ch=>({objective:'Σήκωσε'+ch+' κεφάλι'}))]){
      assert.ok(problem({...m,...bad},role));
    }
    move(m,0,45,90);move(m,n,53,22);
    assert.deepEqual(m.players[0],{x:4,y:55});
    assert.deepEqual(m.players[n],{x:96,y:45});
    move(m,1,100,-10);
    assert.deepEqual(m.players[1],{x:96,y:4});
    move(m,2,96,4);
    assert.match(problem(m,role),/μέτρο/);
  }
});

test('one reviewed lesson and distinct explained answers are required for an attached quiz',()=>{
  const m=layout(),p=blankPack();
  m.pack=p;
  assert.ok(problem(m,'midfielder'));
  p.lesson='Δες τον ελεύθερο συμπαίκτη. '.repeat(5).trim();
  p.questions=p.questions.map((_,i)=>({prompt:'Επιλογή πάσας '+i+';',correct_index:i,choices:['Α','Β','Γ','Δ'],explanation:'Υπάρχει χώρος.'}));
  assert.equal(problem(m,'midfielder'),'');
  for(const bad of [{age_min:5},{age_max:19},{age_max:7,age_min:8},{unit:521},{topic:'roster'},
    {questions:p.questions.slice(1)},{questions:[p.questions[0],...p.questions]}])
    assert.ok(problem({...m,pack:{...p,...bad}},'midfielder'));
  p.questions[0].choices[3]='α';
  assert.ok(problem(m,'midfielder'));
});

test('a queued school week never presents another school, an out-of-date result or a draft as released',()=>{
  const q={status:'queued',position:'midfielder',version:1,can_approve:false,available:false,material:null,origin:'ai'};
  const w={organization_id:owner,current_week:current,week_start:current,remaining:31,added:1,ai_enabled:true,agent_enabled:true,items:[q]};
  assert.equal(board(w,owner,null),w);
  assert.throws(()=>board(w,owner,next));
  assert.throws(()=>board(w,'lefteria_fc',null));
  assert.throws(()=>board({...w,week_start:next},owner,null));
  for(const change of [{items:[q,q]},{remaining:33},{items:[{...q,position:'all'}]},
    {items:[{...q,available:true}]},{items:[{...q,status:'submitted'}]},
    {items:[{...q,status:'draft',material:layout(),can_approve:true}]}])
    assert.throws(()=>board({...w,...change},owner,current));
});

