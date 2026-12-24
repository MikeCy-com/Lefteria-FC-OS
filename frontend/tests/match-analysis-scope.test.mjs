import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
test('staff video analysis never imports the drill editor or educational simulator',()=>{
 for(const file of ['MatchAnalysisStudio.svelte','MatchPitchMapping.svelte','MatchEventOverview.svelte','match-analysis.ts','match-pitch-mapping.ts','match-event-overview.ts']){
  const source=readFileSync(new URL('../src/lib/football/'+file,import.meta.url),'utf8');
  assert.doesNotMatch(source,/(?:from\s+|import\s*\()['"][^'"]*(?:[Dd]rill|[Ff]ootball[Ii][Qq]|football-iq|[Tt]raining[Hh]ub)/);
  assert.doesNotMatch(source,/\b(?:fetch|XMLHttpRequest|localStorage|sessionStorage|indexedDB)\s*\(/);
 }
});
