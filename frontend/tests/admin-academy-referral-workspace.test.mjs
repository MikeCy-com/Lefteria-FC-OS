import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {canReadAcademyReferrals,validReferralReport,referralSummary} from '../src/lib/admin/academy-referral-report.ts';

const fixture={organization_id:'lefteria_fc_academy',source:'partner_referral',total:3,
 counts_by_status:[{status:'new',count:2},{status:'registered',count:1}],
 counts_by_partner_slug:[{partner_slug:'alpha-partner',count:2},{partner_slug:'beta-partner',count:1}]};
test('referral report uses complete validated totals, not fabricated conversions',()=>{
 assert.equal(validReferralReport(fixture),true);
 assert.equal(referralSummary(fixture).byStatus.contacted,0);
 assert.equal(referralSummary(fixture).conversion,1/3*100);
 const empty={...fixture,total:0,counts_by_status:[],counts_by_partner_slug:[]};
 assert.equal(validReferralReport(empty),true);
 assert.equal(referralSummary(empty).conversion,null);
 for(const invalid of [{...fixture,organization_id:'lefteria_fc'},{...fixture,total:4},
 {...fixture,counts_by_status:[{status:'unknown',count:3}]},
 {...fixture,counts_by_partner_slug:[{partner_slug:'alpha-partner',count:1},{partner_slug:'alpha-partner',count:2}]},
 {...fixture,counts_by_status:[{status:'new',count:-3}]},
 {...fixture,private_contact:'unexpected'}])assert.equal(validReferralReport(invalid),false);
});
test('referrals match existing API role and organization access',()=>{
 assert.equal(canReadAcademyReferrals('super_admin',['*:*'],['lefteria_fc_academy']),true);
 assert.equal(canReadAcademyReferrals('manager',['marketing:read'],['lefteria_fc_academy']),true);
 assert.equal(canReadAcademyReferrals('manager',['marketing:read'],['lefteria_fc']),false);
 assert.equal(canReadAcademyReferrals('coach',['marketing:read'],['lefteria_fc_academy']),false);
 assert.equal(canReadAcademyReferrals('marketing',['marketing:read'],['lefteria_fc_academy']),false);
 assert.equal(canReadAcademyReferrals('manager',[],['lefteria_fc_academy']),false);
});
test('Marketing referral report is reachable and loads only the existing private read endpoint',()=>{
 const read=p=>readFileSync(new URL('../src/'+p,import.meta.url),'utf8');
 const page=read('routes/admin/referrals/+page.svelte'),frame=read('lib/admin/AdminFrame.svelte'),nav=read('lib/admin/AdminCrmWorkspaceNav.svelte'),catalog=read('lib/admin/module-catalog.ts');
 for(const [name,source] of [['referrals',page],['frame',frame],['nav',nav]])assert.ok(compile(source,{filename:name+'.svelte',generate:'server'}).js.code.length>100);
 assert.ok(page.includes('/api/admin/crm/academy/leads/referrals/report?organization_id=lefteria_fc_academy'));
 assert.ok(page.includes('validReferralReport(raw)'));
 assert.ok(page.includes('abort.signal.aborted'));
 assert.match(frame,/\{#each domain.links as link,index \(link.id\)\}/);
 assert.ok(nav.includes("allowed:live.has('referrals')"));
 assert.ok(catalog.includes("item.id === 'leads' || item.id === 'referrals'"));
});
