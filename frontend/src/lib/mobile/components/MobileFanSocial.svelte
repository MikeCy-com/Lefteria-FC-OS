<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {ClubHomePreview} from '../club-home.ts';
  import {fanCreatorHref,fanSocialId,type FanSocialPost,type FanSocialView} from '../fan-social.ts';
  import {mixFanFeed} from '../fan-social-feed.ts';
  import {confirmFollowChange,deletionKey} from '../fan-action-guards.ts';
  import {leaseFanAdvertisements,liveFanAdvertisements,fanAdvertisementDeadline,type FanAdLease} from '../fan-advertisements.ts';
  import type {FanReel} from '../fan-reels.ts';
  import type {NetworkMember} from '../fan-community-network.ts';
  import {FAN_PUBLICATION_LABELS,publicationKey,type FanPublication,type FanPublishingFeed} from '../fan-club-publications.ts';
  import {publicAppHref} from '../navigation.ts';
  import PublicImage from '../../public/PublicImage.svelte';
  import RecordActions from '../../public/RecordActions.svelte';
  import MobileIcon from './MobileIcon.svelte';
  import MobilePolls from './MobilePolls.svelte';
  import MobileReelVideo from './MobileReelVideo.svelte';
  import MobileFanSocialMedia from './MobileFanSocialMedia.svelte';
  import MobileFanSocialComposer from './MobileFanSocialComposer.svelte';
  import MobileFanSocialComments from './MobileFanSocialComments.svelte';
  import MobileFanSocialConnections from './MobileFanSocialConnections.svelte';
  import MobileFanAdvertisement from './MobileFanAdvertisement.svelte';

  let {controller,params,preview=null,onNavigate}:{controller:MobileAuthController;params:Pick<URLSearchParams,'get'>;preview?:ClubHomePreview|null;onNavigate:(href:string)=>void|Promise<void>}=$props();
  const mode=$derived(params.get('view')??'for-you');
  const view=$derived<FanSocialView>(mode==='mine'||mode==='following'?mode:'for-you');
  const connectionMode=$derived(mode==='discover'||mode==='friends'||mode==='connections'?mode:null);
  const author=$derived(fanSocialId(params.get('author'))?params.get('author'):null);
  const official=$derived(params.get('official')==='lefteria_fc_academy'?'lefteria_fc_academy':params.get('official')==='lefteria_fc'?'lefteria_fc':null);
  let posts=$state<FanSocialPost[]>([]),reels=$state<FanReel[]>([]),publications=$state<FanPublication[]>([]),officials=$state<string[]>([]);
  let loading=$state(true),loadingMore=$state(false),next=$state<number|null>(null),limit=$state(8),error=$state(''),publicError=$state(''),notice=$state(''),busy=$state('');
  let composer=$state(false),editPost=$state<FanSocialPost|null>(null),comments=$state<string|null>(null),confirmDelete=$state<string|null>(null),member=$state<NetworkMember|null>(null),viewport=$state<HTMLElement>(),main=$state<HTMLElement>(),feedHeight=$state<number|null>(null);
  let alive=false,loadVersion=0,editorVersion=0,request:AbortController|null=null,order=$state<string[]>([]);
  let adLease=$state<FanAdLease|null>(null),adClock=$state(0),adError=$state('');
  let adRequest:AbortController|null=null,adVersion=0,adDeadlineTimer:ReturnType<typeof setTimeout>|undefined;
  const advertisements=$derived(liveFanAdvertisements(adLease,adClock));
  const cards=$derived(mixFanFeed({posts,publications,reels,preview,view,author,official,followedOfficials:officials,advertisements,organicOrder:order}));
  const shown=$derived(cards.slice(0,limit));
  function pendingDeletion(post:FanSocialPost){
    return !!confirmDelete&&confirmDelete===deletionKey($controller.user?.id,post);
  }
  $effect(()=>{
    if(confirmDelete&&!shown.some(card=>card.kind==='creator'&&pendingDeletion(card.post)))confirmDelete=null;
  });
  const title=$derived(author?member?.display_name??'Δημοσιεύσεις μέλους':official?(official==='lefteria_fc'?'Λευτεριά FC':'Ακαδημία Λευτεριάς'):view==='mine'?'Οι στιγμές μου':view==='following'?'Ακολουθείς':'Για εσένα');
  const mutedMedia=$derived(composer||!!comments||!!confirmDelete);
  function href(nextView='for-you'){return '/app?'+new URLSearchParams({tab:'home',channel:'community',view:nextView});}
  function publicationHref(item:FanPublication){
    if(item.kind==='story'||item.kind==='announcement')return publicAppHref('news',{article:item.articleSlug??item.id,organization_id:item.owner});
    if(item.kind==='product')return publicAppHref('shop',{catalog:'merchandise',organization_id:item.owner});
    if(item.kind==='event')return publicAppHref('events',{organization_id:item.owner});
    return '/app?'+new URLSearchParams({tab:'home',publication:publicationKey(item)});
  }
  const ownerName=(owner:string)=>owner==='lefteria_fc'?'ΛΕΥΤΕΡΙΑ FC':'ΑΚΑΔΗΜΙΑ ΛΕΥΤΕΡΙΑΣ';
  const audienceName={private:'Μόνο εγώ',followers:'Ακόλουθοι',friends:'Φίλοι',public:'Κοινότητα'};
  const stateName={draft:'Πρόχειρο',checking:'Αυτόματος έλεγχος',pending:'Χρειάζεται έλεγχο περιεχομένου',published:'Δημοσιευμένη',rejected:'Χρειάζεται αλλαγές'};
  const date=(value:string)=>new Date(value).toLocaleDateString('el-CY',{timeZone:'Asia/Nicosia',day:'numeric',month:'short'});
  const money=(value:number)=>new Intl.NumberFormat('el-CY',{style:'currency',currency:'EUR'}).format(value);
  function fail(cause:unknown){
    const status=cause&&typeof cause==='object'&&'status'in cause?cause.status:null;
    return status===409?'Η ανάρτηση άλλαξε. Ανανέωσε για να συνεχίσεις.':status===403?'Ολοκλήρωσε τον έλεγχο του προφίλ σου για συμμετοχή στην κοινότητα.':status===429?'Δοκίμασε ξανά σε λίγο.':'Η ενέργεια δεν επιβεβαιώθηκε. Δοκίμασε ξανά.';
  }
  function scheduleAdDeadline(){
    clearTimeout(adDeadlineTimer);adClock=performance.now();
    if(adLease&&adClock>=adLease.deadline)adLease=null;
    const deadline=fanAdvertisementDeadline(adLease,adClock);
    if(deadline!==null)adDeadlineTimer=setTimeout(()=>{if(alive)scheduleAdDeadline();},Math.max(1,deadline-adClock));
  }
  async function refreshAdvertisements(){
    if(adRequest||connectionMode||author||view==='mine'||official)return;
    const current=++adVersion,abort=new AbortController(),started=performance.now();adRequest=abort;
    const timeout=setTimeout(()=>abort.abort(),15000);
    try{const page=await controller.getFanAdvertisements(abort.signal);if(alive&&current===adVersion){adLease=leaseFanAdvertisements(page,started,performance.now());adError='';scheduleAdDeadline();}}
    catch(cause){if(alive&&current===adVersion){adLease=null;adError='Οι ενημερώσεις συνεργασιών δεν είναι προσωρινά διαθέσιμες.';scheduleAdDeadline();}}
    finally{clearTimeout(timeout);if(current===adVersion)adRequest=null;}
  }
  function unavailableAdvertisement(id:string){if(adLease)adLease={...adLease,items:adLease.items.filter(row=>row.id!==id)};scheduleAdDeadline();}
  async function load(){
    confirmDelete=null;
    const revision=++loadVersion;loading=true;loadingMore=false;error='';publicError='';order=[];request?.abort();request=new AbortController();const abort=request;
    adVersion++;adRequest?.abort();adRequest=null;adLease=null;adError='';scheduleAdDeadline();
    const includeOfficial=!author&&view!=='mine';
    void refreshAdvertisements();
    const result=await Promise.allSettled([
      controller.getFanSocialFeed(view,0,author),
      includeOfficial?fetch('/app/fan-feed.json',{credentials:'omit',cache:'no-store',signal:abort.signal}).then(async response=>{if(!response.ok)throw Error('public');return await response.json() as FanPublishingFeed;}):Promise.resolve(null),
      includeOfficial?controller.getFanReels():Promise.resolve(null),
      includeOfficial&&view==='following'?controller.getFanSocialTargets('official','following'):Promise.resolve(null),
      author?controller.findFanMembers('member','',author):Promise.resolve(null)
    ]);
    if(!alive||revision!==loadVersion)return;
    const [social,published,clips,followed,identity]=result;
    if(social.status==='fulfilled'){posts=social.value.items;next=social.value.next_offset;}else{posts=[];next=null;error=fail(social.reason);}
    if(published.status==='fulfilled'){publications=published.value?.items??[];if(published.value?.partial)publicError='Μερικές δημοσιεύσεις του συλλόγου δεν είναι διαθέσιμες.';}else{publications=[];publicError='Οι δημοσιεύσεις του συλλόγου δεν φορτώθηκαν.';}
    if(clips.status==='fulfilled')reels=clips.value?.items??[];else{reels=[];publicError=publicError||'Τα βίντεο του συλλόγου δεν φορτώθηκαν.';}
    if(followed.status==='fulfilled')officials=followed.value?.items.filter(row=>row.relationship==='active').map(row=>row.id)??[];
    else{officials=[];error='Οι σελίδες που ακολουθείς δεν φορτώθηκαν. Ανανέωσε τη ροή.';}
    if(identity.status==='fulfilled')member=identity.value?.items.find(row=>row.member_id===author)??null;
    const selected=params.get('post');
    if(selected&&fanSocialId(selected)&&params.get('write')!=='1'){
      try{const post=await controller.getFanSocialPost(selected);if(alive&&revision===loadVersion)posts=[post,...posts.filter(row=>row.id!==post.id)];}
      catch(cause){if(alive&&revision===loadVersion)error=fail(cause);}
    }
    if(!alive||revision!==loadVersion)return;loading=false;
    if(params.get('write')==='1'&&!composer){
      const id=params.get('post'),editRevision=editorVersion;
      const current=()=>alive&&revision===loadVersion&&editRevision===editorVersion&&!composer&&params.get('write')==='1'&&params.get('post')===id;
      if(id&&fanSocialId(id)){
        try{
          const post=await controller.getFanSocialPost(id);
          if(current()){
            if(post.own)openComposer(post);
            else error='Δεν έχεις πρόσβαση στην επεξεργασία αυτής της ανάρτησης.';
          }
        }catch(cause){if(current())error=fail(cause);}
      }else if(!id&&current())openComposer(null);
    }
  }
  async function more(){
    if(!alive||loading||loadingMore)return;
    if(limit<cards.length){limit+=8;return;}
    if(next===null)return;
    const revision=loadVersion,cursor=next;loadingMore=true;
    const current=()=>alive&&revision===loadVersion;
    try{
      const page=await controller.getFanSocialFeed(view,cursor,author);
      if(current()&&next===cursor){
        order=cards.filter(card=>card.kind!=='advertisement').map(card=>card.key);
        posts=[...posts,...page.items.filter(row=>!posts.some(old=>old.id===row.id))];next=page.next_offset;limit+=8;
      }
    }catch(cause){if(current()&&next===cursor)error=fail(cause);}
    finally{if(current())loadingMore=false;}
  }
  function unavailable(id:string){posts=posts.filter(row=>row.id!==id);if(comments===id)comments=null;notice='Μια ανάρτηση δεν είναι πλέον διαθέσιμη.';}
  function saved(post:FanSocialPost){posts=posts.some(row=>row.id===post.id)?posts.map(row=>row.id===post.id?post:row):view==='mine'?[post,...posts]:posts;}
  async function refreshPost(id:string){try{const post=await controller.getFanSocialPost(id);if(alive)saved(post);}catch(cause){if(alive&&cause&&typeof cause==='object'&&'status'in cause&&(cause.status===404||cause.status===403||cause.status===401))unavailable(id);}}
  async function like(post:FanSocialPost){if(busy)return;busy=post.id;error='';try{const result=await controller.setFanSocialLike(post.id,!post.liked);if(alive)saved({...post,...result});}catch(cause){if(alive)error=fail(cause);}finally{if(alive)busy='';}}
  async function remove(post:FanSocialPost){if(busy||loading||!post.own||!pendingDeletion(post))return;busy=post.id;error='';try{await controller.removeFanSocialPost(post.id,post.revision);if(alive){posts=posts.filter(row=>row.id!==post.id);confirmDelete=null;notice='Η ανάρτηση διαγράφηκε.';}}catch(cause){if(alive)error=fail(cause);}finally{if(alive)busy='';}}
  async function share(post:FanSocialPost){
    const url=new URL('/app?tab=home&channel=community&post='+post.id,location.origin).href;
    try{if(navigator.share)await navigator.share({title:'Μια στιγμή από τη Λευτεριά',url});else{await navigator.clipboard.writeText(url);notice='Ο σύνδεσμος αντιγράφηκε. Η πρόσβαση παραμένει όπως την επέλεξε ο δημιουργός.';}}catch(cause){if(!(cause instanceof DOMException&&cause.name==='AbortError'))notice='Η κοινοποίηση δεν είναι διαθέσιμη σε αυτόν τον φυλλομετρητή.';}
  }
  async function followMember(){if(!member||busy||!confirmFollowChange(member.relationship))return;busy=member.member_id;try{await controller.changeFanSocialFollow('fan',member.member_id,member.relationship==='none'?'follow':'unfollow');if(alive){const page=await controller.findFanMembers('member','',member.member_id);if(alive)member=page.items[0]??null;}}catch(cause){if(alive)error=fail(cause);}finally{if(alive)busy='';}}
  function openComposer(post:FanSocialPost|null){editorVersion++;editPost=post;composer=true;}
  function closeComposer(){editorVersion++;composer=false;editPost=null;if(params.get('write')==='1')void onNavigate(href('mine'));}
  function reveal(){if(viewport&&viewport.scrollTop+viewport.clientHeight>=viewport.scrollHeight-120&&!loading&&!loadingMore&&limit<cards.length)limit+=8;}
  onMount(()=>{
    alive=true;if(!connectionMode)void load();
    const measure=()=>{if(!viewport||innerWidth>767){feedHeight=null;return;}const bottom=document.querySelector('[data-testid="bottom-nav"]')?.getBoundingClientRect().top??innerHeight;const height=Math.max(280,Math.floor(bottom-viewport.getBoundingClientRect().top-10));if(feedHeight!==height)feedHeight=height;};
    const size=new ResizeObserver(measure);if(main)size.observe(main);window.addEventListener('resize',measure);measure();
    let checking=false;
    const check=async()=>{
      if(document.hidden||checking||!viewport)return;
      scheduleAdDeadline();
      const bounds=viewport.getBoundingClientRect(),top=Math.max(bounds.top,0),bottom=Math.min(bounds.bottom,innerHeight);
      const ids=composer?[]:Array.from(viewport.querySelectorAll<HTMLElement>('[data-post-id]')).filter(node=>{const box=node.getBoundingClientRect();return box.bottom>top&&box.top<bottom;}).slice(0,2).map(node=>node.dataset.postId!);
      checking=true;try{await Promise.allSettled([refreshAdvertisements(),...ids.map(refreshPost)]);}finally{checking=false;}
    };
    const visibility=()=>{adVersion++;adRequest?.abort();adRequest=null;adLease=null;scheduleAdDeadline();if(!document.hidden){void refreshAdvertisements();void check();}};
    document.addEventListener('visibilitychange',visibility);const timer=setInterval(check,25000);
    return()=>{alive=false;loadVersion++;request?.abort();adVersion++;adRequest?.abort();clearTimeout(adDeadlineTimer);clearInterval(timer);size.disconnect();window.removeEventListener('resize',measure);document.removeEventListener('visibilitychange',visibility);};
  });
</script>

<section class="community" data-testid="fan-social-home">
  <aside class="community-rail" aria-label="Η κοινότητά σου"><div class="rail-brand"><MobileIcon name="crest" size={32}/><span>ΜΙΑ ΟΜΑΔΑ.<br/><strong>ΜΙΑ ΚΕΡΚΙΔΑ.</strong></span></div>
    <a class:chosen={!connectionMode&&view==='for-you'} href={href()}><MobileIcon name="home"/>Για εσένα</a><a class:chosen={!connectionMode&&view==='following'} href={href('following')}><MobileIcon name="users"/>Ακολουθείς</a>
    <a class:chosen={mode==='discover'} href={href('discover')}><MobileIcon name="search"/>Ανακάλυψε</a><a class:chosen={mode==='friends'} href={href('friends')}><MobileIcon name="messages"/>Φίλοι & μηνύματα</a>
    <a class:chosen={view==='mine'} href={href('mine')}><MobileIcon name="grid"/>Οι στιγμές μου</a><a href="/app?tab=profile"><MobileIcon name="user"/>Το προφίλ μου</a>
    <a class="create" href={href('mine')+'&write=1'}><MobileIcon name="plus"/>Νέα στιγμή</a><a class="rail-shop" href={publicAppHref('shop',{catalog:'merchandise'})}><MobileIcon name="bag"/><span>Φόρεσε την ομάδα σου<small>Το επίσημο κατάστημα</small></span><MobileIcon name="arrow" size={17}/></a>
    <small class="rail-note">Η δική σου γωνιά για την ομάδα, τις στιγμές και τους ανθρώπους της.</small>
  </aside>
  <div class="community-main" bind:this={main}>
    <header class="community-top"><div><span class="eyebrow">Η ΚΕΡΚΙΔΑ ΤΗΣ ΛΕΥΤΕΡΙΑΣ</span><h1>{connectionMode?'Η κοινότητά μας':title}</h1></div><div class="top-actions"><a href={href('discover')} aria-label="Αναζήτηση κοινότητας"><MobileIcon name="search"/></a><a href={href('friends')} aria-label="Φίλοι και μηνύματα"><MobileIcon name="messages"/></a>{#if !connectionMode}<button aria-label="Ανανέωση ροής" disabled={loading} onclick={()=>void load()}><MobileIcon name="refresh" size={18}/></button>{/if}</div></header>
    <nav class="feed-tabs" aria-label="Ροή κοινότητας"><a aria-current={!connectionMode&&view==='for-you'?'page':undefined} href={href()}>Για εσένα</a><a aria-current={!connectionMode&&view==='following'?'page':undefined} href={href('following')}>Ακολουθείς</a><a aria-current={mode==='friends'?'page':undefined} href={href('friends')}>Φίλοι</a><a aria-current={view==='mine'?'page':undefined} href={href('mine')}>Οι στιγμές μου</a></nav>
    {#if connectionMode}<MobileFanSocialConnections {controller} mode={connectionMode==='connections'?'following':connectionMode} initialQuery={params.get('q')??''}/>
    {:else}
      {#if author&&member}<div class="creator-profile"><div class="creator-avatar"><MobileIcon name="user" size={24}/></div><div><h2>{member.display_name}</h2><span>@{member.handle}</span><p>{member.bio}</p></div><div class="creator-actions">{#if member.allows_follows||member.relationship!=='none'}<button disabled={!!busy} onclick={()=>void followMember()}>{member.relationship==='active'?'Ακολουθείς ✓':member.relationship==='pending'?'Ακύρωση αιτήματος':'Ακολούθησε'}</button>{/if}{#if member.can_message}<a href={'/app?tab=home&channel=members&view=thread&member='+member.member_id}>Μήνυμα</a>{/if}<a href={'/app?tab=home&channel=members&view=member&member='+member.member_id}>Σύνδεση & ορατότητα</a></div></div>{/if}
      {#if view==='mine'}<div class="mine-intro"><p>Τα πρόχειρά σου παραμένουν ιδιωτικά. Επίλεξε κοινό και δημοσίευσε ό,τι θέλεις να μοιραστείς.</p><a href={href('mine')+'&write=1'}><MobileIcon name="plus" size={18}/>Νέα στιγμή</a></div>{/if}
      {#if error||publicError||adError}<div class="feed-warning" role="status"><p>{error||publicError||adError}</p><button disabled={loading} onclick={()=>void load()}>Ανανέωση</button>{#if error}<a href="/app?tab=home&channel=members&view=settings">Το προφίλ της κοινότητας</a>{/if}</div>{/if}
      {#if notice}<div class="feed-notice" role="status">{notice}<button aria-label="Κλείσιμο ενημέρωσης" onclick={()=>notice=''}><MobileIcon name="close" size={16}/></button></div>{/if}
      <!-- svelte-ignore a11y_no_noninteractive_tabindex (Scrollable feed supports native keyboard scrolling.) -->
      <section class="feed-viewport" bind:this={viewport} style:--slide-height={feedHeight===null?undefined:feedHeight+'px'} onscroll={reveal} aria-label="Δημοσιεύσεις κοινότητας" tabindex="0">
        {#if loading&&!cards.length}<div class="feed-empty" role="status"><MobileIcon name="crest" size={36}/><p>Η κερκίδα ετοιμάζεται…</p></div>{/if}
        {#each shown as card,index(card.key)}
          {#if card.kind==='creator'}{@const post=card.post}
            <article class="feed-card creator-card" class:has-media={!!post.video||!!post.images.length} data-testid="fan-social-post" data-post-id={post.id}>
              <header class="card-author"><a href={post.own?'/app?tab=profile':post.author.member_id?fanCreatorHref(post.author.member_id):href()}><span class="avatar">{#if post.author.avatar_url}<img src={post.author.avatar_url} alt=""/>{:else}<MobileIcon name="user" size={20}/>{/if}</span><span><strong>{post.author.display_name}</strong><small>{post.author.handle?'@'+post.author.handle:'Φίλαθλος'} · {date(post.created_at)}</small></span></a>{#if post.own}<span class="post-state">{stateName[post.state]}<small>{audienceName[post.audience]}</small></span>{/if}</header>
              {#if post.video||post.images.length}<div class="creator-media"><MobileFanSocialMedia {controller} {post} active={!mutedMedia} onUnavailable={()=>unavailable(post.id)}/></div>{:else}<div class="text-moment"><MobileIcon name="crest" size={32}/><p>{post.body}</p></div>{/if}
              <footer class="creator-caption">{#if (post.video||post.images.length)&&post.body}<p>{post.body}</p>{/if}{#if post.tags.length}<div class="post-tags">{#each post.tags as tag}<span>#{tag.replace(/^#/,'')}</span>{/each}</div>{/if}
                <div class="post-actions">{#if post.state==='published'}<button class:liked={post.liked} disabled={!!busy} aria-pressed={post.liked} aria-label="Μου αρέσει" onclick={()=>void like(post)}><span aria-hidden="true">{post.liked?'♥':'♡'}</span>{post.likes_count}</button><button aria-label="Σχόλια" onclick={()=>comments=post.id}><MobileIcon name="messages" size={21}/>{post.comments_count}</button><button aria-label="Κοινοποίηση συνδέσμου" onclick={()=>void share(post)}><MobileIcon name="arrow" size={20}/></button>{/if}
                  {#if post.own}
                    <RecordActions label="Δική μου ανάρτηση" context={$controller.user?.id+':'+$controller.user?.role+':'+post.id+':'+post.revision+':'+post.state} disabled={loading||!!busy||!!confirmDelete}>
                      {#snippet more()}
                        <button type="button" disabled={!!busy} onclick={()=>openComposer(post)}>Επεξεργασία ανάρτησης</button>
                        <button type="button" data-danger disabled={!!busy} onclick={()=>confirmDelete=deletionKey($controller.user?.id,post)}>Διαγραφή ανάρτησης</button>
                      {/snippet}
                    </RecordActions>
                  {/if}
                </div>
              </footer>
              {#if post.own&&pendingDeletion(post)}<div class="delete-confirm" role="alert"><strong>Διαγραφή αυτής της ανάρτησης;</strong><p>Η ανάρτηση και το περιεχόμενό της θα αφαιρεθούν.</p><div><button disabled={!!busy} onclick={()=>confirmDelete=null}>Ακύρωση</button><button disabled={!!busy} onclick={()=>void remove(post)}>Διαγραφή ανάρτησης</button></div></div>{/if}
            </article>
          {:else if card.kind==='advertisement'}
            <article class="feed-card advertisement-card" data-testid="fan-advertisement" data-ad-id={card.advertisement.id} data-ad-revision={card.advertisement.revision}><MobileFanAdvertisement {controller} advertisement={card.advertisement} active={!mutedMedia} onUnavailable={unavailableAdvertisement}/></article>
          {:else if card.kind==='reel'}{@const reel=card.reel}
            <article class="feed-card official-reel" data-testid="fan-reel-preview"><header class="card-author"><a href={href()+'&official='+reel.organization_id}><span class="avatar official"><MobileIcon name="crest"/></span><span><strong>{ownerName(reel.organization_id)} ✓</strong><small>Επίσημο βίντεο · {date(reel.published_at)}</small></span></a></header>
              <div class="official-video">{#if reel.provider==='direct'}<MobileReelVideo src={reel.media_url} title={reel.title} active={!mutedMedia}/>{:else}<a href={'/app?tab=home&channel=reels&reel='+reel.id}><MobileIcon name="film" size={50}/><strong>{reel.title}</strong><span>Πάτησε για προβολή βίντεο</span></a>{/if}</div>
              <a class="reel-caption" data-testid="fan-reel-open" href={'/app?tab=home&channel=reels&reel='+reel.id}><span><h2>{reel.title}</h2><p>{reel.caption}</p><small>♡ {reel.likes_count} · {reel.comments_count} σχόλια</small></span><MobileIcon name="arrow"/></a></article>
          {:else if card.kind==='publication'}{@const item=card.publication}
            <article class="feed-card publication" class:illustrated={!!item.image} data-kind={item.kind}>
              <a href={publicationHref(item)} data-testid="fan-publication-link"><div class="publication-media">{#if item.image}<PublicImage src={item.image} alt={item.kind==='product'?item.title:''} eager={index===0}/>{:else}<MobileIcon name={item.kind==='event'?'calendar':item.kind==='announcement'?'bell':item.kind==='product'?'bag':'crest'} size={64}/>{/if}</div>
                <div class="publication-caption"><p class="publication-label"><span>{FAN_PUBLICATION_LABELS[item.kind]}</span><span>{ownerName(item.owner)}</span></p><h2>{item.title}</h2>{#if item.summary}<p class="excerpt">{item.summary}</p>{/if}
                  {#if item.kind==='product'}<div class="product-price">{#if item.priceEur!==undefined}<strong>{money(item.priceEur)}</strong>{/if}<span>{item.inStock===true?'Διαθέσιμο':item.inStock===false?'Εκτός αποθέματος':'Δες διαθεσιμότητα'}</span></div>{#if item.sizes?.length}<p class="product-sizes">{item.sizes.join(' · ')}</p>{/if}<span class="publication-cta">Στο επίσημο κατάστημα <MobileIcon name="bag" size={20}/></span>
                  {:else}<span class="publication-cta">{item.kind==='event'?'Δες την εκδήλωση':item.kind==='sponsor'?'Γνώρισε τον χορηγό':'Περισσότερα'}<MobileIcon name="arrow" size={20}/></span>{/if}
                  {#if item.date}<time datetime={item.date}>{date(item.date)}{item.location?' · '+item.location:''}</time>{/if}
                </div></a></article>
          {:else if card.kind==='match'}{@const match=card.match}
            <article class="feed-card match-card" data-testid="mobile-club-next-match"><span class="eyebrow">{match.status==='Live'?'ΖΩΝΤΑΝΑ':match.status==='Half Time'?'ΗΜΙΧΡΟΝΟ':'Η ΕΠΟΜΕΝΗ ΜΑΣ ΣΤΙΓΜΗ'}</span><MobileIcon name="crest" size={64}/><time datetime={match.date}>{date(match.date)}</time><h2>{match.home}<span>{match.score??'VS'}</span>{match.away}</h2><a class="match-main" href={match.slug?publicAppHref('matches',{match:match.slug}):publicAppHref('fixtures')}>Όλα για τον αγώνα <MobileIcon name="arrow"/></a><div class="match-actions"><a href="/app?tab=predict"><MobileIcon name="target" size={18}/>Κάνε πρόβλεψη</a><a href="/app?tab=potm"><MobileIcon name="star" size={18}/>Ψήφισε MVP</a></div></article>
          {:else}<div class="feed-polls"><MobilePolls {controller} inFeed organization={card.owner} title={card.owner==='lefteria_fc'?'Η γνώμη της κερκίδας':'Η φωνή της Ακαδημίας'}/></div>{/if}
        {/each}
        {#if !loading&&!cards.some(card=>card.kind!=='polls')&&!error}<div class="feed-empty"><MobileIcon name="users" size={42}/><h2>{view==='following'?'Φτιάξε τη δική σου κερκίδα':view==='mine'?'Κράτησε την πρώτη σου στιγμή':'Η κοινότητα ξεκινά εδώ'}</h2><p>{view==='following'?'Ακολούθησε τις επίσημες σελίδες, φίλους και παίκτες για να βλέπεις τις δημοσιεύσεις τους.':view==='mine'?'Δημιούργησε μια ανάρτηση με βίντεο, φωτογραφίες ή ένα μήνυμα.':'Οι δημοσιεύσεις της κοινότητας εμφανίζονται εδώ.'}</p><a href={view==='mine'?href('mine')+'&write=1':href('discover')}>{view==='mine'?'Δημιουργία ανάρτησης':'Ανακάλυψε προφίλ'}</a></div>{/if}
        {#if limit<cards.length||next!==null}<button class="load-more" disabled={loading||loadingMore} onclick={()=>void more()}>{loadingMore?'Φόρτωση…':'Περισσότερες στιγμές'}</button>{/if}
      </section>
    {/if}
  </div>
  <aside class="community-side"><div class="side-card"><span class="eyebrow">Η ΔΙΚΗ ΣΟΥ ΦΩΝΗ</span><h2>Πιο κοντά<br/>στην ομάδα.</h2><p>Μοιράσου μια στιγμή. Βρες τους φίλους σου. Ζήσε κάθε αγώνα μαζί μας.</p><a href={href('discover')}>Βρες την κοινότητα <MobileIcon name="arrow" size={18}/></a></div><nav><a href="/app?tab=predict"><MobileIcon name="target"/>Προβλέψεις αγώνων</a><a href="/app?tab=potm"><MobileIcon name="star"/>Ο παίκτης του αγώνα</a><a href="/app?tab=home&channel=reels"><MobileIcon name="film"/>Όλα τα βίντεο συλλόγου</a><a href={href('connections')}><MobileIcon name="users"/>Οι συνδέσεις μου</a><a href="/app?tab=home&channel=mine"><MobileIcon name="book"/>Ιδιωτικό αρχείο αναρτήσεων</a></nav><p>Λευτεριά FC<br/><span>Η ομάδα μας. Η ιστορία μας.</span></p></aside>
</section>
{#if composer}<MobileFanSocialComposer {controller} initial={editPost} onClose={closeComposer} onSaved={saved}/>{/if}
{#if comments}<MobileFanSocialComments {controller} postId={comments} onClose={()=>comments=null} onChanged={()=>comments&&void refreshPost(comments)} onUnavailable={()=>comments&&unavailable(comments)}/>{/if}

<style>
  .community{display:grid;grid-template-columns:190px minmax(0,620px) minmax(180px,230px);gap:24px;width:min(100%,1120px);margin:auto;color:var(--lf-text);grid-column:1/-1}.community-main{min-width:0}.community-rail,.community-side{align-self:start;position:sticky;top:24px}.community-rail{display:grid;gap:4px;padding-top:12px}.rail-brand{display:flex;align-items:center;gap:10px;padding:0 6px 24px;color:var(--lf-accent)}.rail-brand span{font:600 19px/1.1 var(--lf-heading)}.rail-brand strong{color:var(--lf-text);font-weight:800}.community a{text-decoration:none;color:inherit}.community-rail>a,.community-side nav a{display:flex;align-items:center;gap:12px;min-height:48px;padding:8px 12px;border-radius:var(--lf-radius);font-size:13px;font-weight:600}.community-rail>a.chosen{color:var(--lf-accent);background:var(--lf-accent-wash)}.community-rail>a.create{margin-top:16px;background:var(--lf-accent);color:var(--lf-on-accent);justify-content:center}.rail-shop{margin-top:24px;border:1px solid var(--lf-line)}.rail-shop small{display:block;color:var(--lf-muted);font-size:10px;margin-top:3px}.rail-note{font-size:11px;line-height:1.6;color:var(--lf-muted);padding:16px 10px}.community-top{display:flex;align-items:center;justify-content:space-between;gap:12px;padding:8px 0 16px}.eyebrow{font-size:10px;font-weight:700;letter-spacing:.1em;color:var(--lf-accent)}h1{font:800 var(--lf-page-title)/1.1 var(--lf-heading);margin:4px 0 0}.top-actions{display:flex;gap:4px}.top-actions a,.top-actions button{display:grid;place-items:center;min-width:44px;min-height:44px;padding:8px}.feed-tabs{display:flex;gap:20px;overflow-x:auto;border-bottom:1px solid var(--lf-line);margin-bottom:14px}.feed-tabs a{flex:none;min-height:46px;align-content:center;border-bottom:2px solid transparent;font-size:13px;font-weight:700;color:var(--lf-muted)}.feed-tabs a[aria-current]{color:var(--lf-text);border-color:var(--lf-accent)}button{min-height:44px;padding:8px 12px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);background:var(--lf-surface);color:var(--lf-text);font:inherit;cursor:pointer}button:disabled{opacity:.55;cursor:default}.feed-viewport{display:flex;flex-direction:column;gap:16px;outline-offset:3px}.feed-card{position:relative;flex:none;min-width:0;overflow:hidden;border:1px solid var(--lf-line);border-radius:14px;background:var(--lf-surface)}.card-author{display:flex;justify-content:space-between;align-items:center;gap:10px;padding:14px 16px}.card-author>a{display:flex;align-items:center;gap:10px;min-width:0}.card-author strong{display:block;font-size:13px;overflow-wrap:anywhere}.card-author small{display:block;font-size:10px;color:var(--lf-muted);margin-top:3px}.avatar{display:grid;place-items:center;width:36px;height:36px;flex:none;border-radius:50%;border:1px solid var(--lf-line);background:var(--lf-bg);overflow:hidden}.avatar img{width:100%;height:100%;object-fit:cover}.avatar.official{color:var(--lf-accent);border-color:var(--lf-brand-edge)}.post-state{font-size:10px;color:var(--lf-accent);text-align:right}.post-state small{font-size:9px}.creator-media,.official-video{height:clamp(280px,58dvh,580px);min-height:0;background:var(--lf-bg)}.text-moment{display:grid;align-content:center;justify-items:center;min-height:300px;padding:32px;background:radial-gradient(ellipse at top, var(--lf-accent-wash),transparent 80%)}.text-moment>p{font:700 clamp(24px,4vw,36px)/1.2 var(--lf-heading);white-space:pre-wrap;overflow-wrap:anywhere;width:100%;text-align:center}.text-moment :global(svg){color:var(--lf-accent);opacity:.7}.creator-caption{padding:10px 16px 12px}.creator-caption>p{margin:0 0 8px;white-space:pre-wrap;overflow-wrap:anywhere;font-size:14px;line-height:1.5}.post-tags{display:flex;flex-wrap:wrap;gap:8px;color:var(--lf-accent);font-size:12px}.post-actions{display:flex;align-items:center;gap:6px;flex-wrap:wrap}.post-actions>button{display:flex;align-items:center;gap:6px;border:0;background:none;font-size:12px;padding:8px}.post-actions>button>span{font-size:29px;line-height:1}.post-actions .liked{color:var(--lf-accent)}.post-actions :global([data-record-actions]){margin-inline-start:auto}.delete-confirm{position:absolute;inset:auto 0 0;z-index:3;padding:24px;background:var(--lf-bg);border-top:2px solid var(--lf-accent)}.delete-confirm p{font-size:13px}.delete-confirm>div{display:flex;gap:10px}.official-video>a{display:grid;height:100%;place-content:center;justify-items:center;gap:20px;padding:24px;text-align:center;background:radial-gradient(ellipse at top,var(--lf-accent-wash),transparent 80%)}.official-video :global(svg){color:var(--lf-accent)}.official-video strong{font:700 32px/1.1 var(--lf-heading)}.official-video span{font-size:12px;color:var(--lf-muted)}.reel-caption{display:flex;align-items:center;justify-content:space-between;padding:18px;gap:12px}.reel-caption h2,.publication h2{font:800 clamp(24px,3vw,32px)/1.08 var(--lf-heading);margin:0;overflow-wrap:anywhere}.reel-caption p{font-size:12px;line-height:1.5;margin:6px 0;color:var(--lf-muted)}.reel-caption small{font-size:11px;color:var(--lf-accent)}.reel-caption> :global(svg){flex:none;color:var(--lf-accent)}.publication>a{display:flex;flex-direction:column;min-height:380px}.publication-media{height:300px;display:grid;place-items:center;background:var(--lf-bg);color:var(--lf-accent)}.publication-media :global(img){width:100%;height:100%;object-fit:cover}.publication-caption{padding:20px}.publication-label{display:flex;justify-content:space-between;gap:10px;flex-wrap:wrap;margin:0 0 10px;font-size:9px;font-weight:700;letter-spacing:.06em;color:var(--lf-muted)}.publication-label span:first-child{color:var(--lf-accent)}.publication .excerpt{display:-webkit-box;-webkit-line-clamp:3;line-clamp:3;-webkit-box-orient:vertical;overflow:hidden;font-size:13px;line-height:1.5;margin:8px 0;color:var(--lf-muted)}.publication-cta{display:flex;align-items:center;justify-content:space-between;gap:10px;margin-top:16px;font-size:12px;font-weight:700;color:var(--lf-accent)}.publication time{display:block;margin-top:10px;font-size:11px;color:var(--lf-muted)}.publication[data-kind=product] .publication-media{background:var(--lf-paper);padding:24px}.publication[data-kind=product] .publication-media :global(img){object-fit:contain;mix-blend-mode:multiply}.product-price{display:flex;align-items:baseline;gap:12px;margin-top:12px}.product-price strong{font:800 30px/1 var(--lf-heading);color:var(--lf-accent)}.product-price span,.product-sizes{font-size:11px;color:var(--lf-muted)}.publication[data-kind=sponsor] .publication-media{padding:32px;background:var(--lf-paper)}.publication[data-kind=sponsor] .publication-media :global(img){object-fit:contain}.match-card{display:flex;flex-direction:column;align-items:center;justify-content:center;min-height:440px;padding:32px 24px;gap:16px;text-align:center;background:radial-gradient(ellipse at top,var(--lf-accent-wash),transparent 85%)}.match-card> :global(svg){color:var(--lf-accent)}.match-card h2{display:grid;gap:12px;font:800 34px/1.05 var(--lf-heading);margin:0;overflow-wrap:anywhere}.match-card h2 span{font:600 18px/1 var(--lf-heading);color:var(--lf-accent)}.match-card time{font-size:12px;color:var(--lf-muted)}.match-main{display:flex;align-items:center;justify-content:center;gap:12px;min-height:44px;margin-top:8px;font-size:13px}.match-actions{display:flex;gap:8px;justify-content:center;flex-wrap:wrap}.match-actions a{display:flex;align-items:center;gap:6px;min-height:44px;padding:8px;border:1px solid var(--lf-brand-edge);border-radius:var(--lf-radius);font-size:12px;color:var(--lf-accent)}.feed-polls:empty{display:none}.load-more{width:100%;margin-bottom:16px}.feed-empty{display:grid;place-content:center;justify-items:center;gap:10px;padding:24px 12px;text-align:center;border:1px dashed var(--lf-line);background:var(--lf-surface)}.feed-empty h2{font:700 var(--lf-workspace-section)/1.2 var(--lf-heading);margin:0}.feed-empty p{max-width:28rem;color:var(--lf-muted);font-size:13px;line-height:1.6;margin:0}.feed-empty>a{min-height:44px;padding:10px 16px;background:var(--lf-accent);color:var(--lf-on-accent);border-radius:var(--lf-radius);font-size:13px;font-weight:700}.feed-empty :global(svg){color:var(--lf-accent)}.feed-warning,.feed-notice{display:flex;align-items:center;gap:8px;flex-wrap:wrap;padding:10px 12px;margin-bottom:12px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);font-size:11px;background:var(--lf-surface)}.feed-warning p{margin:0;flex:1}.feed-warning button,.feed-notice button{min-height:36px;font-size:11px}.feed-warning a{color:var(--lf-accent)}.feed-notice button{margin-left:auto}.mine-intro{display:flex;gap:12px;align-items:center;justify-content:space-between;margin-bottom:16px}.mine-intro p{font-size:12px;line-height:1.5;color:var(--lf-muted);margin:0}.mine-intro>a{flex:none;display:flex;gap:6px;align-items:center;min-height:44px;color:var(--lf-accent);font-size:12px}.creator-profile{display:flex;flex-wrap:wrap;gap:14px;align-items:center;padding:20px 0;border-bottom:1px solid var(--lf-line);margin-bottom:16px}.creator-profile h2{font:700 30px/1 var(--lf-heading);margin:0 0 6px}.creator-profile p,.creator-profile span{font-size:12px;color:var(--lf-muted);margin:4px 0}.creator-avatar{display:grid;place-items:center;width:56px;height:56px;border-radius:50%;background:var(--lf-surface);color:var(--lf-accent)}.creator-actions{display:flex;gap:10px;flex-wrap:wrap;width:100%;font-size:12px}.creator-actions a{min-height:44px;align-content:center;color:var(--lf-accent)}.community-side{padding-top:18px}.side-card{padding:24px 18px;border:1px solid var(--lf-brand-edge);border-radius:12px;background:linear-gradient(145deg,var(--lf-accent-wash),transparent)}.side-card h2{font:800 36px/.95 var(--lf-heading);margin:16px 0}.side-card p{font-size:12px;color:var(--lf-muted);line-height:1.6}.side-card a{display:flex;justify-content:space-between;align-items:center;min-height:44px;margin-top:16px;font-size:12px;font-weight:700;color:var(--lf-accent)}.community-side nav{display:grid;gap:4px;margin-top:20px}.community-side nav a{font-size:11px;font-weight:400;padding-inline:0;color:var(--lf-muted)}.community-side nav :global(svg){color:var(--lf-accent);width:18px}.community-side>p{font:700 16px/1.4 var(--lf-heading);margin-top:28px}.community-side>p span{font:400 10px/1.5 var(--lf-body);color:var(--lf-muted)}
  @media(max-width:1250px){.community{grid-template-columns:170px minmax(0,620px);justify-content:center;gap:20px}.community-side{display:none}}
  @media(max-width:1023px){.community{grid-template-columns:minmax(0,680px);gap:0;max-width:680px}.community-rail{display:none}}
  @media(max-width:767px){.community{width:100%}.community-top{padding:4px 0 10px}.community-top .eyebrow{font-size:11px;letter-spacing:.04em}.community-top h1{font-size:var(--lf-page-title)}.top-actions{gap:0}.top-actions a,.top-actions button{min-width:44px;padding:6px;border:0;background:transparent}.feed-tabs{gap:18px;margin-bottom:10px}.feed-tabs a{font-size:12px;min-height:40px}.feed-viewport{--slide-height:max(24rem,calc(100dvh - 16rem - env(safe-area-inset-top,0px) - env(safe-area-inset-bottom,0px)));block-size:var(--slide-height);overflow-y:auto;scroll-snap-type:y mandatory;scrollbar-width:none;gap:12px;border-radius:12px;overscroll-behavior-y:contain}.feed-card{height:var(--slide-height);scroll-snap-align:start;scroll-snap-stop:normal;border-radius:12px}.creator-card,.official-reel{display:flex;flex-direction:column}.card-author{padding:10px 12px;flex:none}.card-author strong{font-size:12px}.creator-media,.official-video{flex:1;min-height:0;height:auto}.creator-media :global(.social-media){min-height:0}.creator-caption{padding:8px 12px;flex:none;max-height:40%;overflow-y:auto}.creator-caption>p{font-size:12px;line-height:1.4}.post-actions>button{min-height:40px}.text-moment{flex:1;min-height:0;padding:24px;overflow:auto}.text-moment>p{font-size:30px}.publication>a{min-height:0;height:100%}.publication-media{flex:1;min-height:0;height:auto;overflow:hidden}.publication-caption{flex:none;padding:16px}.publication h2{font-size:27px}.publication .excerpt{-webkit-line-clamp:2;line-clamp:2;font-size:12px}.publication-label{font-size:8px;margin-bottom:8px}.publication-cta{margin-top:12px;min-height:28px}.publication time{margin-top:4px}.publication[data-kind=sponsor] .publication-media,.publication[data-kind=product] .publication-media{padding:20px}.product-price{margin-top:8px}.product-price strong{font-size:28px}.product-sizes{margin:8px 0 0}.reel-caption{padding:12px;flex:none}.reel-caption h2{font-size:24px}.reel-caption p{display:-webkit-box;-webkit-line-clamp:2;line-clamp:2;-webkit-box-orient:vertical;overflow:hidden}.match-card{min-height:0;padding:24px 16px;gap:12px}.match-card h2{font-size:30px}.match-card> :global(svg){width:48px;height:48px}.feed-polls{scroll-snap-align:start}.feed-empty{margin-top:10px}.feed-warning{font-size:10px;padding:8px;margin-bottom:8px}.feed-warning button{min-height:32px}.mine-intro{margin-bottom:10px}.mine-intro p{font-size:10px}.creator-profile{padding:12px 0;margin-bottom:10px}.creator-profile h2{font-size:26px}}
  @media(prefers-reduced-motion:reduce){.feed-viewport{scroll-snap-type:none}}
</style>
