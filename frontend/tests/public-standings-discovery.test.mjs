import test from 'node:test';
import assert from 'node:assert/strict';
import { standingsTables } from '../src/lib/public/team-tables.ts';
import { comparisonTeams, standingsMatches } from '../src/lib/public/standings-view.ts';

const row = { organization_id:'lefteria_fc', competition:'Πρωτάθλημα', season:'2026/27', points:10 };
const teams = [
  { ...row, id:'leaders', team_name:'Αστέρας' },
  { ...row, id:'club', team_name:'ΛΕΥΤΕΡΙΑ FC' },
  { ...row, id:'third', team_name:'Αθλητικός Όμιλος' },
  { ...row, id:'historic', team_name:'Αθλητικός Όμιλος', season:'2025/26' },
  { ...row, id:'cup', team_name:'Αθλητικός Όμιλος', competition:'Κύπελλο' }
];
const groups = standingsTables(teams);

test('standings search matches Greek words without accents and retains official ranks and scope', () => {
  const match = standingsMatches(groups, groups[0].key, '  ΟΜΙΛΟΣ   αθλητικοσ ');
  assert.deepEqual(match.boards, [groups[0]]);
  assert.deepEqual([...match.rows], [teams[2]]);
  assert.equal(match.boards[0].rows.indexOf(teams[2]), 2);
  assert.equal(standingsMatches(groups, '', 'ομιλος').boards.length, 3);
  assert.equal(standingsMatches(groups, groups[1].key, 'λευτερια').rows.size, 0);
  assert.equal(standingsMatches(groups, '', '').rows.size, teams.length);
});

test('club comparison is confined to a single published table with one identifiable club', () => {
  const pair = comparisonTeams(groups[0].rows);
  assert.equal(pair.club.rank, 2);
  assert.deepEqual(pair.opponents.map(team => [team.row.id, team.rank]), [['leaders', 1], ['third', 3]]);
  assert.equal(comparisonTeams([teams[1]]), null);
  assert.equal(comparisonTeams([teams[0], teams[2]]), null);
  assert.equal(comparisonTeams([...groups[0].rows, { ...row, id:'other', team_name:'Lefteria FC' }]), null);
  assert.equal(comparisonTeams([teams[2], { ...row, id:'junior', team_name:'ΛΕΥΤΕΡΙΑ FC ΑΚΑΔΗΜΙΑ' }]), null);
});
