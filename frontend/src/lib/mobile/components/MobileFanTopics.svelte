<script lang="ts">
  import {onMount} from 'svelte';
  import {fanCommunityHref} from '../fan-social.ts';
  import {topicHref} from '../fan-social-text.ts';
  import type {FanInterests,TopicAction} from '../fan-discovery.ts';
  import type {MobileAuthController} from '../controller.ts';
  import MobileIcon from './MobileIcon.svelte';

  let {controller,topic=null,discover=false,onChange,onCompose}:{
    controller:MobileAuthController;topic?:string|null;discover?:boolean;onChange?:()=>void;onCompose?:()=>void;
  }=$props();
  let prefs=$state<FanInterests|null>(null),loading=$state(true),error=$state(''),message=$state('');
  let request:AbortController|undefined;
  const followed=$derived(!!topic&&prefs?.followed.includes(topic));
  const muted=$derived(!!topic&&prefs?.muted.includes(topic));

  async function synchronize(change?:{tag:string;action:TopicAction}){
    if(change&&(loading||!prefs))return;
    if(change&&prefs&&((change.action==='follow'&&prefs.followed.length>=50)||
      (change.action==='mute'&&prefs.muted.length>=50))){
      error='Μπορείς να κρατήσεις έως 50 θέματα σε κάθε λίστα. Αφαίρεσε πρώτα ένα θέμα.';return;
    }
    request?.abort();
    const {signal}=request=new AbortController();
    loading=true;error='';message='';
    try{
      const data=change&&prefs?await controller.changeFanInterest(change.tag,change.action,prefs.revision,signal)
        :await controller.getFanInterests(signal);
      if(signal.aborted)return;
      prefs=data;
      if(change){
        message=change.action==='mute'?'Το θέμα κρύφτηκε από τις προτάσεις σου.':
          change.action==='follow'?'Το θέμα προστέθηκε στη ροή «Ακολουθείς».':'Η επιλογή αφαιρέθηκε.';
        onChange?.();
      }
    }catch(cause){
      if(signal.aborted)return;
      prefs=null;
      error=cause&&typeof cause==='object'&&'status' in cause&&cause.status===409
        ?'Οι προτιμήσεις άλλαξαν σε άλλη συσκευή. Φόρτωσε τις νέες επιλογές.':'Οι επιλογές σου δεν επιβεβαιώθηκαν.';
    }finally{if(!signal.aborted)loading=false;}
  }
  onMount(()=>{
    function refresh(){
      request?.abort();prefs=null;message='';error='';
      if(!document.hidden)void synchronize();
    }
    refresh();document.addEventListener('visibilitychange',refresh);
    return()=>{request?.abort();document.removeEventListener('visibilitychange',refresh);};
  });
</script>

<section class="interests" aria-label="Τα θέματά μου" aria-busy={loading}>
  {#if topic&&prefs}
    <div class="actions">
      <button type="button" class="primary" aria-pressed={!!followed} disabled={loading}
        onclick={()=>void synchronize({tag:topic!,action:followed?'clear':'follow'})}>
        <MobileIcon name={followed?'check':'plus'} size={18}/>{followed?'Ακολουθείς':'Ακολούθησε'}
      </button>
      <button type="button" aria-pressed={!!muted} disabled={loading} onclick={()=>void synchronize({tag:topic!,action:muted?'clear':'mute'})}>
        {muted?'Άρση σίγασης':'Σίγαση'}
      </button>
      {#if onCompose&&!muted}<button type="button" class="write" onclick={onCompose}><MobileIcon name="plus" size={18}/>Ανάρτηση</button>{/if}
    </div>
    {#if muted}<p>Έχεις κρύψει αυτό το θέμα. Επίλεξε «Άρση σίγασης» για να δεις ξανά τις αναρτήσεις.</p>{/if}
  {:else if prefs}
    <div class="heading">
      {#if discover}<a href={fanCommunityHref('topics')}>Τα θέματά μου <MobileIcon name="arrow" size={17}/></a>
      {:else}<a href="/app?tab=home&channel=community&view=discover">Ανακάλυψε θέματα <MobileIcon name="search" size={17}/></a>{/if}
      {#if prefs.muted.length}
        <details>
          <summary>Σε σίγαση ({prefs.muted.length})</summary>
          <div class="muted">
            {#each prefs.muted as tag (tag)}
              <button type="button" disabled={loading} aria-label={'Άρση σίγασης για #'+tag}
                onclick={()=>void synchronize({tag,action:'clear'})}>#{tag} <MobileIcon name="close" size={16}/></button>
            {/each}
          </div>
        </details>
      {/if}
    </div>
    {#if prefs.followed.length}
      <nav aria-label="Θέματα που ακολουθείς">
        {#each prefs.followed as tag (tag)}<a href={topicHref(tag)}>#{tag}</a>{/each}
      </nav>
    {:else}<p>Πάτησε σε ένα #θέμα και επίλεξε «Ακολούθησε» για να βλέπεις τις νέες αναρτήσεις εδώ.</p>{/if}
  {/if}
  {#if loading&&!prefs}<p role="status">Φόρτωση θεμάτων…</p>{/if}
  {#if error}<p role="alert">{error} <button type="button" onclick={()=>void synchronize()}>Ανανέωση</button></p>
  {:else if message}<p role="status">{message}</p>{/if}
</section>

<style>
  .interests{min-width:0;margin-bottom:8px;color:var(--lf-text);position:relative}
  .actions,.heading,nav,.muted{display:flex;align-items:center;gap:8px;min-width:0}
  .actions,.heading{flex-wrap:wrap}
  .heading{justify-content:space-between}
  .heading a,.heading summary{display:flex;align-items:center;gap:8px;min-height:44px;color:var(--lf-accent);font:700 18px/1.1 var(--lf-heading);cursor:pointer;text-decoration:none}
  .heading summary{font:inherit;font-weight:600;font-size:13px;color:var(--lf-muted);text-decoration:underline;text-underline-offset:4px}
  .muted{z-index:5;position:absolute;inset:auto 0 auto auto;width:min(100%,360px);max-height:36dvh;overflow:auto;flex-wrap:wrap;background:var(--lf-surface);border:1px solid var(--lf-line);border-radius:var(--lf-radius);padding:12px;box-sizing:border-box}
  nav{overflow-x:auto;scrollbar-width:thin}
  button,nav a{min-height:44px;border-radius:var(--lf-radius);display:inline-flex;align-items:center;justify-content:center;gap:6px;cursor:pointer;background:var(--lf-surface);border:1px solid var(--lf-line);color:var(--lf-text);padding:6px 12px;box-sizing:border-box;font:inherit;font-weight:700;font-size:13px;text-decoration:none;overflow-wrap:anywhere}
  nav a{white-space:nowrap;max-width:90%;display:block;overflow:hidden;text-overflow:ellipsis;flex:none;line-height:30px}
  .primary,.actions button[aria-pressed=true]:not(.primary){background:var(--lf-accent);color:var(--lf-on-accent);border-color:transparent}
  .primary[aria-pressed=true]{color:var(--lf-accent);background:var(--lf-accent-wash);border-color:currentColor}
  button:disabled{opacity:.6;cursor:progress}
  p{margin:4px 0;color:var(--lf-muted);font-size:13px;line-height:1.45}
  p[role=status]{color:var(--lf-accent)}
  @media(max-width:420px){.actions{gap:4px}.actions button{font-size:12px;padding:4px 8px;gap:4px}.write{flex:1}}
</style>
