import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
test('staff video analysis never imports the drill editor or educational simulator',()=>{
 for(const file of ['MatchAnalysisStudio.svelte','MatchPitchMapping.svelte','MatchEventOverview.svelte','match-analysis.ts','match-pitch-mapping.ts','match-event-overview.ts','match-timed-annotations.ts']){
  const source=readFileSync(new URL('../src/lib/football/'+file,import.meta.url),'utf8');
  assert.doesNotMatch(source,/(?:from\s+|import\s*\()['"][^'"]*(?:[Dd]rill|[Ff]ootball[Ii][Qq]|football-iq|[Tt]raining[Hh]ub)/);
  assert.doesNotMatch(source,/\b(?:fetch|XMLHttpRequest|localStorage|sessionStorage|indexedDB)\s*\(/);
 }
});

test('training analysis reuses verified calendar and schedule scopes, not lesson or drill plans',()=>{
 const mobile=readFileSync(new URL('../src/lib/mobile/components/MobileCalendar.svelte',import.meta.url),'utf8');
 const admin=readFileSync(new URL('../src/routes/admin/schedule/+page.svelte',import.meta.url),'utf8');
 assert.match(mobile,/trainingAnalysisScope=\$derived\(staff&&!!matchController&&status==='ready'&&calendar\?\.role===role/);
 assert.match(mobile,/initialEvent\.kind==='training'&&detailItem\?\.kind==='training'&&!detailItem\.is_cancelled/);
 assert.match(mobile,/detailItem\.id===initialEvent\.id/);
 assert.match(mobile,/\{#key trainingAnalysisScope\}<MatchAnalysisStudio trainingContext=/);
 assert.match(admin,/if\(!isAcademyTrainingList\(data,group,dates\.start,dates\.end\)\)/);
 assert.match(admin,/\{#if !session\.is_archived&&!session\.is_cancelled\}/);
 assert.match(admin,/<MatchAnalysisStudio trainingContext=\{\{title:session\.title,date:session\.day\}\}/);
 assert.match(admin,/sessions=null;analysisSessionId=null/);
});
