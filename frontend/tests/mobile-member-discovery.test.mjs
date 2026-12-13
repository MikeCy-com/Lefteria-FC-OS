import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import test from 'node:test';
import {compile} from 'svelte/compiler';

const component=name=>readFileSync(new URL('../src/lib/mobile/components/Mobile'+name+'.svelte',import.meta.url),'utf8');

test('member views compile with accessible form, navigation and chat controls',()=>{
  for(const name of ['GroupChat','PrivateChat','AppNotificationInbox','Calendar','Profile']){
    const result=compile(component(name),{filename:'Mobile'+name+'.svelte',generate:'client'});
    assert.deepEqual(result.warnings.filter(item=>item.code.startsWith('a11y_')),[],name);
  }
});

test('group discovery filters the authorized directory without changing the opened room or sending a query',()=>{
  const source=component('GroupChat');
  assert.match(source,/rooms\.filter\(room=>normalizeRoom\(room\.name\)\.includes\(roomFilter\)\)/);
  assert.match(source,/each matchingRooms as room \(room\.organization_id\+':'\+room\.group_id\)/);
  assert.match(source,/roomQuery='';draft=''/);
  assert.match(source,/aria-label="Αναζήτηση ομάδας"/);
  assert.match(source,/event\.key==='Escape'/);
  assert.doesNotMatch(source,/controller\.[^\n]*(roomQuery|roomFilter)|localStorage|sessionStorage/);
});

test('unread filters use only the current page and retain the server unread count',()=>{
  const source=component('AppNotificationInbox');
  assert.match(source,/items\.filter\(item=>!item\.seen\)/);
  assert.match(source,/aria-pressed=\{unreadOnly\}/);
  assert.match(source,/each visibleNotices as notice \(notice\.announcement_id\)/);
  assert.match(source,/onUnreadChange\?\.\(scope,page\.unread_count\)/);
  assert.match(source,/Σε αυτή τη σελίδα/);
  assert.ok(source.indexOf('class="items"')<source.indexOf('<MobileWebPushControls'));
});

test('club time zone is outside the category strip and today uses the existing date handler',()=>{
  const source=component('Calendar');
  assert.match(source,/selectDate\(clubToday\(timeZone\)\)/);
  assert.match(source,/class="calendar-tools"[\s\S]*class="calendar-zone"/);
  assert.match(source,/class="reset-filter" onclick=\{\(\)=>filter='all'\}/);
  assert.match(source,/\.category-tabs button \{[^}]*min-height:44px/);
});
