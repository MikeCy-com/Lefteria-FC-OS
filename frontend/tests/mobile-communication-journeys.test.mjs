import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {announcementDetailHref,validAnnouncementArchive} from '../src/lib/mobile/app-announcements.ts';
import {validActivityPage} from '../src/lib/mobile/notification-activity.ts';
import {isPollList} from '../src/lib/engagement/polls.ts';

const view=name=>readFileSync(new URL('../src/lib/mobile/components/Mobile'+name+'.svelte',import.meta.url),'utf8');
const academy='lefteria_fc_academy';

test('communication controls compile with accessible, local state',()=>{
  for(const name of ['AnnouncementArchive','AppAnnouncements','NotificationActivity','InvitationActions','GroupUnreadActions','Polls']){
    const source=view(name);
    const {warnings}=compile(source,{filename:'Mobile'+name+'.svelte',generate:'client'});
    assert.deepEqual(warnings.filter(w=>w.code.startsWith('a11y_')||w.code==='non_reactive_update'),[],name);
    assert.doesNotMatch(source,/sessionStorage|localStorage|fetch\(|\{@html/);
  }
});

test('archive search stays on the loaded page and detail links retain team and page identity',()=>{
  const notice={id:'ann_'+'1'.repeat(32),organization_id:academy,group_id:'team-5',group_name:'Κ12',audience:'both',
    title:'Αλλαγή προπόνησης',body:'Νέα ώρα',published_at:'2026-12-01T14:00:00Z'};
  assert.equal(validAnnouncementArchive({announcements:[notice],next_offset:null},20),true);
  const query=new URL(announcementDetailHref(notice,20),'https://club.invalid').searchParams;
  assert.deepEqual(Object.fromEntries(query),{tab:'announcements',organization_id:academy,group:'team-5',notice:notice.id,view:'notice',archive_offset:'20'});
  const archive=view('AnnouncementArchive');
  assert.match(archive,/notice\.group_name,notice\.title,notice\.body/);
  assert.match(archive,/search='';field\?\.focus\(\)/);
  assert.match(archive,/announcementDetailHref\(notice,offset\)/);
  assert.match(archive,/matches\.length\} από \{page\.announcements\.length/);
  assert.match(archive,/source=controller,requestedOffset=offset/);
  assert.match(archive,/source===controller && offset===requestedOffset/);
  assert.deepEqual(archive.match(/(?:controller|source)\.\w+\(/g),['source.getAnnouncementArchive(']);
  assert.match(archive,/await source\.getAnnouncementArchive\(requestedOffset\)/);
});

test('activity and message counts preserve private access boundaries',()=>{
  const id='11111111-1111-4111-8111-111111111111';
  const response={items:[{kind:'private_message',organization_id:academy,group_id:'team-5',channel:null,
    entity_id:id,conversation_id:id,group_name:null,title:null,occurred_at:'2026-12-01T14:00:00Z'}],next_offset:null};
  assert.equal(validActivityPage(response,'all',0,false),false);
  assert.equal(validActivityPage(response,'all',0,true,'lefteria_fc'),false);
  assert.equal(validActivityPage(response,'all',0,true,academy),true);
  assert.match(view('NotificationActivity'),/filters\.filter\(f=>privateAllowed\|\|f\.id!=='private_message'\)/);
  assert.match(view('GroupUnreadActions'),/summary\.unread_count===999\?'999\+'/);
  assert.match(view('InvitationActions'),/role==='fan'\|\|canOpenPrivateChat\(role\)/);
});

test('poll bars use server percentages and submission requires an explicit option click',()=>{
  const poll={id:'p1',organization_id:academy,question:'Επιλογή',description:null,image_url:null,
    audience:'academy',allowed_roles:['parent'],is_active:true,multi_choice:true,total_votes:10,user_vote:['a'],
    options:['a','b'].map(id=>({id,label:id,votes:6,percent:60}))};
  assert.equal(isPollList([poll],academy),true);
  assert.equal(isPollList([poll],'lefteria_fc'),false);
  assert.equal(isPollList([{...poll,options:[poll.options[0],{...poll.options[1],percent:101}]}],academy),false);
  const source=view('Polls');
  assert.match(source,/<progress max="100" value=\{option\.percent\}/);
  assert.match(source,/aria-pressed=\{poll\.user_vote\?\.includes\(option\.id\)/);
  assert.match(source,/onclick=\{\(\) => void vote\(poll, option\.id\)\}/);
  assert.match(source,/if \(next\.length === 0\) return/);
});
