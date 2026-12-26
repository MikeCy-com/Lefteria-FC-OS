import test from 'node:test';
import assert from 'node:assert/strict';
import { matchCalendar } from '../src/lib/public/match-calendar.ts';

const site = {organization_id:'lefteria_fc',generated_at:'2026-07-01T10:00:00Z',time_zone:'Asia/Nicosia'};
const start = '2026-07-04T20:30:00+03:00';
const match = {organization_id:'lefteria_fc',id:'internal-test',public_slug:'summer-cup',status:'Scheduled',
  match_date:'2026-07-04',match_time:'20:30',home_team:'ΛΕΥΤΕΡΙΑ FC',away_team:'Ομάδα επισκεπτών',
  venue:'Δοκιμή, γήπεδο; 1\\2\r\nATTENDEE:ignored', private_note:'not-for-export'};

test('calendar uses server kickoff, stable public identifier and safe folded text',()=>{
  const text=matchCalendar({...match,away_team:'Ομάδα '.repeat(24)},start,site);
  assert.ok(text.endsWith('END:VCALENDAR\r\n'));
  assert.ok(text.includes('DTSTART:20260704T173000Z\r\n'));
  assert.ok(text.includes('UID:match-summer-cup@lefteriafc.cy'));
  assert.ok(text.replaceAll('\r\n ','').includes('LOCATION:Δοκιμή\\, γήπεδο\\; 1\\\\2\\nATTENDEE:ignored'));
  assert.doesNotMatch(text,/internal-test|not-for-export|DTEND:|DURATION:|\r\nATTENDEE:/);
  for (const line of text.split('\r\n')) assert.ok(Buffer.byteLength(line) <= 75);
});

test('export stays unavailable for unpublished, closed, uncertain or out-of-scope matches',()=>{
  for (const status of ['Completed','Cancelled','Postponed','Half Time','Live'])
    assert.equal(matchCalendar({...match,status},start,site),null);
  for (const value of [null,'','2026-07-04T20:30:00','2026-07-05T20:30:00Z'])
    assert.equal(matchCalendar(match,value,site),null);
  assert.equal(matchCalendar({...match,public_slug:null},start,site),null);
  assert.equal(matchCalendar(match,start,{...site,generated_at:start}),null);
  assert.equal(matchCalendar(match,start,{...site,generated_at:null}),null);
  assert.equal(matchCalendar(match,start,{...site,time_zone:undefined}),null);
  assert.equal(matchCalendar(match,start,{...site,time_zone:'UTC'}),null);
  assert.equal(matchCalendar(match,start,{...site,organization_id:'lefteria_fc_academy'}),null);
  assert.equal(matchCalendar(match,start,null),null);
});
