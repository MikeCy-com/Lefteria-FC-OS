<script lang="ts">
  import { untrack } from 'svelte';
  import type { MobileAuthController } from '../controller.ts';
  import type { CoachTrainingAttendance } from '../coach-training-attendance.ts';

  let { controller, identityId, month }: {
    controller: MobileAuthController;
    identityId: string;
    month: string;
  } = $props();

  type Session = NonNullable<ReturnType<MobileAuthController['coachTrainingAttendanceSession']>>;
  let session: Session | null = null;
  let pending: AbortController | null = null;
  let status = $state<'loading' | 'ready' | 'denied' | 'error'>('loading');
  let summary = $state.raw<CoachTrainingAttendance | null>(null);

  function clear() {
    pending?.abort();
    pending = null;
    summary = null;
    session = null;
    status = 'denied';
  }

  async function read(active: Session) {
    if (session !== active || !active.isCurrent()) return;
    pending?.abort();
    const request = new AbortController();
    pending = request;
    status = 'loading';
    summary = null;
    try {
      const result = await active.read(request.signal);
      if (request.signal.aborted || session !== active || !active.isCurrent()) return;
      summary = result;
      status = result ? 'ready' : 'denied';
    } catch {
      if (!request.signal.aborted && session === active && active.isCurrent()) status = 'error';
    }
  }

  function watch(source: MobileAuthController, id: string, period: string) {
    let watching = true;
    let scheduled = false;
    const unsubscribe = source.subscribe(() => {
      if (session && !session.isCurrent()) clear();
      if (session || scheduled) return;
      scheduled = true;
      // Logout and role revocation clear several stores before publishing their final identity.
      // Clear private data synchronously, then consider a new session after those updates finish.
      queueMicrotask(() => {
        scheduled = false;
        if (!watching || session) return;
        session = source.coachTrainingAttendanceSession(id, period);
        if (session) void read(session);
      });
    });
    return () => { watching = false; unsubscribe(); clear(); };
  }

  $effect(() => {
    const source = controller, id = identityId, period = month;
    return untrack(() => watch(source, id, period));
  });
</script>

<section class="training-attendance" data-testid="coach-training-attendance" aria-labelledby="coach-attendance-heading"
  aria-busy={status === 'loading'}>
  <h2 id="coach-attendance-heading">Παρουσίες προπονήσεων</h2>
  {#if status === 'loading'}
    <p role="status">Φόρτωση παρουσιών…</p>
  {:else if status === 'error'}
    <p role="alert">Δεν ήταν δυνατή η φόρτωση των παρουσιών.</p>
    <button type="button" data-testid="coach-training-attendance-retry" onclick={() => session && void read(session)}>Δοκιμή ξανά</button>
  {:else if status === 'denied'}
    <p>Δεν έχεις πρόσβαση στις παρουσίες προπονήσεων της Ακαδημίας.</p>
  {:else if summary?.percentage === null}
    <p>Δεν έχουν καταχωριστεί παρουσίες για τις προπονήσεις του μήνα.</p>
  {:else if summary}
    <dl data-testid="coach-training-attendance-summary">
      <div><dt>Προπονήσεις με καταγραφή</dt><dd>{summary.sessions}</dd></div>
      <div><dt>Παρουσίες</dt><dd>{summary.present}</dd></div>
      <div><dt>Συμμετοχή</dt><dd>{summary.percentage}%</dd></div>
    </dl>
    <p>Απουσίες: <strong>{summary.absent}</strong></p>
  {/if}
</section>

<style>
  .training-attendance { display:grid; min-width:0; gap:10px; }
  h2,p,dl,dd { margin:0; }
  h2 { font:700 18px/1.2 var(--lf-heading); }
  p,dt { color:var(--lf-muted); }
  dl { display:grid; grid-template-columns:repeat(3,minmax(0,1fr)); gap:8px; }
  dl div { display:flex; flex-direction:column-reverse; justify-content:flex-end; gap:4px; padding:10px;
    border:1px solid var(--lf-line); border-radius:8px; background:#111; }
  dt { font-size:13px; line-height:1.3; overflow-wrap:anywhere; }
  dd { font:700 22px/1.1 var(--lf-heading); font-variant-numeric:tabular-nums; }
  button { justify-self:start; min-height:44px; padding:5px 12px; border:1px solid var(--lf-line);
    border-radius:8px; background:#111; color:var(--lf-text); cursor:pointer; }
</style>
