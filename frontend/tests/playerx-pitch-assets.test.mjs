import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';

const read=file=>readFileSync(new URL(file,import.meta.url),'utf8');

test('PlayerX serves exactly the five public football surfaces used by the shared renderer',()=>{
  const approved=[
    '/football/players/skin-light.jpg','/football/players/skin-dark.jpg',
    '/football/players/hair-short.png','/football/pitch/grass_ground_diff_1k.jpg',
    '/football/pitch/grass_ground_nor_gl_1k.jpg'
  ].sort();
  const sources=['players','environment'].map(file=>read('../src/lib/football/'+file+'.ts')).join('\n');
  const requested=[...sources.matchAll(/\.imageMap\(['"](\/football\/[^'"]+)['"]/g)].map(m=>m[1]).sort();
  assert.deepEqual(requested,approved);
  const caddy=read('../../deploy/playerx/school.caddy');
  const paths=caddy.match(/^\s*@school path (.+)$/m)[1].split(/\s+/);
  assert.deepEqual(paths.filter(path=>path.startsWith('/football')).sort(),approved);
  assert.deepEqual(paths.filter(path=>path.includes('*')),['/_app/*']);
  assert.match(caddy,/handle @school \{\s+reverse_proxy playerx-web:3000 \{\s+header_up -Cookie\s+header_up -Authorization\s+header_down -Set-Cookie/);
  assert.match(caddy,/handle \{\s+respond "" 404/);
});
