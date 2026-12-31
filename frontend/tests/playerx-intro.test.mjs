import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import { REQUEST } from '../src/lib/playerx/access.ts';
import { claimIntro, INTRO_SRC, playIntro } from '../src/lib/playerx/intro.ts';

function fixture(level = 1) {
  const store = new Map(), timers = new Map();
  const motion = Object.assign(new EventTarget(), { matches: false });
  const host = Object.assign(new EventTarget(), {
    sessionStorage: { getItem: key => store.get(key), setItem: (key, value) => store.set(key, value) },
    document: Object.assign(new EventTarget(), { hidden: false }),
    location: { search: '', hash: '' },
    navigator: { connection: { saveData: false } },
    performance: { getEntriesByType: () => [{ type: 'navigate' }] },
    matchMedia: query => query.includes('motion') ? motion : { matches: false },
    setTimeout: (callback, ms) => { timers.set(ms, callback); return ms; },
    clearTimeout: id => timers.delete(id)
  });
  const log = [];
  const video = Object.assign(new EventTarget(), {
    play: async () => { log.push([video.src, video.muted, video.volume]); },
    pause: () => { log.push('pause'); video.dispatchEvent(new Event('pause')); },
    removeAttribute: name => delete video[name],
    load: () => log.push('release')
  });
  // Any attempt to set a gain or toggle mute, even back to its original
  // value, would override the native media element's audio settings.
  Object.defineProperties(video, {
    muted: { get: () => false, set: value => log.push(['mute write', value]) },
    volume: { get: () => level, set: value => log.push(['level write', value]) }
  });
  return { host, motion, timers, video, log, start: () => playIntro(host, video, () => log.push('finish')) };
}

test('use the uploaded MP4 unchanged with an explicit path through the school proxy', () => {
  const video = readFileSync(new URL('../static' + INTRO_SRC, import.meta.url));
  assert.equal(createHash('sha256').update(video).digest('hex'),
    '7c9a9fc5e5fcc57b11661288c4535b8d735c1941ae4f4a88b849a730ffd0e4e8');
  assert.ok(video.indexOf('moov') > 0 && video.indexOf('moov') < video.indexOf('mdat'));
  const config = readFileSync(new URL('../../deploy/playerx/school.caddy', import.meta.url), 'utf8');
  assert.ok(config.match(/^\s*@school path (.+)$/m)[1].split(/\s+/).includes(INTRO_SRC));
});

test('only an ordinary first visit in this tab can start the intro', () => {
  const { host } = fixture();
  assert.equal(claimIntro(host, false), true);
  assert.equal(claimIntro(host, false), false);
  const restored = fixture().host;
  assert.equal(claimIntro(restored, true), false);
  assert.equal(claimIntro(restored, false), false);
  for (const change of [
    w => w.sessionStorage.setItem(REQUEST, 'pending'),
    w => w.document.hidden = true,
    w => w.location.search = '?from=app',
    w => w.location.hash = '#continue',
    w => w.navigator.connection.saveData = true,
    w => w.performance.getEntriesByType = () => [{ type: 'back_forward' }],
    w => w.performance.getEntriesByType = () => [{ type: 'reload' }],
    w => w.matchMedia = query => ({ matches: query.includes('motion') }),
    w => w.matchMedia = query => ({ matches: query.includes('reduced-data') }),
    w => w.sessionStorage.getItem = () => { throw Error('unavailable'); }
  ]) {
    const w = fixture().host;
    change(w);
    assert.equal(claimIntro(w, false), false, String(change));
  }
});

test('start with audio enabled and leave the existing media level alone', () => {
  for (const level of [0, 0.18, 1]) {
    const { start, log } = fixture(level);
    start().finish();
    assert.deepEqual(log, [[INTRO_SRC, false, level], 'pause', 'release', 'finish']);
  }
});

test('release once on finish or skip and never replay on resume', () => {
  for (const reason of ['ended', 'error', 'pause', 'skip', 'Escape', 'hide', 'pagehide', 'reduce', 'deadline']) {
    const { host, motion, timers, video, log, start } = fixture();
    const control = start();
    video.dispatchEvent(new Event('playing'));
    assert.deepEqual([...timers.keys()], [6000]);
    if (reason === 'skip') control.finish();
    else if (reason === 'Escape') host.dispatchEvent(Object.assign(new Event('keydown'), { key: 'Escape' }));
    else if (reason === 'hide') {
      host.document.hidden = true;
      host.document.dispatchEvent(new Event('visibilitychange'));
    } else if (reason === 'pagehide') host.dispatchEvent(new Event('pagehide'));
    else if (reason === 'reduce') motion.dispatchEvent(new Event('change'));
    else if (reason === 'deadline') timers.get(6000)();
    else video.dispatchEvent(new Event(reason));
    host.dispatchEvent(new Event('pageshow'));
    video.dispatchEvent(new Event('ended'));
    control.dispose();
    assert.equal(timers.size, 0);
    assert.equal(video.src, undefined);
    assert.deepEqual(log, [[INTRO_SRC, false, 1], 'pause', 'release', 'finish'], reason);
  }
});

test('autoplay rejection enters the school immediately with no silent retry', async () => {
  const blocked = fixture();
  let attempts = 0;
  blocked.video.play = () => {
    attempts++;
    return Promise.reject(new DOMException('autoplay blocked', 'NotAllowedError'));
  };
  blocked.start();
  await Promise.resolve();
  assert.equal(attempts, 1);
  assert.equal(blocked.timers.size, 0);
  assert.deepEqual(blocked.log, ['pause', 'release', 'finish']);
});

test('slow startups fall through and disposal ignores late rejections', async () => {
  const slow = fixture();
  slow.start();
  slow.timers.get(1800)();
  assert.equal(slow.log.at(-1), 'finish');
  const lost = fixture();
  lost.video.play = () => Promise.reject(Error('unmounted'));
  lost.start().dispose();
  await Promise.resolve();
  assert.deepEqual(lost.log, ['pause', 'release']);
  assert.equal(lost.timers.size, 0);
});
