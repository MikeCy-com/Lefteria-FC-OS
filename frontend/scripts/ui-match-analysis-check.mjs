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
      // Reuse the production drill component; the analyst explicitly chooses
      // an illustrative object and duration rather than inferring real motion.
      const shared=mapping.getByTestId('analysis-shared-drill');
      await shared.getByLabel('Αντικείμενο προεπισκόπησης',{exact:true}).selectOption('player');
      await shared.getByLabel('Ενδεικτική διάρκεια',{exact:true}).selectOption('4');
      await shared.getByRole('button',{name:'Προεπισκόπηση στο γήπεδο 3D',exact:true}).click();
      const drill=shared.getByTestId('drill-animation-editor');
      await drill.waitFor();
      const first=drill.getByRole('button',{name:'1 · 4″',exact:true});
      const last=drill.getByRole('button',{name:'2 · 1″',exact:true});
      assert.equal(await first.getAttribute('aria-pressed'),'true');
      assert.equal(await drill.locator('svg g[transform="translate(150 100)"]').count(),1);
      await last.click();
      assert.equal(await last.getAttribute('aria-pressed'),'true');
      assert.equal(await drill.locator('svg g[transform="translate(450 300)"]').count(),1);
      assert.equal(await drill.getByRole('button',{name:'+ Βήμα',exact:true}).count(),0,'read-only projection cannot mutate an approved drill');
      await drill.getByRole('button',{name:'3D · Διαγώνια',exact:true}).click();
      const perspective=drill.getByTestId('drill-perspective-pitch');
      await perspective.waitFor();
      await page.waitForFunction(()=>['ready','failed'].includes(document.querySelector('[data-testid="drill-perspective-pitch"]')?.dataset.renderer));
      const renderer=await perspective.getAttribute('data-renderer');
      if(renderer==='ready')assert.equal(await perspective.getByTestId('drill-3d-canvas').count(),1);
      else {
        await drill.getByRole('button',{name:'Συνέχεια στην κάτοψη 2D',exact:true}).click();
        assert.equal(await drill.locator('svg g[transform="translate(450 300)"]').count(),1);
      }
      console.log('Shared mapped drill renderer: '+viewport.width+'px '+renderer);
      await shared.getByRole('button',{name:'Κλείσιμο προεπισκόπησης',exact:true}).click();
      assert.equal(await drill.count(),0);
      await shared.getByRole('button',{name:'Προεπισκόπηση στο γήπεδο 3D',exact:true}).click();
      await drill.waitFor();
      await studio.getByLabel('Ταχύτητα',{exact:true}).selectOption({label:'0.5×'});
      assert.equal(await video.evaluate(v=>v.playbackRate),.5);
      await studio.getByRole('button',{name:'Προβολή ±5″',exact:true}).click();
      await page.waitForFunction(()=>document.querySelector('[data-testid="analysis-video"]')?.currentTime>0);
      assert.equal(await drill.count(),0,'video playback releases the local shared drill preview');
      await studio.getByRole('button',{name:'Πάγωμα φάσης',exact:true}).click();
      await studio.getByRole('button',{name:'2 Σουτ',exact:true}).focus();await page.keyboard.press('2');
      assert.equal(await list.getByRole('button').count(),2);
      assert.equal(await mapping.getByTestId('analysis-mapped-coordinates').count(),0,'new event has no inherited calibration');
      await list.getByRole('button',{name:/Πάσα/}).click();
      assert.match(await mapping.getByTestId('analysis-mapped-coordinates').textContent(),/Τελικό: X 75% · Y 75%/);
      await mapping.getByRole('button',{name:'Εκκαθάριση χάρτη',exact:true}).click();
      assert.equal(await mapping.getByTestId('analysis-mapped-coordinates').count(),0);
      assert.match(await corners.textContent(),/0\/4/);
      await studio.getByRole('checkbox',{name:'Αγαπημένες',exact:true}).check();
      assert.equal(await list.getByRole('button').count(),1);
      await studio.getByLabel('Φάση',{exact:true}).selectOption('shot');
      assert.equal(await list.getByRole('button').count(),0);
      assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+2),'analysis fits viewport');
      await page.evaluate(()=>{Object.defineProperty(document,'visibilityState',{configurable:true,get:()=> 'hidden'});document.dispatchEvent(new Event('visibilitychange'));});
      await studio.waitFor({state:'detached'});
      const urls=await page.evaluate(()=>window.analysisUrls);
      assert.ok(urls.created.length>0&&urls.created.every(url=>urls.revoked.includes(url)),'all local media URLs revoked');
      assert.deepEqual(errors,[]);assert.deepEqual(writes,[]);assert.deepEqual(external,[]);
      console.log('Local match analysis passed: '+viewport.width+'px, real synthetic video, tagging, annotations, manual pitch mapping, canonical drill preview, filters, playback, lifecycle');
    }finally{await context.close();}
  }
}finally{await browser?.close();await server.close();}
