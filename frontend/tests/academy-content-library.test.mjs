import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {validDrill} from '../src/lib/admin/central-academy-drills.ts';
import {validDrillAnimation} from '../src/lib/admin/drill-animation.ts';
const read=name=>JSON.parse(readFileSync(new URL('../../docs/content-library/academy-2027/'+name,import.meta.url),'utf8'));
const ages=[['u8','U8','u6-u8'],['u10','U10','u9-u11'],['u12','U12','u12-u14'],['u14','U14','u12-u14'],['u16-u18','U16–U18','u15-u18']];
const records=ages.flatMap(([slug])=>read('drills-'+slug+'.json'));
test('Academy editorial inventory: 250 unique drafts, 50 core formats, compatible animations and age-adapted variants',()=>{
 const formats=[...read('formats-01.json'),...read('formats-02.json')];
 assert.equal(formats.length,50);assert.equal(new Set(formats.map(f=>f[0])).size,50);
 assert.equal(records.length,250);
 assert.equal(new Set(records.map(r=>r.source_key)).size,250);
 assert.equal(new Set(records.map(r=>r.drill.id)).size,250);
 for(const [slug,age,band] of ages){
  const rows=read('drills-'+slug+'.json');assert.equal(rows.length,50);
  assert.deepEqual(new Set(rows.map(r=>r.format_key)),new Set(formats.map(f=>f[0])));
  for(const row of rows){
   const d=row.drill;
   assert.equal(row.source_key,row.format_key+'-'+slug);
   assert.equal(row.exact_age,age);
   assert.equal(row.review_state,'editorial_review_required');
   assert.equal(d.age_band,band);assert.equal(d.status,'draft');assert.equal(d.version,1);
   assert.ok(validDrill(d),row.source_key+' invalid drill record');
   assert.ok(validDrillAnimation(d.coaching_content.animation),row.source_key+' invalid animation');
   assert.ok(d.coaching_content.animation.frames.some((f,i)=>i>0&&f.positions.some((p,j)=>p.x!==d.coaching_content.animation.frames[0].positions[j].x||p.y!==d.coaching_content.animation.frames[0].positions[j].y)),row.source_key+' static animation');
  }
 }
 const bank=read('coach-question-bank.json');
 assert.equal(bank.length,50);assert.deepEqual(new Set(bank.map(q=>q[0])),new Set(formats.map(f=>f[0])));
 for(const q of bank){assert.equal(q.length,6);assert.equal(new Set(q.slice(2)).size,4);}
});
test('Academy session templates resolve exact draft drill IDs, age and time budgets with final 25 minutes',()=>{
 const byKey=new Map(records.map(r=>[r.source_key,r]));const keys=new Set();let minutes=0;
 for(const [slug,age,count,total,practice,method] of [['u8','U8',17,60,20,'Play–Practice–Play (PPP)'],['u10','U10',17,60,20,'Global–Analytical–Global (GAG)'],['u12','U12',16,70,30,'GAG + Progressive']]){
  const sessions=read('sessions-'+slug+'.json');assert.equal(sessions.length,count);
  for(const s of sessions){
   assert.ok(!keys.has(s.session_key));keys.add(s.session_key);
   assert.equal(s.exact_age,age);assert.equal(s.review_state,'editorial_review_required');
   assert.equal(s.methodology_version,'ΛΕΥΤΕΡΙΑ v1');assert.equal(s.coaching_methodology,method);
   assert.equal(s.duration_minutes,total);assert.equal(s.opening_minutes,15);assert.equal(s.practice_minutes,practice);assert.equal(s.final_game_minutes,25);
   const segments=s.segments;assert.equal(segments.length,age==='U12'?5:4);
   assert.equal(segments[0].phase,'opening_play');assert.equal(segments[0].category,'game');assert.equal(segments[0].duration_minutes,15);
   assert.equal(segments.at(-1).phase,'final_game');assert.equal(segments.at(-1).category,'game');assert.equal(segments.at(-1).duration_minutes,25);
   assert.ok(segments.slice(1,-1).every(r=>r.phase==='focused_practice'&&r.duration_minutes===10));
   let cursor=0;const used=new Set();
   for(const seg of segments){
    const row=byKey.get(seg.source_key);assert.ok(row,seg.source_key);
    assert.equal(row.exact_age,age);assert.equal(seg.drill_id,row.drill.id);assert.equal(seg.proposed_drill_version,row.drill.version);
    assert.equal(seg.category,row.drill.category);assert.equal(seg.title,row.drill.title);assert.ok(!used.has(seg.drill_id));used.add(seg.drill_id);
    assert.equal(seg.start_minute,cursor);cursor+=seg.duration_minutes;assert.equal(seg.end_minute,cursor);
   }
   assert.equal(cursor,total);minutes+=cursor;
  }
 }
 assert.equal(keys.size,50);assert.equal(minutes,3160);
});

test('explicit age-specific active-player plans and copied session text agree',()=>{
 const byKey=new Map(records.map(row=>[row.source_key,row]));
 const explicit=records.filter(row=>row.active_player_plan);
 assert.equal(explicit.length,90);
 for(const row of explicit){
  const p=row.active_player_plan,c=row.drill.coaching_content;
  assert.equal(p.scope,'per_activity_space');assert.equal(p.counts_include_all_roles,true);
  assert.ok(p.supported_player_counts.includes(p.recommended_players));
  assert.equal(c.recommended_players,p.recommended_players);
  assert.equal(c.min_players,Math.min(...p.supported_player_counts));
  assert.equal(c.max_players,Math.max(...p.supported_player_counts));
  assert.ok(c.setup.startsWith(p.setup+'.'));
  assert.ok(row.drill.instructions.startsWith('Οργάνωση: '+p.setup+'.'));
  assert.equal(c.steps[0].instructions,c.setup);
 }
 for(const [key,n,counts] of [
  ['gate-game-u8',4,[4]],['support-angle-u10',4,[4]],['rondo-u10',5,[5,6]],
  ['neutral-game-u12',7,[7,11]],['neutral-game-u14',11,[11]],
  ['compact-block-u8',3,[3]],['overlap-u8',2,[2]],['two-one-u14',4,[4]],
  ['keeper-support-u10',4,[4]],['build-out-u12',5,[5,7]]
 ]){
  const p=byKey.get(key).active_player_plan;
  assert.equal(p.recommended_players,n,key);assert.deepEqual(p.supported_player_counts,counts,key);
 }
 for(const slug of ['u8','u10','u12'])for(const session of read('sessions-'+slug+'.json')){
  for(const seg of session.segments){
   const row=byKey.get(seg.source_key),d=row.drill,c=d.coaching_content;
   for(const [key,value] of Object.entries({objective:d.objective,setup:c.setup,instructions:d.instructions,
    coaching_cue:c.key_points,success_criteria:c.success_criteria,pitch_dimensions:c.pitch_dimensions,equipment:c.equipment}))
     assert.equal(seg[key],value,session.session_key+' '+key);
   assert.deepEqual(seg.active_player_plan,row.active_player_plan);
   if(row.format_key==='warmup-ball'&&seg.phase==='focused_practice')assert.match(seg.methodology_focus,/Δεν αποτελεί δεύτερη προθέρμανση/);
  }
 }
});

test('unopposed U8 demonstrations describe and depict three active players only',()=>{
 for(const key of ['compact-block-u8','keeper-support-u8']){
  const row=records.find(r=>r.source_key===key),d=row.drill,c=d.coaching_content;
  assert.equal(c.recommended_players,3);assert.deepEqual(row.active_player_plan.supported_player_counts,[3]);
  assert.match(d.instructions,/χωρίς αντίπαλο/);
  assert.match(c.steps[1].instructions,/οπτικό|υποθετικά/);
  assert.doesNotMatch(c.steps[1].instructions,/Αν κερδίσει, επιτίθεται|Όταν η μπροστινή λύση κλείνει/);
  assert.equal(c.animation.objects.filter(k=>k==='player'||k==='keeper').length,3);
  assert.ok(!c.animation.objects.includes('opponent'));
  assert.ok(validDrill(d)&&validDrillAnimation(c.animation));
 }
});
