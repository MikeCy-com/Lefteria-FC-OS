import test from 'node:test';
import assert from 'node:assert/strict';
import {catalogHref, withCatalogSlugs, matchingCatalogRows} from '../src/lib/public/PublicCatalog.ts';

test('same-name catalog rows stay accessible during a rolling upgrade without exposing IDs', () => {
  const org='lefteria_fc';
  const records = [
    {id:'cms-'+'a'.repeat(32),name:'Academy'},
    {id:'opaque-a',name:'Gold Mark'},{id:'opaque-b',name:'Gold Mark'},
    {id:'registered',name:'New name',public_slug:'new-name',public_slug_aliases:['gold-mark-2']}
  ].map(row=>({...row,organization_id:org}));
  const directory = withCatalogSlugs('sponsors',records,org);
  const links = directory.map(row=>catalogHref('sponsors',row,row.name).split('?')[0]);
  assert.deepEqual(links,['/sponsors/academy-2','/sponsors/gold-mark','/sponsors/gold-mark-3','/sponsors/new-name']);
  for (const [i,row] of directory.entries())
    assert.equal(matchingCatalogRows('sponsors',links[i].split('/').pop(),directory)[0].id,row.id);
  assert.equal(matchingCatalogRows('sponsors','gold-mark-2',directory)[0].id,'registered');
  assert.equal(matchingCatalogRows('sponsors','former-name--opaque-b',directory)[0].id,'opaque-b');
  assert.equal(withCatalogSlugs('sponsors',records,'lefteria_fc_academy').length,0);
});

test('native partners with an internal CMS slug retain a human public address', () => {
  const id='cms-'+'c'.repeat(32);
  const row={id,slug:id,name:'Λευτεριά Community',organization_id:'lefteria_fc'};
  assert.equal(catalogHref('partners',row,row.name),'/partners/leyteria-community?scope=first_team');
});

test('a later bare ID cannot take over an older permanent catalog URL', () => {
  const org='lefteria_fc';
  const original={organization_id:org,id:'original',name:'Gold Sponsor',public_slug:'gold-sponsor',public_slug_aliases:['blue-sponsor']};
  const newcomer={organization_id:org,id:'blue-sponsor',name:'District Sponsor',public_slug:'district-sponsor',public_slug_aliases:[]};
  const records = [newcomer,original];
  assert.equal(matchingCatalogRows('sponsors','blue-sponsor',records)[0],original);
  assert.equal(matchingCatalogRows('sponsors','old-name--blue-sponsor',records)[0],newcomer);
  assert.equal(matchingCatalogRows('sponsors','district-sponsor',records)[0],newcomer);
});
