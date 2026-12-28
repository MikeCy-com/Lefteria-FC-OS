<script lang="ts">
  import { onMount } from 'svelte';
  import { createApiClient } from '../api/client';
  import type { AdminAuthController } from './controller';
  import { canOperateFootVers } from './permissions';
  import { readVerification, verificationChange, type ListedMember } from './footvers-business-review';

  let { auth, member, busy=$bindable(false), close, refresh }: {
    auth:AdminAuthController; member:ListedMember & {handle:string}; busy:boolean;
    close:()=>void; refresh:()=>void;
  } = $props();
  const api=createApiClient({baseUrl:typeof window==='undefined'?'':window.location.origin});
  const scope=new AbortController();
  const endpoint='/api/admin/footvers/business-verification';
  const user=$derived($auth.status==='authenticated' ? $auth.session?.user : null);
  const actor=$derived(user && canOperateFootVers(user) && member.state==='listed' ? user.id : null);
  let heading=$state<HTMLHeadingElement>();
  let snapshot=$state.raw<ReturnType<typeof readVerification>>(null);
  let identity=$state(false),age19=$state(false),error=$state(''),notice=$state('');
  const change=$derived(verificationChange(member,snapshot,identity,age19));

  async function request(save=false) {
    const current=actor, body=save?change:null;
    if (!current || $auth.busy || busy || scope.signal.aborted || (save && !body)) return;
    if (body) {
      const account='@'+member.handle+'\n'+member.member_id;
      const message=body.verified
        ? 'Έλεγξες εκτός FootVers την ταυτότητα του μέλους και επιβεβαίωσες ότι έχει συμπληρώσει τα 19 έτη. Να καταχωριστεί η επαλήθευση για επιχειρηματική χρήση;'
        : 'Να ανακληθεί η επαλήθευση για επιχειρηματική χρήση του μέλους;';
      if (!confirm(message+'\n'+account)) return;
    }

    if (save) heading?.focus();
    busy=true; snapshot=null; identity=false; age19=false; error=''; notice='';
    const options={
      credentials:'same-origin' as const,cache:'no-store' as const,redirect:'error' as const,
      signal:AbortSignal.any([scope.signal,AbortSignal.timeout(15_000)]),headers:{'X-Lefteria-Admin':'1'}
    };
    try {
      const result=body
        ? await api.PUT(endpoint,{...options,body})
        : await api.GET(endpoint,{...options,params:{query:{member_id:member.member_id}}});
      if (scope.signal.aborted || actor!==current) return;
      const status=result.response.status;
      if (status===401) {auth.invalidateSession();return;}
      if (status===403) {
        error='Δεν επιτρέπεται η επαλήθευση για αυτό το μέλος.';
        void auth.bootstrap();
        return;
      }
      if (status===404 || status===409) {
        error='Άλλαξε η εγγραφή του μέλους ή η κατάσταση επαλήθευσης. Ανανέωσε τα εγκεκριμένα μέλη.';
        return;
      }
      if (!result.response.ok) throw Error();
      const verified=readVerification(member,result.data,body??undefined);
      if (!verified) throw Error();
      snapshot=verified;
      if (body) notice=verified.verified?'Η επαλήθευση καταχωρίστηκε.':'Η επαλήθευση ανακλήθηκε.';
    } catch {
      if (!scope.signal.aborted && actor===current) error=save
        ? 'Η αλλαγή δεν επιβεβαιώθηκε. Ανανέωσε τη λίστα και έλεγξε ξανά την κατάσταση.'
        : 'Δεν ήταν δυνατή η ανάκτηση της κατάστασης. Ανανέωσε τη λίστα.';
    } finally { if (!scope.signal.aborted) busy=false; }
  }

  onMount(()=>{
    heading?.focus();
    void request();
    return ()=>{scope.abort();busy=false;};
  });
</script>

{#if actor}
  <section aria-label={'Έλεγχος του μέλους @'+member.handle} aria-busy={busy} data-testid="footvers-business-verification">
    <h3 bind:this={heading} tabindex="-1">Επαγγελματική χρήση · 19+</h3>
    {#if busy}<p role="status">Έλεγχος κατάστασης…</p>{/if}
    {#if notice}<p class="admin-success" role="status">{notice}</p>{/if}
    {#if error}<p class="admin-error" role="alert">{error}</p>{/if}
    {#if snapshot}
      {#if snapshot.verified}
        <p>Η ταυτότητα και η ηλικία 19+ του μέλους @{member.handle} έχουν επαληθευτεί.</p>
      {:else if !member.current_version || !member.age_eligible}
        <p role="alert">Τα τρέχοντα στοιχεία του μέλους δεν επιτρέπουν επαλήθευση.</p>
      {:else}
        <p>Εκκρεμεί επαλήθευση για το μέλος @{member.handle}. Έλεγξε τα στοιχεία εκτός FootVers. Μην καταχωρίσεις έγγραφα ή ημερομηνία γέννησης.</p>
        <label><input type="checkbox" autocomplete="off" disabled={busy} bind:checked={identity}/>
          Έλεγξα την ταυτότητα του συγκεκριμένου μέλους.</label>
        <label><input type="checkbox" autocomplete="off" disabled={busy} bind:checked={age19}/>
          Επιβεβαίωσα ότι έχει συμπληρώσει τα 19 έτη.</label>
      {/if}
    {/if}
    <div class="actions">
      {#if snapshot && (snapshot.verified || (member.current_version && member.age_eligible))}
        <button type="button" class={snapshot.verified?'admin-secondary':'admin-primary'} disabled={!change || busy || $auth.busy}
          onclick={()=>void request(true)}>{snapshot.verified?'Ανάκληση επαλήθευσης':'Επαλήθευση 19+'}</button>
      {:else if error}
        <button type="button" class="admin-secondary" disabled={busy} onclick={refresh}>Ανανέωση μελών</button>
      {/if}
      <button type="button" class="admin-secondary" disabled={busy} onclick={close}>Κλείσιμο</button>
    </div>
  </section>
{/if}

<style>
  section{border-top:1px solid var(--admin-line);width:100%;padding-top:1rem}
  h3{margin:0;font:700 1.15rem var(--admin-display)}
  p{line-height:1.5;margin:.75rem 0}
  label,.actions{display:flex;align-items:center;gap:.75rem}
  label{min-height:44px;cursor:pointer}
  input[type=checkbox]{flex:none;width:20px;height:20px;accent-color:var(--admin-gold)}
  .actions{margin-top:.75rem;flex-wrap:wrap}
  button{min-height:44px}
</style>
