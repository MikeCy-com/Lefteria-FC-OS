<script lang="ts">
  import {getContext,onDestroy} from 'svelte';
  import {page} from '$app/state';
  import {MOBILE_AUTH_CONTEXT,type MobileAuthController} from '../../../../lib/mobile/controller.ts';
  import {invitation,grantUrl} from '../../../../lib/playerx/access.ts';
  import PlayerXBrand from '../../../../lib/playerx/PlayerXBrand.svelte';
  import MobileLogin from '../../../../lib/mobile/components/MobileLogin.svelte';
  import type {PageProps} from './$types';
  let {data}:PageProps=$props();
  const os=getContext<MobileAuthController>(MOBILE_AUTH_CONTEXT);
  const handoff=$derived(invitation(new URLSearchParams(page.url.search),data.web));
  const player=$derived($os.user?.role==='player'&&$os.user.current_role_available);
  let busy=$state(false),failed=$state(false),phone=$state('');
  let live=true;
  onDestroy(()=>{live=false;});
  let resendSeconds=$state(0);
  $effect(()=>{
    const until=$os.resendAvailableAt;
    const sync=()=>{resendSeconds=Math.max(0,Math.ceil((until-Date.now())/1000));};
    sync();
    const timer=setInterval(sync,1000);
    return()=>clearInterval(timer);
  });
  async function approve(){
    const scope=handoff;
    if(!player||busy||!scope)return;
    failed=false;busy=true;
    try{
      const dataOut=await os.approvePlayerX({...scope,consent:true});
      if(live&&scope===handoff&&player)location.replace(grantUrl(dataOut,scope.state,data.school,data.web));
    }catch{failed=true;}
    finally{busy=false;}
  }
</script>
<svelte:head><title>Σύνδεση στο PlayerX | ΛΕΥΤΕΡΙΑ FC</title><meta name="referrer" content="no-referrer"/></svelte:head>
{#if handoff&&$os.status==='anonymous'}
  <MobileLogin step={$os.step} bind:phone identities={$os.identities} detectedRole={$os.detectedRole}
    busy={$os.busy} error={$os.error} {resendSeconds}
    onRequestOtp={async value=>{await os.requestOtp(value);phone=os.getState().phone||value;}}
    onVerifyOtp={async(code,days)=>{await os.verifyOtp(code,days);}}
    onChooseRole={async(role,days)=>{await os.chooseRole(role,days);}}
    onRegisterFan={async input=>{await os.registerFan(input);}}
    onStepChange={step=>os.changeStep(step)}/>
{:else}
  <main class="lf-mobile-theme">
    <article>
      <div class="handoff">
        <img src="/mobile/club-logo.png" alt="ΛΕΥΤΕΡΙΑ FC" width="54" height="54"/>
        <span aria-hidden="true">→</span>
        <PlayerXBrand variant="icon" alt=""/>
      </div>
      <h1>Σύνδεση στο PlayerX</h1>
      {#if !handoff}<p role="alert">Ο σύνδεσμος δεν είναι έγκυρος. Ξεκίνησε νέα σύνδεση από το PlayerX.</p>
      {:else if $os.status==='unavailable'}<button onclick={()=>void os.bootstrap()}>Δοκιμή ξανά</button>
      {:else if player}
        <p>Θέλεις να συνεχίσεις ως <strong>{$os.user?.name}</strong>; Το PlayerX θα χρησιμοποιεί τον λογαριασμό παίκτη για τα μαθήματα και την πρόοδό σου. Η πρόσβαση είναι δωρεάν.</p>
        <button disabled={busy||$os.busy} onclick={approve}>{busy?'Έλεγχος…':'Συνέχεια στο PlayerX'}</button>
      {:else if $os.availableRoles.includes('player')}
        <button disabled={$os.busy} onclick={()=>void os.switchRole('player')}>Επιλογή λογαριασμού παίκτη</button>
      {:else}<p>Απαιτείται ενεργός λογαριασμός παίκτη της ΛΕΥΤΕΡΙΑΣ.</p>{/if}
      {#if failed||$os.error}<p role="alert">Δεν επιβεβαιώθηκε η πρόσβαση παίκτη. Δοκίμασε ξανά ή επικοινώνησε με τη γραμματεία.</p>{/if}
      <a href="/app">Ακύρωση και επιστροφή στον σύλλογο</a>
    </article>
  </main>
{/if}
<style>
  main{display:grid;min-height:100dvh;place-items:center;padding:20px}
  .handoff{display:flex;align-items:center;gap:16px;font-size:1.5rem;color:var(--lf-muted)}
  article{display:grid;gap:16px;width:min(100%,440px);padding:24px;background:var(--lf-surface);border-top:3px solid var(--lf-accent);line-height:1.55}
  button,a{display:block;text-align:center;min-height:48px;color:var(--lf-accent);padding:12px}
  button{font:700 1rem var(--lf-body);background:var(--lf-accent);color:var(--lf-on-accent);cursor:pointer;border:none}
</style>
