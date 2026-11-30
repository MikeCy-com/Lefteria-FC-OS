import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {validSocialSettings,officialMetaAuthorization} from '../src/lib/admin/social-settings.ts';

const academy='lefteria_fc_academy',fc='lefteria_fc';
const candidate={id:'123456789',name:'Academy fixture',tasks:['CREATE_CONTENT'],instagram_id:null};
const account={id:'11111111-2222-4333-8444-555555555555',organization_id:academy,provider:'facebook',external_account_id:candidate.id,display_name:candidate.name,revision:1,authorized:true,tasks:candidate.tasks,linked_instagram_id:null,updated_at:'2026-11-30T12:00:00Z'};
const settings={organization_id:academy,meta_configured:true,candidates:[candidate],connections:[account]};
test('settings never render a foreign owner, duplicate identity or exposed credential',()=>{
 assert.ok(validSocialSettings(settings,academy));
 assert.ok(!validSocialSettings(settings,fc));
 assert.ok(!validSocialSettings({...settings,candidates:[{...candidate,envelope:'fixture-secret'}]},academy));
 assert.ok(!validSocialSettings({...settings,connections:[{...account,organization_id:fc}]},academy));
 assert.ok(!validSocialSettings({...settings,connections:[account,account]},academy));
 assert.ok(!validSocialSettings({...settings,connections:[{...account,access_token:'fixture-secret'}]},academy));
});
test('authorization redirect is exact official host and valid code flow',()=>{
 const url='https://www.facebook.com/v27.0/dialog/oauth?response_type=code&state='+'a'.repeat(64);
 assert.ok(officialMetaAuthorization(url));
 for(const bad of [url.replace('www.facebook.com','www.facebook.com.example'),url.replace('https:','http:'),url.replace('/dialog/oauth','/other'),url.replace('response_type=code','response_type=token'),url.replace('www.facebook.com','user@www.facebook.com'),url+'#token'])assert.equal(officialMetaAuthorization(bad),null);
});
test('settings compile and use real authenticated endpoints with explicit owner and Page selection',()=>{
 const source=readFileSync(new URL('../src/routes/admin/settings/social/+page.svelte',import.meta.url),'utf8');
 const entry=readFileSync(new URL('../src/routes/admin/settings/+page.svelte',import.meta.url),'utf8');
 assert.ok(compile(source,{filename:'social.svelte',generate:'server'}).js.code.length>100);
 assert.ok(compile(entry,{filename:'settings.svelte',generate:'server'}).js.code.length>100);
 assert.match(entry,/href="\/admin\/settings\/social"/);
 assert.ok(source.includes("mutate(org.id,'/meta/start',{},'start')"));
 assert.ok(source.includes("mutate(owner,'/meta/select',{page_id:candidate.id},'select',candidate)"));
 assert.ok(source.includes("mutate(owner,'/disconnect',{id:connection.id,revision:connection.revision},'disconnect')"));
 assert.ok(source.includes('window.location.assign(url)'));
 assert.ok(source.includes('!current.meta_configured'));
 assert.ok(source.includes("user.role==='super_admin'"));
});
