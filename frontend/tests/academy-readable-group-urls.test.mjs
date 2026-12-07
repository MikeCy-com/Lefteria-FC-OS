import test from 'node:test';
import assert from 'node:assert/strict';
import { academyGroupLink } from '../src/lib/public/navigation.ts';
import { groupPagePath } from '../src/lib/public/group-pages.ts';
import { resolveAcademyGroup, withAcademyGroupSlugs } from '../src/lib/public/academy-group-urls.ts';

test('current and historical Academy routes select the published group without exposing its ID', () => {
  const stadium = { id: 'opaque--A', name: 'U12', public_slug: 'u12-stadium', public_slug_aliases: ['u12-centre'] };
  const park = { id: 'opaque/B', name: 'U12', public_slug: 'u12-park', public_slug_aliases: [] };
  const groups = [park, stadium];
  assert.equal(academyGroupLink(stadium), '/academy/u12-stadium');
  assert.equal(groupPagePath(park, 'training'), '/academy/u12-park/training');
  for (const value of ['u12-centre','u12-stadium','opaque--A','previous-name--opaque--A'])
    assert.equal(resolveAcademyGroup(value, groups), stadium);
  assert.equal(resolveAcademyGroup('previous-name--opaque/B', groups), park);
  assert.equal(resolveAcademyGroup('u12', groups), undefined);
  const renamed = {...stadium, name:'New display name'};
  assert.equal(academyGroupLink(renamed), '/academy/u12-stadium');
});

test('unmigrated projections retain their working links and invalid or conflicting aliases never pick a group', () => {
  const legacy = {id:'opaque/B',name:'U12 Λεμεσού'};
  assert.equal(academyGroupLink(legacy), '/academy/u12-lemesoy');
  assert.equal(resolveAcademyGroup('opaque/B', [legacy]), legacy);
  for (const invalid of ['registration','groups','philosophy','/admin','../private','legacy-130d36bf-d0ae-4b6a-98f0-b29cbba629c5','a'.repeat(81)]) {
    const group = {...legacy, public_slug: invalid};
    assert.equal(academyGroupLink(group), '/academy/u12-lemesoy');
    assert.equal(resolveAcademyGroup(invalid, [group]), undefined);
  }
  const first = {...legacy,public_slug:'u12-park',public_slug_aliases:['old-name']};
  const second = {id:'second',name:'U13',public_slug:'old-name'};
  assert.equal(resolveAcademyGroup('old-name',[first,second]), undefined);
});

test('rolling upgrades preserve access to same-name groups and avoid reserved pages, historical names and legacy IDs', () => {
  const fixture = [
    {id:'A', name:'U12'}, {id:'B', name:'U12'}, {id:'C', name:'Groups'},
    {id:'D',name:'U17',public_slug:'u17',public_slug_aliases:['u12-3']},
    {id:'E',name:'U12'}, {id:'u19',name:'U19'}, {id:'F',name:'130d36bf-d0ae-4b6a-98f0-b29cbba629c5'}
  ].map(group => ({...group, organization_id:'lefteria_fc_academy'}));
  const groups = withAcademyGroupSlugs(fixture);
  assert.deepEqual(groups.map(academyGroupLink), [
    '/academy/u12','/academy/u12-2','/academy/groups-2','/academy/u17','/academy/u12-4','/academy/u19-2','/academy/academy-group'
  ]);
  assert.deepEqual(withAcademyGroupSlugs([...fixture].reverse()).map(academyGroupLink).reverse(), groups.map(academyGroupLink));
  for (const group of groups) {
    const path = academyGroupLink(group);
    assert.equal(resolveAcademyGroup(path.slice('/academy/'.length),groups)?.id,group.id);
  }
  assert.equal(resolveAcademyGroup('u12-3',groups)?.id,'D');
});
