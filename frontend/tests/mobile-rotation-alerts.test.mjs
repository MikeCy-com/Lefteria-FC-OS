import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {runInNewContext} from 'node:vm';

const source=readFileSync(new URL('../static/mobile/rotation-alerts/worker.js',import.meta.url),'utf8');
test('a background wake exposes only a generic reminder and opens the signed-in match',async()=>{
  const handlers={},notifications=[],urls=[];
  const self={registration:{scope:'https://example.invalid/mobile/rotation-alerts/synthetic-game-1/',
    showNotification:async(title,options)=>notifications.push({title,options})},
    clients:{openWindow:async url=>urls.push(url)},addEventListener:(type,callback)=>{handlers[type]=callback;}};
  runInNewContext(source,{self,URL});
  let completion;
  handlers.push({get data(){throw new Error('Notification payload must not be read');},waitUntil:p=>{completion=p;}});
  await completion;
  assert.equal(notifications.length,1);
  assert.equal(notifications[0].options.tag,'lefteria-match-rotation');
  assert.doesNotMatch(JSON.stringify(notifications),/synthetic-game|token|player/i);
  handlers.notificationclick({notification:{close(){}},waitUntil:p=>{completion=p;}});
  await completion;
  assert.deepEqual(urls,['/app/match/synthetic-game-1#rotation-clock-title']);
});
