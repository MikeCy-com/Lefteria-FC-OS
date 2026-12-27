import {followPublications} from './public/publication-updates';

export function readingInterrupted() {
  return !!document.querySelector('dialog[open], [role="dialog"][aria-modal="true"], [data-pause-refresh="true"], input:focus, textarea:focus, select:focus, [contenteditable="true"]:focus')
    || Array.from(document.querySelectorAll('video,audio')).some(media => media instanceof HTMLMediaElement && !media.paused && !media.ended);
}

// Listen only while the owning screen is mounted. A focus/online burst
// produces one read. A suspended request can never supply the next view.
export function watchActiveView(read: (signal: AbortSignal) => Promise<unknown>, publicUpdates=false) {
  let active: AbortController | undefined;
  let last = -Infinity;
  function cancel() {
    active?.abort();
    active = undefined;
    last = -Infinity;
  }
  async function resume() {
    if (document.hidden || !navigator.onLine || active || performance.now() - last < 2500 || readingInterrupted()) return;
    const pending = active = new AbortController();
    last = performance.now();
    try { await read(pending.signal); }
    finally { if (active === pending) active = undefined; }
  }
  function visible() { if (document.hidden) cancel(); else void resume(); }
  function restored(event: PageTransitionEvent) { if (event.persisted) void resume(); }
  const stopUpdates=publicUpdates?followPublications(()=>{last=-Infinity;void resume();}):undefined;
  const timer = window.setInterval(resume, 60_000);
  document.addEventListener('visibilitychange', visible);
  window.addEventListener('focus', resume);
  window.addEventListener('online', resume);
  window.addEventListener('offline', cancel);
  window.addEventListener('pagehide', cancel);
  window.addEventListener('pageshow', restored);
  return () => {
    cancel();
    stopUpdates?.();
    window.clearInterval(timer);
    document.removeEventListener('visibilitychange', visible);
    window.removeEventListener('focus', resume);
    window.removeEventListener('online', resume);
    window.removeEventListener('offline', cancel);
    window.removeEventListener('pagehide', cancel);
    window.removeEventListener('pageshow', restored);
  };
}
