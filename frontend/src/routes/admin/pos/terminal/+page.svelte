<script lang="ts">
  import VerificationCode from '../../../../lib/ui/VerificationCode.svelte';
  import ContextHint from '../../../../lib/ui/ContextHint.svelte';
  import {getContext,onMount} from 'svelte';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../../lib/admin/controller.ts';
  import AdminPosCashierShiftsPanel from '../../../../lib/admin/AdminPosCashierShiftsPanel.svelte';
  import {appInstall,type InstallState} from '../../../../lib/mobile/app-install.ts';
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  let username=$state(''),password=$state(''),showPassword=$state(false);
  let smsCode=$state('');
  const signingIn=$derived($auth.status==='anonymous'||$auth.status==='sms');
  let installationHelp: { show: () => void } | undefined = $state();
  let installState=$state<InstallState>({installed:false,available:false,busy:false,ios:false,android:false});
  onMount(()=>appInstall.subscribe(state=>installState=state));
  const owner=$derived($auth.status==='authenticated'&&$auth.session?.user.role==='cashier'
    ? $auth.session.user.organizations.find(org=>org.id==='lefteria_fc'||org.id==='lefteria_fc_academy')?.id as 'lefteria_fc'|'lefteria_fc_academy'|undefined
    :undefined);
  async function login(e:SubmitEvent){
    e.preventDefault();if($auth.busy)return;
    try{await auth.login(username,password,null);}finally{password='';showPassword=false;}
  }
  async function verifySms(e:SubmitEvent){
    e.preventDefault();
    if($auth.busy||!/^[0-9]{6}$/.test(smsCode))return;
    try{await auth.verifySms(smsCode);}finally{smsCode='';}
  }
  async function install(){
    const current=installationHelp;
    const result=await appInstall.install();
    if(current!==installationHelp)return;
    if(result==='help')installationHelp?.show();
  }
</script>
<svelte:head><title>Lefteria POS · Ταμείο</title></svelte:head>
<main class="terminal-shell" class:signing-in={signingIn} data-testid="pos-standalone-terminal">
  <header class="terminal-header">
    <img src="/os/crest-192.png?v=0204ff8f" width="48" height="48" alt=""/>
    <div><p class="admin-eyebrow">LEFTERIA FC</p><h1>POS · Ταμείο</h1></div>
    {#if $auth.status==='authenticated'}<button type="button" class="admin-secondary" disabled={$auth.busy} onclick={()=>void auth.logout()}>Αποσύνδεση</button>{/if}
  </header>
  {#snippet installation()}
  {#if !installState.installed}
    <section class="admin-panel terminal-install" data-testid="pos-install-controls">
      <button type="button" class="admin-primary" disabled={installState.busy} onclick={()=>void install()}>Εγκατάσταση POS</button>
      <ContextHint bind:this={installationHelp} label="Οδηγίες εγκατάστασης POS" context={$auth.session?.user.id??$auth.status}>
        <p>Σε Android ή υπολογιστή, ανοίξτε το POS σε Chrome ή Edge και επιλέξτε Εγκατάσταση εφαρμογής από το μενού, εφόσον υποστηρίζεται.</p>
        <p>Σε iPhone ή iPad, ανοίξτε το Safari και επιλέξτε Κοινοποίηση → Προσθήκη στην οθόνη Αφετηρίας.</p>
        <p>Η εγκατάσταση δεν αποθηκεύει πωλήσεις εκτός σύνδεσης. Απαιτείται σύνδεση στο διαδίκτυο.</p>
      </ContextHint>
    </section>
  {/if}
  {/snippet}
  {#if !signingIn}{@render installation()}{/if}
  {#if signingIn}
    <section class="admin-panel terminal-login" data-testid="pos-cashier-login">
      <h2>Σύνδεση ταμία</h2>
      {#if $auth.error}<p role="alert" class="admin-error">{$auth.error}</p>{/if}
      {#if $auth.status==='sms'}
      <form onsubmit={verifySms} aria-busy={$auth.busy}>
        <div class="code-field">
          <label for="pos-sms-code">Εξαψήφιος κωδικός SMS</label>
          <VerificationCode id="pos-sms-code" name="otp" describedBy="pos-sms-help"
            bind:value={smsCode} disabled={$auth.busy}/>
          <small id="pos-sms-help" class="admin-muted">Ο κωδικός ισχύει για 5 λεπτά. Για νέο κωδικό, επιστρέψτε στη σύνδεση.</small>
        </div>
        <button type="submit" class="admin-primary" disabled={$auth.busy||!/^[0-9]{6}$/.test(smsCode)}>{$auth.busy?'Επιβεβαίωση…':'Σύνδεση με SMS'}</button>
        <button type="button" class="admin-secondary" disabled={$auth.busy}
          onclick={()=>{smsCode='';auth.cancelSms();}}>Επιστροφή στη σύνδεση</button>
      </form>
      {:else}
      <p class="admin-muted">Χρησιμοποιήστε τα στοιχεία που σας έδωσε ο διαχειριστής.</p>
      <form onsubmit={login} aria-busy={$auth.busy}>
        <label>Όνομα χρήστη <input name="username" bind:value={username} required maxlength="80" autocomplete="username" spellcheck="false" autocapitalize="none" disabled={$auth.busy}/></label>
        <div class="password">
          <label for="pos-password">Κωδικός πρόσβασης</label>
          <input id="pos-password" name="password" type={showPassword?'text':'password'} bind:value={password} required autocomplete="current-password" disabled={$auth.busy}/>
          <button type="button" class="admin-secondary" disabled={$auth.busy} aria-controls="pos-password"
            aria-pressed={showPassword} onclick={()=>showPassword=!showPassword}>{showPassword?'Απόκρυψη':'Εμφάνιση'}</button>
        </div>
        <button type="submit" class="admin-primary" disabled={$auth.busy}>{$auth.busy?'Σύνδεση…':'Σύνδεση'}</button>
      </form>
      {/if}
    </section>
    {@render installation()}
  {:else if $auth.status==='authenticated'&&$auth.session?.user.role==='cashier'&&owner}
    {#key $auth.session.user.id+':'+owner}
      <AdminPosCashierShiftsPanel {owner} actorId={$auth.session.user.id}
        onExpired={()=>void auth.bootstrap()} onRevoked={()=>void auth.bootstrap()}/>
    {/key}
  {:else if $auth.status==='authenticated'}
    <section class="admin-panel"><p role="alert">Η εφαρμογή ταμείου απαιτεί ενεργό λογαριασμό ταμία με ανάθεση οργανισμού. Αποσυνδεθείτε πριν χρησιμοποιήσετε διαφορετικό λογαριασμό.</p></section>
  {:else if $auth.status==='unavailable'}
    <section class="admin-panel"><p role="alert">Η σύνδεση δεν είναι διαθέσιμη. Ελέγξτε το δίκτυο.</p><button class="admin-secondary" type="button" disabled={$auth.busy} onclick={()=>void auth.bootstrap()}>Δοκιμή ξανά</button></section>
  {:else}<p role="status">Έλεγχος σύνδεσης…</p>{/if}
</main>
<style>
.terminal-shell{width:min(100%,1200px);margin-inline:auto;padding:clamp(14px,3vw,34px);min-height:100dvh}
.terminal-header{display:flex;align-items:center;gap:12px;flex-wrap:wrap;margin-bottom:16px;padding:17px;
  border:1px solid var(--admin-line);border-radius:var(--admin-radius);background:var(--admin-rail);color:var(--admin-text)}
.terminal-header h1{margin:0}
.terminal-header p{margin:0;color:var(--admin-gold)}
.terminal-header button{margin-inline-start:auto}
.terminal-install{display:flex;gap:8px;align-items:start;flex-wrap:wrap;margin-bottom:16px}
.terminal-shell.signing-in{width:min(100%,36rem);padding:clamp(14px,4vw,36px);display:grid;align-content:center}
.terminal-login{margin-bottom:16px;border-top:3px solid var(--admin-accent)}
.terminal-login .admin-muted{font-size:.875rem;line-height:1.55}
.terminal-login :is(input,button){min-width:0;min-height:46px;font-size:1rem}
.terminal-login .password{display:grid;grid-template-columns:minmax(0,1fr) auto;gap:8px}
.terminal-login .password label{grid-column:1/-1}
.terminal-login .password button{font-size:.8125rem}
.signing-in .terminal-install{justify-content:center;align-items:center;padding:0;border:0;background:transparent}
.signing-in .terminal-install button{font-size:.875rem;color:var(--admin-accent);background:transparent;border-color:var(--admin-line)}
.terminal-login form,.terminal-login label,.terminal-login .code-field{display:grid;gap:8px;min-width:0}
.terminal-login form{gap:16px}
@media(max-width:440px){.signing-in .terminal-install button{width:100%}}
</style>
