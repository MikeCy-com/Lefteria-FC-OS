import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import { navigationOwner } from '../src/lib/public/navigation.ts';
import { createMobileAuthController } from '../src/lib/mobile/controller.ts';
import { managementPollOwners } from '../src/lib/mobile/management-scope.ts';
import { isClubPoll, isPollList } from '../src/lib/engagement/polls.ts';

const read = (path) => readFileSync(new URL('../' + path, import.meta.url), 'utf8');

test('public polls belong to First Team and reject unverified payloads', () => {
  assert.equal(navigationOwner('/polls'), 'team');
  const poll = {
    id: '11111111-1111-4111-8111-111111111111',
    organization_id: 'lefteria_fc',
    question: 'Ποια φανέλα;',
    description: null,
    image_url: null,
    audience: 'all',
    allowed_roles: [],
    expires_at: null,
    is_active: true,
    multi_choice: false,
    created_at: '2026-11-29T00:00:00Z',
    total_votes: 0,
    user_vote: null,
    options: [
      { id: '22222222-2222-4222-8222-222222222222', label: 'Χρυσή', image_url: null, votes: 0, percent: 0 },
      { id: '33333333-3333-4333-8333-333333333333', label: 'Μαύρη', image_url: null, votes: 0, percent: 0 }
    ]
  };
  assert.equal(isClubPoll(poll, 'lefteria_fc'), true);
  assert.equal(isPollList([poll], 'lefteria_fc_academy'), false);
  assert.equal(isClubPoll({ ...poll, user_vote: ['not-a-vote-shape'] }, 'lefteria_fc'), true);
  assert.equal(isClubPoll({ ...poll, options: [poll.options[0]] }, 'lefteria_fc'), false);
  assert.match(read('src/routes/polls/+page.svelte'), /data-testid="public-polls"/);
  assert.match(read('src/routes/admin/polls/+page.svelte'), /data-testid="admin-polls"/);
  assert.match(read('src/lib/mobile/components/MobilePolls.svelte'), /votePoll/);
  const contract = JSON.parse(read('../contracts/openapi.json'));
  for (const path of ['/api/public/polls', '/api/mobile/polls', '/api/mobile/polls/{pollId}/vote', '/api/admin/polls', '/api/admin/polls/{pollId}'])
    assert.ok(contract.paths[path], path);
  assert.equal(contract.paths['/api/public/polls'].get.security, undefined);
  assert.deepEqual(contract.paths['/api/mobile/polls'].get.security, [{ Mobile: [] }]);
  assert.deepEqual(contract.paths['/api/admin/polls'].post.security, [{ WebAdmin: [] }]);
});

const club='lefteria_fc', academy='lefteria_fc_academy';
const option=id=>({id,name:id===club?'Club':'Academy'});
const both={scope_mode:'super_admin',organization_id:null,organization_name:null,available_organizations:[option(club),option(academy)],requires_organization_selection:false,locations:[]};
const site={...both,scope_mode:'location_manager',organization_id:academy,organization_name:'Academy',available_organizations:[option(academy)],locations:[{id:'00000000-0000-4000-8000-000000000001',name:'Assigned site'}]};

test('Management polls use only verified whole-organization grants and distinct accessible regions',()=>{
  assert.deepEqual(managementPollOwners(both),[club,academy]);
  assert.deepEqual(managementPollOwners({...site,scope_mode:'super_admin',locations:[]}),[academy]);
  for(const unverified of [site,null,{...both,requires_organization_selection:true},{...both,available_organizations:[option(club)]},
    {...both,scope_mode:undefined},{...site,scope_mode:'super_admin',available_organizations:[option(club)]}])
    assert.deepEqual(managementPollOwners(unverified),[]);
  const route=read('src/routes/app/[...path]/+page.svelte');
  assert.match(route,/each managementPollOwners\(\$controller.organization\) as owner/);
  assert.match(route,/Δημοσκοπήσεις συλλόγου/);assert.match(route,/Δημοσκοπήσεις Ακαδημίας/);
  const component=read('src/lib/mobile/components/MobilePolls.svelte');
  assert.match(component,/aria-labelledby=\{'mobile-polls-'\+organization\}/);
  assert.match(component,/id=\{'mobile-polls-'\+organization\}.*\{title\}/);
});

test('a late poll result is discarded after territory changes and location managers cannot initiate a vote',async()=>{
  const actor='11111111-1111-4111-8111-111111111111';let scope=both,release;
  const deferred=new Promise(resolve=>{release=resolve;});const calls=[];
  const controller=createMobileAuthController({baseUrl:'https://club.example',storage:{readToken:()=> 'synthetic',write(){},clear(){}},
    async fetch(input){const url=new URL(typeof input==='string'?input:input.url);
      if (url.pathname.endsWith('/me')) return Response.json({id:actor,role:'management',name:'Manager',phone:'+35799000000',platform:'Web/PWA',created_at:'2026-01-01T00:00:00Z',last_login:'2026-12-01T00:00:00Z',available_roles:['management'],current_role_available:true});
      if (url.pathname.endsWith('/workspace'))return Response.json(scope);
      calls.push(url.pathname+url.search);return url.searchParams.get('organization_id')===club?deferred:Response.json([]);
    }});
  await controller.bootstrap();assert.deepEqual(await controller.getPolls(academy),[]);
  const pending=controller.getPolls(club);
  scope=site;await controller.refreshOrganization();release(Response.json([]));
  await assert.rejects(pending);
  for(const owner of [club,academy]){
    await assert.rejects(controller.getPolls(owner));await assert.rejects(controller.votePoll(owner,actor,[actor]));
  }
  assert.deepEqual(calls,[`/api/mobile/polls?organization_id=${academy}`,`/api/mobile/polls?organization_id=${club}`]);
});
