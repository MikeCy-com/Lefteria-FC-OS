import test from 'node:test';
import assert from 'node:assert/strict';
import {FAN_MODERATION_CATEGORIES,readFanModerationPolicy,fanModerationTermsFromText,fanModerationPolicyInput,fanModerationReasonLabel} from '../src/lib/admin/fan-moderation.ts';

const time='2026-12-20T08:00:00Z';
const policy=(changes={})=>({version:1,blocked_terms:['λέξη ελέγχου'],review_categories:[...FAN_MODERATION_CATEGORIES],updated_at:time,
  worker_last_seen_at:null,queued_count:0,unavailable_count:0,...changes});

test('moderation policy accepts the versioned server contract and bounded queue metadata',()=>{
  const source=policy({version:4,worker_last_seen_at:time,queued_count:2,unavailable_count:1});
  const read=readFanModerationPolicy(source);assert.deepEqual(read,source);
  source.blocked_terms.push('άλλη λέξη');assert.deepEqual(read.blocked_terms,['λέξη ελέγχου']);
  for(const change of [{version:0},{version:-1},{version:2147483648},{version:1.5},{updated_at:'invalid'},
    {worker_last_seen_at:false},{queued_count:-1},{unavailable_count:1.5},{review_categories:['sexual']},
    {review_categories:['sexual/minors','unknown']},{review_categories:['sexual/minors','sexual/minors']},
    {blocked_terms:['untrimmed ']},{blocked_terms:['control\tcharacter']}])assert.throws(()=>readFanModerationPolicy(policy(change)));
});

test('literal rule input retains Greek phrases and enforces term, count and control-character limits',()=>{
  assert.deepEqual(fanModerationTermsFromText('  πρώτη φράση  \n\nδεύτερη λέξη\r\n'),['πρώτη φράση','δεύτερη λέξη']);
  assert.deepEqual(fanModerationTermsFromText(' \n '),[]);
  const boundedUnicode='α'+'😀'.repeat(79);assert.deepEqual(fanModerationTermsFromText(boundedUnicode),[boundedUnicode]);
  assert.equal(fanModerationTermsFromText(Array.from({length:100},(_,i)=>'word'+i).join('\n')).length,100);
  for(const text of ['α'+'😀'.repeat(80),'😀','!!!','\u200b','\uff9e','\uff9f','repeat\nrepeat','inside\tcontrol','inside\u0085control',Array.from({length:101},(_,i)=>'word'+i).join('\n')])
    assert.throws(()=>fanModerationTermsFromText(text));
});

test('policy writes carry the current version and cannot disable the required minors category',()=>{
  const terms=['λέξη ελέγχου'],categories=['sexual/minors','harassment'];
  const body=fanModerationPolicyInput(7,terms,categories);
  assert.deepEqual(body,{expected_version:7,blocked_terms:terms,review_categories:categories});
  terms.push('new');categories.push('hate');assert.equal(body.blocked_terms.length,1);assert.equal(body.review_categories.length,2);
  for(const selection of [[],['sexual'],['sexual/minors','unknown'],['sexual/minors','sexual/minors']])
    assert.throws(()=>fanModerationPolicyInput(7,[],selection));
  assert.throws(()=>fanModerationPolicyInput(-1,[],['sexual/minors']));
  assert.throws(()=>fanModerationPolicyInput(0,[],['sexual/minors']));
});

test('moderation reasons have Greek labels without treating provider errors as human-review flags',()=>{
  assert.equal(fanModerationReasonLabel('word_filter'),'Λέξη ή φράση από τους κανόνες ελέγχου');
  assert.equal(fanModerationReasonLabel('harassment'),'Υβριστικό ή προσβλητικό περιεχόμενο');
  assert.equal(fanModerationReasonLabel('provider_unavailable'),'Ο αυτόματος έλεγχος δεν ολοκληρώθηκε');
  assert.equal(fanModerationReasonLabel('<img src=x onerror=alert(1)>'),'Επισήμανση περιεχομένου');
});
