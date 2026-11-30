import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {cyprusLocal,cyprusInstant} from '../src/lib/admin/social-plan-time.ts';
test('Cyprus scheduling converts winter and summer time independently of browser timezone',()=>{
 assert.equal(cyprusInstant('2026-12-10T14:00'),'2026-12-10T12:00:00.000Z');
 assert.equal(cyprusInstant('2026-07-10T14:00'),'2026-07-10T11:00:00.000Z');
 assert.equal(cyprusInstant('2026-03-29T03:30'),null);
 assert.equal(cyprusInstant('2026-10-25T03:30'),null);
 assert.equal(cyprusInstant('2026-02-30T12:00'),null);
 assert.equal(cyprusLocal(new Date('2026-12-10T12:00:00Z')),'2026-12-10T14:00');
});
test('calendar is a private real versioned planner, never a fake publishing confirmation',()=>{
 const source=readFileSync(new URL('../src/lib/admin/SocialContentCalendar.svelte',import.meta.url),'utf8');
 assert.ok(compile(source,{filename:'SocialContentCalendar.svelte',generate:'server'}).js.code.length>100);
 assert.match(source,/expected_revision:expected/);
 assert.match(source,/connection_revision:account.revision/);
 assert.match(source,/raw.revision!==expected\+1/);
 assert.match(source,/connection_current/);
 assert.match(source,/X-Lefteria-Admin/);
 assert.match(source,/Δεν έχει αποσταλεί σε πλατφόρμα/);
 assert.match(readFileSync(new URL('../src/routes/admin/campaigns/+page.svelte',import.meta.url),'utf8'),/<SocialContentCalendar \{owner\} \{canWrite\}\/>/);
});

test('held delivery controls use exact revision API and never advertise live publishing',()=>{
 const source=readFileSync(new URL('../src/lib/admin/SocialHeldDelivery.svelte',import.meta.url),'utf8');
 assert.ok(compile(source,{filename:'SocialHeldDelivery.svelte',generate:'server'}).js.code.length>100);
 assert.match(source,/dispatch_enabled===false/);
 assert.match(source,/plan_revision:rev/);
 assert.match(source,/X-Lefteria-Admin/);
 assert.match(source,/ticket!==sequence/);
 assert.match(source,/Η αυτόματη αποστολή είναι απενεργοποιημένη/);
});

test('content approval stays separate from dispatch and uses the active revision',()=>{
 const source=readFileSync(new URL('../src/lib/admin/SocialHeldDelivery.svelte',import.meta.url),'utf8');
 assert.match(source,/canApprove/);
 assert.match(source,/approval_status!=='approved'/);
 assert.match(source,/request\('approve',chosen\)/);
 assert.match(source,/dispatch_enabled===false/);
});

test('delivery evidence distinguishes accepted scheduling from publication and prevents unsafe local cancellation',()=>{
 const source=readFileSync(new URL('../src/lib/admin/SocialHeldDelivery.svelte',import.meta.url),'utf8');
 assert.match(source,/provider_scheduled/);
 assert.match(source,/reconciliation_required/);
 assert.match(source,/όχι επιβεβαιωμένη δημοσίευση/);
 assert.match(source,/!ledger.attempted/);
 assert.doesNotMatch(source,/credential_envelope/);
});
