import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {once} from 'node:events';
import {createServer} from 'node:http';
import {setTimeout as delay} from 'node:timers/promises';
import {chromium} from 'playwright';
let state='unconsented',reads=[];
const name='Συνθετικό-Δοκιμή', extra='hidden-fixture-1911';
const fixture=createServer((req,res)=>{
  const path=new URL(req.url,'http://127.0.0.1');
  const owner=path.searchParams.get('organization_id')??'lefteria_fc';
  const json=(body,status=200)=>{res.writeHead(status,{'Content-Type':'application/json','Cache-Control':'no-store'});res.end(JSON.stringify(body));};
  if(path.pathname==='/api/public/birthdays'){
    reads.push([state,req.headers.authorization,req.headers.cookie]);
    return json(state==='consented'?[{name,day:8,month:12,today:true,year:1911,player_id:extra}]:[]);
  }
  if(path.pathname==='/api/public/site')return json({organization_id:owner,club:null,teams:[],academy_groups:[],fixtures:[],news:[]});
  if(path.pathname==='/api/public/academy/navigation')return json({organization_id:'lefteria_fc_academy',academy_groups:[]});
  return json({code:'not_found'},404);
});
fixture.listen(0,'127.0.0.1');await once(fixture,'listening');
const available=createServer();available.listen(0,'127.0.0.1');await once(available,'listening');
const port=available.address().port;await new Promise(r=>available.close(r));
const origin='http://127.0.0.1:'+port;
const child=spawn(process.execPath,['build'],{cwd:new URL('../',import.meta.url),env:{...process.env,HOST:'127.0.0.1',PORT:String(port),ORIGIN:'https://lefteriafc.cy',INTERNAL_API_ORIGIN:'http://127.0.0.1:'+fixture.address().port},stdio:['ignore','pipe','pipe']});
let output='',browser;for(const pipe of [child.stdout,child.stderr])pipe.on('data',x=>output=(output+x).slice(-6000));
try {
  let ready=false;
  for(let i=0;i<100&&!ready;i++){try{ready=(await fetch(origin+'/login',{signal:AbortSignal.timeout(3000)})).ok;}catch{}
    if(!ready){assert.equal(child.exitCode,null,output);await delay(400);}}
  assert.ok(ready,output);
  browser=await chromium.launch({args:['--host-resolver-rules=MAP * ~NOTFOUND, EXCLUDE 127.0.0.1']});
  for(const width of [390,1440]){
    const context=await browser.newContext({viewport:{width,height:900}});
    const page=await context.newPage();
    const card=page.getByTestId('birthday-section');
    const req=async action=>{const before=reads.length;const response=await action();assert.equal(response?.status(),200);
      assert.ok(reads.length>before,'Rendered homepage must read current birthday state');return response;};
    state='unconsented';await req(()=>page.goto(origin));assert.equal(await card.count(),0);
    state='consented';const consent=await req(()=>page.reload());await card.getByText(name,{exact:true}).waitFor();
    assert.equal(await card.getByText('8/12',{exact:true}).count(),1);
    const html=await consent.text();assert.ok(!html.includes(extra));assert.ok(!html.includes('"year":1911'));
    const headers=consent.headers()['cache-control']??'(unset)';
    assert.equal(headers,'private, no-store');assert.equal(consent.headers()['x-robots-tag'],undefined);
    const data=await context.request.get(origin+'/__data.json');
    assert.equal(data.status(),200);
    assert.equal(data.headers()['cache-control'],'private, no-store');
    const dataText=await data.text();
    assert.ok(dataText.includes(name)&&!dataText.includes(extra));
    state='withdrawn';
    await req(()=>page.reload());assert.equal(await card.count(),0);assert.equal(await page.getByText(name,{exact:true}).count(),0);
    const fresh=await browser.newContext({viewport:{width,height:900}});
    const freshPage=await fresh.newPage();await req(()=>freshPage.goto(origin));assert.equal(await freshPage.getByTestId('birthday-section').count(),0);
    await fresh.close();await context.close();
    console.log(JSON.stringify({width,htmlCacheControl:headers,states:['unconsented absent','consented visible minimized','withdrawn warm reload absent','withdrawn fresh browser absent']}));
  }
  assert.ok(reads.every(([,auth,cookie])=>!auth&&!cookie));
}finally{await browser?.close();child.kill();await new Promise(r=>fixture.close(r));}
