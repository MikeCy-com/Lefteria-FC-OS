<script lang="ts">
  import VerificationCode from '../ui/VerificationCode.svelte';
  import {onDestroy} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import {beginHandoff,validSession} from './access.ts';
  import {prepareChallenge,waitSeconds,phoneNumber,type Challenge} from './registration.ts';
  import PlayerXBrand from './PlayerXBrand.svelte';
  let {club,onLogin}:{club:string;onLogin:(token:string)=>void}=$props();
  let mode=$state<'choose'|'phone'|'signup'|'verify'>('choose');
  let phone=$state(''),first=$state(''),last=$state(''),birthday=$state(''),code=$state('');
  let busy=$state(false),error=$state(''),resend=$state(0);
  let challenge=$state<Challenge|null>(null);
  const submitLabel=$derived.by(()=>{
    if(busy)return mode==='verify'?'Επαλήθευση…':'Αποστολή…';
    if(mode==='verify')return challenge?.kind==='signup'?'Ολοκλήρωση εγγραφής':'Σύνδεση με SMS';
    return resend?'Νέος κωδικός σε '+resend+'″':'Αποστολή κωδικού';
  });
  const today=new Date().toISOString().slice(0,10);
  const closed=new AbortController();
  onDestroy(()=>closed.abort());
  $effect(()=>{
    if(resend<=0)return;
    const countdown=setTimeout(()=>resend--,1000);
    return()=>clearTimeout(countdown);
  });
  async function clubSignIn(){
    if(busy)return;
    busy=true;error='';
    try{
      const href=await beginHandoff(sessionStorage,club);
      if(!closed.signal.aborted)location.assign(href);
    }catch{busy=false;error='Για τη σύνδεση χρειάζεται ασφαλής σύνδεση και αποθήκευση στην καρτέλα.';}
  }
  function back(){
    if(busy)return;
    if(mode==='verify'&&challenge)mode=challenge.kind;
    else{mode='choose';phone=first=last=birthday='';}
    challenge=null;code=error='';
  }
  async function send(event?:SubmitEvent){
    event?.preventDefault();
    const verifying=mode==='verify'&&!!event;
    if(busy||(!verifying&&resend>0))return;
    const target=mode==='verify'?challenge:prepareChallenge(phone,mode==='signup'?{first,last,birthday}:undefined);
    if(!target||typeof target==='string'){error=target||'Έλεγξε τα στοιχεία σου.';return;}
    if(verifying&&!/^[0-9]{6}$/.test(code)){error='Γράψε τα έξι ψηφία του SMS.';return;}
    busy=true;error='';
    const api=createApiClient({baseUrl:location.origin});
    const options={credentials:'omit' as const,redirect:'error' as const,cache:'no-store' as const,
      signal:AbortSignal.any([closed.signal,AbortSignal.timeout(15000)])};
    function limited(response:Response){
      if(response.status!==429)return false;
      resend=waitSeconds(response.headers.get('Retry-After'));
      error='Έχουν γίνει πολλές προσπάθειες. Περίμενε λίγο και δοκίμασε ξανά.';
      return true;
    }
    try{
      if(verifying){
        const result=await api.POST('/api/playerx/auth/verify-otp',{...options,body:{phone:target.body.phone,code}});
        if(closed.signal.aborted)return;
        code='';
        if(limited(result.response))return;
        if(!result.response.ok||result.data?.role!=='fan'||!validSession(result.data.token))throw Error();
        challenge=null;first=last=birthday=phone='';
        onLogin(result.data.token);
      }else{
        const result=target.kind==='signup'
          ?await api.POST('/api/mobile/auth/register-fan',{...options,body:target.body})
          :await api.POST('/api/mobile/auth/request-otp',{...options,body:target.body});
        if(closed.signal.aborted||limited(result.response))return;
        if(!result.response.ok||!result.data?.phone||phoneNumber(result.data.phone)!==target.body.phone)throw Error();
        challenge=target;phone=target.body.phone;code='';resend=waitSeconds(result.response.headers.get('Retry-After'));mode='verify';
      }
    }catch{
      if(!closed.signal.aborted)error=verifying?'Δεν επιβεβαιώθηκε ο κωδικός. Έλεγξε το τελευταίο SMS και δοκίμασε ξανά.':
        'Δεν ήταν δυνατή η αποστολή κωδικού. Έλεγξε τα στοιχεία σου ή δοκίμασε ξανά αργότερα.';
    }finally{if(!closed.signal.aborted)busy=false;}
  }
</script>

<main class="entry">
  <div class="visual" aria-hidden="true">
    <svg viewBox="0 0 540 630" fill="none" stroke="currentColor" stroke-width="2">
      <g opacity=".32">
        <path d="M22 612V32H518V612ZM22 390H518M108 32V172H432V32M198 32V85H342V32M213 172Q270 232 327 172"/>
        <circle cx="270" cy="390" r="79"/>
        <circle cx="270" cy="390" r="3" fill="currentColor"/>
        <path d="M224 32V15H316V32M22 49Q39 49 39 32M501 32Q501 49 518 49"/>
      </g>
      <path d="M82 504L242 335L448 253L325 131" stroke-width="3" stroke-dasharray="9 10"/>
      {#each [[82,504],[242,335],[448,253],[325,131]] as point}
        <circle cx={point[0]} cy={point[1]} r="16" stroke-width="6" fill="var(--lf-bg)"/>
      {/each}
      <circle cx="325" cy="131" r="33" opacity=".6"/>
      <g stroke="var(--lf-text)" stroke-width="7" stroke-linecap="round">
        {#each [[220,238],[285,190],[396,324],[131,366],[312,451],[114,208]] as point}
          <path transform={'translate('+point.join(' ')+')'} d="M-9-9L9 9M-9 9L9-9"/>
        {/each}
      </g>
    </svg>
  </div>
  <div class="pane">
    <PlayerXBrand/>
    <h1>{mode==='choose'?'Η ψηφιακή σχολή ποδοσφαίρου':mode==='signup'?'Εγγραφή μαθητή':mode==='verify'?'Επιβεβαίωση κινητού':'Σύνδεση μαθητή'}</h1>
    {#if mode==='choose'}
      <p>Μαθήματα, κουίζ και αποφάσεις στο γήπεδο. Συνέχισε από εκεί που σταμάτησες.</p>
      <button class="main" disabled={busy} onclick={clubSignIn}>Σύνδεση με ΛΕΥΤΕΡΙΑ FC</button>
      <p class="note">Δωρεάν για ενεργούς παίκτες της ΛΕΥΤΕΡΙΑΣ.</p>
      <div class="divider">Με συνδρομή</div>
      <button disabled={busy} onclick={()=>{mode='phone';error='';}}>Σύνδεση με κινητό</button>
      <button class="link" disabled={busy} onclick={()=>{mode='signup';error='';}}>Δημιουργία λογαριασμού</button>
    {:else}
      <form onsubmit={send} aria-busy={busy}>
        {#if mode==='verify'}
          <p id="playerx-sms-help">Γράψε τον εξαψήφιο κωδικό που έλαβες στο <bdi>{phone}</bdi>. Χρησιμοποίησε το πιο πρόσφατο SMS.</p>
          <div class="code-field">
            <label for="playerx-sms-code">Κωδικός SMS</label>
            <VerificationCode id="playerx-sms-code" describedBy="playerx-sms-help" bind:value={code} disabled={busy}/>
          </div>
        {:else}
          {#if mode==='signup'}
            <label>Όνομα<input disabled={busy} bind:value={first} required autocomplete="given-name" maxlength="60"/></label>
            <label>Επώνυμο<input disabled={busy} bind:value={last} required autocomplete="family-name" maxlength="60"/></label>
            <label>Ημερομηνία γέννησης<input disabled={busy} type="date" max={today} bind:value={birthday} autocomplete="bday" required/></label>
          {/if}
          <label>Κινητό (για Κύπρο αρκούν 8 ψηφία)<input disabled={busy} type="tel" autocomplete="tel" maxlength="30" bind:value={phone} placeholder="+357 99 000000" required/></label>
          <p class="note">Η πρόσβαση στα μαθήματα απαιτεί ενεργή συνδρομή μαθητή. Η σύνδεση δεν σε χρεώνει.</p>
        {/if}
        <button class="main" disabled={busy||(mode==='verify'?code.length!==6:resend>0)} type="submit">{submitLabel}</button>
        {#if mode==='verify'}<button disabled={busy||resend>0} type="button" onclick={()=>void send()}>Νέο SMS {resend? 'σε '+resend+'″':''}</button>{/if}
        <button type="button" class="link" disabled={busy} onclick={back}>{mode==='verify'?'Διόρθωση στοιχείων':'Πίσω'}</button>
      </form>
    {/if}
    {#if error}<p role="alert">{error}</p>{/if}
    <div class="credit"><img src="/mobile/club-logo.png" alt="" width="34" height="38"/>ΛΕΥΤΕΡΙΑ FC ACADEMY</div>
  </div>
</main>

<style>
  .entry{display:grid;grid-template-columns:minmax(0,1.15fr) minmax(0,1fr);min-height:100dvh;background:var(--lf-bg)}
  .visual{display:grid;place-items:center;overflow:hidden;color:var(--lf-accent);background:repeating-linear-gradient(0deg,transparent 0 11%,color-mix(in srgb,var(--lf-accent) 3%,transparent) 11% 22%),radial-gradient(ellipse at center,var(--lf-accent-wash),var(--lf-bg) 80%)}
  svg{width:min(90%,68dvh);transform:rotate(-8deg)}
  .pane{align-self:center;justify-self:center;display:grid;grid-template-columns:minmax(0,1fr);gap:14px;width:min(100%,520px);padding:clamp(24px,4vw,48px)}
  h1,.pane>p{text-align:center;text-wrap:balance}
  h1{font:800 clamp(1.35rem,2.15vw,1.85rem)/1.15 var(--lf-heading);margin:0}
  p{margin:0 0 8px;line-height:1.6;color:var(--lf-muted)}
  form,label,.code-field{display:grid;gap:12px;min-width:0}label,.code-field{gap:6px}
  button,input{min-height:50px;border:1px solid var(--lf-brand-edge);padding:12px 16px;font:inherit;color:var(--lf-text);background:var(--lf-surface);border-radius:var(--lf-radius);min-width:0;width:100%}
  button{font-weight:700;cursor:pointer}
  .main{background:var(--lf-accent);color:var(--lf-on-accent)}
  .link{border:0;background:transparent;color:var(--lf-accent)}
  .note,.credit,.divider{font-size:.875rem}
  .credit,.divider{display:flex;align-items:center;justify-content:center;gap:12px;color:var(--lf-muted)}
  .credit{margin-top:16px;letter-spacing:.08em;font-weight:700}.credit img{object-fit:contain}
  .divider::before,.divider::after{content:'';flex:1;height:1px;background:var(--lf-line)}
  button:disabled{opacity:.65;cursor:wait}
  [role="alert"]{color:var(--lf-accent-bright)}
  @media(max-width:767px){.entry{grid-template-columns:1fr;align-content:center;position:relative;isolation:isolate}.visual{position:absolute;inset:0;z-index:-1;opacity:.12;align-items:end;mask-image:linear-gradient(transparent 35%,black 75%)}.visual svg{width:115%}.pane{gap:12px;min-width:0}}
  @media(max-height:760px){.pane{gap:10px;padding-block:16px}.credit{margin-top:4px}}
</style>
