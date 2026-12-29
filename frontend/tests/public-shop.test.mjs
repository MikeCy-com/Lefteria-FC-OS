import test from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { registerHooks } from 'node:module';
import { fileURLToPath } from 'node:url';
import { createServer } from 'node:http';
import { compile } from 'svelte/compiler';
import { render } from 'svelte/server';
import { formatShopPrice, merchandiseFilter, shopTab, ticketFilter, uniquePublishedItems } from '../src/lib/public/shop.ts';

test('shop tab normalization and financial display reject malformed prices', () => {
  assert.equal(shopTab(new URL('https://fixture.test/shop')), 'tickets');
  assert.equal(shopTab(new URL('https://fixture.test/shop?tab=merchandise')), 'merchandise');
  assert.equal(shopTab(new URL('https://fixture.test/shop?tab=unexpected')), 'tickets');
  assert.match(formatShopPrice(25), /25/);
  assert.match(formatShopPrice('9.50'), /9/);
  for (const invalid of ['', '  ', null, 'not-a-price', 'Infinity', -1, 1_000_001]) {
    assert.equal(formatShopPrice(invalid), '—');
  }
});

test('merchandise search handles Greek accents, owner, size and stock without hiding rows by default',()=>{
  const shirt={id:'shirt',name:'Φανέλα αγώνος',category:'Εμφάνιση',sizes:['M','XL'],organization_id:'lefteria_fc',in_stock:true};
  const academy={...shirt,id:'junior',organization_id:'lefteria_fc_academy',sizes:['S'],in_stock:false};
  const bag={id:'bag',name:'Τσάντα',category:'Αξεσουάρ',organization_id:'lefteria_fc',sizes:[]};
  const items=query=>merchandiseFilter([shirt,academy,bag],new URLSearchParams(query)).items.map(item=>item.id);
  assert.deepEqual(items({}),['shirt','junior','bag']);
  assert.deepEqual(items({stock:'unknown',category:'none',size:'none'}),['shirt','junior','bag']);
  assert.deepEqual(items({stock:'available'}),['shirt']);
  assert.deepEqual(items({q:'  ΦΑΝΕΛΑ   ΑΓΩΝΟΣ  '}),['shirt','junior']);
  assert.deepEqual(items({q:'Ακαδημια φανελα'}),['junior']);
  assert.deepEqual(items({q:'Ακαδημια φανελα',stock:'available'}),[]);
  assert.deepEqual(items({q:'εμφανιση',size:'S',category:'Εμφάνιση'}),['junior']);
  assert.deepEqual(items({q:'τσαντα',size:'M'}),[]);
});

test('a ticket selection combines the published team, type and explicit availability',()=>{
  const club={id:'match',organization_id:'lefteria_fc',ticket_type:'match',available:true};
  const academy={...club,id:'academy',organization_id:'lefteria_fc_academy',available:false};
  const rows=[club,academy,{...academy,id:'season',ticket_type:'seasonal',available:true},
    {...club,id:'unknown',available:null}];
  const ids=query=>ticketFilter(rows,new URLSearchParams(query)).items.map(item=>item.id);
  assert.deepEqual(ids({team:academy.organization_id,type:'match'}),['academy']);
  assert.deepEqual(ids({team:academy.organization_id,type:'match',availability:'available'}),[]);
  assert.deepEqual(ids({availability:'available'}),['match','season']);
  assert.deepEqual(ids({team:'private',type:'anything',availability:'unknown'}),rows.map(item=>item.id));
});

test('price order preserves the original catalog and keeps unknown prices last in both directions',()=>{
  const prices=['12.00',null,0,9,'9',-1];
  const rows=prices.map((price,id)=>({price,id,category:'Εμφάνιση',sizes:['M'],in_stock:true,
    organization_id:id===0?'lefteria_fc_academy':'lefteria_fc'}));
  const ids=query=>merchandiseFilter(rows,new URLSearchParams(query)).items.map(item=>item.id);
  assert.deepEqual(ids({sort:'low'}),[2,3,4,0,1,5]);
  assert.deepEqual(ids({sort:'high'}),[0,3,4,2,1,5]);
  assert.deepEqual(ids({sort:'low',team:'lefteria_fc',size:'M'}),[2,3,4,1,5]);
  assert.deepEqual(ids({sort:'unknown'}),[0,1,2,3,4,5]);
  assert.deepEqual(rows.map(item=>item.price),prices);
});

test('shared catalog records appear once and cross-organization data is rejected', () => {
  const rows = uniquePublishedItems([
    { organization: 'lefteria_fc', items: [
      { id: 'shared', organization_id: 'lefteria_fc', name: 'FC source' },
      { id: 'wrong-owner', organization_id: 'lefteria_fc_academy', name: 'unauthorized FC row' }
    ] },
    { organization: 'lefteria_fc_academy', items: [
      { id: 'shared', organization_id: 'lefteria_fc_academy', name: 'Academy duplicate' },
      { id: 'academy-only', organization_id: 'lefteria_fc_academy', name: 'Academy product' }
    ] }
  ]);
  assert.deepEqual(rows.map(row => row.name), ['FC source', 'Academy product']);
});

test('real SSR shop uses only safe public API and exposes tickets and merchandise without checkout actions', async () => {
  const requests = [];
  let academyUnavailable = false;
  const fc = {
    organization_id: 'lefteria_fc',
    products: [{ id: 'shirt', organization_id: 'lefteria_fc', name: 'Επίσημη φανέλα',
      category: 'Εμφάνιση', description: 'Αυθεντική φανέλα', image_url: null,
      in_stock: true, price: 45, product_type: 'clothing', sizes: ['S', 'M'], delivery_options: ['Παραλαβή από τον σύλλογο'] },
      { id: 'foreign', organization_id: 'wrong-organization', name: 'hidden-CRM-contact',
        category: 'none', description: null, image_url: null, in_stock: true, price: 1, product_type: 'other', sizes: [], delivery_options: [] }],
    tickets: [{ id: 'match-ticket', name: 'Εισιτήριο αγώνα', ticket_type: 'match',
      organization_id: 'lefteria_fc', price: 12, available: true,
      description: 'Διαθέσιμο στον κατάλογο', fixture_id: null, max_quantity: 4 }]
  };
  const academy = {
    organization_id: 'lefteria_fc_academy',
    products: [{ ...fc.products[0], id: 'academy-product', organization_id: 'lefteria_fc_academy',
      name: '<script>unsafe</script>', category: 'Αξεσουάρ', sizes: ['L', 'XL'], price: '16', in_stock:false }],
    tickets: [{ ...fc.tickets[0], id: 'academy-ticket', organization_id: 'lefteria_fc_academy', name: 'Ακαδημία εισιτήριο' }]
  };
  const server = createServer((request, response) => {
    const url = new URL(request.url, 'http://fixture.test');
    requests.push({ path: url.pathname, org: url.searchParams.get('organization_id'),
      cookie: request.headers.cookie, authorization: request.headers.authorization });
    const org = url.searchParams.get('organization_id');
    response.setHeader('content-type', 'application/json');
    if (url.pathname === '/api/public/site') {
      const site = { organization_id: org, club: null, academy_groups: [], teams: [], fixtures: [], news: [] };
      response.end(JSON.stringify(site)); return;
    }
    if(url.pathname==='/api/public/academy/navigation'){response.end(JSON.stringify({organization_id:'lefteria_fc_academy',academy_groups:[]}));return;}
    if (url.pathname === '/api/public/sections') {
      if (org === 'lefteria_fc_academy' && academyUnavailable) {
        response.statusCode = 503; response.end(JSON.stringify({detail:'unavailable'})); return;
      }
      response.end(JSON.stringify(org === 'lefteria_fc_academy' ? academy : fc)); return;
    }
    response.statusCode = 404; response.end('{}');
  });
  await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
  const origin = 'http://127.0.0.1:' + server.address().port;
  registerHooks({
    resolve(specifier, context, nextResolve) {
      if (specifier === '$app/state')
        return { url: 'data:text/javascript,' + encodeURIComponent('export const page={url:new URL("https://fixture.test/shop")};'), shortCircuit:true };
      if (specifier === '$app/env/private')
        return { url: 'data:text/javascript,' + encodeURIComponent('export const INTERNAL_API_ORIGIN=' + JSON.stringify(origin)), shortCircuit:true };
      if (specifier.startsWith('.') && /\/src\//.test(context.parentURL ?? '') && !/\.[a-z]+$/i.test(specifier)) {
        const candidate = new URL(specifier + '.ts', context.parentURL);
        if (existsSync(candidate)) return nextResolve(candidate.href, context);
      }
      return nextResolve(specifier, context);
    },
    load(url, context, nextLoad) {
      if (url.endsWith('.css')) return {format:'module',source:'export {};',shortCircuit:true};
      if (url.endsWith('.svelte')) {
        const filename = fileURLToPath(url);
        return {format:'module',source:compile(readFileSync(filename,'utf8'),{filename,generate:'server'}).js.code,shortCircuit:true};
      }
      return nextLoad(url, context);
    }
  });
  try {
    const { load } = await import('../src/routes/shop/+page.server.ts');
    const { default: Shop } = await import('../src/routes/shop/+page.svelte');
    const tickets = await load({url:new URL('https://fixture.test/shop')});
    assert.equal(tickets.tab, 'tickets');
    assert.equal(tickets.catalogAvailable, true);
    assert.equal(tickets.tickets.length, 2);
    assert.equal(tickets.products.length, 2);
    const ticketsHTML = render(Shop, { props: {data:tickets} }).body;
    assert.match(ticketsHTML, /data-testid="tickets-section"/);
    assert.match(ticketsHTML, /Εισιτήριο αγώνα/);
    assert.match(ticketsHTML, /topic=tickets(?:&amp;|&)organization_id=lefteria_fc_academy/);
    assert.match(ticketsHTML, /Οι ηλεκτρονικές αγορές δεν είναι ακόμη διαθέσιμες/);
    assert.doesNotMatch(ticketsHTML, /data-testid="merchandise-section"|hidden-CRM-contact|<script>unsafe/);

    const byTeam=await load({url:new URL('https://fixture.test/shop?team=lefteria_fc_academy&type=match')});
    const teamHtml=render(Shop,{props:{data:byTeam}}).body;
    assert.match(teamHtml,/data-testid="ticket-academy-ticket"/);
    assert.match(teamHtml,/href="\/contact\?topic=tickets&(?:amp;)?organization_id=lefteria_fc_academy&(?:amp;)?ticket_id=academy-ticket#contact-compose"/);
    assert.doesNotMatch(teamHtml,/data-testid="ticket-match-ticket"/);
    assert.match(teamHtml,/aria-label="Φίλτρα εισιτηρίων"/);
    const merchandise = await load({url:new URL('https://fixture.test/shop?tab=merchandise')});
    const html = render(Shop, {props:{data:merchandise}}).body;
    assert.match(html, /data-testid="merchandise-section"/);
    assert.match(html, /Επίσημη φανέλα/);
    assert.match(html, /Αυθεντική φανέλα/);
    assert.match(html, /Λεπτομέρειες προϊόντος/);
    assert.match(html, /Παραλαβή από τον σύλλογο/);
    assert.match(html, /aria-label="Διαθέσιμα μεγέθη"/);
    assert.match(html, /ΣΕ ΑΠΟΘΕΜΑ/);
    assert.match(html, /ΕΞΑΝΤΛΗΘΗΚΕ/);
    assert.match(html,/href="\/contact\?organization_id=lefteria_fc_academy&(?:amp;)?product_id=academy-product#contact-compose"/);
    assert.match(html, /&lt;script(?:>|&gt;)unsafe&lt;\/script(?:>|&gt;)/);
    assert.doesNotMatch(html, /hidden-CRM-contact|data-testid="tickets-section"|checkout-submit/);
    const filteredUrl = new URL('https://fixture.test/shop?tab=merchandise');
    filteredUrl.searchParams.set('category','Εμφάνιση');
    filteredUrl.searchParams.set('size','M');
    const filtered = await load({url:filteredUrl});
    assert.deepEqual(filtered.merchandise.items.map(product=>product.id),['shirt']);
    const filteredPage = render(Shop,{props:{data:filtered}}).body;
    assert.match(filteredPage,/aria-label="Φίλτρα προϊόντων"/);
    assert.doesNotMatch(filteredPage,/data-testid="product-academy-product"/);
    filteredUrl.searchParams.set('size','L');
    const emptyResult = await load({url:filteredUrl});
    assert.match(render(Shop,{props:{data:emptyResult}}).body,/Δεν βρέθηκαν προϊόντα για τα επιλεγμένα φίλτρα/);
    const searchUrl=new URL('https://fixture.test/shop?tab=merchandise&q=φανελα&stock=available');
    const searchHTML=render(Shop,{props:{data:await load({url:searchUrl})}}).body;
    assert.ok(searchHTML.includes('data-testid="shop-search"'));
    assert.ok(searchHTML.includes('data-testid="shop-clear"'));
    assert.ok(searchHTML.includes('data-testid="product-shirt"'));
    assert.ok(!searchHTML.includes('data-testid="product-academy-product"'));
    const emptyCatalog={...tickets,tickets:[],products:[],merchandise:null};
    for (const [tab,emptyId] of [['tickets','shop-empty-tickets'],['merchandise','shop-empty-products']]) {
      const empty=render(Shop,{props:{data:{...emptyCatalog,tab}}}).body;
      assert.ok(empty.includes('data-testid="'+emptyId+'"'));
      assert.ok(!empty.includes('data-testid="public-content-unavailable"'));
      assert.ok(!empty.includes('data-testid="shop-search"'));
    }
    assert.ok(requests.length > 0);
    assert.ok(requests.every(row => row.cookie === undefined && row.authorization === undefined));
    assert.ok(requests.every(row => (row.path==='/api/public/academy/navigation'?row.org===null:['/api/public/site','/api/public/sections','/api/public/website/pages'].includes(row.path))));
    assert.ok(requests.every(row => (row.path==='/api/public/academy/navigation'?row.org===null:['lefteria_fc','lefteria_fc_academy'].includes(row.org))));

    academyUnavailable = true;
    const outage = await load({url:new URL('https://fixture.test/shop?tab=merchandise')});
    assert.equal(outage.catalogAvailable, false);
    const unavailableHTML = render(Shop, {props:{data:outage}}).body;
    assert.match(unavailableHTML, /data-testid="public-content-unavailable"/);
    assert.doesNotMatch(unavailableHTML, /Δεν υπάρχουν δημοσιευμένα προϊόντα/);
  } finally {
    await new Promise(resolve => server.close(resolve));
  }
});
