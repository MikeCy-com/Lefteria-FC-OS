import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {validDrillCoachingContent,normalizeDrillContent} from '../src/lib/admin/drill-coaching-content.ts';
const read=p=>readFileSync(new URL('../'+p,import.meta.url),'utf8');
test('structured coaching content validates numeric ranges, order and safe media links',()=>{
 const level={title:'Level 1',difficulty:'beginner',instructions:'Pass',image_url:'https://example.invalid/diagram.png'};
 const content={summary:'Passing',min_players:4,max_players:8,recommended_players:6,steps:[level,{...level,title:'Level 2',difficulty:'advanced'}]};
 assert.equal(validDrillCoachingContent(content),true);
 assert.equal(validDrillCoachingContent({...content,recommended_players:9}),false);
 assert.equal(validDrillCoachingContent({...content,player_id:'private'}),false);
 assert.equal(validDrillCoachingContent({...content,steps:[{...level,video_url:'javascript:alert(1)'}]}),false);
 assert.equal(validDrillCoachingContent({...content,steps:[{...level,title:''}]}),false);
 assert.equal(normalizeDrillContent(content).steps[1].title,'Level 2');
});
test('drill workspace only opens when requested and writes structured content through the existing API',()=>{
 const page=read('src/routes/admin/drills/+page.svelte'),fields=read('src/lib/admin/AdminDrillContentFields.svelte');
 for(const [name,source] of [['drills',page],['fields',fields]])assert.doesNotThrow(()=>compile(source,{filename:name+'.svelte',generate:'server'}));
 assert.match(page,/editorOpen&&\(canWrite\|\|canPropose\)/);
 assert.match(page,/coaching_content_json:JSON.stringify\(normalizedContent\)/);
 assert.match(fields,/content.steps=next/);
 assert.match(fields,/video_url/);
 assert.match(fields,/image_url/);
});
