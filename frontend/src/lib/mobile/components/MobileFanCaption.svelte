<script lang="ts">
  import {tick} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {FanMention} from '../fan-social.ts';
  import {captionLimits} from '../fan-social-text.ts';
  let {controller,body=$bindable(),disabled=false,comment=false}:{
    controller:MobileAuthController;body:string;disabled?:boolean;comment?:boolean
  }=$props();
  let field=$state<HTMLTextAreaElement>(),cursor=$state(-1),options=$state<FanMention[]>([]);
  let pending=$state(false),message=$state(''),selected=$state(0);
  const id=$derived(comment?'social-comment':'social-caption');
  const limit=$derived(comment?1000:2000);
  const warning=$derived(captionLimits(body));
  const fragment=$derived(cursor<0||disabled?undefined:/(?:^|[\s([{,;:!?])@([a-z0-9][a-z0-9_.-]{0,29}|)$/i.exec(body.slice(0,cursor))?.[1]);
  $effect(()=>{
    const query=fragment?.toLowerCase();
    selected=0;message='';options=[];pending=false;
    if(query===undefined||query.length<2)return;
    const abort=new AbortController();
    pending=true;
    const timer=setTimeout(async()=>{
      try{
        const items=await controller.suggestFanMentions(query,abort.signal);
        if(!abort.signal.aborted){options=items;message=items.length?'':'Δεν βρέθηκε διαθέσιμο προφίλ.';}
      }catch{if(!abort.signal.aborted)message='Οι προτάσεις δεν είναι διαθέσιμες τώρα.';}
      finally{if(!abort.signal.aborted)pending=false;}
    },340);
    return()=>{clearTimeout(timer);abort.abort();};
  });
  async function insert(token:string,member=false){
    if(!field||disabled)return;
    const start=member?cursor-(fragment?.length??0)-1:field.selectionStart;
    const end=member?cursor:field.selectionEnd;
    if(start<0||end>body.length)return;
    if(member&&fragment===undefined)return;
    const before=body.slice(0,start);
    const added=(!member&&before&&!/\s$/.test(before)?' ':'')+token+(member?' ':'');
    const value=before+added+body.slice(end);
    if(value.length>limit){message='Δεν υπάρχει χώρος για άλλη αναφορά.';return;}
    body=value;
    const next=start+added.length;
    await tick();
    field?.focus();field?.setSelectionRange(next,next);
    cursor=next;
  }
  function position(){cursor=field?.selectionStart??-1;}
  function navigate(event:KeyboardEvent){
    if(fragment===undefined||event.isComposing)return;
    if(event.key==='Escape'){event.preventDefault();event.stopPropagation();cursor=-1;return;}
    if(!options.length)return;
    if(event.key==='ArrowDown'||event.key==='ArrowUp'){
      event.preventDefault();selected=(selected+(event.key==='ArrowDown'?1:-1)+options.length)%options.length;
    }else if(event.key==='Enter'){
      event.preventDefault();void insert('@'+options[selected].handle,true);
    }
  }
</script>

<div class="caption-tools">
  <label for={id}>{comment?'Το σχόλιό σου':'Η λεζάντα σου'}</label>
  <textarea {id} bind:this={field} bind:value={body} rows={comment?2:4} maxlength={limit} {disabled}
    placeholder={comment?'Πάμε ΛΕΥΤΕΡΙΑ!':'Το γκολ, η ομάδα, η στιγμή σου… #Λευτεριά'}
    oninput={position} onclick={position} onselect={position} onkeydown={navigate}
    onkeyup={event=>{if(['ArrowLeft','ArrowRight','Home','End'].includes(event.key))position();}}></textarea>
  {#if fragment!==undefined}
    <div class="suggestions" aria-label="Προτάσεις μελών" role="group">
      {#each options as member,index (member.member_id)}
        <button type="button" class:current={selected===index} onclick={()=>void insert('@'+member.handle,true)}>@{member.handle}</button>
      {/each}
      <small role="status">{pending?'Αναζήτηση…':message||(fragment.length<2?'Γράψε τουλάχιστον δύο χαρακτήρες μετά το @.':'')}</small>
      <button type="button" class="dismiss" onclick={()=>cursor=-1} aria-label="Κλείσιμο προτάσεων">×</button>
    </div>
  {/if}
  <div class="quick">
    <button type="button" {disabled} onclick={()=>void insert('#')}># Hashtag</button>
    <button type="button" {disabled} onclick={()=>void insert('@')}>@ Αναφορά</button>
    <small>{body.length}/{limit}</small>
  </div>
  {#if warning}<small role="alert">{warning}</small>{/if}
</div>

<style>
  .caption-tools{min-width:0;display:grid;gap:6px;grid-column:1/-1}
  label{font-weight:700;font-size:14px}
  textarea{box-sizing:border-box;width:100%;min-height:64px;resize:vertical;max-height:24dvh;background:var(--lf-bg);color:var(--lf-text);font:inherit;font-size:16px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);padding:10px 12px}
  .quick,.suggestions{display:flex;align-items:center;gap:6px;flex-wrap:wrap}
  .suggestions{border:1px solid var(--lf-line);padding:4px;max-height:135px;overflow:auto;background:var(--lf-bg)}
  button{font:inherit;font-weight:700;font-size:14px;color:var(--lf-accent);background:var(--lf-accent-wash);border:1px solid var(--lf-line);border-radius:var(--lf-radius);cursor:pointer;min-height:44px;min-width:44px;padding:4px 10px;overflow-wrap:anywhere}
  button.current,button:focus-visible{background:var(--lf-accent);color:var(--lf-on-accent)}
  button.dismiss{margin-left:auto;background:none;color:var(--lf-text);font-size:20px}
  small{color:var(--lf-muted);font-size:12px}
  .quick small{margin-left:auto;font-variant-numeric:tabular-nums}
  small[role=alert]{color:var(--lf-accent)}
</style>
