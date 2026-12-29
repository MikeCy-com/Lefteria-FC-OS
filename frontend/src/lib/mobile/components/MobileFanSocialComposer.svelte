<script lang="ts">
  import MobileFanCaption from './MobileFanCaption.svelte';
  import {captionLimits} from '../fan-social-text.ts';
  import {onMount,untrack} from 'svelte';
  import {beforeNavigate} from '$app/navigation';
  import MobileIcon from './MobileIcon.svelte';
  import MobileFanSocialMedia from './MobileFanSocialMedia.svelte';
  import type {MobileAuthController} from '../controller.ts';
  import {fanSocialFileError,FAN_VIDEO_SECONDS,type FanAudience,type FanSocialPost} from '../fan-social.ts';
  import {startFanCapture,type FanCapture} from '../fan-media-capture.ts';
  let {controller,initial=null,initialTopic=null,initialStory=false,onClose,onSaved}:{controller:MobileAuthController;initialStory?:boolean;initialTopic?:string|null;initial?:FanSocialPost|null;onClose:()=>void;onSaved:(post:FanSocialPost)=>void}=$props();
  let story=$state(untrack(()=>initial?!!initial.is_story:initialStory)),started=$state(false);
  let dialog=$state<HTMLDialogElement>(),camera=$state<HTMLVideoElement>(),body=$state(untrack(()=>initial?.body??(initialTopic?'#'+initialTopic+' ':''))),audience=$state<FanAudience>(untrack(()=>initial?.audience??'private'));
  let post=$state<FanSocialPost|null>(untrack(()=>initial)),files=$state<File[]>([]),previews=$state<string[]>([]),busy=$state(false),step=$state(''),error=$state('');
  let capture=$state<FanCapture|null>(null),photoStream=$state<MediaStream|null>(null),openingCamera=$state(false),seconds=$state(0),microphone=$state(true),facing=$state<'user'|'environment'>('environment');
  let videoEnabled=$state<boolean|null>(null);
  let refreshing=$state(false),pollingPaused=$state(false),statusPolls=0,refreshVersion=0;
  const STATUS_POLL_LIMIT=30;
  let confirmClose=$state(false),invalidDuration=$state(false),alive=false,leaving=false,poll:ReturnType<typeof setTimeout>|undefined,upload:AbortController|null=null,captureAbort:AbortController|null=null;
  let draftId='',videoId='',savedBody=$state(untrack(()=>initial?.body??''));
  const isVideo=$derived(files[0]?.type.startsWith('video/')??false);
  const processing=$derived(post?.video?.state==='quarantined'||post?.video?.state==='processing');
  const checking=$derived(post?.state==='checking');
  const mediaPresent=$derived(files.length>0||!!post?.images.length||!!post?.video);
  const safetyHold=$derived(!!post?.moderation?.reason_codes.includes('safety_review_required'));
  const checkUnavailable=$derived(checking&&post?.moderation?.status==='unavailable');
  const dirty=$derived(body!==savedBody||files.length>0||audience!==(post?.audience??'private'));
  const hasContent=$derived(!invalidDuration&&(!!body.trim()||files.length>0||!!post?.images.length||!!post?.video));
  const canPublish=$derived(!busy&&!(story&&post?.state==='published'&&!dirty)&&!processing&&post?.video?.state!=='rejected'&&(!checking||audience==='private'));
  const canRetry=$derived(checkUnavailable&&!mediaPresent&&!safetyHold&&!busy&&!dirty&&!processing&&post?.video?.state!=='rejected'&&post?.audience!=='private');
  function clearPreviews(){for(const url of previews)URL.revokeObjectURL(url);previews=[];}
  function stopCapture(){captureAbort?.abort();capture?.cancel();capture=null;photoStream?.getTracks().forEach(track=>track.stop());photoStream=null;if(camera)camera.srcObject=null;openingCamera=false;}
  function close(){if(busy)return;if(dirty||capture||photoStream||openingCamera){stopCapture();confirmClose=true;return;}leaving=true;onClose();}
  function cancel(){leaving=true;upload?.abort();stopCapture();onClose();}
  beforeNavigate(navigation=>{if(!leaving&&(dirty||busy||capture||photoStream||openingCamera)){navigation.cancel();stopCapture();confirmClose=true;}});
  function failure(cause:unknown){
    const status=cause&&typeof cause==='object'&&'status' in cause?cause.status:null;
    if(status===409)return 'Η ανάρτηση άλλαξε. Ανανέωσε πριν συνεχίσεις.';
    if(status===403)return 'Για δημοσίευση χρειάζεται ενεργό, εγκεκριμένο προφίλ φιλάθλου. Έλεγξε την ορατότητα του προφίλ σου.';
    if(status===413)return 'Το αρχείο είναι μεγαλύτερο από το επιτρεπόμενο όριο.';
    if(status===429)return 'Έφτασες το όριο ενεργειών. Δοκίμασε λίγο αργότερα.';
    return cause instanceof Error?cause.message:'Η αποθήκευση δεν ολοκληρώθηκε. Δοκίμασε ξανά.';
  }
  function arrange(index:number,move:-1|0|1){
    if(busy||isVideo||!files[index])return;
    const selected=[...files];
    const [image]=selected.splice(index,1);
    if(move)selected.splice(index+move,0,image);
    if(selected.length)selectFiles(selected);
    else{clearPreviews();files=[];invalidDuration=false;error='';}
  }
  function selectFiles(selected:File[]){
    error='';if(!selected.length)return;
    for(const file of selected){const invalid=fanSocialFileError(file);if(invalid){error=invalid;return;}}
    const videos=selected.filter(file=>file.type.startsWith('video/'));
    if(videos.length&&videoEnabled!==true){error='Το ανέβασμα βίντεο δεν είναι διαθέσιμο για το προφίλ σου αυτή τη στιγμή. Μπορείς να αποθηκεύσεις φωτογραφίες ιδιωτικά ή να δημοσιεύσεις κείμενο.';return;}
    if(videos.length&&selected.length!==1){error='Επίλεξε ένα βίντεο ή έως τέσσερις φωτογραφίες.';return;}
    if(selected.length>4){error='Μπορείς να προσθέσεις έως τέσσερις φωτογραφίες.';return;}
    clearPreviews();invalidDuration=false;files=selected;previews=selected.map(file=>URL.createObjectURL(file));videoId=crypto.randomUUID();
  }
  async function record(){
    if(capture||photoStream||openingCamera||busy||videoEnabled!==true)return;
    error='';openingCamera=true;captureAbort=new AbortController();const request=captureAbort;
    try{
      const session=await startFanCapture({audio:microphone,facingMode:facing,signal:request.signal,onSeconds:value=>{if(alive)seconds=value;}});
      if(!alive||request.signal.aborted){session.cancel();return;}
      capture=session;openingCamera=false;if(camera){camera.srcObject=session.stream;void camera.play().catch(()=>{});}
      const result=await session.result;
      if(alive&&!request.signal.aborted&&result)selectFiles([result]);
    }catch(cause){if(alive&&!request.signal.aborted)error=failure(cause);}
    finally{if(alive&&captureAbort===request){capture=null;openingCamera=false;if(camera)camera.srcObject=null;}}
  }
  async function photoCamera(){
    if(capture||photoStream||openingCamera||busy)return;openingCamera=true;error='';
    captureAbort=new AbortController();const request=captureAbort;
    try{
      if(!globalThis.isSecureContext||!navigator.mediaDevices?.getUserMedia)throw Error('Η κάμερα δεν είναι διαθέσιμη. Επίλεξε φωτογραφία από τη συσκευή σου.');
      const stream=await navigator.mediaDevices.getUserMedia({audio:false,video:{facingMode:{ideal:facing},width:{ideal:1920},height:{ideal:1080}}});
      if(!alive||request.signal.aborted){stream.getTracks().forEach(track=>track.stop());return;}
      photoStream=stream;openingCamera=false;
    }catch(cause){if(alive&&!request.signal.aborted){error=failure(cause);openingCamera=false;}}
  }
  async function takePhoto(){
    if(!camera?.videoWidth||!photoStream)return;
    const stream=photoStream,request=captureAbort;
    const canvas=document.createElement('canvas');canvas.width=camera.videoWidth;canvas.height=camera.videoHeight;
    const context=canvas.getContext('2d');if(!context){error='Η λήψη φωτογραφίας δεν υποστηρίζεται εδώ.';stopCapture();return;}
    context.drawImage(camera,0,0);const blob=await new Promise<Blob|null>(resolve=>canvas.toBlob(resolve,'image/jpeg',.9));
    if(!alive||photoStream!==stream||captureAbort!==request||request?.signal.aborted)return;
    stopCapture();if(!blob){error='Η φωτογραφία δεν αποθηκεύτηκε. Δοκίμασε ξανά.';return;}
    selectFiles([new File([blob],'lefteria-photo-'+Date.now()+'.jpg',{type:'image/jpeg'})]);
  }
  function statusMessage(current:FanSocialPost){
    if(current.is_story&&current.state==='published'&&!current.story_active)return 'Η ιστορία είναι στο ιδιωτικό σου αρχείο.';
    if(current.state==='published')return current.is_story?'Η ιστορία δημοσιεύτηκε. Θα φαίνεται για 24 ώρες.':'Η ανάρτηση δημοσιεύτηκε.';
    if(current.state==='pending')return 'Η ανάρτηση επισημάνθηκε βάσει των κανόνων της κοινότητας και στάλθηκε για έλεγχο. Μέχρι τότε είναι ορατή μόνο σε εσένα.';
    if(current.state==='checking'&&current.moderation?.reason_codes.includes('safety_review_required'))
      return 'Η ανάρτηση παραμένει ιδιωτική. Ο απαιτούμενος έλεγχος ασφάλειας δεν είναι ακόμη διαθέσιμος.';
    if(current.state==='checking'&&current.moderation?.status==='unavailable'&&(current.images.length||current.video))
      return 'Η δημοσίευση φωτογραφιών και βίντεο δεν είναι ακόμη διαθέσιμη. Η ανάρτηση παραμένει ιδιωτική.';
    if(current.state==='checking')return current.moderation?.status==='unavailable'
      ?'Ο αυτόματος έλεγχος δεν ολοκληρώθηκε. Η ανάρτηση παραμένει ιδιωτική. Δοκίμασε ξανά σε λίγο.'
      :current.moderation?.status==='retry'?'Ο αυτόματος έλεγχος θα επαναληφθεί. Μέχρι να ολοκληρωθεί, η ανάρτηση είναι ορατή μόνο σε εσένα.'
      :'Ελέγχουμε την ανάρτησή σου. Μέχρι να ολοκληρωθεί ο έλεγχος, είναι ορατή μόνο σε εσένα.';
    if(current.state==='rejected')return 'Η ανάρτηση χρειάζεται αλλαγές. Επεξεργάσου το περιεχόμενο και δημοσίευσέ το ξανά.';
    return current.video?.state==='processing'||current.video?.state==='quarantined'
      ?'Το βίντεο αποθηκεύτηκε και ετοιμάζεται.':'Το πρόχειρο αποθηκεύτηκε μόνο για εσένα.';
  }
  function awaitingStatus(current:FanSocialPost|null){return !!current&&(current.video?.state==='quarantined'||current.video?.state==='processing'||
    current.state==='checking'&&current.moderation?.status!=='unavailable');}
  function stopStatusWatch(){clearTimeout(poll);refreshVersion++;refreshing=false;}
  function watchStatus(reset=false){
    clearTimeout(poll);if(reset){statusPolls=0;pollingPaused=false;}
    if(!alive||busy||!awaitingStatus(post)){if(!awaitingStatus(post))pollingPaused=false;return;}
    if(statusPolls>=STATUS_POLL_LIMIT){pollingPaused=true;return;}
    poll=setTimeout(()=>void refresh(false),4000);
  }
  function received(current:FanSocialPost){
    const changedBody=body!==savedBody;post=current;
    if(!changedBody)body=current.body;
    savedBody=current.body;onSaved(current);
  }
  async function refresh(manual=true){
    if(!post||!alive||busy||refreshing)return;
    clearTimeout(poll);if(manual){statusPolls=0;pollingPaused=false;error='';}else statusPolls++;
    const id=post.id,request=++refreshVersion;refreshing=true;
    try{
      const current=await controller.getFanSocialPost(id);
      if(!alive||request!==refreshVersion||post?.id!==id)return;
      received(current);step=statusMessage(current);
    }catch(cause){if(alive&&request===refreshVersion){error=failure(cause);pollingPaused=awaitingStatus(post);}return;}
    finally{if(alive&&request===refreshVersion)refreshing=false;}
    if(alive&&request===refreshVersion)watchStatus();
  }
  async function refreshConflict(cause:unknown){
    if(!post||!cause||typeof cause!=='object'||!('status'in cause)||cause.status!==409)return;
    const id=post.id;
    try{const current=await controller.getFanSocialPost(id);if(alive&&post?.id===id)received(current);}
    catch(refreshError){if(alive)error=failure(refreshError);}
  }
  async function retryCheck(){
    if(!post||!canRetry)return;
    const id=post.id;busy=true;error='';step='Επανάληψη αυτόματου ελέγχου…';stopStatusWatch();
    try{
      const current=await controller.getFanSocialPost(id);if(!alive)return;
      received(current);audience=current.audience;
      if(current.state==='checking'&&current.moderation?.status==='unavailable'&&current.audience!=='private'&&
        !current.images.length&&!current.video&&!current.moderation.reason_codes.includes('safety_review_required')){
        const saved=await controller.publishFanSocialPost(id,current.audience,current.revision);if(!alive)return;
        received(saved);audience=saved.audience;step=statusMessage(saved);
      }else step=statusMessage(current);
    }catch(cause){if(alive){step='';error=failure(cause);await refreshConflict(cause);}}
    finally{if(alive){busy=false;watchStatus(true);}}
  }
  async function removeStoredMedia(slot:number|null){
    if(!post||busy)return;busy=true;error='';stopStatusWatch();
    try{const current=slot!==null?await controller.changeFanSocialImage(post.id,slot,post.revision,null):post.video?await controller.removeFanSocialVideo(post.id,post.video.id,post.revision):post;
      if(alive){post=current;onSaved(current);step='Το αρχείο αφαιρέθηκε. Η ανάρτηση χρειάζεται νέα υποβολή για να δημοσιευτεί.';}}
    catch(cause){if(alive){step='';error=failure(cause);await refreshConflict(cause);}}finally{if(alive){busy=false;watchStatus(true);}}
  }
  async function save(publish=false){
    if(busy||capture||photoStream||openingCamera||!hasContent||captionLimits(body))return;
    if(story&&post?.story_active&&(!publish||audience==='private')&&
      !window.confirm('Να αποσυρθεί η ενεργή ιστορία και να αποθηκευτεί ως ιδιωτικό πρόχειρο;'))return;
    busy=true;error='';stopStatusWatch();upload=new AbortController();const request=upload;
    try{
      step='Αποθήκευση λεζάντας…';
      let saved=post;started=true;
      if(!saved&&story)saved=await controller.createFanStory(draftId,body.trim(),request.signal);
      else if(!saved||saved.body!==body.trim()||saved.state==='checking'&&audience!==saved.audience)
        saved=await controller.saveFanSocialPost(saved?.id??draftId,body.trim(),saved?.revision??0);
      if(!!saved.is_story!==story)throw Error('Ο τύπος της δημοσίευσης άλλαξε. Άνοιξε ξανά το πρόχειρο.');
      if(!alive||request.signal.aborted)return;post=saved;body=saved.body;savedBody=saved.body;
      if(files.length){
        if(saved.video){step='Αντικατάσταση βίντεο…';saved=await controller.removeFanSocialVideo(saved.id,saved.video.id,saved.revision);if(!alive)return;post=saved;}
        for(const slot of [...saved.images]){saved=await controller.changeFanSocialImage(saved.id,slot,saved.revision,null,request.signal);if(!alive)return;post=saved;}
        if(isVideo){step='Ανέβασμα βίντεο · '+(files[0].size/1024/1024).toFixed(1)+' MiB';
          saved=await controller.uploadFanSocialVideo(saved.id,videoId,saved.revision,files[0],request.signal);
        }else{
          for(let index=0;index<files.length;index++){step='Ανέβασμα φωτογραφίας '+(index+1)+' από '+files.length;
            saved=await controller.changeFanSocialImage(saved.id,index+1,saved.revision,files[index],request.signal);if(!alive)return;post=saved;}
        }
        if(!alive)return;post=saved;clearPreviews();files=[];
      }
      if(story&&!publish&&saved.audience!=='private'&&!processing){
        saved=await controller.publishFanSocialPost(saved.id,'private',saved.revision);
        if(!alive)return;
        post=saved;
      }else if(publish){
        if(saved.video&&saved.video.state!=='ready'){step='Το βίντεο αποθηκεύτηκε και ετοιμάζεται. Η δημοσίευση βίντεο δεν είναι ακόμη διαθέσιμη.';}
        else{step=audience==='private'?'Αποθήκευση ιδιωτικής ανάρτησης…':'Έλεγχος ανάρτησης για δημοσίευση…';saved=await controller.publishFanSocialPost(saved.id,audience,saved.revision);if(!alive)return;post=saved;}
      }
      onSaved(saved);
      if(!publish&&story&&saved.audience==='private')audience='private';
      step=statusMessage(saved);
    }catch(cause){if(alive){step='';error=request.signal.aborted?'Το ανέβασμα ακυρώθηκε. Το αποθηκευμένο πρόχειρο παραμένει δικό σου.':failure(cause);await refreshConflict(cause);}}
    finally{if(alive){busy=false;upload=null;watchStatus(true);}}
  }
  onMount(()=>{alive=true;draftId=crypto.randomUUID();videoId=crypto.randomUUID();dialog?.showModal();
    void controller.getFanSocialCapabilities().then(value=>{if(alive)videoEnabled=value.video_upload_enabled;}).catch(()=>{if(alive)videoEnabled=false;});
    if(post&&(checking||post.state==='pending'))step=statusMessage(post);watchStatus(true);
    return()=>{alive=false;stopStatusWatch();upload?.abort();stopCapture();clearPreviews();};});
  $effect(()=>{if(camera&&(capture||photoStream)){camera.srcObject=capture?.stream??photoStream;void camera.play().catch(()=>{});}});
</script>

<dialog bind:this={dialog} class="social-composer" aria-labelledby="fan-social-compose-title" oncancel={event=>{event.preventDefault();close();}} data-testid="fan-social-composer">
  <header><div><small>ΛΕΥΤΕΡΙΑ · Η ΔΙΚΗ ΣΟΥ ΣΤΙΓΜΗ</small><h2 id="fan-social-compose-title">{story?(initial?'Επεξεργασία ιστορίας':'Νέα ιστορία'):initial?'Επεξεργασία ανάρτησης':'Μοιράσου τη στιγμή'}</h2></div><button class="icon" aria-label="Κλείσιμο δημιουργίας" onclick={close}><MobileIcon name="close"/></button></header>
  {#if confirmClose}<div class="confirm"><h3>Να κλείσει η δημιουργία;</h3><p>Οι αλλαγές που δεν αποθήκευσες θα χαθούν. Τα αποθηκευμένα πρόχειρα παραμένουν στο προφίλ σου.</p>
    <button onclick={()=>confirmClose=false}>Συνέχεια επεξεργασίας</button><button onclick={cancel}>Κλείσιμο</button></div>
  {:else}
    {#if !initial&&!post&&!started&&!initialTopic}
      <div class="post-type" role="group" aria-label="Μορφή δημοσίευσης">
        <button type="button" disabled={busy} aria-pressed={!story} onclick={()=>story=false}><MobileIcon name="grid" size={18}/>Ανάρτηση</button>
        <button type="button" disabled={busy} aria-pressed={story} onclick={()=>story=true}><MobileIcon name="clock" size={18}/>Ιστορία · 24 ώρες</button>
      </div>
    {/if}
    {#if story}
      <p class="story-info">Η ιστορία φαίνεται για 24 ώρες από την έγκριση. Μετά μένει στο ιδιωτικό σου αρχείο. Οι φίλοι σου μπορούν να απαντήσουν με προσωπικό μήνυμα, αν το επιτρέπουν οι ρυθμίσεις σας.</p>
    {/if}
    {#snippet details()}
      <section class="post-details">
        {#if story}
          <label for="story-text">Η ιστορία σου</label>
          <textarea id="story-text" rows="4" bind:value={body} maxlength="2000" disabled={busy}
            placeholder="Τι θέλεις να μοιραστείς με την κερκίδα;"></textarea>
          <small>{body.length} / 2000</small>
          {#if captionLimits(body)}<p role="alert">{captionLimits(body)}</p>{/if}
        {:else}
          <MobileFanCaption {controller} bind:body disabled={busy}/>
        {/if}
        <label for="social-audience">Ποιος θα το βλέπει;</label><select id="social-audience" bind:value={audience} disabled={busy}>
          <option value="private">Μόνο εγώ · πρόχειρο</option><option value="followers">Οι ακόλουθοί μου</option><option value="friends">Φίλοι · ακολουθούμε ο ένας τον άλλο</option><option value="public">Όλη η κοινότητα</option></select>
        <p class="publication-note">{audience==='private'?'Το περιεχόμενο παραμένει ιδιωτικό.':mediaPresent||safetyHold?'Η υποβολή θα παραμείνει ιδιωτική μέχρι να υπάρχει ο απαιτούμενος έλεγχος ασφάλειας.':'Το κείμενο θα δημοσιευτεί στο κοινό που επέλεξες μετά τον απαιτούμενο έλεγχο. Μέχρι τότε παραμένει ιδιωτικό.'}</p>
        {#if mediaPresent}<p class="publication-note" role="status" data-testid="fan-media-publication-unavailable">Η δημοσίευση φωτογραφιών και βίντεο δεν είναι ακόμη διαθέσιμη. Μπορείς να τα κρατήσεις ως ιδιωτικό πρόχειρο.</p>{/if}
        {#if post}<div class="saved-state" data-testid="fan-social-save-state"><strong>{post.state==='published'?(post.is_story&&!post.story_active?'Ιδιωτικό αρχείο':'Δημοσιευμένη'):post.state==='checking'?'Αυτόματος έλεγχος':post.state==='pending'?'Χρειάζεται έλεγχο περιεχομένου':post.state==='rejected'?'Χρειάζεται αλλαγές':'Αποθηκευμένο πρόχειρο'}</strong>
          {#if post.video}<span>Βίντεο: {post.video.state==='ready'?'έτοιμο':post.video.state==='rejected'?'δεν έγινε δεκτό':'σε επεξεργασία'}</span>{/if}
          {#if processing}<button disabled={busy||refreshing} onclick={()=>void refresh()}>Έλεγχος βίντεο</button>{/if}
          {#if checking&&!checkUnavailable}<button disabled={busy||refreshing} onclick={()=>void refresh()}>Ανανέωση κατάστασης</button>{/if}
          {#if checkUnavailable&&!mediaPresent&&!safetyHold}<button disabled={!canRetry} onclick={()=>void retryCheck()}>Επανάληψη αυτόματου ελέγχου</button>{#if dirty}<small>Αποθήκευσε τις αλλαγές του προχείρου πριν ζητήσεις νέο έλεγχο.</small>{/if}{/if}</div>{/if}
        {#if pollingPaused}<p class="publication-note" role="status">Η επεξεργασία συνεχίζεται. Μπορείς να ανανεώσεις την κατάσταση ή να επιστρέψεις αργότερα.</p>{/if}
        {#if step}<p role="status">{step}</p>{/if}{#if error}<p class="error" role="alert">{error}</p>{#if post}<button disabled={busy} onclick={()=>void refresh()}>Ανανέωση προχείρου</button>{/if}{/if}
        <a href="/app?tab=home&channel=members&view=settings" onclick={event=>{if(dirty){event.preventDefault();confirmClose=true;}}}>Ορατότητα προφίλ και επικοινωνία</a>
      </section>
    {/snippet}
    <div class="composer-content">
      {#if story}{@render details()}{/if}
      <section class="capture-panel">
        {#if capture||photoStream||openingCamera}
          <!-- svelte-ignore a11y_media_has_caption (Live camera preview is muted.) -->
          <video class="camera" bind:this={camera} muted autoplay playsinline aria-label="Προεπισκόπηση κάμερας"></video>
          <div class="record-controls"><strong>{openingCamera?'Άνοιγμα κάμερας…':photoStream?'Έτοιμο για φωτογραφία':seconds+' / '+FAN_VIDEO_SECONDS+' δευτ.'}</strong>
            {#if capture}<button class="primary" onclick={()=>capture?.stop()}>Τέλος εγγραφής</button>{:else if photoStream}<button class="primary" onclick={()=>void takePhoto()}>Λήψη φωτογραφίας</button>{/if}<button onclick={stopCapture}>Ακύρωση κάμερας</button></div>
        {:else if previews.length}
          <div class="selected-media" class:video-preview={isVideo}>
            {#if isVideo}
              <!-- svelte-ignore a11y_media_has_caption (Selected user clip uses native controls.) -->
              <video src={previews[0]} controls playsinline aria-label="Προεπισκόπηση επιλεγμένου βίντεο" onloadedmetadata={event=>{if(Number.isFinite(event.currentTarget.duration)&&event.currentTarget.duration>60){invalidDuration=true;error='Το βίντεο πρέπει να είναι έως 60 δευτερόλεπτα.';}}}></video>
            {:else}
              {#each previews as source,index (source)}
                <div class="photo-choice">
                  <img src={source} alt={'Επιλεγμένη φωτογραφία '+(index+1)}/>
                  <div role="group" aria-label={'Φωτογραφία '+(index+1)}>
                    <button type="button" disabled={busy||index===0} aria-label="Μετακίνηση πριν" onclick={()=>arrange(index,-1)}>←</button>
                    <button type="button" disabled={busy} aria-label="Αφαίρεση φωτογραφίας" onclick={()=>arrange(index,0)}><MobileIcon name="close" size={16}/></button>
                    <button type="button" disabled={busy||index===previews.length-1} aria-label="Μετακίνηση μετά" onclick={()=>arrange(index,1)}>→</button>
                  </div>
                </div>
              {/each}
            {/if}
          </div>
          <button disabled={busy} onclick={()=>{clearPreviews();files=[];invalidDuration=false;error='';}}>Αφαίρεση επιλογής</button>
        {:else if post&&(post.video||post.images.length)}<div class="stored-media"><MobileFanSocialMedia {controller} {post}/></div><div class="media-choices">{#if post.video}<button disabled={busy} onclick={()=>void removeStoredMedia(null)}>Αφαίρεση αποθηκευμένου βίντεο</button>{/if}{#each post.images as slot}<button disabled={busy} onclick={()=>void removeStoredMedia(slot)}>Αφαίρεση φωτογραφίας {slot}</button>{/each}</div>
        {:else if story}
          <div class="private-media"><MobileIcon name="shield" size={24}/>
            <div><h3>Ιδιωτικό πρόχειρο</h3><p>Προς το παρόν δημοσιεύονται ιστορίες με κείμενο. Οι φωτογραφίες και τα βίντεο μένουν ιδιωτικά.</p></div>
          </div>
        {:else}<div class="capture-empty"><MobileIcon name="film" size={42}/><h3>Από το γήπεδο στην κερκίδα</h3><p>Ένα βίντεο έως 60″ ή έως τέσσερις φωτογραφίες.</p></div>{/if}
        <div class="media-choices">
          <label class="upload"><MobileIcon name="plus" size={18}/><span>{videoEnabled?'Επιλογή φωτογραφιών ή βίντεο':'Επιλογή φωτογραφιών'}</span><input type="file" accept={videoEnabled?'image/jpeg,image/png,image/webp,video/mp4,video/webm,video/quicktime':'image/jpeg,image/png,image/webp'} multiple disabled={busy||!!capture||!!photoStream||openingCamera} onchange={event=>{selectFiles(Array.from(event.currentTarget.files??[]));event.currentTarget.value='';}}/></label>
          <button disabled={busy||!!capture||!!photoStream||openingCamera||videoEnabled!==true} onclick={record}><MobileIcon name="film" size={18}/>Εγγραφή βίντεο</button>
          <button disabled={busy||!!capture||!!photoStream||openingCamera} onclick={photoCamera}><MobileIcon name="grid" size={18}/>Κάμερα φωτογραφίας</button>
        </div>
        {#if videoEnabled===false}<p class="publication-note" role="status">Η εγγραφή και το ανέβασμα βίντεο δεν είναι διαθέσιμα για το προφίλ σου αυτή τη στιγμή. Μπορείς να αποθηκεύσεις φωτογραφίες ιδιωτικά ή να δημοσιεύσεις κείμενο.</p>{:else if videoEnabled===null}<p class="publication-note" role="status">Έλεγχος διαθεσιμότητας βίντεο…</p>{/if}
        <div class="camera-preferences"><label><input type="checkbox" bind:checked={microphone} disabled={busy||!!capture||!!photoStream||openingCamera}/>Με ήχο</label>
          <label>Κάμερα<select bind:value={facing} disabled={busy||!!capture||!!photoStream||openingCamera}><option value="environment">Πίσω</option><option value="user">Μπροστά</option></select></label></div>
      </section>
      {#if !story}{@render details()}{/if}
    </div>
    <footer>{#if busy}<button onclick={()=>upload?.abort()}>Ακύρωση ανεβάσματος</button>{/if}
      <button disabled={busy||!hasContent||!!captionLimits(body)||!!capture||!!photoStream||openingCamera} onclick={()=>void save(false)}>{story&&post?.story_active?'Απόσυρση σε πρόχειρο':'Αποθήκευση προχείρου'}</button>
      <button class="primary" disabled={!canPublish||!hasContent||!!captionLimits(body)||!!capture||!!photoStream||openingCamera} onclick={()=>void save(true)}>{audience==='private'?'Αποθήκευση μόνο για εμένα':story?'Δημοσίευση ιστορίας':'Δημοσίευση'}<MobileIcon name="arrow" size={18}/></button></footer>
  {/if}
</dialog>
<style>
  .stored-media{height:320px;max-height:42dvh;border-radius:12px;overflow:hidden}
  .social-composer{box-sizing:border-box;width:min(64rem,calc(100% - 32px));max-width:100%;max-height:92dvh;padding:0;border:1px solid var(--lf-line);border-radius:16px;background:var(--lf-bg);color:var(--lf-text)}
  .social-composer::backdrop{background:color-mix(in srgb,var(--lf-bg) 85%,transparent)}header,footer{display:flex;align-items:center;justify-content:space-between;gap:12px;padding:20px 24px;border-bottom:1px solid var(--lf-line)}
  h2,h3,p{margin:0}h2{font:800 30px/1.1 var(--lf-heading)}header small{color:var(--lf-accent);font-size:11px;letter-spacing:.1em}header .icon{border:0;min-width:44px;padding:8px}
  .composer-content{display:grid;grid-template-columns:1.2fr 1fr;gap:24px;padding:24px}.capture-panel{min-width:0}.post-details{display:flex;flex-direction:column;gap:12px}
  .capture-empty{display:grid;gap:12px;justify-items:center;align-content:center;min-height:280px;padding:24px;border:1px dashed var(--lf-brand-edge);border-radius:12px;background:var(--lf-surface);text-align:center}
  .capture-empty :global(svg){color:var(--lf-accent)}.capture-empty h3{font:700 26px/1.1 var(--lf-heading)}.capture-empty p,.publication-note{font-size:13px;color:var(--lf-muted);line-height:1.5}
  button,.upload,select{box-sizing:border-box;min-height:44px;max-width:100%;padding:10px 12px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);background:var(--lf-surface);color:var(--lf-text);font:inherit}
  button,.upload{display:inline-flex;align-items:center;justify-content:center;gap:8px;cursor:pointer;font-size:13px;font-weight:600}.primary{background:var(--lf-accent);color:var(--lf-on-accent);border-color:var(--lf-accent)}
  .media-choices{display:flex;flex-wrap:wrap;gap:8px;margin-top:12px}.upload{position:relative;overflow:hidden}.upload input{position:absolute;inset:0;opacity:0;cursor:pointer;width:100%}.upload:focus-within{outline:2px solid var(--lf-accent)}
  .camera-preferences{display:flex;align-items:center;justify-content:space-between;gap:12px;margin-top:12px;font-size:12px}.camera-preferences label{display:flex;align-items:center;gap:8px}.camera-preferences input{width:18px;height:18px}
  .post-details>small{align-self:flex-end;color:var(--lf-muted);font-size:11px}.post-details>a{color:var(--lf-accent);font-size:12px;min-height:44px;align-content:center}
  .saved-state{display:grid;gap:8px;padding:12px;border-left:3px solid var(--lf-accent);background:var(--lf-surface);font-size:13px}.saved-state span{color:var(--lf-muted)}
  .selected-media{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:4px;max-height:380px;overflow:hidden;border-radius:12px;background:var(--lf-bg)}.selected-media img{width:100%;height:180px;object-fit:contain}.video-preview{display:block}.selected-media video,.camera{display:block;width:100%;max-height:380px;background:var(--lf-bg);object-fit:contain}
  .record-controls{display:flex;align-items:center;justify-content:space-between;gap:8px;flex-wrap:wrap;margin-top:8px;font-size:13px}footer{justify-content:flex-end;flex-wrap:wrap;border-bottom:0;border-top:1px solid var(--lf-line)}.confirm{padding:24px}.confirm p{margin:12px 0;color:var(--lf-muted)}.confirm button{margin-right:8px}.error{color:var(--lf-accent-bright)}
  @media(max-width:767px){.social-composer{position:fixed;inset:0;width:100%;height:100dvh;max-height:100dvh;margin:0;border:0;border-radius:0}header{position:sticky;top:0;background:var(--lf-bg);z-index:2;padding:16px}h2{font-size:26px}.composer-content{grid-template-columns:1fr;padding:16px;gap:20px}.capture-empty{min-height:210px}footer{padding:16px 16px max(16px,env(safe-area-inset-bottom))}footer button{flex:1}.selected-media video,.camera{max-height:42dvh}}
  .selected-media:not(.video-preview){grid-template-columns:repeat(auto-fit,minmax(min(100%,144px),1fr));height:auto;max-height:none}
  .photo-choice{min-width:0}
  .photo-choice img{aspect-ratio:4/5;object-fit:contain;display:block;width:100%;height:auto}
  .photo-choice div{display:grid;grid-template-columns:repeat(3,minmax(44px,1fr));gap:2px;padding-block:4px}
  .photo-choice div button{min-height:44px;padding:4px;justify-content:center}
  .post-type{display:flex;flex-wrap:wrap;gap:8px;padding:12px 20px 0}
  .post-type button{display:inline-flex;align-items:center;justify-content:center;gap:6px;min-height:44px;flex:auto;padding:6px 12px;font-size:14px}
  .post-type button[aria-pressed=true]{color:var(--lf-on-accent);background:var(--lf-accent);border-color:transparent}
  #story-text{resize:vertical;min-height:140px;width:100%;padding:20px;box-sizing:border-box;border:1px solid var(--lf-brand-edge);border-radius:var(--lf-radius);background:linear-gradient(125deg,transparent 58%,var(--lf-accent-wash) 58% 66%,transparent 66%),var(--lf-surface);color:var(--lf-text);font:800 clamp(21px,4vw,28px)/1.18 var(--lf-heading);text-align:center;overflow-wrap:anywhere}
  #story-text:focus-visible{outline:2px solid var(--lf-accent);outline-offset:3px}
  .private-media{display:flex;align-items:flex-start;gap:12px;padding:14px;background:var(--lf-surface);border:1px solid var(--lf-line);border-radius:var(--lf-radius)}
  .private-media h3{margin:0;color:var(--lf-accent);font-size:16px}
  .private-media p{margin:6px 0 0;color:var(--lf-muted);font-size:14px;line-height:1.5}
  .story-info{border-inline-start:3px solid var(--lf-accent);background:var(--lf-accent-wash);color:var(--lf-text);font-size:14px;line-height:1.45;margin:12px 20px 4px;padding:12px}
</style>
