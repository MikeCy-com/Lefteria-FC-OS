import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';

const read = path => readFileSync(new URL('../src/lib/public/'+path,import.meta.url),'utf8');
const footer = read('PublicFooter.svelte');
const css = read('club-polish.css');
const shell = read('PublicShell.svelte');

test('footer remains usable without a configured social profile and never invents one',()=>{
  assert.ok(compile(footer,{filename:'PublicFooter.svelte',generate:'server'}).js.code.length>100);
  assert.match(footer,/const hasPublicSocials = \$derived\(socialGroups\.length > 0\)/);
  assert.match(footer,/\{#if hasPublicSocials\}/);
  assert.match(footer,/data-testid="footer-social-fallback"/);
  assert.match(footer,/href="\/news">ΤΕΛΕΥΤΑΙΑ ΝΕΑ/);
  assert.match(footer,/href="\/events">ΕΚΔΗΛΩΣΕΙΣ/);
  assert.match(footer,/footerSocialGroups\(site \?\? \{ club \}\)/);
  assert.match(read('footer-socials.mjs'),/social_links/);
  assert.match(read('footer-socials.mjs'),/isPublicHttps/);
  assert.match(footer,/data-testid="public-back-top"/);
});

test('Greek footer links to fixtures and the official app without prompting installation',()=>{
  assert.match(footer,/\['matches','Αγώνες','\/team\?tab=schedule'\]/);
  assert.match(footer,/href="\/app" data-testid="footer-app-link"/);
  assert.match(footer,/Άνοιγμα εφαρμογής/);
  assert.match(footer,/\['tickets','Κατάλογος εισιτηρίων','\/shop','calendar'\]/);
  assert.match(footer,/\['cart','Ρουχισμός και προϊόντα','\/shop\?tab=merchandise','bag'\]/);
  assert.match(footer,/href="\/academy\/registration" data-testid="footer-customer-register">Εγγραφή αθλητή/);
  assert.doesNotMatch(footer,/Οι παραγγελίες μου|Το καλάθι μου|Δημιουργία λογαριασμού/);
  assert.match(footer,/class="public-footer-social-label"/);
  const install=read('AppInstallButton.svelte');
  assert.match(install,/data-testid="official-app-browser"/);
  assert.match(install,/href="\/app"/);
  assert.ok(compile(install,{filename:'AppInstallButton.svelte',generate:'server'}).js.code.length>100);
  assert.doesNotMatch(footer,/<AppInstallButton|footer-app-download/);
  assert.doesNotMatch(footer,/Download Our Official App/);
  assert.match(shell,/<PublicFooter/);
});

test('shared footer styling supports focus and phone layout',()=>{
  for(const selector of [
    '.public-footer-follow-empty',
    '.public-footer-social-group > div a',
    '.public-footer-bottom'
  ])assert.ok(css.includes(selector),'Missing footer refinement '+selector);
  assert.match(css,/\.public-footer :is\(a,button\):focus-visible/);
  assert.match(css,/@media\(max-width:560px\)/);
  assert.match(css,/\.public-footer-follow > \.public-back-top/);
  assert.match(css,/min-height:48px/);
});

test('Academy footer remains inside Academy scope across cities and links',()=>{
  assert.match(footer,/organization = 'lefteria_fc'/);
  assert.match(footer,/const isAcademy = \$derived\(organization === 'lefteria_fc_academy'\)/);
  assert.match(footer,/const links = \$derived\.by\(\(\) => \{\s*const slots = isAcademy \? academyLinks : clubLinks;/);
  assert.match(footer,/const destinations = \$derived\(websiteNavigation\.flatMap/);
  assert.match(footer,/\['groups','Ηλικιακά τμήματα','\/academy\/groups'\]/);
  assert.match(footer,/\['partners','Συνεργάτες Ακαδημίας','\/partners\?scope=academy'\]/);
  assert.match(footer,/\['sponsors','Χορηγοί Ακαδημίας','\/sponsors\/academy'\]/);
  assert.match(footer,/data-organization=\{organization\}/);
  assert.match(footer,/site\?\.academy_groups\?\.find\(group => group\.organization_id === 'lefteria_fc_academy' && group\.banner_url\)/);
  assert.match(footer,/cityBannerImage \? `url\("\$\{cityBannerImage\}"\)` : 'none'/);
  assert.match(footer,/return slots\.flatMap\([\s\S]*?if \(rank < 0\) return \[\];\s*const \[key, title, path\] = destinations\[rank\]/);
  assert.match(footer,/each secondary as \[id,label,path\]/);
  assert.match(footer,/isAcademy \? \['groups','registration','contact'\] : \['matches','registration','contact'\]/);
  assert.match(footer,/compact\.current \? links\.filter\(\(\[id\]\)=>!shortcuts\.includes\(id\)\) : links/);
  assert.match(footer,/aria-expanded=\{showLinks\} aria-controls="footer-links"/);
  assert.match(footer,/aria-expanded=\{showServices\} aria-controls="footer-services"/);
  assert.match(footer,/\['groups','Ηλικιακά τμήματα','\/academy\/groups'\]/);
  assert.match(shell,/<PublicFooter \{club\} \{site\} \{organization\} \{websiteNavigation\} groups=\{navigationGroups\} \/>/);
});

test('footer-specific install treatment does not alter mobile login or member settings',()=>{
 const install=read('AppInstallButton.svelte');
 assert.match(install,/footer = false/);
 assert.match(install,/\{#if footer\}/);
 assert.match(install,/class="public-app-open footer-app-open"/);
 assert.match(install,/\{:else\}\s*\{#if \$appInstall.installed\}\s*<a href="\/app" class="public-app-open"/);
 assert.match(install,/\.public-app-open\.footer-app-open \{/);
});
