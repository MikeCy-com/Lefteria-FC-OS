import test from 'node:test';
import assert from 'node:assert/strict';
import { academyGroupLink } from '../src/lib/public/navigation.ts';
import {
  publicSlug, personPublicLink, fixturePublicLink, publicCanonicalHref, withRosterRoutes, personBySlug
} from '../src/lib/public/public-urls.ts';

test('Greek roster links use public names and protected players have neutral readable routes', () => {
  assert.equal(publicSlug('Ανδρέας Παπαδόπουλος'), 'andreas-papadopoylos');
  assert.equal(publicSlug('U12 Λεμεσού'), 'u12-lemesoy');
  assert.equal(publicSlug('Ακαδημία Κ-12'), 'akadimia-k-12');
  assert.equal(personPublicLink('player',{id:'130d36bf-d0ae-4b6a-98f0-b29cbba629c5',name:'Ανδρέας Πα.'}),
    '/player/paiktis');
  assert.equal(academyGroupLink({id:'4852141a-3340-406c-960a-da2b6a6dcdf8',name:'U12 Λ.'}),
    '/academy/u12-l--4852141a-3340-406c-960a-da2b6a6dcdf8');
  assert.equal(fixturePublicLink({id:'abc--ID',home_team:'Λευτεριά FC',away_team:'ΑΕΛ Λεμεσού'}),
    '/match/leyteria-fc-vs-ael-lemesoy--abc--ID');
  const people=withRosterRoutes('staff',[{id:'first',name:'Coach'},{id:'second',name:'Coach'}]);
  assert.deepEqual(people.map(row=>personPublicLink('staff',row)),['/staff/coach','/staff/coach-2']);
  assert.equal(personBySlug(people,'coach-2').id,'second');
  assert.equal(personBySlug([{id:'first',name:'Coach',public_slug:'head-coach',public_slug_aliases:['old-name']}],'old-name').id,'first');
});

test('unsafe characters do not reach route name or canonical query; unknown display name retains stable ID', () => {
  assert.equal(publicSlug(' <script>alert(1)</script> '),'script-alert-1-script');
  assert.equal(personPublicLink('player',{id:'exact%id/1',name:'  '}),'/player/paiktis');
  assert.equal(fixturePublicLink({id:'raw',home_team:'',away_team:''}),'/match/raw');
  assert.equal(publicCanonicalHref('/player/andreas-pa--id?team_id=private&token=secret'),
    'https://lefteriafc.cy/player/andreas-pa--id');
  assert.equal(publicCanonicalHref('//evil.test/'), 'https://lefteriafc.cy/');
});
