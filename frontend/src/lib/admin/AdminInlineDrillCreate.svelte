<script lang="ts">
  import {getContext,onDestroy} from 'svelte';
  import AdminDrillAnimation from './AdminDrillAnimation.svelte';
  import {validDrillAnimation,normalizeAnimation,type DrillAnimation} from './drill-animation.ts';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from './controller.ts';
  import {drillCategories,drillAges,validDrillForm,type Drill,type DrillForm} from './central-academy-drills.ts';
  import {inlineDrillRole,matchingInlineDrill} from './inline-drill-creation.ts';
  let {actor,disabled=false,onApproved,onBusy}:{actor:string;disabled?:boolean;onApproved:(drill:Drill)=>void;onBusy:(busy:boolean)=>void}=$props();
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const role=$derived($auth.status==='authenticated'&&$auth.session?.user.id===actor?
    inlineDrillRole($auth.session.user.role,$auth.session.user.permissions,$auth.session.user.organizations.some(x=>x.id==='lefteria_fc_academy')):null);
  const blank=():DrillForm=>({title:'',category:'technical',age_band:'all',duration_minutes:15,objective:'',instructions:''});
  const labels:Record<string,string>={technical:'Τεχνική',tactical:'Τακτική',physical:'Φυσική κατάσταση',goalkeeping:'Τερματοφύλακες',warmup:'Προθέρμανση',game:'Παιχνίδι',recovery:'Αποκατάσταση',other:'Άλλο'};
  let form=$state<DrillForm>(blank()),draft=$state<Drill|null>(null);
  let animation=$state<DrillAnimation|undefined>(undefined);
  let open=$state(false),busy=$state(false),error=$state(''),notice=$state('');
  let disposed=false,controller:AbortController|null=null;
  onDestroy(()=>{disposed=true;controller?.abort();onBusy(false);});
  function reset(){form=blank();draft=null;animation=undefined;error='';notice='';}
  async function write(approve=false){
    if(!role||disabled||busy||!validDrillForm(form)||(animation!==undefined&&!validDrillAnimation(animation))||approve&&(!draft||role!=='admin')||!approve&&draft)return;
    const owner=role,body={...form},previous=draft,structured=animation?JSON.stringify({animation:normalizeAnimation(animation)}):undefined;
    const request=new AbortController();controller=request;busy=true;onBusy(true);error='';notice='';
    const current=()=>!disposed&&!request.signal.aborted&&role===owner;
    try{
      const suffix=approve&&previous?'/'+encodeURIComponent(previous.id):owner==='coach'?'/proposals':'';
      const response=await fetch('/api/admin/academy/drills'+suffix,{
        method:approve?'PUT':'POST',credentials:'same-origin',cache:'no-store',signal:request.signal,
        headers:{'Content-Type':'application/json',Accept:'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify(approve&&previous?{action:'approve',expected_version:previous.version,title:null,category:null,age_band:null,duration_minutes:null,objective:null,instructions:null}:owner==='admin'?{action:'create',expected_version:0,...body,coaching_content_json:structured}:{...body,coaching_content_json:structured})
      });
      if(!current())return;
      if(response.status===401||response.status===403){void auth.bootstrap();throw Error('Η πρόσβαση άλλαξε.');}
      if(response.status===409)throw Error('Η έκδοση άλλαξε. Ελέγξτε την κεντρική βιβλιοθήκη.');
      if(!response.ok)throw Error('Η αποθήκευση δεν επιβεβαιώθηκε.');
      const raw:unknown=await response.json();
      if(!current())return;
      if(!matchingInlineDrill(raw,body,approve?'approved':'draft',approve&&previous?previous:undefined)||JSON.stringify(raw.coaching_content?.animation?{animation:normalizeAnimation(raw.coaching_content.animation)}:undefined)!==structured)throw Error('Η έκδοση δεν επαληθεύτηκε. Ελέγξτε την κεντρική βιβλιοθήκη.');
      if(approve){reset();open=false;onApproved(raw);notice='Η άσκηση εγκρίθηκε και προστέθηκε στη σειρά. Αποθηκεύστε το πλάνο.';}
      else if(owner==='coach'){reset();open=false;notice='Η πρόταση αποθηκεύτηκε για έγκριση. Δεν προστέθηκε ακόμη στη σειρά.';}
      else{draft=raw;notice='Το πρόχειρο αποθηκεύτηκε. Εγκρίνετε για προσθήκη ή κρατήστε το στη βιβλιοθήκη.';}
    }catch(e){if(current())error=e instanceof Error?e.message:'Ελέγξτε τη βιβλιοθήκη πριν δοκιμάσετε ξανά.';}
    finally{if(!disposed){busy=false;onBusy(false);}}
  }
</script>
{#if role}
  <section class="inline-create" data-testid="training-inline-drill">
    {#if !open}<button type="button" disabled={disabled||busy} onclick={()=>{reset();open=true;}}>+ Νέα άσκηση</button>{/if}
    {#if notice}<p role="status">{notice}</p>{/if}
    {#if error}<p role="alert">{error}</p>{/if}
    {#if open}
      <h5>{draft?'Έγκριση νέας άσκησης':'Δημιουργία άσκησης'}</h5>
      <form onsubmit={e=>{e.preventDefault();void write();}}>
        <fieldset disabled={disabled||busy||!!draft}>
          <label>Όνομα<input bind:value={form.title} maxlength="180" required/></label>
          <label>Κατηγορία<select bind:value={form.category}>{#each drillCategories as c}<option value={c}>{labels[c]}</option>{/each}</select></label>
          <label>Ηλικία<select bind:value={form.age_band}>{#each drillAges as a}<option value={a}>{a==='all'?'Όλες':a.toUpperCase()}</option>{/each}</select></label>
          <label>Διάρκεια (λεπτά)<input type="number" min="1" max="120" bind:value={form.duration_minutes} required/></label>
          <label>Στόχος<textarea bind:value={form.objective} maxlength="1000" required></textarea></label>
          <label>Οδηγίες<textarea bind:value={form.instructions} maxlength="4000" required></textarea></label>
        </fieldset>
        {#if !draft}<AdminDrillAnimation bind:animation disabled={disabled||busy}/>{:else if draft.coaching_content?.animation}<AdminDrillAnimation animation={draft.coaching_content.animation} readonly/>{/if}
        {#if !draft}<button type="submit" disabled={disabled||busy||!validDrillForm(form)}>{role==='coach'?'Υποβολή για έγκριση':'Αποθήκευση πρόχειρου'}</button>
        {:else}<button type="button" disabled={disabled||busy} onclick={()=>void write(true)}>Έγκριση & προσθήκη</button>{/if}
        <button type="button" disabled={busy} onclick={()=>{reset();open=false;}}>{draft?'Κράτηση πρόχειρου στη βιβλιοθήκη':'Κλείσιμο'}</button>
      </form>
    {/if}
  </section>
{/if}
<style>
  .inline-create{display:grid;gap:8px;padding:12px;border:1px solid var(--admin-line);border-radius:6px}
  fieldset{display:grid;gap:8px;border:0;padding:0;margin:0;min-width:0}
  label{display:grid;gap:4px}input,select,textarea{width:100%;box-sizing:border-box}
  button{padding:8px 12px;min-height:40px;border:1px solid var(--admin-line);border-radius:5px;background:var(--admin-soft);color:inherit;cursor:pointer}
  form{display:grid;gap:8px}h5,p{margin:0}
</style>
