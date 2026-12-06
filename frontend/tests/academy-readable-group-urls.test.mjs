import test from 'node:test';
import assert from 'node:assert/strict';
import { academyGroupLink } from '../src/lib/public/navigation.ts';
import { groupPagePath } from '../src/lib/public/group-pages.ts';
import { resolveAcademyGroup } from '../src/lib/public/academy-group-urls.ts';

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
  assert.equal(academyGroupLink(legacy), '/academy/u12-lemesoy--opaque%2FB');
  assert.equal(resolveAcademyGroup('opaque/B', [legacy]), legacy);
  for (const invalid of ['registration','groups','philosophy','/admin','../private','a'.repeat(81)]) {
    const group = {...legacy, public_slug: invalid};
    assert.equal(academyGroupLink(group), academyGroupLink(legacy));
    assert.equal(resolveAcademyGroup(invalid, [group]), undefined);
  }
  const first = {...legacy,public_slug:'u12-park',public_slug_aliases:['old-name']};
  const second = {id:'second',name:'U13',public_slug:'old-name'};
  assert.equal(resolveAcademyGroup('old-name',[first,second]), undefined);
});
