import test from 'node:test';
import assert from 'node:assert/strict';
import { approvedCoachReport, recentCoachMatches } from '../src/lib/mobile/coach-reports.ts';

const today = '2026-12-07';
const coachId = 'assigned-coach';
const match = (id, date, change = {}) => ({
  id, date, end_date: date, start_time: '18:00', title: id, kind: 'match', status: 'Completed',
  is_cancelled: false, organization_id: 'lefteria_fc_academy', ...change
});
const month = {
  identity_id: coachId, role: 'coach', organization_id: null, selected_player_id: null,
  month: '2026-12', next_offset: null, players: [], items: [
    match('a', '2026-12-02'), match('b', '2026-12-04'), match('c', '2026-12-05'),
    match('d', today, { status: 'FT' }), match('future', '2026-12-10'), match('other-month', '2026-11-30'),
    match('postponed', today, { status: 'postponed' }), match('cancelled', today, { is_cancelled: true }),
    match('session', today, { kind: 'training' }), match('other-owner', today, { organization_id: 'foreign' })
  ]
};

test('coach reports index ranks three completed fixtures in the full current coach month', () => {
  assert.deepEqual(recentCoachMatches(month, coachId, today).map(item => item.id), ['d','c','b']);
  for (const change of [{identity_id:'other'}, {role:'management'}, {month:'2026-11'}, {next_offset:25},
    {organization_id:'lefteria_fc'}, {selected_player_id:'child'}, {players:[{id:'child'}]}]) {
    assert.deepEqual(recentCoachMatches({...month,...change}, coachId, today), []);
  }
});

const workspace = {
  completed: true, roster_stale: false, state: 'approved',
  roster: [{player_id:'one',name:'Άννα'}, {player_id:'two',name:'Κάρλος'}],
  statistics: [
    {player_id:'one',minutes_played:12,goals:2,assists:1},
    {player_id:'two',minutes_played:24,goals:0,assists:3}
  ],
  timing: { frozen: true, attendance_ids: ['one', 'two'] }
};
test('match report totals and player contributions use the approved squad statistics', () => {
  const report = approvedCoachReport(workspace);
  assert.deepEqual(report.totals, {minutes:36,goals:2,assists:4});
  assert.deepEqual(report.players.map(player => player.name), ['Κάρλος','Άννα']);
  assert.equal(report.present, 2);
  for (const timing of [{frozen:true,attendance_ids:null}, {frozen:false,attendance_ids:['one','two']}]) {
    assert.equal(approvedCoachReport({...workspace,timing}).present, null);
  }
});
test('incomplete, stale or unapproved match workspaces have no reportable figures', () => {
  for (const change of [{completed:false}, {roster_stale:true}, {state:'draft'}, {state:'selected'},
    {state:'submitted'}, {state:'rejected'}]) {
    assert.equal(approvedCoachReport({...workspace,...change}), null);
  }
});
