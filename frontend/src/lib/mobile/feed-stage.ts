// Measure the actual space between the app header and bottom navigation.
// Only the visible index belongs to the stage. Its content and requests stay with the caller.
export function feedStage(node: HTMLElement, enabled: boolean) {
  let frame = 0;
  let height = 0;
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');
  function measure() {
    frame = 0;
    if (!enabled) return;
    const nav = document.querySelector<HTMLElement>('[data-testid="bottom-nav"]')?.getBoundingClientRect();
    const screen = window.visualViewport;
    const bottom = screen ? screen.height + screen.offsetTop : innerHeight;
    const available = nav && nav.top > 0 && nav.width >= innerWidth * .65 ? Math.min(nav.top,bottom) : bottom;
    const next = Math.max(280, Math.floor(available - Math.max(0,node.getBoundingClientRect().top) - 8));
    if (height === next) return;
    height = next;
    node.style.setProperty('--slide-height', height+'px');
  }
  function queue() {
    if (enabled && !frame) frame = requestAnimationFrame(measure);
  }
  function keyboard(event: KeyboardEvent) {
    if (!enabled || event.target !== node || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
    if (!['ArrowDown','ArrowUp','PageDown','PageUp'].includes(event.key)) return;
    const down = event.key.endsWith('Down');
    const cards = Array.from(node.querySelectorAll<HTMLElement>('[data-feed-item]'));
    const top = node.getBoundingClientRect().top;
    const target = (down ? cards : cards.reverse()).find(card =>
      card.offsetHeight > 0 && (card.getBoundingClientRect().top - top) * (down ? 1 : -1) > 4);
    if (!target) return;
    event.preventDefault();
    node.scrollBy({top:target.getBoundingClientRect().top-top, behavior:reduced.matches?'auto':'smooth'});
  }
  const observer = new ResizeObserver(queue);
  if (node.parentElement) observer.observe(node.parentElement);
  window.addEventListener('resize',queue);
  window.visualViewport?.addEventListener('resize',queue);
  node.addEventListener('keydown',keyboard);
  queue();
  return {
    update(active:boolean) {
      enabled = active;
      if (!active) { height=0; node.style.removeProperty('--slide-height'); }
      else queue();
    },
    destroy() {
      cancelAnimationFrame(frame);
      observer.disconnect();
      window.removeEventListener('resize',queue);
      window.visualViewport?.removeEventListener('resize',queue);
      node.removeEventListener('keydown',keyboard);
    }
  };
}
