// Render the actual shared navigation against a synthetic loopback public API.
import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {once} from 'node:events';
import {createServer} from 'node:http';
import {fileURLToPath} from 'node:url';
import {setTimeout as delay} from 'node:timers/promises';
import {chromium} from 'playwright';

const club='lefteria_fc', academy='lefteria_fc_academy';
const group={id:'fixture-native-group',organization_id:academy,name:'Ομάδα πλοήγησης',display_order:2,
  public_slug:'fixture-current-group',public_slug_aliases:['fixture-former-group']};
const site=owner=>({organization_id:owner,club:null,teams:[],academy_groups:owner===academy?[group]:[],fixtures:[],news:[]});
const navPath='/api/public/academy/navigation';
const requests=[];
let mode='current';
const service=createServer((req,res)=>{
  const url=new URL(req.url,'http://fixture.invalid');
  requests.push({target:req.url,cookie:req.headers.cookie,authorization:req.headers.authorization});
  const owner=url.searchParams.get('organization_id')??club;
  const json=(body,status=200)=>{
    res.statusCode=status;res.setHeader('content-type','application/json');return res.end(JSON.stringify(body));
  };
  if(url.pathname==='/api/public/site')return json(site(owner));
  if(url.pathname===navPath){
    if(mode==='legacy'){res.statusCode=404;return res.end();}
    if(mode==='unavailable')return json({code:'public_content_unavailable'},503);
    return json({organization_id:academy,academy_groups:[group]});
  }
  return json({code:'not_found'},404);
});
service.listen(0,'127.0.0.1');await once(service,'listening');
const available=createServer();available.listen(0,'127.0.0.1');await once(available,'listening');const port=available.address().port;
await new Promise(resolve=>available.close(resolve));
const origin='http://127.0.0.1:'+port;
let runtime,app;
try{
  runtime=spawn(process.execPath,['node_modules/vite/bin/vite.js','--host','127.0.0.1','--port',String(port),'--strictPort'],{
    cwd:fileURLToPath(new URL('../',import.meta.url)),
    env:{...process.env,INTERNAL_API_ORIGIN:'http://127.0.0.1:'+service.address().port},stdio:['ignore','pipe','pipe']
  });
  let output='';for(const stream of [runtime.stdout,runtime.stderr])stream.on('data',x=>output=(output+x).slice(-6000));
  const deadline=Date.now()+90000;let ready=false;
  while(Date.now()<deadline&&!ready){
    try{ready=(await fetch(origin+'/login',{signal:AbortSignal.timeout(7000)})).ok;}catch{}
    if(!ready){assert.equal(runtime.exitCode,null,output);await delay(400);}
  }
  assert.ok(ready,output);
  app=await chromium.launch();
  for(const width of [390,1440]){
    const page=await app.newPage({viewport:{width,height:900}});
    await page.route('**/*',r=>new URL(r.request().url()).hostname==='127.0.0.1'?r.continue():r.abort());
    for(const state of ['current','legacy','unavailable']){
      mode=state;
      await page.goto(origin+'/about',{waitUntil:'networkidle'});
      if(width===390){
        const drawer=page.getByTestId('public-menu-drawer');
        for(let attempt=0;attempt<5&&!(await drawer.isVisible());attempt++){
          await page.getByTestId('public-menu-open').click();
          if(!(await drawer.isVisible()))await delay(400);
        }
        await page.locator('#public-menu-category-academy').click();
      }else await page.getByTestId('public-rail-academy').click();
      const scope=width===390?page.getByTestId('public-menu-drawer'):page.locator('#rail-links-academy');
      await scope.getByRole('link',{name:'Ηλικιακά τμήματα',exact:true}).waitFor();
      const link=scope.getByRole('link',{name:group.name,exact:true});
      if(state==='unavailable')assert.equal(await link.count(),0);
      else assert.equal(await link.getAttribute('href'),'/academy/'+group.public_slug);

    }
    mode='current';
    const alias='/academy/'+group.public_slug_aliases[0];
    const canonical='/academy/'+group.public_slug;
    const aliasResponse=await fetch(origin+alias,{redirect:'manual'});
    assert.equal(aliasResponse.status,301);
    assert.equal(aliasResponse.headers.get('location'),canonical);
    assert.equal((await fetch(origin+canonical)).status,200);
    await page.goto(origin+alias,{waitUntil:'domcontentloaded'});
    await page.waitForURL('**'+canonical);
    await page.getByRole('heading',{name:group.name,exact:true}).first().waitFor();
    await page.close();
  }
  const before=requests.length;
  const edge=await fetch(origin+navPath);
  assert.equal(edge.status,404,'The internal SSR side-read is not a bare preview route.');
  assert.ok(!requests.slice(before).some(row=>row.target===navPath),'Bare preview must not proxy internal navigation.');
  assert.ok(requests.every(row=>!row.cookie&&!row.authorization),'SSR forwarded incoming identity.');
  console.log('Rendered Academy navigation: current, old API compatibility, and unavailable fallback at 390px/1440px; canonical alias and bare-preview isolation passed.');
}finally{
  await app?.close();runtime?.kill();
  await new Promise(resolve=>service.close(resolve));
}
