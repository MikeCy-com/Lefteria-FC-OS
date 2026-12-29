<script lang="ts">
  import '../feed-stage.css';
  import {matchTopic,topicKey} from '../fan-social-text.ts';
  import MobileFanDay from './MobileFanDay.svelte';
  import MobileFanTopics from './MobileFanTopics.svelte';
  import MobileFanActivity from './MobileFanActivity.svelte';
  import type {DayItem} from '../fan-discovery.ts';
  import MobileSocialActions from './MobileSocialActions.svelte';
  import MobileFanShareSheet from './MobileFanShareSheet.svelte';
  import MobileSocialText from './MobileSocialText.svelte';
  import {feedStage} from '../feed-stage.ts';
  import MobileFeedFixture from './MobileFeedFixture.svelte';
  import MobileFeedPublication from './MobileFeedPublication.svelte';
  import {getContext,onMount,tick} from 'svelte';
  import {FOOTVERS_CONTEXT,type FootVersClient} from '../footvers/client';
  import FootVersReport from '../footvers/FootVersReport.svelte';
  import {isPollList,type ClubPoll} from '../../engagement/polls.ts';
  import type {MobileAuthController} from '../controller.ts';
  import type {ClubHomePreview} from '../club-home.ts';
  import {createStoryHref,threadHref} from '../fan-stories.ts';
  import {fanCreatorHref,fanSocialId,type FanSocialPost,type FanSocialView} from '../fan-social.ts';
  import {rankOrganic,withPlacements} from '../fan-social-feed.ts';
  import {freshMix,type MixSession,owners} from '../fan-feed-mix.ts';
  import {confirmFollowChange,deletionKey} from '../fan-action-guards.ts';
  import {leaseFanAdvertisements,liveFanAdvertisements,fanAdvertisementDeadline,type FanAdLease} from '../fan-advertisements.ts';
  import type {FanReel} from '../fan-reels.ts';
  import type {NetworkMember} from '../fan-community-network.ts';
  import {publicationKey,type FanPublication,type FanPublishingFeed} from '../fan-club-publications.ts';
  import {publicAppHref} from '../navigation.ts';
  import RecordActions from '../../public/RecordActions.svelte';
  import MobileIcon from './MobileIcon.svelte';
  import MobilePolls from './MobilePolls.svelte';
  import MobileReelVideo from './MobileReelVideo.svelte';
  import MobileFanSocialMedia from './MobileFanSocialMedia.svelte';
  import MobileFanSocialComposer from './MobileFanSocialComposer.svelte';
  import MobileFanSocialComments from './MobileFanSocialComments.svelte';
  import MobileFanSocialConnections from './MobileFanSocialConnections.svelte';
  import MobileReelComments from './MobileReelComments.svelte';
  import MobileFanAdvertisement from './MobileFanAdvertisement.svelte';

  let {controller,params,preview=null,onNavigate}:{controller:MobileAuthController;params:Pick<URLSearchParams,'get'>;preview?:ClubHomePreview|null;onNavigate:(href:string)=>void|Promise<void>}=$props();
  const mode=$derived(params.get('shared')!==null?'for-you':params.get('view')??'for-you');
  const shared=$derived(params.get('shared'));
  const day=$derived(mode==='day');
  const mail=$derived(mode==='mail');
  const peer=$derived(params.get('member'));
  const activity=$derived(mode==='activity');
  const activityList=$derived(activity&&params.get('post')===null);
  const view=$derived<FanSocialView>(shared!==null?'for-you':
    mode==='mine'||mode==='following'||mode==='saved'||mode==='reposts'||mode==='mentions'||mode==='tag'||mode==='topics'?mode:'for-you');
  const topic=$derived(view==='tag'?topicKey(params.get('tag')):null);
  const fixture=$derived(topic?[preview?.next,preview?.scheduled].find(row=>row?.slug&&matchTopic(row.slug)===topic):undefined);
  const collection=$derived(mail||day||activity||view==='topics'||view==='tag'||view==='saved'||view==='reposts'||view==='mentions'||shared!==null);
  const collectionTitle=$derived(mail?'Ανάρτηση από μήνυμα':fixture?'Κερκίδα αγώνα':day?'24 ώρες':activity?'Δραστηριότητα':view==='topics'?'Τα θέματά μου':shared!==null?'Κοινοποιημένη ανάρτηση':view==='saved'?'Αποθηκευμένα':
    view==='mentions'?'Αναφορές σε εμένα':view==='reposts'?'Αναδημοσιεύσεις':topic?'#'+params.get('tag'):'Feed');
  const connectionMode=$derived(mode==='discover'||mode==='friends'||mode==='connections'?mode:null);
  const author=$derived(!mail&&!day&&!activity&&shared===null&&(view==='for-you'||view==='reposts')&&fanSocialId(params.get('author'))?params.get('author'):null);
  const official=$derived(collection||author?null:params.get('official')==='lefteria_fc_academy'?'lefteria_fc_academy':params.get('official')==='lefteria_fc'?'lefteria_fc':null);
  const showDay=$derived(!collection&&!connectionMode&&!author&&!official&&view==='for-you'&&!params.get('post'));
  let currentDay=$state<DayItem|null>(null),dayVersion=$state(0),viewingStory=$state(false);
  let posts=$state<FanSocialPost[]>([]),reels=$state<FanReel[]>([]),publications=$state<FanPublication[]>([]),officials=$state<string[]>([]);
  let loading=$state(true),loadingMore=$state(false),next=$state<number|null>(null),limit=$state(8),error=$state(''),publicError=$state(''),notice=$state(''),busy=$state('');
  let composer=$state(false),editPost=$state<FanSocialPost|null>(null),comments=$state<string|null>(null),confirmDelete=$state<string|null>(null),member=$state<NetworkMember|null>(null),viewport=$state<HTMLElement>();
  let alive=false,loadVersion=0,editorVersion=0,request:AbortController|null=null,order=$state<string[]>([]);
  let adLease=$state<FanAdLease|null>(null),adClock=$state(0),adError=$state('');
  let adRequest:AbortController|null=null,adVersion=0,adDeadlineTimer:ReturnType<typeof setTimeout>|undefined;
  const advertisements=$derived(liveFanAdvertisements(adLease,adClock));
  let session=$state<MixSession>({seed:0,policy:null});
  const profileTabs=[['all','Όλα'],['video','Βίντεο'],['photo','Φωτογραφίες'],['text','Κείμενα']] as const;
  let mediaTab=$state<typeof profileTabs[number][0]>('all');
  const personal=$derived(!!author||view==='mine'||view==='saved');
  const profilePosts=$derived(!personal||mediaTab==='all'?posts:posts.filter(post=>
    mediaTab===(post.video?'video':post.images.length?'photo':'text')));
  let ballots=$state<Record<string,ClubPoll[]>>({});
  const organic=$derived(rankOrganic({posts:profilePosts,publications,reels,preview,view:shared!==null||activity||mail?'saved':view,author,official,followedOfficials:officials,
    scopedVideos:!official,organicOrder:order,session,selected:params.get('post'),pollOwners:Object.keys(ballots)}));
  const cards=$derived(day?[
    ...posts.map(post=>({kind:'creator' as const,key:'creator:'+post.id,post})),
    ...reels.map(reel=>({kind:'reel' as const,key:'reel:'+reel.id,reel}))
  ]:withPlacements(organic,{view:mail?'saved':view,author,official,followedOfficials:officials,advertisements,organicOrder:order,session}));
  const shown=$derived(cards.slice(0,limit));
  function freezeVisible(){
    if(!loading&&!personal)order=shown.filter(card=>card.kind!=='advertisement').map(card=>card.key);
  }
  function pendingDeletion(post:FanSocialPost){
    return !!confirmDelete&&confirmDelete===deletionKey($controller.user?.id,post);
  }
  $effect(()=>{
    if(confirmDelete&&!shown.some(card=>card.kind==='creator'&&pendingDeletion(card.post)))confirmDelete=null;
  });
  const title=$derived(author?member?.display_name??'Δημοσιεύσεις μέλους':official?(official==='lefteria_fc'?'Λευτεριά FC':'Ακαδημία Λευτεριάς'):view==='mine'?'Οι στιγμές μου':view==='following'?'Ακολουθείς':'Για εσένα');
  const authorImage=$derived(author?posts.find(post=>post.author.member_id===author&&post.author.avatar_url)?.author.avatar_url:null);
  let reelComments=$state<string|null>(null),likingReel=$state<string|null>(null);
  const footVers=getContext<FootVersClient|null>(FOOTVERS_CONTEXT);
  let reporting=$state<{post:FanSocialPost;valid:()=>boolean}|null>(null);
  function openReport(post:FanSocialPost){
    const valid=controller.footVersSession();
    if(footVers && valid && !post.own && !post.is_story && post.state==='published')reporting={post,valid};
  }
  $effect(()=>{
    const selected=reporting;
    if(!selected)return;
    const {id,revision}=selected.post;
    if(!$controller.user?.current_role_available || !selected.valid() ||
       !posts.some(p=>p.id===id && p.revision===revision && p.state==='published' && !p.own && !p.is_story))
      reporting=null;
  });
  let sharing=$state<FanSocialPost|null>(null);
  const mutedMedia=$derived(viewingStory||composer||!!comments||!!confirmDelete||!!reelComments||!!sharing||!!reporting);
  $effect(()=>{
    const selected=sharing;
    if(!selected)return;
    const source=posts.find(row=>row.id===selected.id);
    if(!source?.signals?.can_share||source.revision!==selected.revision){
      sharing=null;notice='Αυτή η κοινοποίηση δεν είναι πλέον διαθέσιμη.';
    }
  });
  let mutation=0;
  let myReference=$state<string|null>(null);
  $effect(()=>{
    if(!notice)return;
    const timeout=setTimeout(()=>notice='',3600);
    return()=>clearTimeout(timeout);
  });
  function displayDay(item:DayItem|null,post?:FanSocialPost,reel?:FanReel){
    if(!day)return;
    if(!item||item.id!==currentDay?.id){
      loadVersion++;comments=null;reelComments=null;likingReel=null;confirmDelete=null;
      reporting=null;sharing=null;notice='';error='';
    }
    currentDay=item;posts=post?[post]:[];reels=reel?[reel]:[];loading=false;
  }
  function ownLibrary(item:FanSocialPost){
    if(item.is_story)return view==='mine'&&item.own;
    if(mail)return item.state==='published'&&item.audience==='public'&&!!item.signals?.can_share;
    if(day)return item.state==='published'&&item.id===currentDay?.id&&item.revision===currentDay?.revision;
    if(activity)return item.state==='published'&&item.id===params.get('post')&&String(item.revision)===params.get('version');
    return (view!=='saved'||!!item.signals?.saved)&&(view!=='reposts'||!!author||!!item.signals?.reposted)&&
      (view!=='tag'||item.tags.some(tag=>topicKey(tag)===topic));
  }
  function hideReel(id:string,cause?:unknown){
    if(!alive)return;
    const status=cause&&typeof cause==='object'&&'status' in cause?cause.status:404;
    if(status===401||status===403){
      reels=[];reelCursor=null;reelComments=null;adLease=null;
      error='Απαιτείται ενεργή πρόσβαση φιλάθλου.';
    }else if(status===404){
      reels=reels.filter(row=>row.id!==id);
      if(reelComments===id)reelComments=null;
      if(adLease)adLease={...adLease,items:adLease.items.filter(row=>row.creative.source_kind!=='reel'||row.creative.source_id!==id)};
      notice='Το βίντεο δεν είναι πλέον διαθέσιμο.';
    }else error=fail(cause);
  }
  async function changeReel(id:string,liked?:boolean){
    const ticket=loadVersion;
    if(liked!==undefined){
      if(likingReel)return;
      likingReel=id;
    }
    try{
      const change=liked===undefined?await controller.getFanReel(id):await controller.setReelLike(id,liked);
      if(alive&&ticket===loadVersion&&(liked!==undefined||id===reelComments)){
        reels=reels.map(row=>row.id===id?{...row,...change}:row);
      }
    }catch(cause){if(alive&&ticket===loadVersion)hideReel(id,cause);}
    finally{if(ticket===loadVersion&&liked!==undefined)likingReel=null;}
  }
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
  function fail(cause:unknown){
    const status=cause&&typeof cause==='object'&&'status'in cause?cause.status:null;
    return status===409?'Η ανάρτηση άλλαξε. Ανανέωσε για να συνεχίσεις.':status===403?'Ολοκλήρωσε τον έλεγχο του προφίλ σου για συμμετοχή στην κοινότητα.':status===429?'Δοκίμασε ξανά σε λίγο.':'Η ενέργεια δεν επιβεβαιώθηκε. Δοκίμασε ξανά.';
  }
  // A renewed or expired placement may insert or remove a slide before the
  // reader. Preserve the active node, but let user scrolling and navigation win.
  function retainSlide(){
    const host=viewport,ticket=loadVersion;
    if(loading||!host||document.hidden||host.scrollTop<1)return;
    const top=host.getBoundingClientRect().top,scroll=host.scrollTop;
    const card=Array.from(host.querySelectorAll<HTMLElement>('[data-feed-item]')).find(row=>{
      const bounds=row.getBoundingClientRect();
      return bounds.bottom>top+host.clientHeight/2&&bounds.top<=top+host.clientHeight/2;
    });
    if(!card)return;
    const offset=card.getBoundingClientRect().top-top;
    void tick().then(()=>{
      if(!alive||ticket!==loadVersion||!card.isConnected||host!==viewport||Math.abs(host.scrollTop-scroll)>2)return;
      const delta=card.getBoundingClientRect().top-host.getBoundingClientRect().top-offset;
      if(Math.abs(delta)>1)host.scrollTop+=delta;
    });
  }
  function scheduleAdDeadline(){
    retainSlide();
    clearTimeout(adDeadlineTimer);adClock=performance.now();
    if(adLease&&adClock>=adLease.deadline)adLease=null;
    const deadline=fanAdvertisementDeadline(adLease,adClock);
    if(deadline!==null)adDeadlineTimer=setTimeout(()=>{if(alive)scheduleAdDeadline();},Math.max(1,deadline-adClock));
  }
  async function refreshAdvertisements(){
    if(adRequest||connectionMode||collection||author||view==='mine'||official)return;
    const current=++adVersion,abort=new AbortController(),started=performance.now();adRequest=abort;
    const timeout=setTimeout(()=>abort.abort(),15000);
    try{const page=await controller.getFanAdvertisements(abort.signal);if(alive&&current===adVersion){freezeVisible();adLease=leaseFanAdvertisements(page,started,performance.now());adError='';scheduleAdDeadline();}}
    catch(cause){if(alive&&current===adVersion){adLease=null;adError='Οι ενημερώσεις συνεργασιών δεν είναι προσωρινά διαθέσιμες.';scheduleAdDeadline();}}
    finally{clearTimeout(timeout);if(current===adVersion)adRequest=null;}
  }
  function unavailableAdvertisement(id:string){if(adLease)adLease={...adLease,items:adLease.items.filter(row=>row.id!==id)};scheduleAdDeadline();}
  async function loadBallots(ticket:number){
    const eligible=owners.filter(owner=>{
      if(official)return owner===official;
      if(view==='following')return officials.includes(owner);
      const rules=session.policy?.scopes[owner];
      return !rules||!!(rules.club_share&&rules.polls);
    });
    const data:Record<string,ClubPoll[]>={};
    await Promise.allSettled(eligible.map(async owner=>{
      const response=await controller.getPolls(owner);
      if(!isPollList(response,owner))return;
      const active=response.filter(poll=>poll.is_active&&(!poll.expires_at||Date.parse(poll.expires_at)>(session.policy?.asOf??Date.now())));
      if(active.length)data[owner]=active;
    }));
    if(!alive||ticket!==loadVersion)return;
    if(viewport&&viewport.scrollTop>0)freezeVisible();
    else if(!loading&&!order.length&&shown.length)order=[shown[0].key];
    ballots=data;
  }
  async function load(){
    confirmDelete=null;
    if(day){displayDay(null);dayVersion++;return;}
    if(activityList)return;
    reelComments=null;likingReel=null;
    limit=8;
    if(viewport)viewport.scrollTop=0;
    const revision=++loadVersion;loading=true;ballots={};reelCursor=null;loadingMore=false;error='';publicError='';order=[];request?.abort();request=new AbortController();const abort=request;
    adVersion++;adRequest?.abort();adRequest=null;adLease=null;adError='';scheduleAdDeadline();
    reporting=null;sharing=null;notice='';
    if(showDay&&revision>1)dayVersion++;
    if(mail){
      posts=[];next=null;
      try{
        if(!fanSocialId(peer))throw Error();
        const source=await controller.getFanMessageSource(peer,Number(params.get('number')),'post',abort.signal);
        if(alive&&revision===loadVersion)posts=[source.post];
      }catch{if(alive&&revision===loadVersion)error='Η κοινοποίηση δεν είναι πλέον διαθέσιμη.';}
      finally{if(alive&&revision===loadVersion)loading=false;}
      return;
    }
    if(activity){
      posts=[];next=null;
      try{
        const id=params.get('post');
        if(!fanSocialId(id))throw Error();
        const post=await controller.getFanSocialPost(id);
        if(!ownLibrary(post)||post.audience==='private')throw Error();
        if(alive&&revision===loadVersion)posts=[post];
      }catch{if(alive&&revision===loadVersion)error='Η ανάρτηση άλλαξε ή δεν είναι διαθέσιμη.';}
      finally{if(alive&&revision===loadVersion)loading=false;}
      return;
    }
    if(shared!==null){
      posts=[];next=null;
      try{
        const post=await controller.resolveFanShare(shared);
        if(alive&&revision===loadVersion)posts=[post];
      }catch{if(alive&&revision===loadVersion)error='Η κοινοποίηση δεν είναι πλέον διαθέσιμη ή δεν έχεις πρόσβαση.';}
      finally{if(alive&&revision===loadVersion)loading=false;}
      return;
    }
    if(view==='mentions'){
      void controller.getFanNetworkOwner().then(info=>{if(alive&&revision===loadVersion)myReference=info.reference;}).catch(()=>{});
    }
    const includeOfficial=!collection&&!author&&view!=='mine';
    void refreshAdvertisements();
    const result=await Promise.allSettled([
      controller.getFanSocialFeed(view,0,author,topic),
      includeOfficial?fetch('/app/fan-feed.json',{credentials:'omit',cache:'no-store',signal:abort.signal}).then(async response=>{if(!response.ok)throw Error('public');return await response.json() as FanPublishingFeed;}):Promise.resolve(null),
      includeOfficial||view==='tag'||view==='topics'?(official?controller.getFanReels():controller.getFanFeedVideos(view,topic)):Promise.resolve(null),
      includeOfficial&&view==='following'?controller.getFanSocialTargets('official','following'):Promise.resolve(null),
      author?controller.findFanMembers('member','',author):Promise.resolve(null)
    ]);
    if(!alive||revision!==loadVersion)return;
    const [social,published,clips,followed,identity]=result;
    session=freshMix(published.status==='fulfilled'?published.value?.mix??null:null);
    if(social.status==='fulfilled'){posts=official?[]:social.value.items;next=official?null:social.value.next_offset;}else{posts=[];next=null;error=fail(social.reason);}
    if(published.status==='fulfilled'){publications=published.value?.items??[];if(published.value?.partial)publicError='Μερικές δημοσιεύσεις του συλλόγου δεν είναι διαθέσιμες.';}else{publications=[];publicError='Οι δημοσιεύσεις του συλλόγου δεν φορτώθηκαν.';}
    if(clips.status==='fulfilled'){reels=clips.value?.items??[];reelCursor=clips.value?.next_offset??null;}else{reels=[];publicError=publicError||'Τα βίντεο του συλλόγου δεν φορτώθηκαν.';}
    if(followed.status==='fulfilled')officials=followed.value?.items.filter(row=>row.relationship==='active').map(row=>row.id)??[];
    else{officials=[];error='Οι σελίδες που ακολουθείς δεν φορτώθηκαν. Ανανέωσε τη ροή.';}
    const policy=session.policy;
    if(!official&&view==='for-you'&&policy&&
      owners.every(owner=>!policy.scopes[owner].club_share||!policy.scopes[owner].reels))reelCursor=null;
    if(includeOfficial)void loadBallots(revision);
    member=identity.status==='fulfilled'?identity.value?.items.find(row=>row.member_id===author)??null:null;
    if(author&&!member)error='Το προφίλ δεν είναι διαθέσιμο.';
    const selected=params.get('post');
    if(!collection&&selected&&fanSocialId(selected)&&params.get('write')!=='1'&&view!=='following'){
      try{const post=await controller.getFanSocialPost(selected);if(alive&&revision===loadVersion&&!official&&(!post.is_story||view==='mine')&&(view!=='mine'||post.own)&&(!author||post.author.member_id===author)){
          posts=[post,...posts.filter(row=>row.id!==post.id)];
        }}
      catch(cause){if(alive&&revision===loadVersion)error=fail(cause);}
    }
    if(!alive||revision!==loadVersion)return;loading=false;
    if(!collection&&params.get('write')==='1'&&!composer){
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
  let reelCursor=$state<number|null>(null);
  const hasMore=$derived(limit<cards.length||next!==null||reelCursor!==null);
  async function more(){
    if(!alive||loading||loadingMore||!hasMore)return;
    const remaining=cards.slice(limit);
    const cursor=remaining.some(card=>card.kind==='creator')?null:next;
    const clipsAt=remaining.some(card=>card.kind==='reel')?null:reelCursor;
    if(cursor===null&&clipsAt===null){limit+=8;return;}
    const revision=loadVersion;
    const originalNext=next,originalClip=reelCursor;
    loadingMore=true;error='';
    try{
      const [social,clips]=await Promise.allSettled([
        cursor===null?Promise.resolve(null):controller.getFanSocialFeed(view,cursor,author,topic),
        clipsAt===null?Promise.resolve(null):official?controller.getFanReels(clipsAt):controller.getFanFeedVideos(view,topic,clipsAt)
      ]);
      if(!alive||revision!==loadVersion||originalNext!==next||originalClip!==reelCursor)return;
      retainSlide();freezeVisible();
      if(social.status==='fulfilled'&&social.value){
        const ids=new Set(posts.map(row=>row.id));
        posts=[...posts,...social.value.items.filter(row=>!ids.has(row.id))];
        next=social.value.next_offset!==null&&social.value.next_offset>(cursor??0)?social.value.next_offset:null;
      }else if(social.status==='rejected')error=fail(social.reason);
      if(clips.status==='fulfilled'&&clips.value){
        const ids=new Set(reels.map(row=>row.id));
        reels=[...reels,...clips.value.items.filter(row=>!ids.has(row.id))];
        reelCursor=clips.value.next_offset!==null&&clips.value.next_offset>(clipsAt??0)?clips.value.next_offset:null;
      }else if(clips.status==='rejected')error=fail(clips.reason);
      limit+=8;
    }finally{if(alive&&revision===loadVersion)loadingMore=false;}
  }
  function unavailable(id:string){
    posts=posts.filter(row=>row.id!==id);
    if(comments===id)comments=null;
    if(mail||shared!==null)error='Η κοινοποίηση δεν είναι πλέον διαθέσιμη ή δεν έχεις πρόσβαση.';
    else notice='Μια ανάρτηση δεν είναι πλέον διαθέσιμη.';
  }
  function saved(post:FanSocialPost){
    if(!ownLibrary(post)){
      if((mail||activity||day)&&posts.some(item=>item.id===post.id))unavailable(post.id);
      else posts=posts.filter(row=>row.id!==post.id);
      return;
    }
    posts=posts.some(row=>row.id===post.id)?posts.map(row=>row.id===post.id?post:row):view==='mine'?[post,...posts]:posts;
  }
  async function refreshPost(id:string){
    const revision=loadVersion,version=mutation;
    try{
      const post=mail?(await controller.getFanMessageSource(peer??'',Number(params.get('number')),'post')).post:
        shared===null?await controller.getFanSocialPost(id):await controller.resolveFanShare(shared);
      if(alive&&revision===loadVersion&&version===mutation&&post.id===id){
        if(post.state!=='published'&&view!=='mine')unavailable(id);
        else saved(post);
      }
    }catch(cause){
      if(alive&&revision===loadVersion&&cause&&typeof cause==='object'&&'status' in cause&&
        (cause.status===404||cause.status===403||cause.status===401))unavailable(id);
    }
  }
  async function interact(post:FanSocialPost,kind:'like'|'repost'|'save'){
    if(busy||loading||post.is_story||post.state!=='published')return;
    if(kind!=='like'&&!post.signals)return;
    const ticket=loadVersion;mutation++;busy=post.id;error='';notice='';
    try{
      if(kind==='like'){
        const result=await controller.setFanSocialLike(post.id,!post.liked);
        if(alive&&ticket===loadVersion)posts=posts.map(row=>row.id===post.id?{...row,...result}:row);
      }else{
        const next=!(kind==='save'?post.signals?.saved:post.signals?.reposted);
        const updated=await controller.setFanPostMark(post.id,post.revision,kind,next);
        if(!alive||ticket!==loadVersion)return;
        saved(updated);
        notice=kind==='save'?(next?'Αποθηκεύτηκε μόνο για εσένα.':'Αφαιρέθηκε από τα αποθηκευμένα.'):
          (next?'Αναδημοσιεύτηκε στο προφίλ σου.':'Η αναδημοσίευση αναιρέθηκε.');
      }
    }catch(cause){
      if(!alive||ticket!==loadVersion)return;
      const code=cause&&typeof cause==='object'&&'status'in cause?cause.status:null;
      if(code===404||code===409||code===403)await refreshPost(post.id);
      error=fail(cause);
    }finally{if(alive){mutation++;busy='';}}
  }
  async function remove(post:FanSocialPost){if(busy||loading||!post.own||!pendingDeletion(post))return;busy=post.id;error='';try{await controller.removeFanSocialPost(post.id,post.revision);if(alive){posts=posts.filter(row=>row.id!==post.id);confirmDelete=null;notice='Η ανάρτηση διαγράφηκε.';}}catch(cause){if(alive)error=fail(cause);}finally{if(alive)busy='';}}
  async function followMember(target=member?.member_id,relationship=member?.relationship){
    if(!target||!relationship||busy||loading||!confirmFollowChange(relationship))return;
    const ticket=loadVersion;mutation++;busy=target;error='';notice='';
    try{
      await controller.changeFanSocialFollow('fan',target,relationship==='none'?'follow':'unfollow');
      if(!alive||ticket!==loadVersion)return;
      const page=await controller.findFanMembers('member','',target);
      if(!alive||ticket!==loadVersion)return;
      const current=page.items.find(row=>row.member_id===target);
      if(!current){await load();return;}
      if(member?.member_id===target)member=current;
      posts=posts.map(row=>row.author.member_id===target&&row.signals?
        {...row,signals:{...row.signals,relationship:current.relationship,can_follow:current.allows_follows}}:row);
      if(relationship==='active'&&current.relationship==='none')await load();
      notice=current.relationship==='pending'?'Το αίτημα στάλθηκε.':current.relationship==='active'?'Ακολουθείς αυτό το προφίλ.':
        relationship==='pending'?'Το αίτημα ακυρώθηκε.':'Δεν ακολουθείς πλέον αυτό το προφίλ.';
    }catch(cause){
      if(alive&&ticket===loadVersion){
        const source=posts.find(item=>item.author.member_id===target);
        if(source)await refreshPost(source.id);
        error=fail(cause);
      }
    }finally{if(alive){mutation++;busy='';}}
  }
  function openComposer(post:FanSocialPost|null){editorVersion++;editPost=post;composer=true;}
  function closeComposer(){editorVersion++;composer=false;editPost=null;if(showDay)dayVersion++;if(params.get('write')==='1')void onNavigate(href('mine'));}
  function reveal(){
    if(!viewport||mutedMedia||error||!hasMore)return;
    if(viewport.scrollTop+viewport.clientHeight>=viewport.scrollHeight-Math.max(160,viewport.clientHeight*1.25))void more();
  }
  onMount(()=>{
    alive=true;
    if(day||activityList||connectionMode)return()=>{alive=false;loadVersion++;};
    void load();
    let checking=false;
    const check=async()=>{
      if(document.hidden||checking||!viewport||busy||loading)return;
      scheduleAdDeadline();
      const bounds=viewport.getBoundingClientRect(),top=Math.max(bounds.top,0),bottom=Math.min(bounds.bottom,innerHeight);
      const ids=composer?[]:Array.from(viewport.querySelectorAll<HTMLElement>('[data-post-id]')).filter(node=>{const box=node.getBoundingClientRect();return box.bottom>top&&box.top<bottom;}).slice(0,2).map(node=>node.dataset.postId!);
      checking=true;try{await Promise.allSettled([refreshAdvertisements(),...ids.map(refreshPost)]);}finally{checking=false;}
    };
    const visibility=()=>{
      adVersion++;adRequest?.abort();adRequest=null;adLease=null;scheduleAdDeadline();
      if(mail||activity||view==='topics'||view==='tag'){
        if(document.hidden){
          loadVersion++;request?.abort();posts=[];next=null;comments=null;sharing=null;confirmDelete=null;
        }else void load();
      }else if(!document.hidden){void refreshAdvertisements();void check();}
    };
    document.addEventListener('visibilitychange',visibility);const timer=setInterval(check,25000);
    return()=>{alive=false;loadVersion++;request?.abort();adVersion++;adRequest?.abort();clearTimeout(adDeadlineTimer);clearInterval(timer);document.removeEventListener('visibilitychange',visibility);};
  });
</script>

<section class="community" data-testid="fan-social-home">
  <aside class="community-rail" aria-label="Η κοινότητά σου"><div class="rail-brand"><MobileIcon name="crest" size={32}/><span>ΜΙΑ ΟΜΑΔΑ.<br/><strong>ΜΙΑ ΚΕΡΚΙΔΑ.</strong></span></div>
    <a class:chosen={!connectionMode&&!collection&&!author&&!official&&view==='for-you'} href={href()}><MobileIcon name="home"/>Για εσένα</a><a class:chosen={!connectionMode&&view==='following'} href={href('following')}><MobileIcon name="users"/>Ακολουθείς</a>
    <a class:chosen={mode==='discover'} href={href('discover')}><MobileIcon name="search"/>Ανακάλυψε</a><a class:chosen={mode==='friends'} href={href('friends')}><MobileIcon name="messages"/>Φίλοι & μηνύματα</a>
    <a class:chosen={view==='mine'} href={href('mine')}><MobileIcon name="grid"/>Οι στιγμές μου</a><a href="/app?tab=profile"><MobileIcon name="user"/>Το προφίλ μου</a>
    <a class:chosen={activity} href={href('activity')}><MobileIcon name="bell"/>Δραστηριότητα</a>
    <a class:chosen={view==='topics'} href={href('topics')}><MobileIcon name="search"/>Τα θέματά μου</a>
    <a class:chosen={view==='saved'} href={href('saved')}><MobileIcon name="star"/>Αποθηκευμένα</a>
    <a class:chosen={view==='mentions'} href={href('mentions')}><MobileIcon name="messages"/>Αναφορές</a>
    <a class:chosen={view==='reposts'} href={href('reposts')}><MobileIcon name="refresh"/>Αναδημοσιεύσεις</a>
    <a class="create" href={href('mine')+'&write=1'}><MobileIcon name="plus"/>Νέα στιγμή</a><a class="rail-shop" href={publicAppHref('shop',{catalog:'merchandise'})}><MobileIcon name="bag"/><span>Φόρεσε την ομάδα σου<small>Το επίσημο κατάστημα</small></span><MobileIcon name="arrow" size={17}/></a>
    <small class="rail-note">Η δική σου γωνιά για την ομάδα, τις στιγμές και τους ανθρώπους της.</small>
  </aside>
  <div class="community-main">
    <header class="community-top">
      <div><h1>{connectionMode?'Κοινότητα':author||official?title:collection?collectionTitle:'Feed'}</h1></div>
      <div class="top-actions">
        <a class="profile-shortcut" href="/app?tab=profile" aria-label="Το προφίλ μου"><MobileIcon name="user"/></a>
        <a href={href('discover')} aria-label="Αναζήτηση κοινότητας"><MobileIcon name="search"/></a>
        <a href={href('activity')} aria-current={activity?'page':undefined} aria-label="Δραστηριότητα"><MobileIcon name="bell"/></a>
        <a href={href('friends')} aria-label="Φίλοι και μηνύματα"><MobileIcon name="messages"/></a>
        {#if !connectionMode&&!activityList&&!day}<button aria-label="Ανανέωση ροής" disabled={loading||!!busy} onclick={()=>void load()}><MobileIcon name="refresh" size={18}/></button>{/if}
      </div>
    </header>
    <nav class="feed-tabs" aria-label="Ροή κοινότητας"><a aria-current={!connectionMode&&!collection&&!author&&!official&&view==='for-you'?'page':undefined} href={href()}>Για εσένα</a><a aria-current={!connectionMode&&view==='following'?'page':undefined} href={href('following')}>Ακολουθείς</a>
      <a aria-current={view==='topics'?'page':undefined} href={href('topics')}>Θέματα</a>
      <a aria-current={activity?'page':undefined} href={href('activity')}>Δραστηριότητα</a>
      <a href="/app?tab=profile">Προφίλ</a>
      <a href={publicAppHref('team')}>Παίκτες</a><a aria-current={mode==='friends'?'page':undefined} href={href('friends')}>Φίλοι</a><a aria-current={view==='mine'?'page':undefined} href={href('mine')}>Οι στιγμές μου</a>
      <a aria-current={view==='saved'?'page':undefined} href={href('saved')}>Αποθηκευμένα</a>
      <a aria-current={view==='mentions'?'page':undefined} href={href('mentions')}>Αναφορές</a>
      <a aria-current={view==='reposts'?'page':undefined} href={href('reposts')}>Αναδημοσιεύσεις</a>
    </nav>
    {#if activityList}<MobileFanActivity {controller}/>
    {:else if connectionMode}<MobileFanSocialConnections {controller} mode={connectionMode==='connections'?'following':connectionMode} initialQuery={params.get('q')??''}/>
    {:else}
      {#if day||showDay}
        {#key dayVersion}
          <MobileFanDay {controller} viewer={day} onViewing={active=>viewingStory=active} pick={day?params.get('pick'):null}
            locked={mutedMedia||!!busy||!!likingReel} onDisplay={displayDay}/>
        {/key}
      {/if}
      {#if mail&&fanSocialId(peer)}
        <a class="activity-back" href={threadHref(peer)}><MobileIcon name="back" size={18}/>Πίσω στη συνομιλία</a>
      {:else if activity}
        <a class="activity-back" href={href('activity')}><MobileIcon name="back" size={18}/>Όλη η δραστηριότητα</a>
      {/if}
      {#if fixture?.slug}
        <a class="fixture-thread" href={publicAppHref('matches',{match:fixture.slug})}>
          <MobileIcon name="crest" size={32}/>
          <span><strong>{fixture.home} <b>{fixture.score??'–'}</b> {fixture.away}</strong>
            <small>{fixture.status==='Scheduled'?date(fixture.date):fixture.status==='Live'?'Ζωντανά':'Ημίχρονο'} · #{topic}</small></span>
          <MobileIcon name="arrow" size={20}/>
        </a>
      {/if}
      {#if topic||view==='topics'}
        <MobileFanTopics {controller} {topic} onChange={()=>void load()} onCompose={()=>openComposer(null)}/>
      {/if}
      {#if author&&member}<div class="creator-profile"><div class="creator-avatar">
        {#if authorImage}<img src={authorImage} alt=""/>{:else}{member.display_name.trim().charAt(0)}{/if}
      </div><div><h2>{member.display_name}</h2><span>@{member.handle}</span><p>{member.bio}</p></div><div class="creator-actions">{#if member.allows_follows||member.relationship!=='none'}<button disabled={!!busy} onclick={()=>void followMember()}>{member.relationship==='active'?'Ακολουθείς ✓':member.relationship==='pending'?'Ακύρωση αιτήματος':'Ακολούθησε'}</button>{/if}{#if member.can_message}<a href={'/app?tab=home&channel=members&view=thread&member='+member.member_id}>Μήνυμα</a>{/if}<a href={'/app?tab=home&channel=members&view=member&member='+member.member_id}>Σύνδεση & ορατότητα</a></div></div>{/if}
      {#if view==='mine'}<div class="mine-intro"><p>Τα πρόχειρά σου παραμένουν ιδιωτικά. Επίλεξε κοινό και δημοσίευσε ό,τι θέλεις να μοιραστείς.</p><a href={createStoryHref}><MobileIcon name="plus" size={18}/>Νέα ιστορία</a><a href={href('mine')+'&write=1'}><MobileIcon name="plus" size={18}/>Νέα στιγμή</a></div>{/if}
      {#if author&&member}
        <nav class="profile-tabs" aria-label="Αναρτήσεις προφίλ">
          <a aria-current={view!=='reposts'?'page':undefined} href={fanCreatorHref(author)}>Αναρτήσεις</a>
          <a aria-current={view==='reposts'?'page':undefined} href={fanCreatorHref(author)+'&view=reposts'}>Αναδημοσιεύσεις</a>
        </nav>
      {/if}
      {#if personal&&!loading}
        <nav class="profile-tabs" aria-label="Μορφή δημοσίευσης">
          {#each profileTabs as [key,label]}
            <button type="button" aria-pressed={mediaTab===key} onclick={()=>{mediaTab=key;limit=8;if(viewport)viewport.scrollTop=0;}}>{label}</button>
          {/each}
        </nav>
      {/if}
      {#if error||publicError||adError}<div class="feed-warning" role="status"><p>{error||publicError||adError}</p><button disabled={loading} onclick={()=>void load()}>Ανανέωση</button>{#if error}<a href="/app?tab=home&channel=members&view=settings">Το προφίλ της κοινότητας</a>{/if}</div>{/if}
      {#if notice}<div class="feed-notice" role="status">{notice}<button aria-label="Κλείσιμο ενημέρωσης" onclick={()=>notice=''}><MobileIcon name="close" size={16}/></button></div>{/if}
      {#if !day||cards.length}
      <!-- svelte-ignore a11y_no_noninteractive_tabindex (Scrollable feed supports native keyboard scrolling.) -->
      <section class="feed-viewport club-stage" bind:this={viewport} use:feedStage={true} onscroll={reveal} aria-label="Δημοσιεύσεις κοινότητας" tabindex="0">
        {#if loading&&!cards.length}<div class="feed-empty" role="status"><MobileIcon name="crest" size={36}/><p>Η κερκίδα ετοιμάζεται…</p></div>{/if}
        {#each shown as card,index(card.key)}
          {#if card.kind==='creator'}{@const post=card.post}
            <article data-feed-item class="feed-card creator-card" class:has-media={!!post.video||!!post.images.length} data-testid="fan-social-post" data-post-id={post.id}>
              <header class="card-author">
                <div class="author-details">
                  {#if post.is_story}
                    <span class="via">Ιστορία · {post.story_active&&post.story_expires_at?'Έως '+new Date(post.story_expires_at).toLocaleString('el-CY',{timeZone:'Asia/Nicosia',day:'numeric',month:'short',hour:'2-digit',minute:'2-digit'}):post.state==='published'?'Ιδιωτικό αρχείο':'24 ώρες'}</span>
                  {:else if view==='mentions'&&myReference}
                    {#if post.signals?.mentions.some(row=>row.member_id===myReference)}
                      <span class="via">Σε ανέφεραν στην ανάρτηση</span>
                    {:else}
                      <button class="via mention-comment" onclick={()=>comments=post.id}>Σε ανέφεραν σε σχόλιο →</button>
                    {/if}
                  {:else if post.signals?.reposted_by&&view!=='reposts'&&!author}
                    {@const via=post.signals.reposted_by}
                    <a class="via" href={fanCreatorHref(via.member_id)}>↻ Αναδημοσίευση από @{via.handle}</a>
                  {:else if post.signals?.reposted&&!author}
                    <a class="via" href={href('reposts')}>↻ Το αναδημοσίευσες</a>
                  {/if}
                  <a href={post.own?'/app?tab=profile':post.author.member_id?fanCreatorHref(post.author.member_id):href()}>
                    <strong>{post.author.display_name}</strong>
                    <small>{post.author.handle?'@'+post.author.handle:'Φίλαθλος'} · {date(post.created_at)}</small>
                  </a>
                </div>
                {#if post.own}
                  {#if post.is_story&&post.state==='published'&&!post.story_active}
                    <span class="post-state">Αρχείο<small>Μόνο εγώ</small></span>
                  {:else}
                    <span class="post-state">{stateName[post.state]}<small>{audienceName[post.audience]}</small></span>
                  {/if}
                    <RecordActions label="Δική μου ανάρτηση" context={$controller.user?.id+':'+$controller.user?.role+':'+post.id+':'+post.revision+':'+post.state} disabled={loading||!!busy||!!confirmDelete}>
                      {#snippet more()}
                        <button type="button" disabled={!!busy} onclick={()=>openComposer(post)}>{post.is_story?'Επεξεργασία ιστορίας':'Επεξεργασία ανάρτησης'}</button>
                        <button type="button" data-danger disabled={!!busy} onclick={()=>confirmDelete=deletionKey($controller.user?.id,post)}>{post.is_story?'Διαγραφή ιστορίας':'Διαγραφή ανάρτησης'}</button>
                      {/snippet}
                    </RecordActions>
                {:else if footVers && !post.is_story && post.state==='published'}
                  <button class="report-post" type="button" disabled={loading||!!busy}
                    aria-label={'Αναφορά ανάρτησης · '+post.author.display_name} onclick={()=>openReport(post)}>Αναφορά</button>
                {/if}
              </header>
              {#if post.video||post.images.length}
                <div class="creator-media">
                  <MobileFanSocialMedia {controller} {post} active={!mutedMedia} onUnavailable={()=>unavailable(post.id)}
                    onLike={!post.is_story&&post.state==='published'&&!post.liked&&!busy?()=>void interact(post,'like'):undefined}/>
                </div>
                {#if post.body}<footer class="creator-caption"><p><MobileSocialText body={post.body} mentions={post.signals?.mentions}/></p></footer>{/if}
              {:else}
                <div class="text-moment"><MobileIcon name="crest" size={32}/><p><MobileSocialText body={post.body} mentions={post.signals?.mentions}/></p></div>
              {/if}
              {#if !post.is_story&&post.state==='published'}
                <MobileSocialActions {post} busy={loading||!!busy} onLike={()=>void interact(post,'like')}
                  onComments={()=>comments=post.id} onMark={kind=>void interact(post,kind)}
                  onFollow={()=>void followMember(post.author.member_id??undefined,post.signals?.relationship)}
                  onShare={()=>sharing=post}/>
              {/if}
              {#if post.own&&pendingDeletion(post)}<div class="delete-confirm" role="alert"><strong>Διαγραφή αυτής της ανάρτησης;</strong><p>Η ανάρτηση και το περιεχόμενό της θα αφαιρεθούν.</p><div><button disabled={!!busy} onclick={()=>confirmDelete=null}>Ακύρωση</button><button disabled={!!busy} onclick={()=>void remove(post)}>{post.is_story?'Διαγραφή ιστορίας':'Διαγραφή ανάρτησης'}</button></div></div>{/if}
            </article>
          {:else if card.kind==='advertisement'}
            <article data-feed-item class="feed-card advertisement-card" data-testid="fan-advertisement" data-ad-id={card.advertisement.id} data-ad-revision={card.advertisement.revision}><MobileFanAdvertisement {controller} advertisement={card.advertisement} active={!mutedMedia} onUnavailable={unavailableAdvertisement}/></article>
          {:else if card.kind==='reel'}{@const reel=card.reel}
            <article data-feed-item class="feed-card official-reel" data-testid="fan-reel-preview"><header class="card-author"><a href={href()+'&official='+reel.organization_id}><span class="avatar official"><MobileIcon name="crest"/></span><span><strong>{ownerName(reel.organization_id)} ✓</strong><small>Επίσημο βίντεο · {date(reel.published_at)}</small></span></a></header>
              <div class="official-video">{#if reel.provider==='direct'}<MobileReelVideo src={reel.media_url} title={reel.title} active={!mutedMedia}/>{:else}<a href={'/app?tab=home&channel=reels&reel='+reel.id}><MobileIcon name="film" size={50}/><strong>{reel.title}</strong><span>Πάτησε για προβολή βίντεο</span></a>{/if}</div>
              <div class="reel-caption">
                <div>
                  <h2><MobileSocialText body={reel.title}/></h2>
                  {#if reel.caption}<p><MobileSocialText body={reel.caption}/></p>{/if}
                </div>
                <a class="reel-open" data-testid="fan-reel-open" aria-label={'Άνοιγμα βίντεο · '+reel.title}
                  href={'/app?tab=home&channel=reels&reel='+reel.id}><MobileIcon name="arrow"/></a>
              </div>
              <div class="reel-actions">
                <button type="button" disabled={!!likingReel} class:liked={reel.liked} aria-pressed={reel.liked} aria-label={'Μου αρέσει · '+reel.likes_count} onclick={()=>void changeReel(reel.id,!reel.liked)}>
                  <strong aria-hidden="true">{reel.liked?'♥':'♡'}</strong> {reel.likes_count}
                </button>
                <button type="button" aria-label={'Σχόλια · '+reel.comments_count} onclick={()=>reelComments=reel.id}>
                  <MobileIcon name="messages" size={20}/> {reel.comments_count}
                </button>
              </div>
            </article>
          {:else if card.kind==='publication'}{@const item=card.publication}
            <MobileFeedPublication {item} href={publicationHref(item)} eager={index===0}/>
          {:else if card.kind==='match'}{@const match=card.match}
            <MobileFeedFixture {match} member/>
          {:else}<div data-feed-item class="feed-polls"><MobilePolls {controller} inFeed initialPolls={ballots[card.owner]} organization={card.owner} title={card.owner==='lefteria_fc'?'Η γνώμη της κερκίδας':'Η φωνή της Ακαδημίας'}/></div>{/if}
        {/each}
        {#if !loading&&personal&&mediaTab!=='all'&&!cards.length&&!error}
          <div class="feed-empty" role="status"><p>{next!==null?'Δεν βρέθηκε αυτή η μορφή στις πρόσφατες αναρτήσεις.':'Δεν υπάρχουν ακόμη αναρτήσεις αυτής της μορφής.'}</p>
            <button type="button" onclick={()=>mediaTab='all'}>Όλες οι αναρτήσεις</button></div>
        {:else if !loading&&!cards.length&&!error&&collection}
          <div class="feed-empty"><MobileIcon name="crest" size={40}/>
            <h2>{view==='topics'?'Δεν υπάρχουν νέες αναρτήσεις για τα θέματά σου.':view==='saved'?'Δεν έχεις αποθηκεύσει αναρτήσεις.':view==='mentions'?'Δεν υπάρχουν ακόμη αναφορές.':view==='reposts'?'Δεν υπάρχουν αναδημοσιεύσεις.':'Δεν υπάρχουν διαθέσιμες αναρτήσεις.'}</h2>
            {#if view==='topics'||view==='tag'}<a href={href('discover')}>Ανακάλυψε θέματα</a>
            {:else}<a href={href()}>Επιστροφή στο Feed</a>{/if}
          </div>
        {:else if !loading&&!cards.length&&!error}<div class="feed-empty"><MobileIcon name="users" size={42}/><h2>{view==='following'?'Φτιάξε τη δική σου κερκίδα':view==='mine'?'Κράτησε την πρώτη σου στιγμή':'Η κοινότητα ξεκινά εδώ'}</h2><p>{view==='following'?'Ακολούθησε τις επίσημες σελίδες, φίλους και παίκτες για να βλέπεις τις δημοσιεύσεις τους.':view==='mine'?'Δημιούργησε μια ανάρτηση με βίντεο, φωτογραφίες ή ένα μήνυμα.':'Οι δημοσιεύσεις της κοινότητας εμφανίζονται εδώ.'}</p><a href={view==='mine'?href('mine')+'&write=1':href('discover')}>{view==='mine'?'Δημιουργία ανάρτησης':'Ανακάλυψε προφίλ'}</a></div>{/if}
        {#if hasMore}<button class="load-more" disabled={loading||loadingMore} onclick={()=>void more()}>{loadingMore?'Φόρτωση…':'Περισσότερες στιγμές'}</button>{/if}
      </section>
      {/if}
    {/if}
  </div>
  <aside class="community-side"><div class="side-card"><span class="eyebrow">Η ΔΙΚΗ ΣΟΥ ΦΩΝΗ</span><h2>Πιο κοντά<br/>στην ομάδα.</h2><p>Μοιράσου μια στιγμή. Βρες τους φίλους σου. Ζήσε κάθε αγώνα μαζί μας.</p><a href={href('discover')}>Βρες την κοινότητα <MobileIcon name="arrow" size={18}/></a></div><nav><a href="/app?tab=predict"><MobileIcon name="target"/>Προβλέψεις αγώνων</a><a href="/app?tab=potm"><MobileIcon name="star"/>Ο παίκτης του αγώνα</a><a href="/app?tab=home&channel=reels"><MobileIcon name="film"/>Όλα τα βίντεο συλλόγου</a><a href={href('connections')}><MobileIcon name="users"/>Οι συνδέσεις μου</a><a href="/app?tab=home&channel=mine"><MobileIcon name="book"/>Ιδιωτικό αρχείο αναρτήσεων</a></nav><p>Λευτεριά FC<br/><span>Η ομάδα μας. Η ιστορία μας.</span></p></aside>
</section>
{#if reelComments}
  {@const reelId=reelComments}
  {#key reelId}
    <MobileReelComments id={reelId} {controller} onClose={()=>{if(reelComments===reelId)reelComments=null;}}
      onWithdrawn={()=>{if(reelComments===reelId)hideReel(reelId);}} onDenied={cause=>{if(reelComments===reelId)hideReel(reelId,cause);}}
      onChanged={()=>void changeReel(reelId)}/>
  {/key}
{/if}
{#if reporting}
  {@const selected=reporting}
  {#key selected}
    <FootVersReport {controller} post={selected.post} valid={selected.valid} onClose={()=>reporting=null}
      onUnavailable={()=>{reporting=null;notice='Η ανάρτηση δεν είναι πλέον διαθέσιμη.';void refreshPost(selected.post.id);}}/>
  {/key}
{/if}
{#if sharing}
  {@const selected=sharing}
  <MobileFanShareSheet {controller} post={selected} onClose={()=>sharing=null}
    onUnavailable={()=>{notice='Η κοινοποίηση δεν είναι διαθέσιμη.';void refreshPost(selected.id);}}/>
{/if}
{#if composer}<MobileFanSocialComposer {controller} initial={editPost} initialStory={!editPost&&params.get('type')==='story'} initialTopic={editPost?null:topic} onClose={closeComposer} onSaved={saved}/>{/if}
{#if comments}
  {@const targetPost=posts.find(row=>row.id===comments)}
  <MobileFanSocialComments {controller} postId={comments} mentionsFirst={view==='mentions'&&!!myReference&&!targetPost?.signals?.mentions.some(row=>row.member_id===myReference)} onClose={()=>comments=null} onChanged={()=>comments&&void refreshPost(comments)} onUnavailable={()=>comments&&unavailable(comments)}/>{/if}

<style>
  .report-post{border:0;min-height:44px;padding:0 12px;border-radius:var(--lf-radius);color:var(--lf-text);background:var(--lf-accent-wash);font:inherit;font-weight:600;cursor:pointer}
  .report-post:focus-visible{outline:2px solid var(--lf-accent)}
  .community{display:grid;grid-template-columns:190px minmax(0,620px) minmax(180px,230px);gap:24px;width:min(100%,1120px);margin:auto;color:var(--lf-text);grid-column:1/-1}.community-main{min-width:0}.community-rail,.community-side{align-self:start;position:sticky;top:24px}.community-rail{display:grid;gap:4px;padding-top:12px}.rail-brand{display:flex;align-items:center;gap:10px;padding:0 6px 24px;color:var(--lf-accent)}.rail-brand span{font:600 19px/1.1 var(--lf-heading)}.rail-brand strong{color:var(--lf-text);font-weight:800}.community a{text-decoration:none;color:inherit}.community-rail>a,.community-side nav a{display:flex;align-items:center;gap:12px;min-height:48px;padding:8px 12px;border-radius:var(--lf-radius);font-size:13px;font-weight:600}.community-rail>a.chosen{color:var(--lf-accent);background:var(--lf-accent-wash)}.community-rail>a.create{margin-top:16px;background:var(--lf-accent);color:var(--lf-on-accent);justify-content:center}.rail-shop{margin-top:24px;border:1px solid var(--lf-line)}.rail-shop small{display:block;color:var(--lf-muted);font-size:10px;margin-top:3px}.rail-note{font-size:11px;line-height:1.6;color:var(--lf-muted);padding:16px 10px}.community-top{display:flex;align-items:center;justify-content:space-between;gap:12px;padding:8px 0 16px}.eyebrow{font-size:10px;font-weight:700;letter-spacing:.1em;color:var(--lf-accent)}h1{font:800 var(--lf-page-title)/1.1 var(--lf-heading);margin:4px 0 0}.top-actions{display:flex;gap:4px}.top-actions a,.top-actions button{display:grid;place-items:center;min-width:44px;min-height:44px;padding:8px}.feed-tabs{display:flex;gap:20px;overflow-x:auto;border-bottom:1px solid var(--lf-line);margin-bottom:14px}.feed-tabs a{flex:none;min-height:46px;align-content:center;border-bottom:2px solid transparent;font-size:13px;font-weight:700;color:var(--lf-muted)}.feed-tabs a[aria-current]{color:var(--lf-text);border-color:var(--lf-accent)}button{min-height:44px;padding:8px 12px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);background:var(--lf-surface);color:var(--lf-text);font:inherit;cursor:pointer}button:disabled{opacity:.55;cursor:default}.feed-viewport{display:flex;flex-direction:column;gap:16px;outline-offset:3px}.feed-card{position:relative;flex:none;min-width:0;overflow:hidden;border:1px solid var(--lf-line);border-radius:14px;background:var(--lf-surface)}.card-author{display:flex;justify-content:space-between;align-items:center;gap:10px;padding:14px 16px}.card-author>a{display:flex;align-items:center;gap:10px;min-width:0}.card-author strong{display:block;font-size:13px;overflow-wrap:anywhere}.card-author small{display:block;font-size:10px;color:var(--lf-muted);margin-top:3px}.avatar{display:grid;place-items:center;width:36px;height:36px;flex:none;border-radius:50%;border:1px solid var(--lf-line);background:var(--lf-bg);overflow:hidden}.avatar img{width:100%;height:100%;object-fit:cover}.avatar.official{color:var(--lf-accent);border-color:var(--lf-brand-edge)}.post-state{font-size:10px;color:var(--lf-accent);text-align:right}.post-state small{font-size:9px}.creator-media,.official-video{height:clamp(280px,58dvh,580px);min-height:0;background:var(--lf-bg)}.text-moment{display:grid;align-content:center;justify-items:center;min-height:300px;padding:32px;background:radial-gradient(ellipse at top, var(--lf-accent-wash),transparent 80%)}.text-moment>p{font:700 clamp(24px,4vw,36px)/1.2 var(--lf-heading);white-space:pre-wrap;overflow-wrap:anywhere;width:100%;text-align:center}.text-moment :global(svg){color:var(--lf-accent);opacity:.7}.creator-caption{padding:10px 16px 12px}.creator-caption>p{margin:0 0 8px;white-space:pre-wrap;overflow-wrap:anywhere;font-size:14px;line-height:1.5}.delete-confirm{position:absolute;inset:auto 0 0;z-index:3;padding:24px;background:var(--lf-bg);border-top:2px solid var(--lf-accent)}.delete-confirm p{font-size:13px}.delete-confirm>div{display:flex;gap:10px}.official-video>a{display:grid;height:100%;place-content:center;justify-items:center;gap:20px;padding:24px;text-align:center;background:radial-gradient(ellipse at top,var(--lf-accent-wash),transparent 80%)}.official-video :global(svg){color:var(--lf-accent)}.official-video strong{font:700 32px/1.1 var(--lf-heading)}.official-video span{font-size:12px;color:var(--lf-muted)}.reel-caption{display:flex;align-items:center;justify-content:space-between;padding:18px;gap:12px}.reel-caption h2{font:800 clamp(24px,3vw,32px)/1.08 var(--lf-heading);margin:0;overflow-wrap:anywhere}.reel-caption p{font-size:12px;line-height:1.5;margin:6px 0;color:var(--lf-muted)}.reel-caption small{font-size:11px;color:var(--lf-accent)}.reel-caption> :global(svg){flex:none;color:var(--lf-accent)}.feed-polls:empty{display:none}.load-more{width:100%;margin-bottom:16px}.feed-empty{display:grid;place-content:center;justify-items:center;gap:10px;padding:24px 12px;text-align:center;border:1px dashed var(--lf-line);background:var(--lf-surface)}.feed-empty h2{font:700 var(--lf-workspace-section)/1.2 var(--lf-heading);margin:0}.feed-empty p{max-width:28rem;color:var(--lf-muted);font-size:13px;line-height:1.6;margin:0}.feed-empty>a{min-height:44px;padding:10px 16px;background:var(--lf-accent);color:var(--lf-on-accent);border-radius:var(--lf-radius);font-size:13px;font-weight:700}.feed-empty :global(svg){color:var(--lf-accent)}.feed-warning,.feed-notice{display:flex;align-items:center;gap:8px;flex-wrap:wrap;padding:10px 12px;margin-bottom:12px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);font-size:11px;background:var(--lf-surface)}.feed-warning p{margin:0;flex:1}.feed-warning button,.feed-notice button{min-height:36px;font-size:11px}.feed-warning a{color:var(--lf-accent)}.feed-notice button{margin-left:auto}.mine-intro{display:flex;flex-wrap:wrap;gap:8px 14px;align-items:center;justify-content:space-between;margin-bottom:16px}.mine-intro p{font-size:12px;line-height:1.5;color:var(--lf-muted);margin:0}.mine-intro>a{flex:none;display:flex;gap:6px;align-items:center;min-height:44px;color:var(--lf-accent);font-size:12px}.creator-profile{display:flex;flex-wrap:wrap;gap:14px;align-items:center;padding:20px 0;border-bottom:1px solid var(--lf-line);margin-bottom:16px}.creator-profile h2{font:700 30px/1 var(--lf-heading);margin:0 0 6px}.creator-profile p,.creator-profile span{font-size:12px;color:var(--lf-muted);margin:4px 0}.creator-avatar{display:grid;place-items:center;width:56px;height:56px;border-radius:50%;background:var(--lf-surface);color:var(--lf-accent)}.creator-actions{display:flex;gap:10px;flex-wrap:wrap;width:100%;font-size:12px}.creator-actions a{min-height:44px;align-content:center;color:var(--lf-accent)}.community-side{padding-top:18px}.side-card{padding:24px 18px;border:1px solid var(--lf-brand-edge);border-radius:12px;background:linear-gradient(145deg,var(--lf-accent-wash),transparent)}.side-card h2{font:800 36px/.95 var(--lf-heading);margin:16px 0}.side-card p{font-size:12px;color:var(--lf-muted);line-height:1.6}.side-card a{display:flex;justify-content:space-between;align-items:center;min-height:44px;margin-top:16px;font-size:12px;font-weight:700;color:var(--lf-accent)}.community-side nav{display:grid;gap:4px;margin-top:20px}.community-side nav a{font-size:11px;font-weight:400;padding-inline:0;color:var(--lf-muted)}.community-side nav :global(svg){color:var(--lf-accent);width:18px}.community-side>p{font:700 16px/1.4 var(--lf-heading);margin-top:28px}.community-side>p span{font:400 10px/1.5 var(--lf-body);color:var(--lf-muted)}
  @media(max-width:1250px){.community{grid-template-columns:170px minmax(0,620px);justify-content:center;gap:20px}.community-side{display:none}}
  @media(max-width:1023px){.community{grid-template-columns:minmax(0,680px);gap:0;max-width:680px}.community-rail{display:none}}
  @media(max-width:767px){.community{width:100%}.community-top{padding:4px 0 10px}.community-top h1{font-size:var(--lf-page-title)}.top-actions{gap:0}.top-actions a,.top-actions button{min-width:44px;padding:6px;border:0;background:transparent}.feed-tabs{gap:18px;margin-bottom:10px}.feed-tabs a{font-size:12px;min-height:40px}.feed-viewport{--slide-height:max(24rem,calc(100dvh - 16rem - env(safe-area-inset-top,0px) - env(safe-area-inset-bottom,0px)));block-size:var(--slide-height);overflow-y:auto;scroll-snap-type:y mandatory;scrollbar-width:none;gap:12px;border-radius:12px;overscroll-behavior-y:contain}.feed-card{height:var(--slide-height);scroll-snap-align:start;scroll-snap-stop:normal;border-radius:12px}.creator-card,.official-reel{display:flex;flex-direction:column}.card-author{padding:10px 12px;flex:none}.card-author strong{font-size:12px}.creator-media,.official-video{flex:1;min-height:0;height:auto}.creator-media :global(.social-media){min-height:0}.creator-caption{padding:8px 12px;flex:none;max-height:40%;overflow-y:auto}.creator-caption>p{font-size:12px;line-height:1.4}.text-moment{flex:1;min-height:0;padding:24px;overflow:auto}.text-moment>p{font-size:30px}.reel-caption{padding:12px;flex:none}.reel-caption h2{font-size:24px}.reel-caption p{display:-webkit-box;-webkit-line-clamp:2;line-clamp:2;-webkit-box-orient:vertical;overflow:hidden}.feed-polls{scroll-snap-align:start}.feed-empty{margin-top:10px}.feed-warning{font-size:10px;padding:8px;margin-bottom:8px}.feed-warning button{min-height:32px}.mine-intro{margin-bottom:10px}.mine-intro p{flex-basis:100%;font-size:12px}.creator-profile{padding:12px 0;margin-bottom:10px}.creator-profile h2{font-size:26px}}
  @media(prefers-reduced-motion:reduce){.feed-viewport{scroll-snap-type:none}}
  .community-top{padding:0;gap:8px}
  .community-top>div:first-child{min-width:0}
  .community-top h1{max-width:100%;text-overflow:ellipsis;overflow:hidden;white-space:nowrap}
  .top-actions a[aria-current]{color:var(--lf-accent)}
  .fixture-thread{display:grid;align-items:center;grid-template-columns:auto minmax(0,1fr) auto;gap:12px;padding:12px 16px;margin-bottom:8px;background:linear-gradient(112deg,var(--lf-accent-wash),transparent),var(--lf-surface);border-inline-start:3px solid var(--lf-accent);color:var(--lf-text);text-decoration:none}
  .fixture-thread strong{font:800 21px/1.1 var(--lf-heading);overflow-wrap:anywhere}
  .fixture-thread b,.fixture-thread :global(svg){color:var(--lf-accent)}
  .fixture-thread small{font-size:12px;margin-top:4px;display:block;color:var(--lf-muted);overflow-wrap:anywhere}
  .activity-back{display:flex;align-items:center;gap:8px;min-height:44px;color:var(--lf-accent);font-size:14px;font-weight:700;text-decoration:none}
  .feed-tabs{scrollbar-width:none;overscroll-behavior-x:contain}
  @media(max-width:420px){.community-top .top-actions .profile-shortcut{display:none}.community-top .top-actions{gap:0}.community-top .top-actions a,.community-top .top-actions button{box-sizing:border-box;padding:4px}.community-top>div:first-child h1{font-size:21px}}
  .community-top h1{font-size:var(--lf-workspace-title);margin:0;overflow-wrap:anywhere}
  .feed-tabs{margin-bottom:8px}
  .feed-tabs a{min-height:44px}
  .club-stage .creator-card,.club-stage .official-reel{display:flex;flex-direction:column}
  .club-stage .creator-media,.club-stage .official-video{flex:1;min-height:0;height:auto}
  .official-video :global(.player){height:100%}
  .club-stage .creator-media :global(.social-media){min-height:0}
  .club-stage .text-moment{flex:1;min-height:0;overflow:auto}
  .club-stage .creator-caption,.club-stage .reel-caption{max-height:38%;overflow-y:auto;flex:none}
  .club-stage .card-author{flex:none}
  
  
  .club-stage .load-more{min-height:48px}
  @media(max-width:767px){
    .community-main{min-width:0}
    .community-top .top-actions{flex-shrink:0}
    .feed-tabs{gap:16px}

  }
  .creator-profile{border-top:3px solid var(--lf-accent);padding:16px;background:linear-gradient(112deg,var(--lf-accent-wash),transparent),var(--lf-surface);overflow-wrap:anywhere}
  .creator-avatar{width:72px;height:72px;border:2px solid var(--lf-accent);font:800 30px/1 var(--lf-heading);overflow:hidden}
  .creator-avatar img{width:100%;height:100%;object-fit:cover}
  .creator-profile>div:nth-child(2){min-width:0;flex:1}
  .creator-profile .creator-actions{align-items:center;gap:12px}
  .creator-actions button{min-height:44px;background:var(--lf-accent);color:var(--lf-on-accent);border:0;padding:8px 16px;font-weight:700}
  .creator-profile .creator-actions a{font-size:14px}
  .club-stage .creator-card{container:moment / size;isolation:isolate}
  .creator-card>.card-author{flex-shrink:0;gap:8px;min-height:44px;background:var(--lf-surface);border-bottom:1px solid var(--lf-line)}
  .author-details{display:flex;flex-direction:column;flex:1;min-width:0;gap:3px}
  .author-details a{display:block;color:inherit;text-decoration:none}
  .author-details .via{font-weight:700;font-size:12px;line-height:1.28;color:var(--lf-accent);overflow-wrap:anywhere}
  .author-details .mention-comment{background:none;border:0;text-align:start;padding:5px 0 8px;cursor:pointer;text-decoration:underline;text-underline-offset:3px}
  .author-details strong,.author-details small{overflow:hidden;text-overflow:ellipsis;white-space:nowrap;display:block}
  .author-details strong{font:750 19px/1.1 var(--lf-heading)}
  .author-details small{font-size:12px;line-height:1.25;color:var(--lf-muted)}
  .creator-card .post-state{flex:none}
  .club-stage .text-moment{align-content:safe center;padding:clamp(16px,5vw,32px)}
  .text-moment>p{margin-block:12px}
  .community-main{position:relative}
  .community-main .feed-notice{position:absolute;inset:auto 12px 12px;z-index:5;min-height:48px;box-sizing:border-box;box-shadow:0 6px 24px color-mix(in srgb,var(--lf-bg) 52%,transparent);background:var(--lf-surface);border-inline-start:3px solid var(--lf-accent)}
  .community-main .feed-notice button{min-width:44px;min-height:44px}
  .profile-tabs a{display:flex;align-items:center;font:700 17px/1.1 var(--lf-heading);border-bottom:3px solid transparent;color:var(--lf-muted);min-height:44px;text-decoration:none}
  .profile-tabs a[aria-current]{border-color:currentColor;color:var(--lf-accent)}
  @container moment (min-height:480px) and (min-width:315px){
    .club-stage .creator-caption{padding-inline-end:78px;max-height:24%}
    .club-stage .text-moment{padding-inline-end:80px}
    .creator-card .card-author{padding-block:8px}
  }
  @container moment (max-height:479px){
    .creator-card .card-author{padding-block:5px}
    .club-stage .creator-caption{max-height:23%;padding-block:4px}
    .club-stage .creator-caption>p{font-size:13px;margin:0}
  }
  .club-stage .feed-polls{overflow-y:auto;display:grid;align-content:safe center;background:var(--lf-surface);padding:16px}
  .official-reel{position:relative}
  .reel-open{display:grid;place-items:center;min-height:44px;min-width:44px;color:var(--lf-accent)}
  .reel-caption>div{min-width:0;overflow-wrap:anywhere}
  .reel-actions{display:flex;justify-content:space-evenly;flex:none;gap:8px}
  .reel-actions button{display:flex;align-items:center;justify-content:center;gap:6px;color:var(--lf-text);background:transparent;border:0;min-width:48px;min-height:44px;font:700 14px/1 var(--lf-heading);font-variant-numeric:tabular-nums;cursor:pointer}
  .reel-actions button.liked{color:var(--lf-accent);border-color:currentColor}
  .reel-actions strong{font-size:23px}
  @media(min-height:660px) and (min-width:340px){
    .reel-actions{position:absolute;right:10px;bottom:30%;flex-direction:column}
    .reel-actions button{min-height:52px;flex-direction:column;background:color-mix(in srgb,var(--lf-bg) 80%,transparent);border:1px solid var(--lf-line);border-radius:var(--lf-radius);padding:5px;gap:2px}
    .club-stage .reel-caption{max-height:24%}
  }
  .profile-tabs{display:flex;gap:14px;overflow-x:auto;border-bottom:1px solid var(--lf-line);margin-block:0 12px}
  .profile-tabs button{min-height:44px;background:transparent;white-space:nowrap;color:var(--lf-muted);font:700 17px/1.1 var(--lf-heading);border:0;border-bottom:3px solid transparent;padding:0 4px;cursor:pointer}
  .profile-tabs button[aria-pressed=true]{color:var(--lf-accent);border-color:currentColor}
</style>
