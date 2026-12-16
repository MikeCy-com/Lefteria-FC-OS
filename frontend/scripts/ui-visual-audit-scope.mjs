import assert from 'node:assert/strict';

/** Positive suite selection. A bare invocation retains the complete audit. */
export function resolveVisualAuditScope(args = []) {
  assert.ok(Array.isArray(args) && args.every(value => typeof value === 'string'),
    'Visual audit arguments must be strings.');
  assert.ok(args.length <= 1, 'Choose at most one --scope=all|routes|drill-graphics argument.');
  const argument = args[0] ?? '--scope=all';
  const match = /^--scope=(all|routes|drill-graphics)$/.exec(argument);
  assert.ok(match, 'Expected --scope=all, --scope=routes or --scope=drill-graphics.');
  const scope = match[1];
  return Object.freeze({
    scope,
    runRoutes: scope !== 'drill-graphics',
    runDrillGraphics: scope !== 'routes',
    reportFile: scope === 'drill-graphics' ? 'drill-graphics-results.json' : 'results.json'
  });
}

const drillGroups = Object.freeze([
  'Default shared 3D player and focus',
  'Native tap, drag, cancel and keyboard positioning',
  'All seven kinds, direct player selection, distinct keeper and fit/focus',
  '16 objects, repeated pool reuse and settled idle',
  'Playback, pause and edit guards preserve frames',
  'Exact v1 save/reopen, saving lock and readonly no-write preview',
  'Context-loss recovery preserves unsaved draft',
  'Camera reopen teardown, paused/hidden/idle bounded draw loops',
  'Read-only manager can inspect shared 3D without edit controls or writes'
]);

/** An empty failure list alone cannot certify that either viewport ran. */
export function assertDrillGraphicsCoverage(records) {
  assert.ok(Array.isArray(records), 'Drill graphics must provide viewport evidence.');
  assert.equal(records.length, 2, 'Drill graphics must pass desktop and phone.');
  const viewports = ['desktop', 'phone'];
  assert.deepEqual(records.map(record => record?.viewport).sort(), viewports,
    'Drill graphics evidence must contain one desktop and one phone record.');
  for (const viewport of viewports) {
    const record = records.find(result => result.viewport === viewport);
    assert.equal(record.status, 'passed', `Drill graphics ${viewport} did not pass.`);
    assert.ok(Array.isArray(record.cases), `Drill graphics ${viewport} is missing groups.`);
    assert.equal(record.cases.length, drillGroups.length, `Drill graphics ${viewport} must finish all nine groups.`);
    assert.equal(new Set(record.cases).size, drillGroups.length, `Drill graphics ${viewport} groups must be distinct.`);
    assert.deepEqual([...record.cases].sort(), [...drillGroups].sort(),
      `Drill graphics ${viewport} is missing required acceptance groups.`);
  }
  return { viewports, groupsPerViewport: drillGroups.length, passedGroups: viewports.length * drillGroups.length };
}
