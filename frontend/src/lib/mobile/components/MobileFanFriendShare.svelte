<script lang="ts">
  import {onMount} from 'svelte';
  import {referenceAttempt,threadHref,type ShareFriend} from '../fan-stories.ts';
  import type {FanSocialPost} from '../fan-social.ts';
  import type {MobileAuthController} from '../controller.ts';
  import MobileIcon from './MobileIcon.svelte';
  let {controller,post,sending=$bindable(false)}:{controller:MobileAuthController;post:FanSocialPost;sending?:boolean}=$props();
  let query=$state(''),searched=$state(''),friends=$state<ShareFriend[]>([]),next=$state<number|null>(null);
  let selected=$state<ShareFriend|null>(null),note=$state(''),sent=$state(false),loading=$state(true);
  let enabled=$state(true),error=$state(''),failedPictures=$state<string[]>([]);
  let search:AbortController|undefined,write:AbortController|undefined;
  const attempt=referenceAttempt();
  function failure(cause:unknown){
    const status=cause&&typeof cause==='object'&&'status'in cause?cause.status:null;
    return status===429?'Περίμενε λίγο πριν στείλεις άλλο μήνυμα.':
      status===403||status===401?'Τα προσωπικά μηνύματα δεν είναι διαθέσιμα.':
      status===404||status===409?'Η ανάρτηση ή η συνομιλία δεν είναι πλέον διαθέσιμη.':
      'Η αποστολή δεν επιβεβαιώθηκε. Δοκίμασε ξανά με το ίδιο μήνυμα.';
  }
  async function load(offset=0){
    search?.abort();
    const {signal}=search=new AbortController();
    if(!offset){friends=[];next=null;searched=query.trim();}
    loading=true;error='';
    try{
      const data=await controller.getShareFriends(searched,offset,signal);
      if(signal.aborted)return;
      const used=new Set(friends.map(row=>row.member_id));
      friends=data.enabled?[...friends,...data.items.filter(row=>!used.has(row.member_id))]:[];
      enabled=data.enabled;next=data.next;
    }catch{if(!signal.aborted){friends=[];next=null;error='Η λίστα φίλων δεν φορτώθηκε.';}}
    finally{if(!signal.aborted)loading=false;}
  }
  function choose(friend:ShareFriend|null){
    if(sending)return;
    selected=friend;note='';sent=false;error='';
  }
  async function send(event:SubmitEvent){
    event.preventDefault();
    if(!selected||sending||sent||!post.signals?.can_share||post.is_story)return;
    const peer=selected.member_id,client=attempt.identify('post',post,peer,note);
    const {signal}=write=new AbortController();
    sending=true;error='';
    try{
      await controller.sendFanReference('post',post.id,post.revision,peer,client,note,signal);
      if(signal.aborted)return;
      sent=true;attempt.clear();note='';
    }catch(cause){if(!signal.aborted)error=failure(cause);}
    finally{if(!signal.aborted)sending=false;}
  }
  onMount(()=>{
    void load();
    return()=>{search?.abort();write?.abort();};
  });
</script>

{#snippet portrait(row:ShareFriend)}
  <span class="portrait">
    {#if row.avatar_url&&!failedPictures.includes(row.member_id)}
      <img src={row.avatar_url} alt="" width="44" height="44" loading="lazy"
        onerror={()=>failedPictures=[...failedPictures,row.member_id]}/>
    {:else}{row.name.trim().charAt(0)}{/if}
  </span>
  <span class="identity"><strong>{row.name}</strong><small>@{row.handle}</small></span>
{/snippet}
{#if selected}
  <div class="peer">{@render portrait(selected)}
    {#if sent}<MobileIcon name="check"/>{:else}<button type="button" disabled={sending} onclick={()=>choose(null)}>Αλλαγή</button>{/if}
  </div>
  {#if sent}
    <p role="status">Η ανάρτηση στάλθηκε σε προσωπικό μήνυμα.</p>
    <a class="send" href={threadHref(selected.member_id)}>Άνοιγμα συνομιλίας <MobileIcon name="arrow" size={18}/></a>
    <button class="more" type="button" onclick={()=>{choose(null);void load();}}>Αποστολή σε άλλον φίλο</button>
  {:else}
    <form onsubmit={send}>
      <label>Προσωπικό μήνυμα <small>Προαιρετικό</small>
        <textarea bind:value={note} rows="3" maxlength="1000" disabled={sending} placeholder="Γράψε κάτι για την ανάρτηση…"></textarea>
      </label>
      <p>Ο φίλος σου θα δει την αρχική ανάρτηση μόνο όσο έχει πρόσβαση.</p>
      <button class="send" disabled={sending} type="submit">{sending?'Αποστολή…':'Στείλε την ανάρτηση'} <MobileIcon name="arrow" size={18}/></button>
    </form>
  {/if}
{:else if !enabled&&!error}
  <p>Για να στείλεις ανάρτηση, πρέπει να επιτρέπονται τα προσωπικά μηνύματα και να έχετε ενεργό προφίλ και οι δύο.</p>
  <a class="more" href="/app?tab=home&channel=members&view=settings">Ρυθμίσεις επικοινωνίας</a>
{:else}
  <form class="search" onsubmit={event=>{event.preventDefault();void load();}}>
    <input type="search" placeholder="Όνομα ή @φίλος" aria-label="Αναζήτηση φίλου" bind:value={query} maxlength="60"/>
    <button type="submit" disabled={loading} aria-label="Αναζήτηση"><MobileIcon name="search" size={19}/></button>
  </form>
  <div class="people" aria-label="Φίλοι με ενεργά μηνύματα" role="group">
    {#each friends as row (row.member_id)}
      <button type="button" class="peer" onclick={()=>choose(row)}>{@render portrait(row)}<MobileIcon name="chevron" size={18}/></button>
    {/each}
  </div>
  {#if loading}<p role="status">Φόρτωση φίλων…</p>
  {:else if !friends.length&&!error}
    <p>{searched?'Δεν βρέθηκε φίλος με αυτό το όνομα.':'Εδώ εμφανίζονται φίλοι που ακολουθείτε ο ένας τον άλλο και έχετε ενεργά μηνύματα.'}</p>
    {#if searched}<button class="more" onclick={()=>{query='';void load();}}>Όλοι οι φίλοι</button>
    {:else}<a class="more" href="/app?tab=home&channel=community&view=friends">Φίλοι και μηνύματα</a>{/if}
  {:else if next!==null}<button type="button" class="more" onclick={()=>void load(next??0)}>Περισσότεροι φίλοι</button>{/if}
{/if}
{#if error}<p role="alert">{error}</p>{#if !selected}<button class="more" onclick={()=>void load()}>Ανανέωση</button>{/if}{/if}

<style>
  button,a,input,textarea{box-sizing:border-box;font:inherit;color:var(--lf-text);background:var(--lf-bg);border-radius:var(--lf-radius);border:1px solid var(--lf-line);padding:10px 12px;min-height:44px}
  a,button,.peer,.search{display:flex;align-items:center;gap:12px}
  button,a{justify-content:center;text-decoration:none;cursor:pointer;font-size:14px;font-weight:700}
  input,textarea{width:100%;min-width:0;font-size:16px}
  .people{max-height:42dvh;overflow-y:auto;overscroll-behavior:contain}
  .peer{width:100%;text-align:left;background:transparent;border:0;border-bottom:1px solid var(--lf-line);border-radius:0;padding:12px 4px;box-sizing:border-box}
  .peer:hover,.peer:focus-visible{background:var(--lf-accent-wash)}
  .portrait{display:grid;place-items:center;flex:none;width:44px;height:44px;border-radius:50%;overflow:hidden;color:var(--lf-accent);background:var(--lf-bg);font:800 21px/1 var(--lf-heading)}
  img{width:100%;height:100%;object-fit:cover}
  .identity{min-width:0;flex:1;display:grid;gap:4px;overflow-wrap:anywhere}
  strong{font:800 20px/1.05 var(--lf-heading)}
  label{display:block;font-size:14px;margin:12px 0}
  textarea{margin-top:8px;resize:vertical}
  p,small{font-size:13px;line-height:1.45;color:var(--lf-muted);font-weight:400}
  .send,.more{width:100%;margin-top:12px}
  .send{background:var(--lf-accent);color:var(--lf-on-accent)}
  button:disabled{opacity:.6;cursor:progress}
  p[role=status],p[role=alert]{color:var(--lf-accent)}
</style>
