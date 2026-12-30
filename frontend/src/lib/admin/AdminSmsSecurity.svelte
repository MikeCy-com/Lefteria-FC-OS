<script lang="ts">
  import VerificationCode from '../ui/VerificationCode.svelte';
  import {onMount} from 'svelte';
  import PublicIcon from '../public/PublicIcon.svelte';
  let {onChanged,onInvalid}: {onChanged:()=>void;onInvalid:()=>void}=$props();
  type Setting={enabled:boolean;phone_approved:boolean};
  let setting=$state<Setting|null>(null);
  let desired=$state<boolean|null>(null);
  let password=$state('');
  let code=$state('');
  let busy=$state(false);
  let loading=$state(true);
  let error=$state('');
  let awaiting=$state(false);
  // Keep the challenge out of application stores, URLs and browser storage.
  let challenge='';
  let mounted=true;
  const root='/api/admin/auth/profile/sms-2fa';
  const abort=new AbortController();
  const headers={'X-Lefteria-Admin':'1','Content-Type':'application/json'};

  async function readSetting(){
    if(!mounted)return;
    loading=true;error='';
    try{
      const response=await fetch(root,{credentials:'same-origin',cache:'no-store',signal:abort.signal});
      if(!mounted)return;
      if(response.status===401){onInvalid();return;}
      if(!response.ok)throw Error();
      const value=await response.json();
      if(!mounted)return;
      if(typeof value?.enabled!=='boolean'||typeof value?.phone_approved!=='boolean')throw Error();
      setting=value;
    }catch{if(mounted)error='Δεν ήταν δυνατή η φόρτωση της ρύθμισης 2FA.';}
    finally{if(mounted)loading=false;}
  }
  onMount(()=>{
    void readSetting();
    return ()=>{mounted=false;abort.abort();challenge='';password='';code='';};
  });
  function reset(){
    desired=null;password='';code='';challenge='';awaiting=false;error='';
  }
  function choose(){
    if(!setting||!setting.phone_approved||busy)return;
    reset();desired=!setting.enabled;
  }
  async function request(event:SubmitEvent){
    event.preventDefault();
    if(!mounted||busy||desired===null||!password)return;
    busy=true;error='';
    try{
      const response=await fetch(root+'/request',{method:'POST',credentials:'same-origin',cache:'no-store',headers,
        body:JSON.stringify({current_password:password,enabled:desired}),signal:abort.signal});
      if(!mounted)return;
      if(response.status===401){onInvalid();return;}
      if(response.status===403){error='Ο τρέχων κωδικός πρόσβασης δεν επιβεβαιώθηκε.';return;}
      if(response.status===429){error='Πολλές προσπάθειες. Δοκιμάστε αργότερα.';return;}
      if(response.status!==202)throw Error();
      const value=await response.json();
      if(!mounted)return;
      if(typeof value?.challenge_token!=='string'||!/^[A-Za-z0-9_-]{43}$/.test(value.challenge_token))throw Error();
      challenge=value.challenge_token;awaiting=true;
    }catch{if(mounted)error='Δεν ήταν δυνατή η αποστολή SMS. Δοκιμάστε αργότερα ή επικοινωνήστε με τον σύλλογο.';}
    finally{if(mounted){busy=false;password='';}}
  }
  async function confirm(event:SubmitEvent){
    event.preventDefault();
    if(!mounted||busy||desired===null||!challenge||!/^[0-9]{6}$/.test(code))return;
    busy=true;error='';
    try{
      const response=await fetch(root+'/confirm',{method:'POST',credentials:'same-origin',cache:'no-store',headers,
        body:JSON.stringify({challenge_token:challenge,code,enabled:desired}),signal:abort.signal});
      if(!mounted)return;
      if(response.status===204){reset();onChanged();return;}
      if(response.status===401){
        const body=await response.json().catch(()=>null);
        if(!mounted)return;
        if(body?.code==='admin_sms_invalid'){error='Ο κωδικός είναι λανθασμένος ή έχει λήξει.';return;}
        onInvalid();return;
      }
      throw Error();
    }catch{if(mounted)error='Η αλλαγή 2FA δεν επιβεβαιώθηκε. Δοκιμάστε ξανά.';}
    finally{if(mounted){busy=false;code='';}}
  }
</script>

<section class="sms-security" aria-labelledby="own-sms-2fa-title" data-testid="admin-own-sms-security">
  <header>
    <div>
      <h3 id="own-sms-2fa-title"><PublicIcon name="lock" size={17}/> Επαλήθευση δύο παραγόντων (SMS)</h3>
      <p class="admin-muted">Προαιρετική προστασία του λογαριασμού σας. Απενεργοποιημένη από προεπιλογή.</p>
    </div>
    {#if setting}
      <strong class="sms-state" class:enabled={setting.enabled}>{setting.enabled?'Ενεργή':'Ανενεργή'}</strong>
    {/if}
  </header>
  {#if loading}
    <p role="status" class="admin-muted">Φόρτωση ρύθμισης…</p>
  {:else if !setting}
    <button class="admin-secondary" type="button" onclick={()=>void readSetting()}>Επανάληψη</button>
  {:else if !setting.phone_approved}
    <p class="admin-muted">Για ενεργοποίηση, επικοινωνήστε με τον σύλλογο ώστε να επιβεβαιωθεί ο αριθμός κινητού σας.</p>
  {:else if desired===null}
    <button class="admin-secondary" type="button" role="switch" aria-checked={setting.enabled}
      aria-label="Επαλήθευση δύο παραγόντων με SMS" onclick={choose} disabled={busy}>
      {setting.enabled?'ΑΠΕΝΕΡΓΟΠΟΙΗΣΗ 2FA':'ΕΝΕΡΓΟΠΟΙΗΣΗ 2FA'}
    </button>
  {:else}
    <p>{desired?'Ενεργοποίηση':'Απενεργοποίηση'} 2FA: απαιτείται ο τρέχων κωδικός πρόσβασης και επιβεβαίωση μέσω SMS.</p>
    {#if awaiting}
      <form class="admin-self-form" onsubmit={confirm} aria-busy={busy}>
        <label for="own-sms-code">Εξαψήφιος κωδικός SMS</label>
        <VerificationCode id="own-sms-code" describedBy="own-sms-help" bind:value={code} disabled={busy}/>
        <small id="own-sms-help" class="admin-muted">Ο κωδικός ισχύει για 5 λεπτά. Μετά την αλλαγή θα αποσυνδεθείτε από όλες τις συσκευές.</small>
        <button type="submit" class="admin-primary" disabled={busy||!/^[0-9]{6}$/.test(code)}>
          {busy?'Επιβεβαίωση…':desired?'Ενεργοποίηση 2FA':'Απενεργοποίηση 2FA'}
        </button>
      </form>
    {:else}
      <form class="admin-self-form" onsubmit={request} aria-busy={busy}>
        <label for="own-sms-password">Τρέχων κωδικός πρόσβασης</label>
        <input id="own-sms-password" type="password" autocomplete="current-password" maxlength="4096"
          required bind:value={password} disabled={busy}/>
        <button type="submit" class="admin-primary" disabled={busy||!password}>
          {busy?'Αποστολή…':'ΑΠΟΣΤΟΛΗ SMS'}
        </button>
      </form>
    {/if}
    <button class="admin-secondary" type="button" disabled={busy} onclick={reset}>Ακύρωση</button>
  {/if}
  {#if error}<p class="admin-self-error" role="alert">{error}</p>{/if}
</section>

<style>
  .sms-security{display:grid;gap:12px;padding:14px 0;border-block:1px solid var(--admin-line);min-width:0}
  .sms-security header{display:flex;align-items:flex-start;justify-content:space-between;gap:12px;flex-wrap:wrap}
  .sms-security h3{display:flex;align-items:center;gap:7px;font-size:1rem;margin:0 0 6px}
  .sms-security p{margin:0;line-height:1.5}
  .sms-state{border:1px solid var(--admin-line);padding:4px 10px;border-radius:var(--admin-radius);font-size:.875rem}
  .sms-state.enabled{color:var(--admin-text);font-weight:750}
  .sms-security form{display:grid;gap:8px;min-width:0}
  .sms-security input,.sms-security button{min-height:44px}
</style>
