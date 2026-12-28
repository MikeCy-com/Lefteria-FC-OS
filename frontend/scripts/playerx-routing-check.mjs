// Run after npm run build. In-memory requests use reserved origins and no credentials.
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {Writable} from 'node:stream';
import {finished} from 'node:stream/promises';
import {create_server} from '../build/server/index.js';
import {manifest} from '../build/server/manifest.js';

const app=create_server(manifest);
const club='https://club.example.invalid';
const school='https://school.example.invalid';
const unknown='https://unregistered.example.invalid';
await app.init({env:{PLAYERX_WEB_ORIGIN:school,PLAYERX_CLUB_ORIGIN:club,PLAYERX_ENABLED:'true'}});

const cases=[
  [school,'/playerx',200],
  [club,'/playerx',303,school+'/playerx'],
  [club,'/playerx?return_url='+encodeURIComponent(unknown),303,school+'/playerx'],
  [unknown,'/playerx',404],
  [school,'/auth/start',303,school+'/playerx'],
  [school,'/auth/web-callback',200],
  [school,'/auth/callback',200],
  [club,'/auth/web-callback',404],
  [club,'/auth/callback',404],
  [club,'/app/playerx/web-approve',200],
  [club,'/app/playerx/authorize',200],
  [school,'/app/playerx/web-approve',404],
  [school,'/app/playerx/authorize',404],
  [club,'/admin/playerx',200],
  [club,'/admin/playerx/quizzes',200],
  [club,'/app/open',200],
  [club,'/admin/pos/terminal',200]
];
for(const [site,path,code,redirect] of cases){
  const url=new URL(path,site);
  const request=new Request(url,{headers:{accept:'text/html'}});
  const result=await app.respond(request,{getClientAddress:()=> '127.0.0.1'});
  assert.equal(result.status,code,url.href);
  if(redirect)assert.equal(new URL(result.headers.get('location'),site).href,redirect);
  assert.match(result.headers.get('cache-control')||'',/no-store/);
  assert.match(result.headers.get('x-robots-tag')||'',/noindex/);
  const html=await result.text();
  // The intro is a client-only choice after checking session and accessibility.
  assert.doesNotMatch(html,/\/playerx\/intro\.mp4|data-testid="playerx-intro"/,url.href);
  if(code!==200)continue;
  const pos=path==='/admin/pos/terminal';
  if(pos)assert.match(html,/rel="manifest" href="\/pos\.webmanifest"/);
  else assert.doesNotMatch(html,/rel="manifest"/);
  const branded=site===school||path.startsWith('/admin/playerx');
  const icons=[...html.matchAll(/<link rel="(?:apple-touch-)?icon"[^>]*href="([^"]+)"/g)].map(match=>match[1]);
  assert.deepEqual(icons,branded
    ? ['/playerx/favicon.png','/playerx/apple-touch-icon.png']
    : ['/club/logo512.png','/os/crest-192.png?v=0204ff8f'],url.href);
  if(site===school)assert.match(html,/<img [^>]*src="\/playerx\/wordmark\.webp"[^>]*alt="PlayerX"/);
  if(path.startsWith('/app/playerx/')){
    // The member app boots its own session before rendering any approval UI.
    assert.match(html,/data-testid="mobile-app-launch"/);
    assert.doesNotMatch(html,/src="\/playerx\/(icon|wordmark)\.webp"/);
  }
}
console.log('PlayerX compiled route checks passed ('+cases.length+').');

// Exercise the actual adapter's media range handling, including a late seek.
const {handler}=await import('../build/handler.js');
const film=readFileSync(new URL('../static/playerx/intro.mp4',import.meta.url));
for(const start of [0,film.length-64]){
  const chunks=[];
  const response=new Writable({write(chunk,_encoding,done){chunks.push(chunk);done();}});
  response.writeHead=(status,headers)=>{
    assert.equal(status,206);
    assert.equal(headers['content-type'],'video/mp4');
    assert.equal(headers['content-range'],'bytes '+start+'-'+(start+63)+'/'+film.length);
  };
  handler({method:'GET',url:'/playerx/intro.mp4',headers:{host:new URL(school).host,range:'bytes='+start+'-'+(start+63)}},response);
  await finished(response);
  assert.deepEqual(Buffer.concat(chunks),film.subarray(start,start+64));
}
console.log('PlayerX MP4 range and content-type checks passed.');

// Check the edge's exact allowlist against the production adapter. A missing
// surface silently switches to the flat fallback, even when the route is 200.
const caddy=readFileSync(new URL('../../deploy/playerx/school.caddy',import.meta.url),'utf8');
const surfaces=caddy.match(/^\s*@school path (.+)$/m)[1].split(/\s+/).filter(path=>path.startsWith('/football/'));
assert.equal(surfaces.length,5);
for(const path of surfaces){
  const chunks=[];
  const response=new Writable({write(chunk,_encoding,done){chunks.push(chunk);done();}});
  response.writeHead=(status,headers)=>{
    assert.equal(status,200,path);
    assert.equal(headers['content-type'],path.endsWith('.png')?'image/png':'image/jpeg',path);
  };
  handler({method:'GET',url:path,headers:{host:new URL(school).host}},response);
  await finished(response);
  assert.deepEqual(Buffer.concat(chunks),readFileSync(new URL('../static'+path,import.meta.url)),path);
}
console.log('PlayerX school pitch texture checks passed ('+surfaces.length+').');
