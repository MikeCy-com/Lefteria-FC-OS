import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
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
    'src/lib/ui/ImageResolutionHint.svelte'
  ];
  for(const path of targets){
    const source=read(path);
    assert.doesNotThrow(()=>compile(source,{filename:path,generate:'server'}));
    assert.match(source,/ImageResolutionHint|recommendationLabel/);
  }
  assert.match(read('src/routes/admin/announcements/+page.svelte'),/uploadDraftMedia\(draft,'banner',f\)/);
  assert.match(read('src/lib/admin/AdminPlayerPrivateProfilePanel.svelte'),/Η φωτογραφία παραμένει ιδιωτική/);
  assert.match(read('src/lib/mobile/components/MobileProfile.svelte'),/Η φωτογραφία προφίλ έχει δημόσιο σύνδεσμο/);
});
