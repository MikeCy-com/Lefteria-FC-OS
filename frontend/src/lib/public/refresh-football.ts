import { followPublications } from './publication-updates';
import { readingInterrupted } from '../active-view';

// Register only on read-only public routes. Keep filters, focus and selected
// cards in place. SvelteKit reruns the loaders that declared this dependency.
export type PublicRefreshState = 'ready'|'suspended'|'offline'|'loading'|'failed';
type HomeObserver = {
  readId: () => string | undefined;
  change: (state:PublicRefreshState, immediate?:boolean) => void;
};

// Keep the subscription at route level even when a section is empty, hidden
// or temporarily unavailable. The home page has its own consent lifecycle.
export function isPublicReadRoute(path: string) {
  return /^\/(?:(?:news|events|seasons|sponsors|partners)(?:\/[^/]+)?|(?:pages|match|player|staff)\/[^/]+|about|shop|team(?:\/standings)?|academy(?:\/(?!registration(?:\/|$))[^/]+(?:\/[^/]+)?)?)\/?$/.test(path);
}

export function publicReadTab(tab: string) {
  return ['news','matches','fixtures','standings','team','shop','academy','events','about'].includes(tab);
}

export function watchPublicFootball(observer?: HomeObserver) {
  let stopped = false;
  let busy = false;
  let queued = false;
  let suspended = false;
  let generation = 0;
  let last = -Infinity;

  function suspend(immediate = true) {
    generation++;
    queued = false;
    suspended = true;
    observer?.change(navigator.onLine ? 'suspended' : 'offline', immediate);
  }

  async function refresh(force = false) {
    if (stopped || document.hidden || !navigator.onLine) return;
    // Never delay the consent-sensitive home observer.
    if (!observer && readingInterrupted()) return;
    if (busy) {
      // A request sent before the tab was hidden cannot restore published
      // names. Queue one new read once the older invalidation has finished.
      if (force) queued = true;
      return;
    }
    if (!force && performance.now() - last < 2500) return;
    busy = true;
    last = performance.now();
    const started = generation;
    const previous = observer?.readId();
    if (force) observer?.change('loading');
    const current = () => !stopped && started === generation && !document.hidden && navigator.onLine;
    try {
      const { invalidate } = await import('$app/navigation');
      if (!current()) return;
      await invalidate('public:football');
      if (current() && observer) {
        const next = observer.readId();
        observer.change(next && next !== previous ? 'ready' : 'failed');
      }
    } catch {
      if (current()) observer?.change('failed');
    } finally {
      busy = false;
      if (queued && !stopped) {
        queued = false;
        void refresh(true);
      }
    }
  }

  function retry() {
    if (!navigator.onLine || document.hidden) { suspend(); return; }
    generation++;
    suspended = false;
    observer?.change('loading');
    void refresh(true);
  }
  function resume() {
    if (document.hidden || !navigator.onLine) return;
    if (suspended) retry();
    else void refresh();
  }
  function visibility() {
    if (document.hidden) suspend();
    else resume();
  }
  function hide() { suspend(); }
  function show(event: PageTransitionEvent) {
    if (event.persisted || suspended) resume();
  }
  if (document.hidden || !navigator.onLine) suspend(false);
  const stopUpdates=followPublications(()=>void refresh(true));
  const timer = window.setInterval(resume, 60_000);
  document.addEventListener('visibilitychange', visibility);
  window.addEventListener('pagehide', hide);
  window.addEventListener('pageshow', show);
  window.addEventListener('offline', hide);
  window.addEventListener('online', resume);
  window.addEventListener('focus', resume);
  function stop() {
    stopped = true;
    stopUpdates();
    window.clearInterval(timer);
    document.removeEventListener('visibilitychange', visibility);
    window.removeEventListener('pagehide', hide);
    window.removeEventListener('pageshow', show);
    window.removeEventListener('offline', hide);
    window.removeEventListener('online', resume);
    window.removeEventListener('focus', resume);
  }
  return { retry, stop };
}

export function refreshFootball() {
  return watchPublicFootball().stop;
}
