import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {publicImages} from '../src/lib/public/images.ts';

const read=p=>readFileSync(new URL('../'+p,import.meta.url),'utf8');
const css=read('src/lib/public/club-home.css');
const page=read('src/routes/+page.svelte');
const spotlight=read('src/lib/public/HomeAcademySpotlight.svelte');
const news=read('src/lib/public/NewsCards.svelte');
const homepage=read('src/lib/public/HomeNews.svelte');

test('homepage preserves its working news CMS, filters, navigation and Academy CTA',()=>{
  for(const [name,source] of [
    ['routes/+page.svelte',page],
    ['HomeAcademySpotlight.svelte',spotlight],
    ['HomeNews.svelte',homepage],
    ['NewsCards.svelte',news]
  ])assert.ok(compile(source,{filename:name,generate:'server'}).js.code.length>100);
  assert.match(page,/<HomeAcademySpotlight site=\{data\.site\} groups=\{data\.navigationGroups\}/);
  assert.match(page,/<SidelineBanner \/>/);
  assert.match(page,/<HomeNews articles=\{data\.news\?\.items \?\? \[\]\} available=\{data\.newsAvailable\}/);
  assert.match(homepage,/article\.category === category/);
  assert.match(homepage,/summaries:'true'/);
  assert.match(homepage,/controller\.abort\(\)/);
  assert.match(homepage,/NewsCards articles=\{rows\}/);
  assert.match(news,/articleLink\(article,newsScope\)/);
  assert.match(spotlight,/data-testid="home-academy-spotlight"/);
  assert.match(spotlight,/href="\/academy"/);
  assert.match(spotlight,/sections\.length/);
  assert.doesNotMatch(spotlight,/href="\/team"|hardcoded.*sponsor|localStorage/);
});
test('news cards fit desktop, tablet and phone without narrowing the empty state',()=>{
  assert.match(css,/\.club-home-news \.public-news-grid\s*\{[^}]*grid-template-columns: repeat\(4, minmax\(0, 1fr\)\)/);
  assert.match(css,/\.club-home-news \.public-news-grid > \.public-news-card:first-child:not\(:only-child\)\s*\{[^}]*grid-row: auto/);
  assert.match(css,/@media \(max-width: 1199px\)[\s\S]*?\.club-home-news \.public-news-grid\s*\{[^}]*grid-template-columns: repeat\(2, minmax\(0, 1fr\)\)/);
  assert.match(css,/@media \(max-width: 767px\)[\s\S]*?\.club-home-news \.public-news-grid\s*\{[^}]*grid-template-columns: minmax\(0, 1fr\)/);
  assert.match(css,/\.club-home-news \.public-news-grid > \.public-news-card:not\(:first-child\) \.public-news-image\s*\{[^}]*aspect-ratio: 1\.85/);
  assert.match(css,/\.club-home-news \.public-news-grid \.public-empty \+ \.public-news-quote\s*\{[^}]*grid-column: 1 \/ -1/);
  assert.match(css,/\.public-news-grid \.public-empty\s*\{\s*grid-column: 1 \/ -1/);
});
test('Academy spotlight presents a real scoped Academy link without sponsor guesses',()=>{
  assert.match(spotlight,/data-testid="home-academy-spotlight"/);
  assert.match(spotlight,/data-testid="home-academy-link"/);
  assert.ok(spotlight.includes('href="/academy"'));
  assert.match(spotlight,/sections\.length/);
  assert.match(spotlight,/group\.banner_url/);
  assert.match(spotlight,/<EditorialPhoto src=\{image\} fallback=\{publicImages\.academy\} \/>/);
  for(const photo of [publicImages.academy,publicImages.hero]) {
    assert.ok(photo.startsWith('/club/'));
    const image=readFileSync(new URL('../static'+photo,import.meta.url));
    assert.equal(image.toString('ascii',8,12),'WEBP');
  }
  assert.ok(!spotlight.includes('href="/team"'));
});
