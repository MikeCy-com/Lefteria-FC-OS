// Register only on read-only public routes. Keep filters, focus and selected
// cards in place. SvelteKit reruns the loaders that declared this dependency.
export function refreshFootball() {
  let stopped = false;
  let busy = false;
  let last = -Infinity;
  async function refresh() {
    if (stopped || busy || document.hidden || !navigator.onLine || performance.now() - last < 2500) return;
    busy = true;
    last = performance.now();
    try {
      const { invalidate } = await import('$app/navigation');
      if (!stopped) await invalidate('public:football');
    } catch {
      // The next focus, reconnect or interval will retry a failed navigation.
    } finally { busy = false; }
  }
  const timer = window.setInterval(refresh, 60_000);
  document.addEventListener('visibilitychange', refresh);
  window.addEventListener('focus', refresh);
  window.addEventListener('online', refresh);
  return () => {
    stopped = true;
    window.clearInterval(timer);
    document.removeEventListener('visibilitychange', refresh);
    window.removeEventListener('focus', refresh);
    window.removeEventListener('online', refresh);
  };
}
