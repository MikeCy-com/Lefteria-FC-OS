<script lang="ts">
  import {onDestroy} from 'svelte';

  type Track = 'parent' | 'player';
  type AgeRecord = {
    status: 'not_reviewed' | 'reviewed' | 'revoked';
    identity_id: string;
    display_name: string | null;
    track: Track | null;
    case_reference: string | null;
  };
  const uuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
  const validId = (value: unknown): value is string =>
    typeof value === 'string' && uuid.test(value) && value !== '00000000-0000-0000-0000-000000000000';

  let phone = $state(''), record = $state<AgeRecord | null>(null);
  let track = $state<Track>('player'), birthDate = $state(''), caseReference = $state('');
  let attested = $state(false), busy = $state(false), error = $state(''), notice = $state('');
  let generation = 0;
  const phoneValid = $derived(/^[1-9][0-9]{7,14}$/.test(phone.trim()));
  const canVerify = $derived(record && record.status !== 'reviewed' && birthDate &&
    validId(caseReference.trim()) && attested && !busy);

  function clearProof() {
    birthDate = ''; caseReference = ''; attested = false;
  }
  function reset() {
    generation++; record = null; error = ''; notice = ''; clearProof();
  }
  onDestroy(reset);

  async function request(body: Record<string, unknown>) {
    const response = await fetch('/api/admin/hub/fan-subscription-age', {
      method: 'POST', credentials: 'same-origin', cache: 'no-store',
      headers: {'Content-Type': 'application/json', 'X-Lefteria-Admin': '1'},
      body: JSON.stringify(body)
    });
    if (!response.ok) {
      if (response.status === 400 || response.status === 422)
        throw new Error('Τα στοιχεία ηλικίας ή φακέλου δεν πληρούν τις προϋποθέσεις της διαδρομής.');
      if (response.status === 409)
        throw new Error('Ο φάκελος ή η πολιτική έχει αλλάξει. Αναζητήστε ξανά τον λογαριασμό.');
      throw new Error('Δεν επιβεβαιώθηκε η πρόσβαση στον φάκελο ή η διαθεσιμότητα του ελέγχου.');
    }
    const data: unknown = await response.json();
    if (!data || typeof data !== 'object' || !('status' in data)) throw new Error('Μη έγκυρη απάντηση ελέγχου ηλικίας.');
    return data as Record<string, unknown>;
  }
  async function readRecord(id: number) {
    const data = await request({operation: 'read', phone: phone.trim()});
    if (id !== generation) return;
    if (data.status === 'not_found') {
      notice = 'Δεν βρέθηκε ενεργός λογαριασμός φιλάθλου με αυτό το τηλέφωνο.'; return;
    }
    if (!validId(data.identity_id) || (data.display_name !== null && typeof data.display_name !== 'string') ||
        !['not_reviewed','reviewed','revoked'].includes(String(data.status)) ||
        (data.track !== null && data.track !== 'parent' && data.track !== 'player') ||
        (data.case_reference !== null && !validId(data.case_reference)) ||
        (data.status === 'reviewed' && (!data.track || !data.case_reference)))
      throw new Error('Δεν επιβεβαιώθηκαν τα στοιχεία του λογαριασμού.');
    record = data as AgeRecord;
  }
  async function lookup() {
    if (busy || !phoneValid) return;
    reset();
    const id = generation; busy = true;
    try { await readRecord(id); }
    catch (e) { if (id === generation) error = e instanceof Error ? e.message : 'Αποτυχία αναζήτησης.'; }
    finally { if (id === generation) busy = false; }
  }
  async function save(revoke = false) {
    if (!record || busy || (revoke ? record.status !== 'reviewed' : !canVerify)) return;
    if (revoke && !window.confirm('Να ανακληθεί η επαλήθευση ηλικίας αυτού του φιλάθλου;')) return;
    const id = ++generation;
    const payload = revoke ? {operation: 'revoke', case_reference: record.case_reference} : {
      operation: track === 'player' ? 'verify_player' : 'verify_parent',
      case_reference: caseReference.trim(), birth_date: birthDate, attested: true
    };
    busy = true; error = ''; notice = '';
    try {
      const data = await request({...payload, identity_id: record.identity_id, phone: phone.trim()});
      if (id !== generation) return;
      if (data.status !== (revoke ? 'revoked' : 'reviewed')) throw new Error('Η μεταβολή του φακέλου δεν επιβεβαιώθηκε.');
      clearProof(); record = null;
      await readRecord(id);
      if (id === generation) notice = revoke ? 'Η επαλήθευση ηλικίας ανακλήθηκε.' : 'Η ηλικία επαληθεύτηκε για την επιλεγμένη συνδρομή.';
    } catch (e) {
      if (id === generation) { record = null; clearProof(); error = e instanceof Error ? e.message : 'Αποτυχία επαλήθευσης.'; }
    } finally { if (id === generation) busy = false; }
  }
</script>

<section aria-labelledby="fan-age-heading" data-testid="fan-subscription-age-review">
  <h3 id="fan-age-heading">Ηλικία συνδρομητή εκπαιδευτικού Hub</h3>
  <form onsubmit={event=>{event.preventDefault();void lookup();}}>
    <fieldset disabled={busy}>
      <legend>Αναζήτηση φιλάθλου</legend>
      <label>Τηλέφωνο με κωδικό χώρας, χωρίς +
        <input bind:value={phone} oninput={reset} inputmode="tel" autocomplete="off" maxlength="15" required/>
      </label>
      <button disabled={!phoneValid}>Εύρεση φιλάθλου</button>
    </fieldset>
  </form>
  {#if record}
    <p>Λογαριασμός <strong>{record.display_name || phone}</strong></p>
    {#if record.status === 'reviewed'}
      <p>Επαληθευμένη συνδρομή {record.track === 'player' ? 'παίκτη' : 'γονέα'} · Φάκελος {record.case_reference}</p>
      <button type="button" disabled={busy} onclick={()=>void save(true)}>Ανάκληση επαλήθευσης ηλικίας</button>
    {:else}
      {#if record.status === 'revoked'}<p>Η προηγούμενη επαλήθευση έχει ανακληθεί.</p>{/if}
      <form onsubmit={event=>{event.preventDefault();void save();}}>
        <fieldset disabled={busy}>
          <legend>Επαλήθευση ηλικίας</legend>
          <label>Διαδρομή
            <select bind:value={track} onchange={()=>attested=false}>
              <option value="player">Παίκτης · 6 έως και 18 ετών</option>
              <option value="parent">Γονέας · από 19 ετών</option>
            </select>
          </label>
          <label>Ημερομηνία γέννησης στο ελεγμένο έγγραφο
            <input type="date" bind:value={birthDate} oninput={()=>attested=false} autocomplete="off" required/>
          </label>
          <label>Αναφορά ελεγμένου φακέλου (UUID)
            <input bind:value={caseReference} oninput={()=>attested=false} maxlength="36" autocomplete="off" required/>
          </label>
          <label class="attest"><input type="checkbox" bind:checked={attested}/>
            {track === 'player'
              ? 'Επαλήθευσα την ημερομηνία γέννησης του συγκεκριμένου φιλάθλου και, για ανήλικο, την εξουσιοδότηση του κηδεμόνα.'
              : 'Επαλήθευσα την ημερομηνία γέννησης του ίδιου του συνδρομητή από το πρωτότυπο έγγραφο.'}
          </label>
          <button disabled={!canVerify}>Καταχώριση επαλήθευσης ηλικίας</button>
        </fieldset>
      </form>
    {/if}
  {/if}
  {#if notice}<p role="status">{notice}</p>{/if}
  {#if error}<p role="alert">{error}</p>{/if}
</section>
<style>
  section{margin-block:16px;padding:14px;border:1px solid var(--admin-border);min-width:0}
  h3{margin-top:0}p{overflow-wrap:anywhere}fieldset{display:flex;flex-wrap:wrap;align-items:flex-end;gap:12px;border:0;padding:8px 0;min-width:0}
  legend{font-weight:700}label{display:grid;gap:6px;min-width:0}button,input,select{font:inherit;min-height:44px;max-width:100%;padding:8px}
  .attest{display:flex;align-items:center;gap:8px;flex-basis:100%}.attest input{flex-shrink:0}
</style>
