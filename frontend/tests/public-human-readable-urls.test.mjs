import test from 'node:test';
import assert from 'node:assert/strict';
import {
  publicSlug, personPublicLink, fixturePublicLink, publicCanonicalHref, rosterIdentity
} from '../src/lib/public/public-urls.ts';
import { matchNavigationKey, navigationLinkCurrent, publicNavigation } from '../src/lib/public/navigation.ts';
import { withNavigationDesign } from '../src/lib/public/navigation-design.ts';
import { requestedClubTeam } from '../src/lib/public/team-scope.ts';

const club='lefteria_fc', academy='lefteria_fc_academy';
const id='130d36bf-d0ae-4b6a-98f0-b29cbba629c5';
const player={id, name:'Ανδρέας Πα.', organization_id:club, age:24, public_slug:'paiktis-10',
  public_slug_aliases:['andreas-pa'], public_legacy_id_available:true};

test('player addresses use stored neutral identities and never identifying legacy names or compounds', () => {
  assert.equal(publicSlug('Ανδρέας Παπαδόπουλος'), 'andreas-papadopoylos');
  assert.equal(publicSlug('U12 Λεμεσού'), 'u12-lemesoy');
  assert.equal(publicSlug('Ακαδημία Κ-12'), 'akadimia-k-12');
  assert.equal(personPublicLink('player',player),'/player/paiktis-10');
  assert.equal(rosterIdentity('player',[player],id),player);
  assert.equal(rosterIdentity('player',[player],'andreas-pa'),undefined);
  assert.equal(rosterIdentity('player',[player],'andreas-pa--'+id),undefined);
  assert.equal(rosterIdentity('player',[player,{...player}],id),undefined);
  assert.equal(personPublicLink('player',{...player,organization_id:academy,public_legacy_id_available:false}),undefined);
  assert.equal(personPublicLink('player',{...player,organization_id:academy,public_slug:'akadimia-paiktis'}),'/player/akadimia-paiktis');
  assert.equal(personPublicLink('player',{...player,public_slug:'andreas-pa',public_legacy_id_available:false}),undefined);
  assert.equal(personPublicLink('player',{...player,public_slug:'paiktis\n',public_legacy_id_available:false}),undefined);
  assert.equal(personPublicLink('player',{...player,id:'andreas-pa',public_slug:null}),undefined);
});

test('stored staff aliases win over raw IDs; other compounds require exact provenance', () => {
  const head={id:'head-id',name:'Current Coach',organization_id:club,public_slug:'current-coach',
    public_slug_aliases:['coach'],public_legacy_id_available:true};
  const assistant={id:'coach',name:'Assistant',organization_id:club,public_slug:'assistant',public_legacy_id_available:false};
  assert.equal(rosterIdentity('staff',[assistant,head],'coach'),head);
  assert.equal(rosterIdentity('staff',[head],'coach--head-id'),head);
  assert.equal(rosterIdentity('staff',[head,assistant],'assistant--coach'),assistant);
  assert.equal(rosterIdentity('staff',[head,assistant],'coach--coach'),undefined);
  assert.equal(rosterIdentity('staff',[head],'invented--head-id'),undefined);
  assert.equal(rosterIdentity('staff',[assistant],'coach'),undefined);
  assert.equal(personPublicLink('staff',{id:'head-id',name:'Current Coach',organization_id:club}),undefined);
});

test('team selectors are explicit and cannot guess or override registered addresses', () => {
  const first={id:'first-id',name:'First',organization_id:club,public_slug:'first',public_legacy_id_available:true};
  const second={id:'first',name:'Second',organization_id:club,public_slug:'second',public_legacy_id_available:false};
  const pick=query=>requestedClubTeam(new URL('https://lefteriafc.cy/team?'+query),[first,second]);
  assert.equal(pick('team=first'),first);
  assert.equal(pick('team_id=first'),second);
  assert.equal(pick('team_id=first-id'),first);
  assert.equal(pick('team=first&team_id=first-id'),undefined);
  assert.equal(pick('team=second&team=first'),undefined);
});

test('canonical URLs do not expose private query and match formatting remains unchanged', () => {
  assert.equal(publicSlug(' <script>alert(1)</script> '),'script-alert-1-script');
  assert.equal(fixturePublicLink({organization_id:club,public_slug:'confirmed-match'}),'/match/confirmed-match');
  assert.equal(fixturePublicLink({organization_id:club,id:'raw',home_team:'Λευτεριά FC',away_team:'ΑΕΛ Λεμεσού'}),undefined);
  assert.equal(fixturePublicLink({organization_id:'other',public_slug:'confirmed-match'}),undefined);
  assert.equal(publicCanonicalHref('/player/paiktis?team_id=private&token=secret'),'https://lefteriafc.cy/player/paiktis');
  assert.equal(publicCanonicalHref('//evil.test/'), 'https://lefteriafc.cy/');
});

test('saved Matches links deduplicate/activate by exact published team across legacy and canonical selectors', () => {
  const teams=[
    {id:'old-women-id', name:'Women', organization_id:club, public_slug:'women-team', public_legacy_id_available:false},
    {id:'other', name:'Other', organization_id:club, public_slug:'other-team', public_slug_aliases:['old-women-id']},
  ];
  const legacy='/team?tab=schedule&team_id=old-women-id';
  const canonical='/team?tab=schedule&team=women-team';
  const other='/team?tab=schedule&team=old-women-id';
  assert.equal(matchNavigationKey(legacy,teams),matchNavigationKey(canonical,teams));
  assert.equal(navigationLinkCurrent(legacy,canonical,[],teams),'page');
  assert.equal(navigationLinkCurrent(legacy,other,[],teams),undefined);
  assert.equal(navigationLinkCurrent(legacy,legacy+'&team=women-team',[],teams),undefined);
  const links=[legacy,canonical,other].map((path,i)=>({path,id:'saved-'+i,label:'Saved '+i,parent:'matches',order:i}));
  const projected=withNavigationDesign(publicNavigation,{links},teams).find(item=>item.id==='team');
  assert.deepEqual(projected.items.filter(([id])=>id.startsWith('saved-')).map(([id])=>id),['saved-0','saved-2']);
});
