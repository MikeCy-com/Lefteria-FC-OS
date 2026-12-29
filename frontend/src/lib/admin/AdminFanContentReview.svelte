<script lang="ts">
  import {onMount} from 'svelte';
  import type {AdminAuthController} from './controller.ts';
  import {readFanSocialPage,readFanSocialPost,readFanSocialComment,fanSocialId,type FanSocialPost,type FanSocialComment} from '../mobile/fan-social.ts';
  import AdminFanContentMedia from './AdminFanContentMedia.svelte';
  import RecordActions from '../public/RecordActions.svelte';
  import {FanModerationHttpError,fanModerationReasonLabel} from './fan-moderation.ts';
  import {moderationRoute} from './footvers-routes';
  let {auth,footVers=false}:{auth:AdminAuthController;footVers?:boolean}=$props();
  const base='/api/admin/social/fan-content';
  const states={pending:'Προς έλεγχο',published:'Δημοσιευμένες',rejected:'Απορριφθείσες'} as const;
  let filter=$state<keyof typeof states>('pending'),rows=$state<FanSocialPost[]>([]),next=$state<number|null>(null),offset=$state(0),loading=$state(true),busy=$state(''),error=$state(''),notice=$state('');
  let commentState=$state<'pending'|'approved'>('pending'),comments=$state<(FanSocialComment&{post_id:string})[]>([]),commentNext=$state<number|null>(null),commentOffset=$state(0),commentsLoading=$state(true);
  let alive=false,revision=0,commentRevision=0,abort:AbortController;
  function denied(status:number){rows=[];comments=[];if(status===401)auth.invalidateSession();else void auth.bootstrap();}
  async function response(path:string,body?:unknown){
    const result=await fetch(moderationRoute(base+path,footVers),{method:body===undefined?'GET':'POST',credentials:'same-origin',cache:'no-store',signal:abort.signal,
      headers:body===undefined?undefined:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},body:body===undefined?undefined:JSON.stringify(body)});
    if(result.status===401||result.status===403){denied(result.status);throw Error('Η πρόσβαση διαχείρισης δεν είναι διαθέσιμη.');}
    if(result.status===409)throw new FanModerationHttpError(409,'Η ανάρτηση άλλαξε. Έλεγξε τη νέα έκδοση πριν αποφασίσεις.');
    if(!result.ok)throw Error(result.status===404?'Το περιεχόμενο αποσύρθηκε ή δεν είναι διαθέσιμο.':'Η ενέργεια δεν επιβεβαιώθηκε από την υπηρεσία.');
    return result.json();
  }
  async function load(start=0){const request=++revision;loading=true;error='';try{const page=readFanSocialPage(await response('/posts?'+new URLSearchParams({state:filter,offset:String(start)})),true);if(alive&&revision===request){rows=page.items;next=page.next_offset;offset=start;}}
    catch(cause){if(alive&&revision===request){rows=[];error=cause instanceof Error?cause.message:'Αδυναμία φόρτωσης.';}}finally{if(alive&&revision===request)loading=false;}}
  async function loadComments(start=0){const request=++commentRevision;commentsLoading=true;try{
    const page=await response('/comments?'+new URLSearchParams({state:commentState,offset:String(start)}));
    if(!page||!Array.isArray(page.items)||page.items.length>20||!(page.next_offset===null||Number.isSafeInteger(page.next_offset)&&page.next_offset>start))throw Error('Τα σχόλια δεν επαληθεύτηκαν.');
    const items=page.items.map((row:unknown)=>{const comment=readFanSocialComment(row,true);if(!row||typeof row!=='object'||!('post_id'in row)||!fanSocialId(row.post_id))throw Error('Το σχόλιο δεν επαληθεύτηκε.');return {...comment,post_id:row.post_id};});
    if(alive&&request===commentRevision){comments=items;commentNext=page.next_offset;commentOffset=start;}
  }catch(cause){if(alive&&request===commentRevision){comments=[];error=cause instanceof Error?cause.message:'Αδυναμία φόρτωσης σχολίων.';}}finally{if(alive&&request===commentRevision)commentsLoading=false;}}
  async function review(post:FanSocialPost,approve:boolean){
    if(busy||(!approve&&!window.confirm(post.state==='published'?'Να αφαιρεθεί η ανάρτηση από τη ροή;':'Να απορριφθεί η ανάρτηση;')))return;
    busy=post.id;error='';notice='';try{
    const saved=readFanSocialPost(await response('/posts/'+post.id+'/review',{expected_version:post.revision,approve}),true);
    if(saved.id!==post.id||saved.state!==(approve?'published':'rejected'))throw Error('Η απόφαση δεν επιβεβαιώθηκε.');
    if(alive){notice=approve?'Η ανάρτηση εγκρίθηκε και εμφανίζεται στο κοινό που επέλεξε ο δημιουργός.':'Η ανάρτηση απορρίφθηκε και δεν εμφανίζεται στη ροή.';await load(offset);}
  }catch(cause){if(alive){if(cause instanceof FanModerationHttpError&&cause.status===409)await load(offset);if(alive)error=cause instanceof Error?cause.message:'Η απόφαση δεν ολοκληρώθηκε.';}}finally{if(alive)busy='';}}
  async function reviewComment(comment:FanSocialComment,approve:boolean){
    if(busy||(!approve&&!window.confirm('Να αφαιρεθεί το σχόλιο;')))return;
    busy=comment.id;error='';notice='';try{
    const saved=await response('/comments/'+comment.id+'/review',{approve});if(saved?.updated!==true)throw Error('Η απόφαση δεν επιβεβαιώθηκε.');
    if(alive){notice=approve?'Το σχόλιο εγκρίθηκε.':'Το σχόλιο αφαιρέθηκε.';await loadComments(commentOffset);}
  }catch(cause){if(alive)error=cause instanceof Error?cause.message:'Η απόφαση δεν ολοκληρώθηκε.';}finally{if(alive)busy='';}}
  onMount(()=>{alive=true;abort=new AbortController();void load();void loadComments();return()=>{alive=false;revision++;commentRevision++;abort.abort();};});
</script>
<section class="content-review" data-testid="admin-fan-content"><header><span>ΠΕΡΙΕΧΟΜΕΝΟ ΚΟΙΝΟΤΗΤΑΣ</span><h2>Οι στιγμές της κερκίδας</h2><p>Οι επισημασμένες αναρτήσεις χρειάζονται ανθρώπινο έλεγχο. Έλεγξε ολόκληρο το περιεχόμενο και τους λόγους επισήμανσης πριν αποφασίσεις για τη συγκεκριμένη έκδοση.</p></header>
  <nav aria-label="Κατάσταση δημοσιεύσεων">{#each Object.entries(states) as [key,label]}<button aria-pressed={filter===key} disabled={!!busy||loading} onclick={()=>{filter=key as keyof typeof states;void load();}}>{label}</button>{/each}<button disabled={!!busy||loading} onclick={()=>void load(offset)}>Ανανέωση</button></nav>
  {#if error}<p class="error" role="alert">{error}</p>{/if}{#if notice}<p class="notice" role="status">{notice}</p>{/if}
  {#if loading}<p role="status">Φόρτωση αναρτήσεων…</p>{:else if !rows.length&&!error}<p>{filter==='pending'?'Δεν υπάρχουν επισημασμένες αναρτήσεις για έλεγχο.':'Δεν υπάρχουν αναρτήσεις σε αυτή την κατάσταση.'}</p>{/if}
  <div class="review-grid">{#each rows as post(post.id+':'+post.revision)}<article><header><h3>{post.author.display_name}</h3><span>{post.author.handle?'@'+post.author.handle:'Φίλαθλος'} · {new Date(post.changed_at).toLocaleString('el-CY',{timeZone:'Asia/Nicosia'})}</span></header>
    {#if post.body}<p class="post-body">{post.body}</p>{/if}{#if post.images.length||post.video}<AdminFanContentMedia {post} {footVers} onDenied={denied}/>{/if}
    {#if post.moderation?.reason_codes.length}<div class="review-reasons" data-testid="fan-moderation-reasons"><strong>Λόγοι επισήμανσης</strong><ul>{#each post.moderation.reason_codes as reason}<li>{fanModerationReasonLabel(reason)} <code>{reason}</code></li>{/each}</ul></div>{/if}
    <p class="audience">Κοινό: {post.audience==='public'?'Όλη η κοινότητα':post.audience==='followers'?'Ακόλουθοι':post.audience==='friends'?'Αμοιβαίες συνδέσεις':'Μόνο δημιουργός'} · Έκδοση {post.revision}</p>
    <div class="actions">
      {#if post.state!=='rejected'}
        <RecordActions label={'Ενέργειες ανάρτησης: '+post.author.display_name} context={[$auth.session?.user.id,$auth.session?.user.role,$auth.session?.user.permissions.join(','),'lefteria_fc',post.id,post.revision,post.state].join(':')} disabled={!!busy}>
          {#snippet primary()}
            {#if post.state==='pending'}<button type="button" class="approve" disabled={!!busy||!!post.video&&post.video.state!=='ready'} onclick={()=>void review(post,true)}>Έγκριση δημοσίευσης</button>{/if}
          {/snippet}
          {#snippet more()}
            <button type="button" data-danger disabled={!!busy} onclick={()=>void review(post,false)}>{post.state==='published'?'Αφαίρεση από τη ροή':'Απόρριψη'}</button>
          {/snippet}
        </RecordActions>
      {:else}<p>Ο δημιουργός μπορεί να κάνει αλλαγές και να δημοσιεύσει ξανά. Θα εφαρμοστούν οι τρέχοντες κανόνες ελέγχου.</p>{/if}
    </div>
  </article>{/each}</div>
  <div class="pagination">{#if offset>0}<button disabled={loading||!!busy} onclick={()=>void load(Math.max(0,offset-20))}>Προηγούμενες</button>{/if}{#if next!==null}<button disabled={loading||!!busy} onclick={()=>next!==null&&void load(next)}>Επόμενες</button>{/if}</div>
  <section class="comment-review"><header><h2>Σχόλια κοινότητας</h2><p>Η έγκριση σχολίου δεν αλλάζει το κοινό της ανάρτησης.</p></header><nav aria-label="Κατάσταση σχολίων"><button aria-pressed={commentState==='pending'} disabled={!!busy||commentsLoading} onclick={()=>{commentState='pending';void loadComments();}}>Σε έλεγχο</button><button aria-pressed={commentState==='approved'} disabled={!!busy||commentsLoading} onclick={()=>{commentState='approved';void loadComments();}}>Εγκεκριμένα</button><button disabled={!!busy||commentsLoading} onclick={()=>void loadComments(commentOffset)}>Ανανέωση σχολίων</button></nav>
    {#if commentsLoading}<p role="status">Φόρτωση σχολίων…</p>{:else if !comments.length}<p>Δεν υπάρχουν σχόλια σε αυτή την κατάσταση.</p>{/if}
    {#each comments as comment(comment.id)}<article><h3>{comment.author_name}</h3><p class="post-body">{comment.body}</p><small>Ανάρτηση {comment.post_id}{comment.parent_id?' · Απάντηση σε σχόλιο':''}</small><div class="actions">
      <RecordActions label={'Ενέργειες σχολίου: '+comment.author_name} context={[$auth.session?.user.id,$auth.session?.user.role,$auth.session?.user.permissions.join(','),'lefteria_fc',comment.post_id,comment.id,comment.state].join(':')} disabled={!!busy}>
        {#snippet primary()}
          {#if comment.state==='pending'}<button type="button" class="approve" disabled={!!busy} onclick={()=>void reviewComment(comment,true)}>Έγκριση σχολίου</button>{/if}
        {/snippet}
        {#snippet more()}
          <button type="button" data-danger disabled={!!busy} onclick={()=>void reviewComment(comment,false)}>Αφαίρεση</button>
        {/snippet}
      </RecordActions>
    </div></article>{/each}
    <div class="pagination">{#if commentOffset>0}<button disabled={commentsLoading||!!busy} onclick={()=>void loadComments(Math.max(0,commentOffset-20))}>Προηγούμενα σχόλια</button>{/if}{#if commentNext!==null}<button disabled={commentsLoading||!!busy} onclick={()=>commentNext!==null&&void loadComments(commentNext)}>Επόμενα σχόλια</button>{/if}</div>
  </section>
</section>
<style>.review-reasons{padding:12px;border-left:3px solid var(--lf-accent);background:var(--lf-bg);font-size:13px;overflow-wrap:anywhere}.review-reasons ul{margin:8px 0 0;padding-left:20px}.review-reasons code{font-size:11px;overflow-wrap:anywhere}.content-review{margin:40px 0;padding-top:24px;border-top:2px solid var(--lf-accent);color:var(--lf-text)}header>span{font-size:10px;letter-spacing:.08em;color:var(--lf-accent)}h2{font:800 36px/1.1 var(--lf-heading);margin:8px 0 12px}h3{font:700 24px/1.1 var(--lf-heading);margin:0 0 6px}header>p{max-width:50rem;color:var(--lf-muted);font-size:13px;line-height:1.6}nav,.actions,.pagination{display:flex;gap:8px;flex-wrap:wrap;margin:16px 0}button{min-height:44px;padding:9px 14px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);background:var(--lf-surface);color:var(--lf-text);font:inherit;cursor:pointer}button:disabled{opacity:.5}button[aria-pressed=true]{border-color:var(--lf-accent);color:var(--lf-accent)}button.approve{background:var(--lf-accent);color:var(--lf-on-accent)}.review-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,360px),1fr));gap:20px}article{padding:20px;border:1px solid var(--lf-line);border-radius:12px;background:var(--lf-surface)}article header>span,small,.audience{font-size:11px;color:var(--lf-muted);overflow-wrap:anywhere}.post-body{white-space:pre-wrap;overflow-wrap:anywhere;font-size:14px;line-height:1.6}.notice,.error{padding:12px;border-left:3px solid var(--lf-accent);background:var(--lf-surface);font-size:13px}.comment-review{margin-top:40px;border-top:1px solid var(--lf-line);padding-top:20px}.comment-review article{margin-top:12px}.comment-review h2{font-size:30px}@media(max-width:767px){article{padding:16px}h2{font-size:30px}nav button{font-size:12px;padding:8px 10px}}</style>
