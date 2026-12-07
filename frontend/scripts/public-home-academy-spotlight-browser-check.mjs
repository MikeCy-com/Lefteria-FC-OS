import assert from 'node:assert/strict';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright';
import { createServer } from 'vite';
import { svelte, vitePreprocess } from '@sveltejs/vite-plugin-svelte';

const entry='virtual:academy-spotlight-fixture';
const path='/__academy-spotlight-fixture';
const resolved='\0'+entry;
const reference='/club/academy-training.webp';
const approved='/__approved-academy.svg';
const foreign='/__foreign-club.svg';
const svg='<svg xmlns="http://www.w3.org/2000/svg" width="320" height="180"><path fill="gold" d="M0 0H320V180H0Z"/></svg>';
const server=await createServer({
  root:fileURLToPath(new URL('../',import.meta.url)),configFile:false,publicDir:'static',oxc:{tsconfig:false},
  server:{host:'127.0.0.1',port:0,hmr:false},
  plugins:[svelte({ preprocess:vitePreprocess() }),{
    name:'synthetic-academy-spotlight-fixture',
    resolveId(source){if(source===entry)return resolved;},
    load(source){if(source!==resolved)return;return `
      import {mount} from 'svelte';
      import Spotlight from '/src/lib/public/HomeAcademySpotlight.svelte';
      const groups=[{organization_id:'lefteria_fc',banner_url:${JSON.stringify(foreign)}}];
      if(new URLSearchParams(location.search).has('academy'))
        groups.push({organization_id:'lefteria_fc_academy',banner_url:${JSON.stringify(approved)}});
      mount(Spotlight,{target:document.querySelector('main'),props:{site:null,groups}});
    `;},
    configureServer(vite){vite.middlewares.use((request,response,next)=>{
      if(request.url?.split('?')[0]!==path)return next();
      response.setHeader('content-type','text/html');
      response.end(`<!doctype html><meta charset="utf-8"><html lang="el"><main></main><script type="module">import '/@id/${entry}'</script></html>`);
    });}
  }]
});

let browser;
try{
  await server.listen();
  const origin=new URL(server.resolvedUrls.local[0]).origin;
  browser=await chromium.launch();
  for(const width of [390,1440]){
    for(const mode of ['published','absent','broken']){
      const page=await browser.newPage({viewport:{width,height:900}});
      page.setDefaultTimeout(5000);
      const requests=[];
      try{
        await page.route('**/*',route=>{
          const url=new URL(route.request().url());
          if(route.request().resourceType()==='image')requests.push(url.href);
          if(url.origin===origin&&url.pathname===approved&&mode!=='broken')
            return route.fulfill({contentType:'image/svg+xml',body:svg});
          if(url.origin!==origin||[approved,foreign].includes(url.pathname))return route.abort();
          return route.continue();
        });
        await page.goto(origin+path+(mode==='absent'?'':'?academy'));
        const region=page.getByTestId('home-academy-spotlight');
        const image=region.locator('img');
        const expected=origin+(mode==='published'?approved:reference);
        await image.scrollIntoViewIfNeeded();
        await page.waitForFunction(({url,width})=>{
          const photo=document.querySelector('[data-testid="home-academy-spotlight"] img');
          return photo?.currentSrc===url&&photo.complete&&photo.naturalWidth===width;
        }, {url:expected,width:mode==='published'?320:1400});
        assert.equal(await image.getAttribute('alt'),'');
        const box=await image.boundingBox();
        assert.ok(box?.width>200&&box?.height>=210,width+' '+mode+' photo bounds');
        assert.equal(await region.getByTestId('home-academy-link').getAttribute('href'),'/academy');
        assert.deepEqual(requests,mode==='broken'?[origin+approved,origin+reference]:[expected]);
      }finally{await page.close();}
    }
  }
  console.log('Academy home spotlight: approved, absent and broken photography at 390px/1440px passed.');
}finally{
  await browser?.close();
  await server.close();
}
