/** Real mounted /app catalog in authenticated and guest shells, against isolated synthetic HTTP. */
import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {once} from 'node:events';
import {createServer} from 'node:http';
import {setTimeout as delay} from 'node:timers/promises';
import {fileURLToPath} from 'node:url';
import {chromium} from 'playwright';

const club='lefteria_fc',academy='lefteria_fc_academy';
const price=(value)=>new Intl.NumberFormat('el-CY',{style:'currency',currency:'EUR'}).format(value);
const photos={
  [club]:'/api/media/20000000-0000-4000-8000-000000000003/original',
  [academy]:'/api/media/20000000-0000-4000-8000-000000000004/original'
};
const product=(owner,name,price,id='φανέλα.1')=>({id,organization_id:owner,name,price,category:'Εμφάνιση',description:null,image_url:photos[owner],in_stock:true,product_type:'clothing',sizes:['M'],delivery_options:[]});
const ticket=(owner,name,price)=>({id:'ticket',organization_id:owner,name,price,ticket_type:'match',available:true,description:null,fixture_id:null,max_quantity:4});
const sections={
  [club]:{organization_id:club,products:[product(club,'FC edition',45)],tickets:[ticket(club,'FC ticket',12)]},
  [academy]:{organization_id:academy,products:[product(academy,'Academy edition',17),product(club,'Foreign disguised item',2,'foreign')],tickets:[ticket(academy,'Academy ticket',3)]}
};
const requests=[];let failure=null;
const service=createServer((req,res)=>{
  const u=new URL(req.url,'http://fixture.invalid'),owner=u.searchParams.get('organization_id')??club;
  requests.push({path:u.pathname,owner,method:req.method,cookie:req.headers.cookie,authorization:req.headers.authorization});
  const send=(data,status=200)=>{res.statusCode=status;res.setHeader('content-type','application/json');res.end(JSON.stringify(data));};
  if(u.pathname==='/api/public/sections'){
    if(failure===owner)return send({},503);
    if(failure==='wrong-owner')return send(sections[club]);
    return send(sections[owner]);
  }
  if(u.pathname==='/api/public/site')return send({organization_id:owner,club:null,teams:[],academy_groups:[],fixtures:[],news:[]});
  if(u.pathname==='/api/public/academy/navigation')return send({organization_id:academy,academy_groups:[]});
  return send({},404);
});
service.listen(0,'127.0.0.1');await once(service,'listening');
const available=createServer();available.listen(0,'127.0.0.1');await once(available,'listening');
const port=available.address().port;await new Promise(resolve=>available.close(resolve));
const origin='http://127.0.0.1:'+port;
let runtime,browser;
const results=[];
try{
  runtime=spawn(process.execPath,['node_modules/vite/bin/vite.js','--host','127.0.0.1','--port',String(port),'--strictPort'],{
    cwd:fileURLToPath(new URL('../',import.meta.url)),env:{...process.env,INTERNAL_API_ORIGIN:'http://127.0.0.1:'+service.address().port},stdio:['ignore','pipe','pipe']
  });
  let output='';for(const stream of [runtime.stdout,runtime.stderr])stream.on('data',x=>output=(output+x).slice(-6000));
  const deadline=Date.now()+90000;let ready=false;
  while(Date.now()<deadline&&!ready){
    try{ready=(await fetch(origin+'/app',{signal:AbortSignal.timeout(7000)})).ok;}catch{}
    if(!ready){assert.equal(runtime.exitCode,null,output);await delay(400);}
  }
  assert.ok(ready,output);
  browser=await chromium.launch();
  for(const viewport of [{width:390,height:844},{width:1440,height:900}])for(const member of [false,true]){
    const context=await browser.newContext({viewport,locale:'el-GR',serviceWorkers:'block'});context.setDefaultTimeout(30000);
    const page=await context.newPage(),error=[],external=[],writes=[],photoRequests=[];
    page.on('pageerror',e=>error.push(e.message));
    if(member)await context.addInitScript(()=>localStorage.setItem('mobile_token','scoped-shop-fan'));
    await context.route('**/*',async route=>{
      const req=route.request(),u=new URL(req.url());
      if(u.origin!==origin){external.push(u.origin);return route.abort();}
      if(!['GET','HEAD','OPTIONS'].includes(req.method()))writes.push(req.method()+' '+u.pathname);
      if(Object.values(photos).includes(u.pathname)){
        photoRequests.push(u.pathname);
        const fill=u.pathname===photos[club]?'#255082':'#7726ab';
        return route.fulfill({contentType:'image/svg+xml',body:'<svg xmlns="http://www.w3.org/2000/svg" width="144" height="144"><rect width="144" height="144" fill="'+fill+'"/></svg>'});
      }
      if(u.pathname==='/api/mobile/auth/me'){
        assert.equal(req.headers().authorization,'Bearer scoped-shop-fan');
        return route.fulfill({json:{id:'11111111-1111-4111-8111-111111111111',phone:'+35799123456',role:'fan',name:'Synthetic fan',platform:'Web/PWA',created_at:'2026-12-19T10:00:00Z',last_login:'2026-12-19T10:00:00Z',available_roles:['fan'],current_role_available:true,avatar_url:null,team_id:null,academy_group_ids:[],linked_player_ids:[]}});
      }
      if(u.pathname.startsWith('/api/mobile/'))return route.fulfill({status:503,json:{}});
      return route.continue();
    });
    try {
      const shop=page.getByTestId('mobile-public-screen');
      const shell=page.getByTestId(member?'mobile-app':'mobile-guest-app');
      const url=(owner,catalog='merchandise')=>origin+'/app?tab=shop&organization_id='+owner+(catalog==='merchandise'?'&catalog=merchandise':'');
      const selected=async(owner,name,cost)=>{
        await shell.waitFor();await shop.getByRole('heading',{name,exact:true}).waitFor();
        assert.equal(await shop.getByText(price(cost),{exact:true}).count(),1);
        assert.equal(await shop.getByText('Foreign disguised item',{exact:true}).count(),0);
        if(name.endsWith('edition')){
          const image=shop.getByRole('img',{name,exact:true});
          assert.equal(await image.getAttribute('src'),photos[owner]);
          await image.scrollIntoViewIfNeeded();
          await image.evaluate(el=>el.decode());
          assert.deepEqual([...new Set(photoRequests.splice(0))],[photos[owner]]);
        }
        const label=owner===academy?'Ακαδημία':'Πρώτη ομάδα';
        assert.equal(await shop.getByTestId('mobile-shop-scope').textContent(),'Κατάλογος: '+label);
      };
      failure=academy;requests.length=0;
      await page.goto(url(club));await selected(club,'FC edition',45);
      assert.deepEqual([...new Set(requests.filter(r=>r.path==='/api/public/sections').map(r=>r.owner))],[club]);
      failure=club;requests.length=0;
      await page.goto(url(academy));await selected(academy,'Academy edition',17);
      assert.ok(requests.some(r=>r.path==='/api/public/sections'&&r.owner===academy));
      assert.ok(requests.filter(r=>r.path==='/api/public/sections').every(r=>r.owner===academy));
      const tabs=shop.getByRole('navigation',{name:'Κατάστημα'});
      await tabs.getByRole('link',{name:'Εισιτήρια',exact:true}).click();await page.waitForURL(url(academy,'tickets'));
      await selected(academy,'Academy ticket',3);
      await tabs.getByRole('link',{name:'Προϊόντα',exact:true}).click();await page.waitForURL(url(academy));await selected(academy,'Academy edition',17);
      failure=academy;requests.length=0;await page.goto(url(academy));
      await shop.getByText('Το περιεχόμενο δεν είναι διαθέσιμο αυτή τη στιγμή.',{exact:true}).waitFor();
      assert.equal(await shop.getByRole('heading',{name:'FC edition',exact:true}).count(),0);
      assert.equal(await shop.getByRole('link',{name:'Δοκίμασε ξανά'}).getAttribute('href'),'/app?tab=shop&organization_id='+academy+'&catalog=merchandise');
      failure=club;await shop.getByRole('link',{name:'Δοκίμασε ξανά'}).click();await selected(academy,'Academy edition',17);
      failure='wrong-owner';await page.goto(url(academy));
      await shop.getByText('Το περιεχόμενο δεν είναι διαθέσιμο αυτή τη στιγμή.',{exact:true}).waitFor();
      assert.equal(await shop.getByRole('heading',{name:'FC edition',exact:true}).count(),0);
      failure=null;requests.length=0;await page.goto(url(academy)+'&organization_id='+club);
      await shop.getByText('Μη έγκυρη επιλογή καταλόγου.',{exact:true}).waitFor();
      assert.equal(await shop.getByRole('link',{name:'Δοκίμασε ξανά'}).count(),0);
      assert.equal(requests.filter(r=>r.path==='/api/public/sections').length,0);
      failure=academy;requests.length=0;await page.goto(url(club));await selected(club,'FC edition',45);
      assert.ok(requests.some(r=>r.path==='/api/public/sections'&&r.owner===club));
      assert.ok(requests.filter(r=>r.path==='/api/public/sections').every(r=>r.owner===club));
      assert.ok(requests.every(r=>!r.authorization&&!r.cookie&&r.method==='GET'));
      assert.deepEqual(error,[]);assert.deepEqual(external,[]);assert.deepEqual(writes,[]);
      results.push({viewport:viewport.width,member,checks:['owner photo','selected price','scope and tabs','unrelated outage','selected unavailable and exact retry','wrong envelope','duplicate no widening','no external or writes']});
    }catch(e){console.error(JSON.stringify({viewport:viewport.width,member,url:page.url(),body:(await page.locator("body").innerText().catch(()=>"")).slice(0,2000),error,external,writes,requests:requests.slice(-12),output},null,2));throw e;}finally{await context.close();}
  }
  console.log(JSON.stringify({results,failures:[]},null,2));
}finally{await browser?.close();runtime?.kill();await new Promise(resolve=>service.close(resolve));}
