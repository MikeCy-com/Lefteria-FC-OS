import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {resolveVisualAuditScope,assertDrillGraphicsCoverage} from '../scripts/ui-visual-audit-scope.mjs';

const gate = readFileSync(new URL('../scripts/drill-graphics-browser-check.mjs',import.meta.url),'utf8');
// Read the actual frozen gate's completion labels, independently of the validator.
const groups = [...gate.matchAll(/cases\.push\('([^']+)'\)/g)].map(match=>match[1]);
const passed = () => ['desktop','phone'].map(viewport=>({viewport,status:'passed',cases:[...groups]}));

test('default and explicit all retain both suites and the original report',()=>{
  const expected={scope:'all',runRoutes:true,runDrillGraphics:true,reportFile:'results.json'};
  assert.deepEqual(resolveVisualAuditScope(),expected);
  assert.deepEqual(resolveVisualAuditScope([]),expected);
  assert.deepEqual(resolveVisualAuditScope(['--scope=all']),expected);
});

test('positive scopes select only their assigned suite and keep reports separate',()=>{
  assert.deepEqual(resolveVisualAuditScope(['--scope=routes']),
    {scope:'routes',runRoutes:true,runDrillGraphics:false,reportFile:'results.json'});
  assert.deepEqual(resolveVisualAuditScope(['--scope=drill-graphics']),
    {scope:'drill-graphics',runRoutes:false,runDrillGraphics:true,reportFile:'drill-graphics-results.json'});
});

test('duplicates, unknown options and malformed scope arguments fail closed',()=>{
  for(const args of [
    ['--scope=routes','--scope=routes'],['--scope=all','--scope=drill-graphics'],
    ['--scope','routes'],['--scope='],['--scope=unknown'],['--scope=ALL'],
    ['--scope=routes '],[' --scope=routes'],['--scope=routes\n'],['--scope=routes=all'],
    ['--skip-drill-graphics'],['--scope=routes','--help'],[''],[null],null,{},'--scope=all'
  ]) assert.throws(()=>resolveVisualAuditScope(args),undefined,JSON.stringify(args));
});

test('strict scope validation happens before artifact creation and server bootstrap',()=>{
  const runner=readFileSync(new URL('../scripts/ui-visual-audit.mjs',import.meta.url),'utf8');
  const validation=runner.indexOf('resolveVisualAuditScope(process.argv.slice(2))');
  assert.ok(validation>=0);
  assert.ok(validation<runner.indexOf('await mkdtemp('));
  assert.ok(validation<runner.indexOf('server = spawn('));
});

test('positive coverage requires the real gate’s nine groups on both viewports',()=>{
  assert.equal(groups.length,9);
  const records=passed(),before=structuredClone(records);
  assert.deepEqual(assertDrillGraphicsCoverage(records),
    {viewports:['desktop','phone'],groupsPerViewport:9,passedGroups:18});
  assert.deepEqual(records,before,'coverage validation must not rewrite evidence');
  assert.deepEqual(assertDrillGraphicsCoverage(records.reverse().map(record=>({...record,cases:[...record.cases].reverse()}))),
    {viewports:['desktop','phone'],groupsPerViewport:9,passedGroups:18});
});

test('missing, duplicate, extra and unsuccessful viewport records cannot pass',()=>{
  for(const records of [undefined,null,{},[],[passed()[0]],[passed()[1]],
    [passed()[0],passed()[0]],[...passed(),passed()[0]],
    [{...passed()[0],viewport:'tablet'},passed()[1]],
    [null,passed()[1]],
    ...['failed','skipped','',undefined].map(status=>[{...passed()[0],status},passed()[1]])
  ]) assert.throws(()=>assertDrillGraphicsCoverage(records));
});

test('partial, duplicate or invented groups fail even when each record says passed',()=>{
  const malformed=[undefined,null,[],groups.slice(1),[...groups,'extra'],
    [...groups.slice(0,8),groups[0]],[...groups.slice(0,8),'invented group']];
  for(const cases of malformed) for(const index of [0,1]){
    const records=passed();records[index].cases=cases;
    assert.throws(()=>assertDrillGraphicsCoverage(records));
  }
});
