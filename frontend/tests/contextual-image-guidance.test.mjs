import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {validateImageSelection} from '../src/lib/ui/image-file-selection.ts';
import {imageRecommendations,recommendationLabel,websiteImageRecommendation} from '../src/lib/ui/image-recommendations.ts';
const read=path=>readFileSync(new URL('../'+path,import.meta.url),'utf8');

test('image recommendations describe slot dimensions, not acceptance restrictions',()=>{
  assert.equal(recommendationLabel('logo'),'1200 × 1200 px (1:1)');
  assert.equal(recommendationLabel('portrait'),'800 × 1000 px (4:5)');
  assert.equal(recommendationLabel('article'),'1600 × 900 px (16:9)');
  assert.equal(websiteImageRecommendation('full'),'page-full');
  assert.equal(websiteImageRecommendation('half'),'page-half');
  assert.equal(websiteImageRecommendation('third'),'page-third');
  assert.equal(websiteImageRecommendation(null),'page-full');
  for(const rec of Object.values(imageRecommendations)){
    assert.ok(rec.width>0&&rec.height>0&&rec.detail.length>0);
  }
  assert.match(read('src/lib/ui/ImageResolutionHint.svelte'),/Οι διαστάσεις είναι ενδεικτικές/);
});

test('the actual editor components compile and expose contextual resolution guidance',()=>{
  const targets=[
    'src/routes/admin/website-pages/+page.svelte',
    'src/lib/admin/AdminNewsEditor.svelte',
    'src/lib/admin/AdminNewsDraftWorkspace.svelte',
    'src/lib/admin/ClubEditor.svelte',
    'src/routes/admin/sponsors/+page.svelte',
    'src/routes/admin/pos/+page.svelte',
    'src/routes/admin/announcements/+page.svelte',
    'src/lib/admin/AdminPlayerPrivateProfilePanel.svelte',
    'src/lib/admin/AdminFanAdvertisements.svelte',
    'src/lib/mobile/components/MobileProfile.svelte',
    'src/lib/ui/ImageResolutionHint.svelte',
    'src/lib/ui/ImageFilePicker.svelte'
  ];
  for(const path of targets){
    const source=read(path);
    assert.doesNotThrow(()=>compile(source,{filename:path,generate:'server'}));
    assert.match(source,/ImageResolutionHint|ImageFilePicker|recommendationLabel/);
  }
  assert.match(read('src/routes/admin/announcements/+page.svelte'),/uploadDraftMedia\(draft,'banner',f\)/);
  assert.match(read('src/lib/admin/AdminPlayerPrivateProfilePanel.svelte'),/Η φωτογραφία παραμένει ιδιωτική/);
  assert.match(read('src/lib/mobile/components/MobileProfile.svelte'),/Η φωτογραφία προφίλ έχει δημόσιο σύνδεσμο/);
});

test('native image picker rejects empty, multiple, unsupported and oversized selections',()=>{
  const mime=['image/jpeg','image/png','image/webp','image/gif'],max=3145728;
  const jpeg={type:'image/jpeg',size:1024};
  assert.equal(validateImageSelection([jpeg],mime,max),null);
  assert.equal(validateImageSelection([],mime,max),'count');
  assert.equal(validateImageSelection([jpeg,jpeg],mime,max),'count');
  assert.equal(validateImageSelection([{type:'image/svg+xml',size:1024}],['image/svg+xml'],max),'type');
  assert.equal(validateImageSelection([{...jpeg,size:0}],mime,max),'size');
  assert.equal(validateImageSelection([{...jpeg,size:max+1}],mime,max),'size');
  assert.equal(validateImageSelection([{...jpeg,size:max}],mime,max),null);
});
test('local preview is explicit, bounded by existing domain rules, and released when the scoped record changes',()=>{
  const picker=read('src/lib/ui/ImageFilePicker.svelte');
  const announcement=read('src/routes/admin/announcements/+page.svelte');
  assert.match(picker,/URL\.createObjectURL\(file\)/);
  assert.match(picker,/onDestroy\(\(\)=>\{if\(previewUrl\)URL\.revokeObjectURL/);
  assert.match(picker,/clear\(\);onConfirm\(file\)/);
  assert.doesNotMatch(picker,/fetch\(|localStorage|sessionStorage/);
  assert.match(announcement,/\{#key JSON\.stringify\(\[\$auth\.session\?\.user\.id,[^\n]+draft\.id,draft\.version,reload\]\)\}/);
  assert.match(announcement,/onConfirm=\{f=>void uploadDraftMedia\(draft,'banner',f\)\}/);
  assert.match(announcement,/await file\.arrayBuffer\(\)\);\s*if\(!current\(\)\)return;/);
  assert.match(announcement,/const data:unknown=await response\.json\(\);\s*if\(!current\(\)\)return;/);
});
