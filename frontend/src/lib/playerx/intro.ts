import { REQUEST } from './access.ts';

export const INTRO_SRC = '/playerx/intro.mp4';
const SEEN = 'playerx.intro.v1';

// Decide before mounting a media element. A skipped launch also counts, so
// returning from the club or signing out cannot unexpectedly start the film.
export function claimIntro(host: Window, restoring: boolean): boolean {
  try {
    const storage = host.sessionStorage;
    if (storage.getItem(SEEN)) return false;
    storage.setItem(SEEN, '1');
    const navigation = host.performance.getEntriesByType('navigation')[0] as PerformanceNavigationTiming | undefined;
    const network = (host.navigator as Navigator & { connection?: { saveData?: boolean } }).connection;
    return !restoring && !storage.getItem(REQUEST) && !host.document.hidden &&
      !host.location.search && !host.location.hash && !network?.saveData &&
      (!navigation || navigation.type === 'navigate') &&
      !host.matchMedia('(prefers-reduced-motion: reduce)').matches &&
      !host.matchMedia('(prefers-reduced-data: reduce)').matches;
  } catch {
    // Private storage or media preferences unavailable. Use the normal entry.
    return false;
  }
}

export function playIntro(host: Window, video: HTMLVideoElement, onfinish: () => void) {
  const events = new AbortController();
  const options = { signal: events.signal };
  const startup = host.setTimeout(finish, 1800);
  const deadline = host.setTimeout(finish, 6000);

  function dispose() {
    if (events.signal.aborted) return;
    events.abort();
    host.clearTimeout(startup);
    host.clearTimeout(deadline);
    video.pause();
    video.removeAttribute('src');
    video.load();
  }

  function finish() {
    if (events.signal.aborted) return;
    dispose();
    onfinish();
  }

  try {
    const motion = host.matchMedia('(prefers-reduced-motion: reduce)');
    motion.addEventListener('change', finish, options);
    host.addEventListener('pagehide', finish, options);
    host.addEventListener('keydown', event => { if (event.key === 'Escape') finish(); }, options);
    host.document.addEventListener('visibilitychange', () => { if (host.document.hidden) finish(); }, options);
    for (const name of ['ended', 'error', 'pause']) video.addEventListener(name, finish, options);
    video.addEventListener('playing', () => host.clearTimeout(startup), options);

    if (motion.matches || host.document.hidden) {
      finish();
    } else {
      // Use the device's media level. If audible autoplay is denied, enter
      // the school immediately without retrying or changing audio settings.
      video.src = INTRO_SRC;
      void video.play().catch(finish);
    }
  } catch {
    finish();
  }
  return { finish, dispose };
}
