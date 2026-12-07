import assert from 'node:assert/strict';
import test from 'node:test';
import {planGrassrootsRotation} from '../src/lib/mobile/match-timing.ts';
import {displayedClockSeconds, validRotationClock} from '../src/lib/mobile/rotation-clock.ts';

const players = [...'abcdef'].map((id, number) => ({id, name: id.toUpperCase(), number}));
function fixture() {
  return {status: 'running', version: 3, confirmed_step: 0, elapsed_seconds: 9, duration_seconds: 60,
    server_time: '2026-12-07T12:00:00Z', players, periods: planGrassrootsRotation(1, 5, players.map(p => p.id)).periods};
}

test('the coach clock follows elapsed playing time across pause, suspend and full time', () => {
  const clock = fixture();
  assert.equal(validRotationClock(clock), true);
  assert.equal(displayedClockSeconds(clock, 4000, 4999), 9);
  assert.equal(displayedClockSeconds(clock, 4000, 5000), 10);
  assert.equal(displayedClockSeconds(clock, 4000, 3000), 9);
  assert.equal(displayedClockSeconds(clock, 4000, 90000), 60);
  assert.equal(displayedClockSeconds({...clock, status: 'paused'}, 4000, 15000), 9);
  assert.equal(displayedClockSeconds({...clock, status: 'finished'}, 4000, 15000), 9);
});

test('every visible rotation agrees with the previous lineup and the confirmed roster', () => {
  for (const corrupt of [
    c => c.periods[1].enter.push('unknown-player'),
    c => {c.periods[1].leave = [];},
    c => {c.periods[1].start_seconds++;},
    c => {c.periods.at(-1).end_seconds--;},
    c => {c.confirmed_step = c.periods.length;},
    c => {c.periods[1].on_field[0] = c.periods[1].on_field[1];}
  ]) {
    const clock = fixture();
    corrupt(clock);
    assert.equal(validRotationClock(clock), false);
  }
});
