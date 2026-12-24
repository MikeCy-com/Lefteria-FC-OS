import test from 'node:test';
import assert from 'node:assert/strict';
import {createEvent} from '../src/lib/football/match-analysis.ts';
import {mappedEventOverview} from '../src/lib/football/match-event-overview.ts';

const corners=[{x:0,y:0},{x:1,y:0},{x:1,y:1},{x:0,y:1}];
const draft=(origin,target=null)=>({corners:structuredClone(corners),origin,target});
const make=(id,kind)=>createEvent(id,id*1000,10000,kind);
test('combine only valid maps with explicit common-pitch orientation; rotate both endpoints',()=>{
 const events=[make(1,'pass'),make(2,'shot'),make(3,'press'),make(4,'goal'),make(5,'pass')];
 const drafts={1:draft({x:.25,y:.25},{x:.75,y:.5}),2:draft({x:.75,y:.75},{x:.25,y:.5}),
 3:draft({x:.5,y:.5}),5:{...draft({x:.2,y:.2}),corners:corners.slice(0,3)}};
 const orientations={1:'reference',2:'rotated',5:'reference'};
 const before=structuredClone({events,drafts,orientations});
 const result=mappedEventOverview(events,drafts,orientations);
 assert.equal(result.total,5);assert.equal(result.mapped.length,2);
 assert.equal(result.unmapped,2);assert.equal(result.unconfirmed,1);
 assert.deepEqual(result.mapped.map(e=>e.origin),[{x:.25,y:.25},{x:.25,y:.25}]);
 assert.deepEqual(result.vectors.map(e=>e.target),[{x:.75,y:.5},{x:.75,y:.5}]);
 assert.equal(result.cells.find(c=>c.column===1&&c.row===1).count,2);
 assert.equal(result.maximum,2);
 assert.deepEqual({events,drafts,orientations},before);
});
test('counts boundary cells, selected events only, and no fabricated paths',()=>{
 const events=[make(1,'press'),make(2,'shot'),make(3,'pass'),make(4,'pass')];
 const drafts={1:draft({x:1,y:1},{x:0,y:0}),2:draft({x:0,y:0}),3:draft({x:.5,y:.5},{x:.5,y:.5}),4:draft({x:.25,y:.25},{x:.75,y:.75})};
 const orientations={1:'reference',2:'reference',3:'reference',4:'reference'};
 const result=mappedEventOverview(events.slice(0,3),drafts,orientations);
 assert.equal(result.mapped.length,3);assert.equal(result.vectors.length,0);
 assert.equal(result.cells.find(c=>c.column===5&&c.row===3).count,1);
 assert.equal(result.cells.find(c=>c.column===0&&c.row===0).count,1);
 assert.equal(result.cells.reduce((n,c)=>n+c.count,0),3);
 assert.deepEqual(mappedEventOverview([events[3],events[3]],drafts,orientations).vectors.map(e=>e.id),[4]);
 const empty=mappedEventOverview([],drafts,orientations);
 assert.equal(empty.total,0);assert.equal(empty.maximum,0);assert.equal(empty.cells.length,24);
});
