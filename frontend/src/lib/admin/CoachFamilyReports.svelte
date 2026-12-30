<script lang="ts">
  import ChoiceSearch from '../ui/ChoiceSearch.svelte';
  import { browser } from '$app/env';
  import { beforeNavigate } from '$app/navigation';
  import { tick, untrack } from 'svelte';
  import type { WebAdminSession } from './controller.ts';

  type Player = { id:string; name:string };
  let {user}:{user:WebAdminSession['user']}=$props();
  const organizations=$derived(user.organizations.filter(o=>o.id==='lefteria_fc'||o.id==='lefteria_fc_academy'));
  let selectedOwner=$state('');
  const owner=$derived(organizations.find(o=>o.id===selectedOwner)?.id??organizations[0]?.id??'');
  let players=$state<Player[]>([]);
  let playerId=$state('');
  let report=$state('');
  let loadStatus=$state<'loading'|'ready'|'failed'>('loading');
  let publishing=$state(false), published=$state(false), publishError=$state('');
  let reload=$state(0);
  let requestId='', previousText='';
  let revision=0;
  let search=$state(''),preview=$state(false);
  let searchInput=$state<HTMLInputElement>(),reportInput=$state<HTMLTextAreaElement>();
  let receiptPanel=$state<HTMLElement>();
  const selected=$derived(players.find(player=>player.id===playerId));
  const organization=$derived(organizations.find(org=>org.id===owner));
  const dirty=$derived(!published&&!!report.trim());
  const normalize=(text:string)=>text.normalize('NFD').replace(/\p{M}/gu,'').toLocaleUpperCase('el').trim();
  const needle=$derived(normalize(search));
  const matches=$derived(players.filter(player=>!needle||normalize(player.name).includes(needle)));
  const outsideSearch=$derived(!!selected&&!matches.some(player=>player.id===playerId));

  function mayLeave(){
    return !publishing&&(!dirty||window.confirm('Να απορριφθεί το κείμενο της αναφοράς; Οι αλλαγές σας θα χαθούν.'));
  }
  beforeNavigate(navigation=>{
    if(!browser||navigation.to?.url.pathname==='/admin/login'||!dirty)return;
    if(navigation.willUnload||!mayLeave())navigation.cancel();
  });
  function changeOwner(select:HTMLSelectElement){
    if(!mayLeave()){select.value=owner;return;}
    selectedOwner=select.value;
  }
  function changePlayer(select:HTMLSelectElement){
    if(!mayLeave()){select.value=playerId;return;}
    clearDraft();
    playerId=select.value;
    search='';
  }
  async function writeAgain(){
    clearDraft();
    await tick();
    reportInput?.focus();
  }

  function clearDraft() {
    revision++;
    report=''; previousText=''; requestId=''; preview=false;
    publishing=false; published=false; publishError='';
  }
  $effect(()=>{
    const targetOwner=owner, actor=user.id, attempt=reload;
    const abort=new AbortController();
    void actor; void attempt;
    untrack(()=>{
      clearDraft();
      players=[]; playerId=''; search=''; loadStatus='loading';
      if(!browser||!targetOwner){loadStatus='failed';return;}
      void (async()=>{
        try {
          const response=await fetch('/api/admin/club/family-report-players?'+new URLSearchParams({organization_id:targetOwner}),
            {credentials:'same-origin',cache:'no-store',signal:abort.signal,headers:{Accept:'application/json'}});
          if(!response.ok)throw new Error();
          const result=await response.json();
          if(result.organization_id!==targetOwner||!Array.isArray(result.players)||
            !result.players.every((p:Player)=>p&&typeof p.id==='string'&&p.id.length>0&&typeof p.name==='string')||
            new Set(result.players.map((p:Player)=>p.id)).size!==result.players.length)throw new Error();
          if(!abort.signal.aborted){players=result.players;loadStatus='ready';}
        }catch{if(!abort.signal.aborted)loadStatus='failed';}
      })();
    });
    return ()=>abort.abort();
  });
  async function publish() {
    const target=players.find(p=>p.id===playerId), text=report.trim(), active=revision, targetOwner=owner;
    if(!target||!text||published||publishing||loadStatus!=='ready')return;
    if(previousText!==text){previousText=text;requestId=crypto.randomUUID();}
    publishing=true;publishError='';
    try {
      const response=await fetch('/api/admin/club/players/'+encodeURIComponent(target.id)+'/family-reports?'+new URLSearchParams({organization_id:targetOwner}),{
        method:'POST',credentials:'same-origin',cache:'no-store',headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({request_id:requestId,text})
      });
      if(!response.ok)throw new Error();
      const receipt=await response.json();
      if(receipt.organization_id!==targetOwner||receipt.player_id!==target.id||typeof receipt.id!=='string'||!receipt.id.trim())throw new Error();
      if(active===revision&&owner===targetOwner&&playerId===target.id){
        published=true;
        await tick();
        receiptPanel?.focus();
      }
    }catch{if(active===revision)publishError='Η κοινοποίηση δεν επιβεβαιώθηκε. Δοκιμάστε ξανά.';}
    finally{if(active===revision)publishing=false;}
  }
</script>

<section class="family-report" data-testid="admin-coach-family-reports">
  <div class="admin-panel target">
    <h2><span aria-hidden="true">01</span> Επιλογή αθλητή</h2>
    {#if organizations.length>1}
      <label>Οργανισμός
        <select value={owner} disabled={publishing} onchange={event=>changeOwner(event.currentTarget)}>
          {#each organizations as org (org.id)}<option value={org.id}>{org.name}</option>{/each}
        </select>
      </label>
    {:else if organization}
      <p class="organization">{organization.name}</p>
    {/if}
    {#if !owner}
      <p role="alert">Δεν έχει ανατεθεί οργανισμός στον λογαριασμό σας.</p>
    {:else if loadStatus==='loading'}
      <p role="status">Φόρτωση αθλητών…</p>
    {:else if loadStatus==='failed'}
      <p role="alert">Οι αθλητές δεν είναι διαθέσιμοι.</p>
      <button type="button" class="admin-secondary" onclick={()=>reload++}>Δοκιμάστε ξανά</button>
    {:else if !players.length}
      <p role="status">Δεν υπάρχουν αθλητές που έχουν ανατεθεί σε εσάς για αυτόν τον οργανισμό.</p>
    {:else}
      {#if players.length>1}
        <label>Αναζήτηση αθλητή
          <input type="search" bind:this={searchInput} bind:value={search} disabled={publishing}
            autocomplete="off" placeholder="Όνομα ή επώνυμο" maxlength="160"/>
        </label>
        {#if search}
          <div class="search-results">
            <p role="status">{matches.length?matches.length+' από '+players.length:'Δεν βρέθηκε αθλητής.'}</p>
            <button type="button" class="admin-secondary" disabled={publishing}
              onclick={()=>{search='';searchInput?.focus()}}>Καθαρισμός</button>
          </div>
        {/if}
      {/if}
      <ChoiceSearch title="Αθλητής">
        <label>Αθλητής
          <select value={playerId} disabled={publishing} onchange={event=>changePlayer(event.currentTarget)}>
            <option value="">Επιλέξτε αθλητή</option>
            {#if selected&&outsideSearch}<option value={selected.id}>{selected.name} · Επιλεγμένος</option>{/if}
            {#each matches as player (player.id)}<option value={player.id}>{player.name}</option>{/each}
          </select>
        </label>
      </ChoiceSearch>
      {#if outsideSearch}
        <p class="selection-note">Η αναζήτηση δεν αλλάζει τον επιλεγμένο αθλητή.</p>
      {/if}
    {/if}
  </div>
  {#if selected&&loadStatus==='ready'}
    {@const player=selected}
    {#if published}
      <div class="admin-panel result" role="status" tabindex="-1" bind:this={receiptPanel}>
        <h2>Η αναφορά κοινοποιήθηκε</h2>
        <p>Οι συνδεδεμένοι κηδεμόνες του αθλητή {player.name} μπορούν να τη δουν στο προφίλ του.</p>
        <button type="button" class="admin-primary" onclick={writeAgain}>Νέα αναφορά</button>
      </div>
    {:else}
      <form class="admin-panel composer" aria-busy={publishing} onsubmit={event=>{event.preventDefault();void publish();}}>
        <h2><span aria-hidden="true">02</span> {preview?'Προεπισκόπηση':'Σύνταξη αναφοράς'}</h2>
        <div class="audience" id="report-audience">
          <strong>{player.name}</strong>
          <span>{organization?.name}</span>
          <p>Το κείμενο θα εμφανιστεί στο προφίλ του αθλητή, στους συνδεδεμένους κηδεμόνες του.</p>
        </div>
        {#if preview}
          <p class="report-preview" data-testid="admin-report-preview">{report.trim()}</p>
        {:else}
          <label>
            <span class="field-title">Κείμενο αναφοράς <small id="report-count">{report.length} / 1600</small></span>
            <textarea bind:this={reportInput} bind:value={report} disabled={publishing} required maxlength="1600"
              rows="6" aria-describedby="report-audience report-count" autocomplete="off"
              oninput={()=>publishError=''} placeholder="Περιγράψτε την πρόοδο και τα επόμενα βήματα του αθλητή."></textarea>
          </label>
        {/if}
        {#if publishError}<p class="admin-error" role="alert">{publishError}</p>{/if}
        <div class="actions">
          <button type="button" class="admin-secondary" disabled={publishing||!report.trim()}
            onclick={async()=>{preview=!preview;await tick();if(!preview)reportInput?.focus();}}>
            {preview?'Επιστροφή στο κείμενο':'Προεπισκόπηση'}
          </button>
          <button class="admin-primary" type="submit" disabled={publishing||!report.trim()}>
            {publishing?'Κοινοποίηση…':'Κοινοποίηση στους κηδεμόνες'}
          </button>
        </div>
      </form>
    {/if}
  {:else if players.length&&loadStatus==='ready'}
    <div class="admin-panel waiting">
      <h2><span aria-hidden="true">02</span> Σύνταξη αναφοράς</h2>
      <p>Επιλέξτε αθλητή για να γράψετε την αναφορά και να δείτε την προεπισκόπηση πριν από την κοινοποίηση.</p>
      <p class="admin-muted">Η αναφορά απευθύνεται στους συνδεδεμένους κηδεμόνες του επιλεγμένου αθλητή.</p>
    </div>
  {/if}
</section>
<style>
  .family-report{display:grid;grid-template-columns:minmax(0,1fr) minmax(0,1.9fr);gap:16px;align-items:start;min-width:0;overflow-wrap:anywhere}
  .family-report>.admin-panel{display:grid;min-width:0;gap:14px;grid-template-columns:minmax(0,1fr)}
  .family-report>.admin-panel+.admin-panel{margin:0}
  h2,p{margin:0}
  h2{display:flex;align-items:center;gap:10px}
  h2 span{display:inline-grid;place-items:center;flex:none;width:32px;height:32px;font-size:1rem;background:var(--admin-gold);color:var(--admin-ink)}
  .waiting h2 span{background:var(--admin-soft);color:var(--admin-muted)}
  .waiting{border-style:dashed}
  label{display:grid;min-width:0;gap:6px;grid-template-columns:minmax(0,1fr)}
  .actions,.field-title,.search-results{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:8px}
  .actions button{flex:1 1 auto}
  .actions .admin-primary{flex-grow:2}
  .family-report button{min-height:44px}
  .selection-note,.organization,.result h2{color:var(--admin-accent)}
  .selection-note,.search-results,.field-title small{font-size:.875rem}
  .audience{display:flex;flex-wrap:wrap;align-items:center;gap:6px 12px;padding:12px 14px;border-left:3px solid var(--admin-accent);background:var(--admin-tint)}
  .audience strong{font:700 1.25rem/1.2 var(--admin-display)}
  .audience span{color:var(--admin-accent);font-size:.875rem}
  .audience p{flex-basis:100%;font-size:.9375rem}
  .report-preview{background:var(--admin-canvas);border:1px solid var(--admin-line);padding:16px;white-space:pre-wrap;line-height:1.55}
  textarea{resize:vertical;line-height:1.5}
  .field-title small{color:var(--admin-muted);font-variant-numeric:tabular-nums}
  .result{border-top:3px solid var(--admin-accent);scroll-margin-top:calc(var(--admin-header-height) + 12px)}
  @media(max-width:900px){
    .family-report{grid-template-columns:minmax(0,1fr);gap:12px}
    .family-report>.admin-panel{gap:10px}
    .target label{display:flex;align-items:center;justify-content:space-between;gap:8px}
    .target label :is(input,select){width:63%;min-width:0;flex:none}
    .actions button{flex-grow:1}
  }
  @media(max-width:360px){.target label{display:grid}.target label :is(input,select){width:100%}}
</style>
