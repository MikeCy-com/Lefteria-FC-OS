/** Actual shared component, loopback only, synthetic media. */
import assert from 'node:assert/strict';
import {chromium} from 'playwright';
import {createServer} from 'vite';
import {svelte,vitePreprocess} from '@sveltejs/vite-plugin-svelte';
import {fileURLToPath} from 'node:url';
import {readFile} from 'node:fs/promises';
const fixture='/__match-analysis-fixture',moduleId='virtual:match-analysis-fixture';
const server=await createServer({
  root:fileURLToPath(new URL('../',import.meta.url)),configFile:false,oxc:{tsconfig:false},
  cacheDir:fileURLToPath(new URL('../node_modules/.vite-match-analysis',import.meta.url)),
  server:{host:'127.0.0.1',port:0,hmr:false},
  plugins:[svelte({preprocess:vitePreprocess()}),{
    name:'synthetic-match-analysis-fixture',
    resolveId(id){if(id===moduleId)return '\0'+id;},
    load(id){if(id==='\0'+moduleId)return `
      import {mount,unmount} from 'svelte';
      import Studio from '/src/lib/football/MatchAnalysisStudio.svelte';
      const studio=mount(Studio,{target:document.querySelector('main'),props:{onClose:()=>void unmount(studio)}});
    `;},
    configureServer(vite){vite.middlewares.use((request,response,next)=>{
      if(request.url!==fixture)return next();
      response.setHeader('content-type','text/html');
      response.end(`<!doctype html><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><style>body{margin:8px}main{max-width:900px;margin:auto}</style><main></main><script type="module">import '/@id/${moduleId}'</script>`);
    });}
  }]
});
const bytes=await readFile(new URL('./fixtures/synthetic-reel-playback.webm',import.meta.url));
let browser;
try{
  await server.listen();browser=await chromium.launch();
  const origin=new URL(server.resolvedUrls.local[0]).origin;
  for(const viewport of [{width:1280,height:900},{width:390,height:844}]){
    const context=await browser.newContext({viewport,hasTouch:viewport.width===390,isMobile:viewport.width===390});
    try{
      const page=await context.newPage(),errors=[],writes=[],external=[];
      page.on('pageerror',error=>errors.push(error.message));
      await page.addInitScript(()=>{
        const create=URL.createObjectURL.bind(URL),revoke=URL.revokeObjectURL.bind(URL);
        window.analysisUrls={created:[],revoked:[]};
        URL.createObjectURL=(blob)=>{const value=create(blob);window.analysisUrls.created.push(value);return value;};
        URL.revokeObjectURL=(url)=>{window.analysisUrls.revoked.push(url);revoke(url);};
      });
      await page.route('**/*',route=>{
        const request=route.request(),url=new URL(request.url());
        if(url.protocol==='blob:')return route.continue();
        if(url.origin!==origin){external.push(url.origin);return route.abort();}
        if(!['GET','HEAD'].includes(request.method())){writes.push(request.url());return route.abort();}
        return route.continue();
      });
      await page.goto(origin+fixture);
      const studio=page.getByTestId('match-analysis-studio');
      await studio.waitFor();assert.equal(await page.getByTestId('analysis-video-input').count(),0);
      await studio.getByRole('checkbox',{name:/Επιβεβαιώνω/}).check();
      await page.getByTestId('analysis-video-input').setInputFiles({name:'invalid.html',mimeType:'text/html',buffer:Buffer.from('<p>synthetic</p>')});
      await studio.getByRole('alert').waitFor();
      const confirmation=studio.getByRole('checkbox',{name:/Επιβεβαιώνω/});
      await confirmation.waitFor();
      assert.equal(await confirmation.isChecked(),false,'Invalid selection consumes the per-file confirmation');
      assert.equal(await page.getByTestId('analysis-video-input').count(),0);
      await confirmation.check();
      await page.getByTestId('analysis-video-input').setInputFiles({name:'invalid-video.webm',mimeType:'video/webm',buffer:Buffer.from('synthetic invalid video bytes')});
      await studio.getByRole('alert').getByText(/Το βίντεο δεν υποστηρίζεται/).waitFor();
      await confirmation.waitFor();
      assert.equal(await confirmation.isChecked(),false,'Decoder failure requires renewed confirmation');
      assert.equal(await page.getByTestId('analysis-video-input').count(),0);
      await confirmation.check();
      await page.getByTestId('analysis-video-input').setInputFiles({name:'synthetic.webm',mimeType:'video/webm',buffer:bytes});
      const video=page.getByTestId('analysis-video');
      await page.waitForFunction(()=>{const v=document.querySelector('[data-testid="analysis-video"]');return v?.readyState>=2&&Number.isFinite(v.duration)&&v.duration>0;});
      await studio.getByRole('button',{name:'3 Πάσα',exact:true}).click();
      const list=studio.getByTestId('analysis-event-list');
      assert.equal(await list.getByRole('button').count(),1);
      await studio.getByLabel('Σημείωση (χωρίς προσωπικά στοιχεία)').fill('Συνθετική παρατήρηση');
      await studio.getByRole('button',{name:'★ Αγαπημένη',exact:true}).click();
      await studio.getByLabel('Χαρακτηρισμός',{exact:true}).selectOption('positive');
      await studio.getByText('Συντεταγμένες για πληκτρολόγιο (%)',{exact:true}).click();
      await studio.getByRole('button',{name:'Προσθήκη σχεδίου',exact:true}).click();
      await page.waitForFunction(()=>document.querySelector('[data-testid="analysis-mark-count"]')?.textContent?.startsWith('1 /'));
      assert.equal(await studio.locator('svg.marks line').count(),1);
      await studio.getByLabel('Στοιχείο',{exact:true}).selectOption('zone');
      await studio.getByRole('button',{name:'Σχεδίασε δύο σημεία',exact:true}).click();
      const target=studio.locator('.draw-target');
      await target.click({position:{x:12,y:12}});
      const box=await target.boundingBox();assert.ok(box);
      await target.click({position:{x:Math.floor(box.width*.65),y:Math.floor(box.height*.65)}});
      await page.waitForFunction(()=>document.querySelector('[data-testid="analysis-mark-count"]')?.textContent?.startsWith('2 /'));
      assert.equal(await studio.locator('svg.marks rect').count(),1);
      // The fixture is synthetic media, not a real pitch. The rectangle below
      // verifies the projection controls without claiming football accuracy.
      await studio.getByTestId('analysis-pitch-mapping-open').click();
      const mapping=studio.getByTestId('analysis-pitch-mapping');
      const corners=mapping.getByRole('button',{name:/Επιλογή γωνιών/});
      await corners.click();
      const addPoint=async(x,y)=>{
        await mapping.getByLabel('X εικόνας (%)',{exact:true}).fill(String(x));
        await mapping.getByLabel('Y εικόνας (%)',{exact:true}).fill(String(y));
        await mapping.getByRole('button',{name:'Καταχώριση σημείου χάρτη',exact:true}).click();
      };
      for(const [x,y] of [[10,10],[90,10],[90,90],[10,90]])await addPoint(x,y);
      assert.match(await corners.textContent(),/4\/4/);
      const originButton=mapping.getByRole('button',{name:'Αρχικό σημείο',exact:true});
      await originButton.click();
      await addPoint(0,0);await mapping.getByRole('alert').waitFor();
      assert.equal(await mapping.getByTestId('analysis-mapped-coordinates').count(),0);
      await addPoint(30,30);
      const coords=mapping.getByTestId('analysis-mapped-coordinates');
      assert.match(await coords.textContent(),/Αρχικό: X 25% · Y 25%/);
      await mapping.getByRole('button',{name:'Τελικό σημείο',exact:true}).click();
      await addPoint(70,70);
      assert.match(await coords.textContent(),/Τελικό: X 75% · Y 75%/);
      assert.equal(await mapping.getByTestId('analysis-mapped-pitch').locator('circle').count(),3);
      await studio.getByTestId('analysis-event-map-open').click();
      const overview=studio.getByTestId('analysis-event-overview');
      const mapCounts=overview.getByTestId('analysis-overview-counts');
      assert.match(await mapCounts.textContent(),/Χαρτογραφημένες 0 \/ 1 · Χωρίς θέση 0 · Χωρίς προσανατολισμό 1/);
      const orientation=mapping.getByLabel('Προσανατολισμός κοινού χάρτη',{exact:true});
      await orientation.selectOption('reference');
      assert.match(await mapCounts.textContent(),/Χαρτογραφημένες 1 \/ 1/);
      const point=overview.getByTestId('analysis-overview-point');
      assert.equal(await point.count(),1);
      assert.ok(Math.abs(Number(await point.getAttribute('cx'))-170)<.001);
      await orientation.selectOption('rotated');
      assert.ok(Math.abs(Number(await point.getAttribute('cx'))-470)<.001);
      await orientation.selectOption('reference');
      await overview.getByRole('button',{name:'Πυκνότητα σημάνσεων',exact:true}).click();
      const cells=overview.getByTestId('analysis-overview-cell');
      assert.equal(await cells.count(),24);
      assert.equal(await cells.evaluateAll(nodes=>nodes.reduce((sum,node)=>sum+Number(node.getAttribute('data-count')),0)),1);
      await overview.getByRole('button',{name:'Πάσες / σουτ',exact:true}).click();
      assert.equal(await overview.getByTestId('analysis-overview-vector').count(),1);
      await overview.getByRole('button',{name:'Σημεία',exact:true}).click();
      // Custom bounds refer to the real selected video; they never create a file.
      await studio.getByText('Προσαρμογή αποσπάσματος',{exact:true}).click();
      const clipControls=studio.locator('.clip-controls');
      const actualDuration=await video.evaluate(v=>Math.round(v.duration*1000));
      const shortEnd=Math.max(1,Math.floor(actualDuration/2));
      await clipControls.getByLabel('Αρχή αποσπάσματος (δευτ.)',{exact:true}).fill('0');
      await clipControls.getByLabel('Τέλος αποσπάσματος (δευτ.)',{exact:true}).fill('0');
      await clipControls.getByRole('button',{name:'Εφαρμογή ορίων',exact:true}).click();
      await clipControls.getByRole('alert').waitFor();
      await clipControls.getByLabel('Τέλος αποσπάσματος (δευτ.)',{exact:true}).fill(String(shortEnd/1000));
      await clipControls.getByRole('button',{name:'Εφαρμογή ορίων',exact:true}).click();
      assert.equal(await clipControls.getByRole('alert').count(),0);
      await studio.getByRole('button',{name:'Προβολή αποσπάσματος',exact:true}).waitFor();
      await studio.getByRole('button',{name:'Προσθήκη στην παρουσίαση',exact:true}).click();
      const playlist=studio.getByTestId('analysis-playlist');
      assert.equal(await playlist.getByTestId('analysis-playlist-row').count(),1);
      await studio.getByRole('button',{name:'Προβολή αποσπάσματος',exact:true}).click();
      await page.waitForFunction(end=>{const v=document.querySelector('[data-testid="analysis-video"]');return v?.paused&&Math.abs(v.currentTime-end/1000)<.1;},shortEnd);
      await clipControls.getByRole('button',{name:'Επαναφορά ±5″',exact:true}).click();
      await studio.getByLabel('Ταχύτητα',{exact:true}).selectOption({label:'0.5×'});
      assert.equal(await video.evaluate(v=>v.playbackRate),.5);
      await studio.getByRole('button',{name:'Προβολή ±5″',exact:true}).click();
      await page.waitForFunction(()=>document.querySelector('[data-testid="analysis-video"]')?.currentTime>0);
      await studio.getByRole('button',{name:'Πάγωμα φάσης',exact:true}).click();
      await studio.getByRole('button',{name:'2 Σουτ',exact:true}).focus();await page.keyboard.press('2');
      assert.equal(await list.getByRole('button').count(),2);
      assert.match(await mapCounts.textContent(),/Χαρτογραφημένες 1 \/ 2 · Χωρίς θέση 1/);
      await studio.getByLabel('Φάση',{exact:true}).selectOption('shot');
      assert.match(await mapCounts.textContent(),/Χαρτογραφημένες 0 \/ 1 · Χωρίς θέση 1/);
      await studio.getByLabel('Φάση',{exact:true}).selectOption('all');
      await studio.getByRole('button',{name:'Προσθήκη στην παρουσίαση',exact:true}).click();
      assert.equal(await playlist.getByTestId('analysis-playlist-row').count(),2);
      await playlist.getByRole('button',{name:'Μετακίνηση πάνω 2',exact:true}).click();
      assert.deepEqual(await playlist.getByTestId('analysis-playlist-row').evaluateAll(rows=>rows.map(row=>row.getAttribute('data-event-id'))),['2','1']);
      await playlist.getByRole('button',{name:'Αφαίρεση από τη λίστα 1',exact:true}).click();
      assert.deepEqual(await playlist.getByTestId('analysis-playlist-row').evaluateAll(rows=>rows.map(row=>row.getAttribute('data-event-id'))),['1']);
      await studio.getByText('Σύνοψη σημάνσεων',{exact:true}).click();
      assert.match(await studio.getByTestId('analysis-tag-summary').textContent(),/Σύνολο 2 · Θετικές 1/);
      assert.equal(await mapping.getByTestId('analysis-mapped-coordinates').count(),0,'new event has no inherited calibration');
      await list.getByRole('button',{name:/Πάσα/}).click();
      assert.match(await mapping.getByTestId('analysis-mapped-coordinates').textContent(),/Τελικό: X 75% · Y 75%/);
      await mapping.getByRole('button',{name:'Εκκαθάριση χάρτη',exact:true}).click();
      assert.equal(await mapping.getByTestId('analysis-mapped-coordinates').count(),0);
      assert.match(await corners.textContent(),/0\/4/);
      assert.match(await mapCounts.textContent(),/Χαρτογραφημένες 0 \/ 2 · Χωρίς θέση 2/);
      assert.equal(await overview.getByTestId('analysis-overview-point').count(),0);
      await studio.getByRole('checkbox',{name:'Αγαπημένες',exact:true}).check();
      assert.equal(await list.getByRole('button').count(),1);
      await studio.getByLabel('Φάση',{exact:true}).selectOption('shot');
      assert.equal(await list.getByRole('button').count(),0);
      await studio.getByLabel('Φάση',{exact:true}).selectOption('all');
      await list.getByRole('button',{name:/Πάσα/}).click();
      await studio.getByRole('button',{name:'Διαγραφή',exact:true}).click();
      assert.equal(await playlist.getByTestId('analysis-playlist-row').count(),0,'deleting a tag removes its presentation reference');
      assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+2),'analysis fits viewport');
      const oldUrl=await video.getAttribute('src');assert.ok(oldUrl?.startsWith('blob:'));
      await studio.getByRole('button',{name:'Αφαίρεση βίντεο',exact:true}).click();
      await confirmation.waitFor();
      assert.equal(await confirmation.isChecked(),false,'Removing a file invalidates its confirmation');
      assert.equal(await page.getByTestId('analysis-video-input').count(),0);
      assert.equal(await video.count(),0);assert.equal(await list.count(),0);
      assert.ok(await page.evaluate(url=>window.analysisUrls.revoked.includes(url),oldUrl),'Previous file URL revoked');
      await confirmation.check();
      await page.getByTestId('analysis-video-input').setInputFiles({name:'synthetic-replacement.webm',mimeType:'video/webm',buffer:bytes});
      await page.waitForFunction(()=>{const v=document.querySelector('[data-testid="analysis-video"]');return v?.readyState>=2&&Number.isFinite(v.duration)&&v.duration>0;});
      assert.notEqual(await video.getAttribute('src'),oldUrl);
      assert.equal(await list.getByRole('button').count(),0,'Replacement file cannot inherit old events');
      // Leave real per-event mapping, custom clip and presentation state in
      // place when replacing this file. Re-use event ID 1 on the next file.
      await studio.getByRole('button',{name:'3 Πάσα',exact:true}).click();
      await studio.getByTestId('analysis-pitch-mapping-open').click();
      await corners.click();
      for(const [x,y] of [[10,10],[90,10],[90,90],[10,90]])await addPoint(x,y);
      assert.match(await corners.textContent(),/4\/4/);
      await originButton.click();await addPoint(30,30);
      await mapping.getByRole('button',{name:'Τελικό σημείο',exact:true}).click();await addPoint(70,70);
      assert.match(await coords.textContent(),/Τελικό: X 75% · Y 75%/);
      await orientation.selectOption('reference');
      await studio.getByTestId('analysis-event-map-open').click();
      await overview.getByRole('button',{name:'Πάσες / σουτ',exact:true}).click();
      assert.equal(await overview.getByTestId('analysis-overview-vector').count(),1);
      assert.match(await mapCounts.textContent(),/Χαρτογραφημένες 1 \/ 1/);
      await studio.getByText('Προσαρμογή αποσπάσματος',{exact:true}).click();
      const replacementDefaultEnd=Math.min(5000,await video.evaluate(v=>Math.round(v.duration*1000)));
      const replacementShortEnd=Math.max(1,Math.floor(replacementDefaultEnd/2));
      assert.ok(replacementShortEnd<replacementDefaultEnd);
      await clipControls.getByLabel('Αρχή αποσπάσματος (δευτ.)',{exact:true}).fill('0');
      await clipControls.getByLabel('Τέλος αποσπάσματος (δευτ.)',{exact:true}).fill(String(replacementShortEnd/1000));
      await clipControls.getByRole('button',{name:'Εφαρμογή ορίων',exact:true}).click();
      await studio.getByRole('button',{name:'Προβολή αποσπάσματος',exact:true}).waitFor();
      assert.equal(await clipControls.getByRole('alert').count(),0);
      await studio.getByRole('button',{name:'Προσθήκη στην παρουσίαση',exact:true}).click();
      assert.deepEqual(await playlist.getByTestId('analysis-playlist-row').evaluateAll(rows=>rows.map(row=>row.getAttribute('data-event-id'))),['1']);
      const mappedFileUrl=await video.getAttribute('src');assert.ok(mappedFileUrl?.startsWith('blob:'));
      await studio.getByRole('button',{name:'Αφαίρεση βίντεο',exact:true}).click();
      await confirmation.waitFor();
      assert.equal(await confirmation.isChecked(),false);
      assert.equal(await page.getByTestId('analysis-video-input').count(),0);
      assert.equal(await mapping.count(),0);assert.equal(await playlist.count(),0);assert.equal(await overview.count(),0);
      assert.ok(await page.evaluate(url=>window.analysisUrls.revoked.includes(url),mappedFileUrl));
      await confirmation.check();
      await page.getByTestId('analysis-video-input').setInputFiles({name:'synthetic-clean-replacement.webm',mimeType:'video/webm',buffer:bytes});
      await page.waitForFunction(()=>{const v=document.querySelector('[data-testid="analysis-video"]');return v?.readyState>=2&&Number.isFinite(v.duration)&&v.duration>0;});
      assert.notEqual(await video.getAttribute('src'),mappedFileUrl);
      assert.equal(await list.getByRole('button').count(),0);
      assert.equal(await playlist.getByTestId('analysis-playlist-row').count(),0);
      await studio.getByRole('button',{name:'3 Πάσα',exact:true}).click();
      await studio.getByTestId('analysis-pitch-mapping-open').click();
      await mapping.waitFor();
      assert.match(await corners.textContent(),/0\/4/,'New event ID 1 must not inherit calibration');
      assert.equal(await coords.count(),0);
      assert.match(await studio.getByTestId('analysis-mark-count').textContent(),/^0 \//);
      await studio.getByTestId('analysis-event-map-open').click();
      await overview.getByRole('button',{name:'Πάσες / σουτ',exact:true}).click();
      assert.match(await mapCounts.textContent(),/Χαρτογραφημένες 0 \/ 1 · Χωρίς θέση 1/);
      assert.equal(await overview.getByTestId('analysis-overview-vector').count(),0);
      // Recalibrate reused ID 1: the previous orientation must not return.
      await corners.click();
      for(const [x,y] of [[10,10],[90,10],[90,90],[10,90]])await addPoint(x,y);
      await originButton.click();await addPoint(30,30);
      await mapping.getByRole('button',{name:'Τελικό σημείο',exact:true}).click();await addPoint(70,70);
      assert.equal(await orientation.inputValue(),'');
      assert.match(await mapCounts.textContent(),/Χαρτογραφημένες 0 \/ 1 · Χωρίς θέση 0 · Χωρίς προσανατολισμό 1/);
      assert.equal(await overview.getByTestId('analysis-overview-vector').count(),0);

      await studio.getByText('Προσαρμογή αποσπάσματος',{exact:true}).click();
      assert.equal(Number(await clipControls.getByLabel('Αρχή αποσπάσματος (δευτ.)',{exact:true}).inputValue()),0);
      assert.equal(Number(await clipControls.getByLabel('Τέλος αποσπάσματος (δευτ.)',{exact:true}).inputValue()),replacementDefaultEnd/1000,'Custom bounds must not survive the file change');
      await studio.getByRole('button',{name:'Προσθήκη στην παρουσίαση',exact:true}).click();
      assert.deepEqual(await playlist.getByTestId('analysis-playlist-row').evaluateAll(rows=>rows.map(row=>row.getAttribute('data-event-id'))),['1']);
      await page.evaluate(()=>{Object.defineProperty(document,'visibilityState',{configurable:true,get:()=> 'hidden'});document.dispatchEvent(new Event('visibilitychange'));});
      await studio.waitFor({state:'detached'});
      const urls=await page.evaluate(()=>window.analysisUrls);
      assert.ok(urls.created.length>0&&urls.created.every(url=>urls.revoked.includes(url)),'all local media URLs revoked');
      assert.deepEqual(errors,[]);assert.deepEqual(writes,[]);assert.deepEqual(external,[]);
      console.log('Local match analysis passed: '+viewport.width+'px, real synthetic video, tagging, annotations, manual pitch mapping, adjustable clips, presentation order, tag summary, filtered orientation-confirmed event maps, playback, lifecycle');
    }finally{await context.close();}
  }
}finally{await browser?.close();await server.close();}
