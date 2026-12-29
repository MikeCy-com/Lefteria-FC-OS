<script lang="ts">
  import ContextHint from '../../../../lib/ui/ContextHint.svelte';
  import {getContext,tick} from 'svelte';
  import {browser} from '$app/env';
  import {beforeNavigate,goto} from '$app/navigation';
  import {page} from '$app/state';
  import {matchesVatDecision,matchesVatProposal,vatOwner} from '../../../../lib/admin/pos-vat-workspace.ts';
  import {hasAdminPermission} from '../../../../lib/admin/permissions.ts';
  import AdminSessionStatus from '../../../../lib/admin/AdminSessionStatus.svelte';
  import Icon from '../../../../lib/public/PublicIcon.svelte';
  import AdminFrame from '../../../../lib/admin/AdminFrame.svelte';
  import IconAction from '../../../../lib/public/IconAction.svelte';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../../lib/admin/controller.ts';

  type Owner='lefteria_fc'|'lefteria_fc_academy';
  type CatalogProduct={id:string;name:string;variants:{id:string;name:string}[]};
  type Proposal={id:string;product_id:string;variant_id:string;
    treatment_code:string;effective_from:string;authority_reference:string;
    justification:string;requested_at:string;status:'pending'};
  type Response={organization_id:Owner;checkout_enabled:false;
    approval_available:false;proposals:Proposal[]};
  type VatReview={proposal_id:string;approved:boolean;review_note:string;
    treatment_revision:number|null;reviewed_at:string};
  type VatAssignment={product_id:string;variant_id:string;treatment_code:string;
    treatment_revision:number;basis_points:number|null;effective_from:string;
    effective_until:string|null;enabled:boolean;approved_at:string;
    authority_reference:string};

  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const rates=[
    {value:'standard_19',label:'19% · κανονικός'},
    {value:'reduced_9',label:'9% · μειωμένος'},
    {value:'reduced_5',label:'5% · μειωμένος'},
    {value:'reduced_3',label:'3% · μειωμένος'},
    {value:'zero_0',label:'0% · μηδενικός συντελεστής'},
    {value:'exempt',label:'Απαλλασσόμενο · χωρίς ΦΠΑ'}
  ];
  const organizations=$derived($auth.session?.user.organizations.filter(
    o=>o.id==='lefteria_fc'||o.id==='lefteria_fc_academy')??[]);
  const authorized=$derived($auth.status==='authenticated'&&
    ['super_admin','accountant'].includes($auth.session?.user.role??'')&&
    hasAdminPermission($auth.session?.user.permissions??[],'finance:write'));
  const actor=$derived(authorized ? $auth.session?.user.id : null);
  const requested=$derived(page.url.searchParams.getAll('organization_id'));
  let choice=$state<{actor:string;id:string;route:string}|null>(null);
  const owner=$derived.by(()=>{
    if(!actor)return null;
    return vatOwner(organizations,choice?.actor===actor&&choice.route===page.url.search?[choice.id]:requested);
  });
  const scope=$derived([actor,$auth.session?.user.role,owner].join(':'));
  let response=$state<Response|null>(null);
  let view=$state<'proposals'|'draft'|'assignments'>('proposals');
  let query=$state(''),status=$state(''),reviewsLoading=$state(false);
  let products=$state<CatalogProduct[]>([]);
  let loading=$state(false),saving=$state(false),error=$state(''),notice=$state('');
  let reviews=$state<VatReview[]>([]),reviewsAvailable=$state(false);
  let assignments=$state<VatAssignment[]>([]),assignmentsError=$state('');
  let assignmentsLoaded=$state(false);
  const canReview=$derived(authorized&&$auth.session?.user.role==='super_admin'&&reviewsAvailable);
  let reviewTarget=$state<string|null>(null),reviewNote=$state(''),reviewSaving=$state(false);
  let productId=$state(''),variantId=$state(''),code=$state('standard_19');
  let effectiveFrom=$state(''),reference=$state(''),reason=$state('');
  let requestId=$state(''),refresh=$state(0);
  const busy=$derived(saving||reviewSaving);
  const activeProduct=$derived(products.find(p=>p.id===productId));
  const dirty=$derived(!!(productId||variantId||effectiveFrom||reference||reason||code!=='standard_19'||reviewNote));
  const canSubmit=$derived(!!owner&&authorized&&
    /^[A-Za-z0-9_-]{1,80}$/.test(productId)&&
    /^[A-Za-z0-9_-]{1,60}$/.test(variantId)&&
    rates.some(r=>r.value===code)&&effectiveFrom>='2020-01-01'&&effectiveFrom<='2100-12-31'&&
    reference.trim()===reference&&reference.length>=10&&reference.length<=500&&
    reason.trim()===reason&&reason.length>=10&&reason.length<=500);
  const validDecision=$derived(reviewNote.trim()===reviewNote&&reviewNote.length>=10&&reviewNote.length<=500);
  // Proposal and decision feeds have independent limits and sort orders.
  const unreviewed=$derived(reviews.length===100?'Χωρίς απόφαση στις 100 πιο πρόσφατες':'Για έλεγχο');
  const decisions=$derived(new Map(reviews.map(review=>[review.proposal_id,review])));
  const names=$derived(new Map(products.map(product=>[product.id,product.name])));
  const normalize=(text:string)=>text.normalize('NFD').replace(/\p{M}/gu,'').toUpperCase().trim();
  const search=$derived(normalize(query));
  const results=$derived((response?.proposals??[]).filter(item=>{
    const review=decisions.get(item.id);
    const state=review ? (review.approved?'approved':'rejected') : 'pending';
    return (!reviewsAvailable||!status||status===state)&&
      normalize([item.product_id,item.variant_id,names.get(item.product_id)].join(' ')).includes(search);
  }));

  function resetRequest(){requestId='';notice='';}
  function clearDraft(){
    requestId='';productId='';variantId='';code='standard_19';effectiveFrom='';reference='';reason='';
  }
  function changeOwner(select:HTMLSelectElement){
    if(!actor||busy||(dirty&&!confirm('Να αλλάξει ο οργανισμός και να διαγραφούν οι μη αποθηκευμένες αλλαγές;'))){
      select.value=owner??'';
      return;
    }
    choice={actor,id:select.value,route:page.url.search};
  }
  beforeNavigate(navigation=>{
    if(!browser||!owner||navigation.to?.url.href===navigation.from?.url.href)return;
    if(busy||(dirty&&!confirm('Να φύγετε χωρίς αποθήκευση των αλλαγών;')))navigation.cancel();
  });
  async function review(item:Proposal){
    if(!canReview||busy||reviewTarget||decisions.has(item.id))return;
    reviewTarget=item.id;reviewNote='';error='';notice='';
    await tick();
    document.getElementById('vat-decision')?.focus();
  }
  async function cancelReview(){
    if(busy)return;
    const previous=reviewTarget;
    reviewTarget=null;reviewNote='';error='';
    await tick();
    document.getElementById('vat-review-'+previous)?.focus();
  }
  function verified(raw:unknown,expected:Owner):raw is Response{
    if(!raw||typeof raw!=='object'||Array.isArray(raw))return false;
    const seen=new Set<string>();
    const x=raw as Record<string,unknown>;
    return x.organization_id===expected&&x.checkout_enabled===false&&
      x.approval_available===false&&Array.isArray(x.proposals)&&
      x.proposals.length<=100&&x.proposals.every((p:unknown)=>{
        if(!p||typeof p!=='object'||Array.isArray(p))return false;
        const q=p as Record<string,unknown>;
        if(typeof q.id!=='string'||!q.id||seen.has(q.id))return false;
        seen.add(q.id);
        return typeof q.product_id==='string'&&
          typeof q.variant_id==='string'&&typeof q.treatment_code==='string'&&
          rates.some(r=>r.value===q.treatment_code)&&
          typeof q.effective_from==='string'&&
          typeof q.justification==='string'&&
          typeof q.authority_reference==='string'&&
          typeof q.requested_at==='string'&&q.status==='pending';
      });
  }
  $effect(()=>{
    if(browser&&$auth.status==='anonymous')void goto('/admin/login',{replace:true});
  });
  $effect(()=>{
    // A draft, a decision and its request ID belong to one staff member and organization.
    void scope;
    clearDraft();notice='';query='';status='';view='proposals';
  });
  $effect(()=>{
    const current=owner;void scope;void refresh;
    response=null;loading=false;error='';
    if(!browser||!authorized||!current)return;
    const controller=new AbortController();
    loading=true;
    void(async()=>{
      try{
        const result=await fetch('/api/admin/finance/pos-vat?'+
          new URLSearchParams({organization_id:current}),{
            credentials:'same-origin',cache:'no-store',signal:controller.signal,
            headers:{Accept:'application/json'}
          });
        if(controller.signal.aborted)return;
        if(result.status===401){void auth.bootstrap();return;}
        if(result.status===403){error='Δεν υπάρχει πρόσβαση στις προτάσεις ΦΠΑ.';void auth.bootstrap();return;}
        if(!result.ok)throw Error(result.status===503
          ?'Απαιτείται εξουσιοδοτημένη ενεργοποίηση των δικαιωμάτων διαχείρισης ΦΠΑ.'
          :'Δεν είναι διαθέσιμες οι προτάσεις ΦΠΑ.');
        const data:unknown=await result.json();
        if(!verified(data,current))throw Error('Μη έγκυρα δεδομένα φορολογικών προτάσεων.');
        if(!controller.signal.aborted&&owner===current)response=data;
      }catch(e){
        if(!controller.signal.aborted)error=e instanceof Error?e.message:'Σφάλμα σύνδεσης.';
      }finally{if(!controller.signal.aborted)loading=false;}
    })();
    return()=>controller.abort();
  });
  $effect(()=>{
    const current=owner,role=$auth.session?.user.role;void scope;
    products=[];
    if(!browser||!current||!authorized||role!=='super_admin')return;
    const controller=new AbortController();
    void(async()=>{
      try{
        const result=await fetch('/api/admin/pos/catalog?'+
          new URLSearchParams({organization_id:current}),{
            credentials:'same-origin',cache:'no-store',signal:controller.signal
          });
        if(!result.ok||controller.signal.aborted)return;
        const raw:unknown=await result.json();
        if(!raw||typeof raw!=='object'||Array.isArray(raw))return;
        const x=raw as Record<string,unknown>;
        if(x.organization_id!==current||!Array.isArray(x.products))return;
        const list=x.products.filter((p:unknown)=>{
          if(!p||typeof p!=='object'||Array.isArray(p))return false;
          const row=p as Record<string,unknown>;
          return typeof row.id==='string'&&typeof row.name==='string'&&
            Array.isArray(row.variants)&&row.variants.every((v:unknown)=>{
              if(!v||typeof v!=='object'||Array.isArray(v))return false;
              const item=v as Record<string,unknown>;
              return typeof item.id==='string'&&typeof item.name==='string';
            });
        }) as CatalogProduct[];
        if(!controller.signal.aborted&&owner===current)products=list.slice(0,250);
      }catch{/* Private catalog is optional; scoped product IDs remain editable. */}
    })();
    return()=>controller.abort();
  });
  $effect(()=>{
    const current=owner;void scope;void refresh;
    reviews=[];reviewsAvailable=false;reviewsLoading=false;reviewTarget=null;reviewNote='';
    if(!browser||!authorized||!current)return;
    reviewsLoading=true;
    const controller=new AbortController();
    void(async()=>{
      try{
        const result=await fetch('/api/admin/finance/pos-vat/reviews?'+
          new URLSearchParams({organization_id:current}),{
            credentials:'same-origin',cache:'no-store',signal:controller.signal
          });
        if(!result.ok||controller.signal.aborted)return;
        const raw:unknown=await result.json();
        if(!raw||typeof raw!=='object'||Array.isArray(raw))return;
        const x=raw as Record<string,unknown>;
        if(x.organization_id!==current||x.checkout_enabled!==false||
          !Array.isArray(x.reviews)||x.reviews.length>100)return;
        const seen=new Set<string>();
        const valid=x.reviews.every((item:unknown)=>{
          if(!item||typeof item!=='object'||Array.isArray(item))return false;
          const r=item as Record<string,unknown>;
          if(typeof r.proposal_id!=='string'||!r.proposal_id||seen.has(r.proposal_id))return false;
          seen.add(r.proposal_id);
          return typeof r.approved==='boolean'&&
            typeof r.review_note==='string'&&typeof r.reviewed_at==='string'&&
            (r.treatment_revision===null||Number.isSafeInteger(r.treatment_revision));
        });
        if(valid&&!controller.signal.aborted&&owner===current){
          reviews=x.reviews as VatReview[];
          reviewsAvailable=true;
        }
      }catch{/* Decision review remains disabled if evidence cannot be verified. */}
      finally{if(!controller.signal.aborted)reviewsLoading=false;}
    })();
    return()=>controller.abort();
  });
  $effect(()=>{
    const current=owner;void scope;void refresh;
    assignments=[];assignmentsError='';assignmentsLoaded=false;
    if(!browser||!authorized||!current)return;
    const controller=new AbortController();
    void(async()=>{
      try{
        const result=await fetch('/api/admin/finance/pos-vat/assignments?'+
          new URLSearchParams({organization_id:current}),{
            credentials:'same-origin',cache:'no-store',signal:controller.signal,
            headers:{Accept:'application/json'}
          });
        if(result.status===401||result.status===403){
          if(!controller.signal.aborted){
            assignmentsError='Δεν υπάρχει πρόσβαση στις εγκεκριμένες ταξινομήσεις.';
            assignmentsLoaded=true;
            void auth.bootstrap();
          }
          return;
        }
        if(!result.ok)throw Error('Δεν είναι διαθέσιμες οι εγκεκριμένες ταξινομήσεις.');
        const raw:unknown=await result.json();
        if(!raw||typeof raw!=='object'||Array.isArray(raw))
          throw Error('Μη έγκυρα στοιχεία ταξινόμησης.');
        const value=raw as Record<string,unknown>;
        if(value.organization_id!==current||value.checkout_enabled!==false||
          value.fiscal_policies_approved!==false||
          !Array.isArray(value.assignments)||value.assignments.length>100)
          throw Error('Ασυμφωνία φορολογικού οργανισμού.');
        const valid=value.assignments.every((a:unknown)=>{
          if(!a||typeof a!=='object'||Array.isArray(a))return false;
          const x=a as Record<string,unknown>;
          return typeof x.product_id==='string'&&typeof x.variant_id==='string'&&
            typeof x.treatment_code==='string'&&rates.some(r=>r.value===x.treatment_code)&&
            Number.isSafeInteger(x.treatment_revision)&&
            (x.basis_points===null||Number.isSafeInteger(x.basis_points))&&
            typeof x.effective_from==='string'&&
            (x.effective_until===null||typeof x.effective_until==='string')&&
            typeof x.enabled==='boolean'&&typeof x.approved_at==='string'&&
            typeof x.authority_reference==='string';
        });
        if(!valid)throw Error('Ασυμβατότητα καταχωρισμένων ταξινομήσεων.');
        if(!controller.signal.aborted&&owner===current){
          assignments=value.assignments as VatAssignment[];
          assignmentsLoaded=true;
        }
      }catch(e){
        if(!controller.signal.aborted){
          assignmentsError=e instanceof Error?e.message:'Σφάλμα φόρτωσης.';
          assignmentsLoaded=true;
        }
      }
    })();
    return()=>controller.abort();
  });

  async function submitReview(approve:boolean){
    if(!owner||!canReview||!reviewTarget||busy||!validDecision||
      !response?.proposals.some(item=>item.id===reviewTarget)||decisions.has(reviewTarget))return;
    const current=owner,target=reviewTarget,started=scope;
    reviewSaving=true;error='';notice='';
    try{
      const result=await fetch('/api/admin/finance/pos-vat/proposals/'+
        encodeURIComponent(target)+'/review?'+
        new URLSearchParams({organization_id:current}),{
          method:'POST',credentials:'same-origin',
          headers:{'Content-Type':'application/json',Accept:'application/json'},
          body:JSON.stringify({approve,review_note:reviewNote})
        });
      if(owner!==current||started!==scope)return;
      if(result.status===401){void auth.bootstrap();return;}
      if(result.status===403)throw Error('Απαιτείται ανεξάρτητος Super Admin. Η αυτοέγκριση δεν επιτρέπεται.');
      if(!result.ok)throw Error(result.status===409
        ?'Έχει καταχωριστεί άλλη απόφαση για αυτό το αίτημα.'
        :result.status===422?'Ελέγξτε την τεκμηρίωση.':
          'Ο ανεξάρτητος έλεγχος δεν ολοκληρώθηκε.');
      const payload:unknown=await result.json();
      if(started!==scope)return;
      if(!matchesVatDecision(payload,target,approve))throw Error('Η απόφαση δεν επαληθεύτηκε.');
      reviewTarget=null;reviewNote='';
      notice='Η απόφαση καταγράφηκε. Η φορολογική ενεργοποίηση και οι πληρωμές παραμένουν κλειδωμένες.';
      refresh++;
    }catch(e){if(started===scope)error=e instanceof Error?e.message:'Σφάλμα ελέγχου.';}
    finally{reviewSaving=false;}
  }
  async function submit(){
    if(!canSubmit||!owner||busy||response?.organization_id!==owner)return;
    const current=owner,started=scope;
    saving=true;error='';notice='';
    try{
      if(!requestId)requestId=crypto.randomUUID();
      const payload={request_id:requestId,product_id:productId,variant_id:variantId,
        treatment_code:code,effective_from:effectiveFrom,
        authority_reference:reference,justification:reason};
      const res=await fetch('/api/admin/finance/pos-vat/proposals?'+
        new URLSearchParams({organization_id:current}),{
          method:'POST',credentials:'same-origin',
          headers:{'Content-Type':'application/json',Accept:'application/json'},
          body:JSON.stringify(payload)
        });
      if(owner!==current||started!==scope)return;
      if(res.status===401||res.status===403){
        error='Δεν υπήρξε εξουσιοδότηση για την αποθήκευση της πρότασης.';
        void auth.bootstrap();return;
      }
      if(!res.ok)throw Error(res.status===409?'Ασυμφωνία κωδικού αιτήματος.':
        res.status===422?'Ελέγξτε το προϊόν, την παραλλαγή και τη φορολογική τεκμηρίωση.':
        'Δεν αποθηκεύτηκε η πρόταση. Επιβεβαιώστε δικαιώματα και σύνδεση.');
      const data:unknown=await res.json();
      if(started!==scope)return;
      if(!matchesVatProposal(data,current,payload))throw Error('Η αποθήκευση δεν επαληθεύτηκε.');
      clearDraft();view='proposals';query='';status='';notice='Η πρόταση καταχωρίστηκε για έλεγχο. Δεν ενεργοποιήθηκε ΦΠΑ ή έκδοση αποδείξεων.';
      refresh++;
    }catch(e){if(started===scope)error=e instanceof Error?e.message:'Σφάλμα αποθήκευσης.';}
    finally{saving=false;}
  }
</script>

<svelte:head><title>ΦΠΑ προϊόντων · Οικονομικές ρυθμίσεις | Λευτεριά FC</title></svelte:head>
{#if $auth.status==='authenticated'&&$auth.session}
  <AdminFrame user={$auth.session.user} active="settings" busy={$auth.busy||busy}
    onLogout={()=>void auth.logout()}>
    <div class="pos-vat-settings" data-testid="admin-pos-vat-settings">
      <header class="admin-workspace-intro">
        <h1 class="admin-repeat-title">ΦΠΑ προϊόντων</h1>
        {#if authorized&&organizations.length}
          <a href={owner?'/admin/finance?organization_id='+encodeURIComponent(owner):'/admin/finance'}>
            <Icon name="back" size={16}/> Οικονομικά
          </a>
        {/if}
      </header>
      {#if !authorized||!organizations.length}
        <p role="alert">Απαιτείται εξουσιοδότηση οικονομικών στον οργανισμό.</p>
      {:else}
        <div class="scope">
          <label for="vat-org">Οργανισμός
            <select id="vat-org" value={owner??''} disabled={busy} onchange={event=>changeOwner(event.currentTarget)}>
              {#if organizations.length!==1||!owner}<option value="">Επιλέξτε οργανισμό</option>{/if}
              {#each organizations as org}<option value={org.id}>{org.name}</option>{/each}
            </select>
          </label>
          {#if owner}
            <button type="button" class="admin-secondary" disabled={busy||loading||reviewsLoading||!!reviewTarget}
              onclick={()=>refresh++}>Ανανέωση</button>
          {/if}
        </div>
        <div class="guard" data-testid="vat-policy-guard">
          <Icon name="lock" size={18}/>
          <p>Οι προτάσεις και οι εγκρίσεις δεν ενεργοποιούν φορολογικές αποδείξεις ή πληρωμές και δεν αλλάζουν τις τιμές.</p>
        </div>
        {#if !owner}
          <p class="empty">Επιλέξτε οργανισμό για τις προτάσεις και τις ταξινομήσεις των προϊόντων του.</p>
        {:else if loading}
          <p role="status">Ανάκτηση φορολογικών προτάσεων…</p>
        {/if}
        {#if error&&!reviewTarget}<p role="alert">{error}</p>{/if}
        {#if notice}<p class="notice" role="status">{notice}</p>{/if}
        {#if response && owner}
          <div class="views" role="group" aria-label="Διαχείριση ΦΠΑ">
            <button type="button" aria-pressed={view==='proposals'} disabled={busy}
              onclick={()=>view='proposals'}>Προτάσεις ({response.proposals.length})</button>
            <button type="button" aria-pressed={view==='draft'} disabled={busy||!!reviewTarget}
              onclick={()=>view='draft'}>Νέα πρόταση</button>
            <button type="button" aria-pressed={view==='assignments'} disabled={busy||!!reviewTarget}
              onclick={()=>view='assignments'}>Ταξινομήσεις</button>
          </div>
          {#if view==='draft'}
            <section class="draft" aria-labelledby="vat-new">
              <h2 id="vat-new">Νέα πρόταση συντελεστή ΦΠΑ</h2>
              <p>Η πρόταση αφορά μία παραλλαγή. Ο μηδενικός συντελεστής και η απαλλαγή είναι ξεχωριστές επιλογές.</p>
              <form onsubmit={e=>{e.preventDefault();void submit();}} class="vat-form">
                <fieldset disabled={busy}>
                  <legend>Στοιχεία προϊόντος</legend>
                  <label>Κωδικός προϊόντος
                    <input required maxlength="80" bind:value={productId}
                      list="vat-product-options" oninput={()=>{variantId='';resetRequest();}}
                      placeholder="Κωδικός από τον κατάλογο"/>
                    <datalist id="vat-product-options">
                      {#each products as product}<option value={product.id}>{product.name}</option>{/each}
                    </datalist>
                  </label>
                  <label>Κωδικός παραλλαγής
                    <input required maxlength="60" bind:value={variantId}
                      list="vat-variant-options" oninput={resetRequest} placeholder="Κωδικός παραλλαγής"/>
                    <datalist id="vat-variant-options">
                      {#each activeProduct?.variants??[] as variant}
                        <option value={variant.id}>{variant.name}</option>
                      {/each}
                    </datalist>
                  </label>
                  {#if activeProduct}
                    <p class="wide selection">{activeProduct.name} {activeProduct.variants.find(v=>v.id===variantId)?.name??''}</p>
                  {/if}
                  <label>Φορολογική κατηγορία
                    <select bind:value={code} onchange={resetRequest}>
                      {#each rates as rate}<option value={rate.value}>{rate.label}</option>{/each}
                    </select>
                  </label>
                  <label>Ισχύς από
                    <input type="date" min="2020-01-01" max="2100-12-31" required bind:value={effectiveFrom} onchange={resetRequest}/>
                  </label>
                </fieldset>
                <fieldset disabled={busy}>
                  <legend>
                    <span class="admin-hint-row">Τεκμηρίωση · 10–500 χαρακτήρες ανά πεδίο
                      <ContextHint label="Μορφή τεκμηρίωσης" context={[$auth.session?.user.id,owner,view].join(':')}
                        text="Συμπληρώστε κάθε πεδίο με 10–500 χαρακτήρες χωρίς κενά στην αρχή ή στο τέλος."/>
                    </span>
                  </legend>
                  <label class="wide">Νομική ή λογιστική αναφορά
                    <textarea required maxlength="500" minlength="10" rows="3"
                      bind:value={reference} oninput={resetRequest}></textarea>
                  </label>
                  <label class="wide">Αιτιολόγηση για αυτό το προϊόν
                    <textarea required maxlength="500" minlength="10" rows="3"
                      bind:value={reason} oninput={resetRequest}></textarea>
                  </label>
                  {#if reference!==reference.trim()||reason!==reason.trim()}
                    <p class="wide" role="status">Αφαιρέστε τα αρχικά ή τελικά κενά από την τεκμηρίωση.</p>
                  {/if}
                </fieldset>
                <button type="submit" class="admin-primary" disabled={!canSubmit||busy}>
                  {saving?'Αποθήκευση…':'Αποθήκευση πρότασης για έλεγχο'}
                </button>

              </form>
            </section>
          {:else if view==='proposals'}
            <section aria-label="Καταχωρισμένες προτάσεις">
              {#if reviewsLoading}
                <p role="status">Έλεγχος αποφάσεων…</p>
              {:else if !reviewsAvailable}
                <p role="alert">Οι αποφάσεις δεν επαληθεύτηκαν. Πατήστε «Ανανέωση» για νέα προσπάθεια.</p>
              {/if}
              {#if response.proposals.length===100}
                <p>Εμφανίζονται οι 100 πιο πρόσφατες προτάσεις.</p>
              {/if}
              {#if !response.proposals.length}
                <p class="empty">Δεν υπάρχουν προτάσεις για τον οργανισμό.</p>
              {:else}
                <div class="filters">
                  <label>Αναζήτηση
                    <input type="search" bind:value={query} disabled={!!reviewTarget} autocomplete="off" placeholder="Προϊόν ή παραλλαγή"/>
                  </label>
                  <label>Κατάσταση
                    <select bind:value={status} disabled={!reviewsAvailable||!!reviewTarget}>
                      <option value="">Όλες</option>
                      <option value="pending">{unreviewed}</option>
                      <option value="approved">Εγκεκριμένες</option>
                      <option value="rejected">Απορριφθείσες</option>
                    </select>
                  </label>
                  {#if query||status}
                    <button class="admin-secondary" disabled={!!reviewTarget} type="button"
                      onclick={()=>{query='';status='';}}>Καθαρισμός</button>
                  {/if}
                </div>
                <div class="vat-list">
                  {#each results as item (item.id)}
                    {@const decided=decisions.get(item.id)}
                    <article class:chosen={reviewTarget===item.id}>
                      <div class="item-title">
                        <h3>{names.get(item.product_id)??item.product_id} · {item.variant_id}</h3>
                        <span class="state" class:approved={decided?.approved}>
                          {decided?(decided.approved?'Εγκρίθηκε ως ανενεργή':'Απορρίφθηκε'):
                            reviewsAvailable?unreviewed:reviewsLoading?'Έλεγχος…':'Χωρίς επαλήθευση'}
                        </span>
                      </div>
                      <p class="rate">{rates.find(r=>r.value===item.treatment_code)?.label} · από {item.effective_from}</p>
                      <dl>
                        <div><dt>Προϊόν</dt><dd>{item.product_id}</dd></div>
                        <div><dt>Υποβολή</dt><dd>{item.requested_at.slice(0,10)}</dd></div>
                        <div><dt>Τεκμηρίωση</dt><dd>{item.authority_reference}</dd></div>
                        <div><dt>Αιτιολόγηση</dt><dd>{item.justification}</dd></div>
                        {#if decided}
                          <div><dt>Απόφαση</dt><dd>{decided.reviewed_at.slice(0,10)} · {decided.review_note}</dd></div>
                        {/if}
                      </dl>
                      {#if !decided&&canReview}
                        {#if reviewTarget===item.id}
                          <section class="review" data-testid="vat-independent-review">
                            <h3>Ανεξάρτητος έλεγχος</h3>
                            <p>Δεν επιτρέπεται αυτοέγκριση. Η έγκριση καταχωρίζει ανενεργή αναθεώρηση.</p>
                            <label>Αιτιολόγηση απόφασης (10–500 χαρακτήρες)
                              <textarea id="vat-decision" disabled={busy} bind:value={reviewNote} rows="3" minlength="10" maxlength="500"></textarea>
                            </label>
                            {#if reviewNote.trim()!==reviewNote}<p>Αφαιρέστε τα αρχικά ή τελικά κενά.</p>{/if}
                            {#if error}<p role="alert">{error}</p>{/if}
                            <div class="vat-review-actions">
                              <button type="button" class="admin-primary" disabled={busy||!validDecision}
                                onclick={()=>void submitReview(true)}>Έγκριση ως ανενεργή</button>
                              <button type="button" class="admin-secondary" disabled={busy||!validDecision}
                                onclick={()=>void submitReview(false)}>Απόρριψη</button>
                              <button type="button" class="admin-secondary" disabled={busy} onclick={cancelReview}>Ακύρωση</button>
                            </div>
                          </section>
                        {:else}
                          <IconAction action="view" label="Ανεξάρτητος έλεγχος" aria-label={'Ανεξάρτητος έλεγχος: '+item.product_id+' · '+item.variant_id} type="button" class="admin-secondary" disabled={!!reviewTarget||busy}
                            id={'vat-review-'+item.id} onclick={()=>review(item)} data-testid="vat-review-open"/>
                        {/if}
                      {/if}
                    </article>
                  {:else}
                    <p class="empty" role="status">Δεν βρέθηκαν προτάσεις για αυτά τα φίλτρα.</p>
                  {/each}
                </div>
              {/if}
            </section>
          {:else}
            <section data-testid="vat-reviewed-assignments">
              <h2>Ελεγμένες ταξινομήσεις προϊόντων</h2>
              <p>Οι ανενεργές αναθεωρήσεις δεν εφαρμόζονται στο ταμείο.</p>
              {#if !assignmentsLoaded}<p role="status">Ανάκτηση ταξινομήσεων…</p>
              {:else if assignmentsError}<p role="alert">{assignmentsError}</p>
              {:else if !assignments.length}<p class="empty">Δεν έχουν καταχωριστεί ελεγμένες ταξινομήσεις.</p>
              {:else}
                <div class="vat-list">
                  {#each assignments as item}
                    <article>
                      <div class="item-title">
                        <h3>{item.product_id} · {item.variant_id}</h3>
                        <span class="state">{item.enabled?'Ενεργή πολιτική':'Ανενεργή πολιτική'}</span>
                      </div>
                      <p class="rate">{rates.find(r=>r.value===item.treatment_code)?.label} · Αναθεώρηση {item.treatment_revision}</p>
                      <p>Από {item.effective_from}{item.effective_until?' έως '+item.effective_until:''}</p>
                      <p>{item.authority_reference}</p>
                    </article>
                  {/each}
                </div>
              {/if}
            </section>
          {/if}
        {/if}
      {/if}
    </div>
  </AdminFrame>
{:else}
  <AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy}
    error={$auth.error} onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>
{/if}

<style>
  .pos-vat-settings,section,.vat-form,label,article,fieldset,.vat-list {display:grid;grid-template-columns:minmax(0,1fr);gap:14px;min-width:0}
  .pos-vat-settings {width:100%;gap:18px;overflow-wrap:anywhere}
  .pos-vat-settings :is(header,h2,h3,p,dl,dd) {margin:0}
  .pos-vat-settings header {padding-bottom:10px}
  header a,.scope,.guard,.item-title,.filters,.vat-review-actions {display:flex;align-items:center;gap:12px}
  header a {min-height:44px;width:fit-content;color:var(--admin-accent);font-weight:600;text-underline-offset:4px}
  .scope,.filters,.vat-review-actions,.item-title {flex-wrap:wrap}
  .scope,.filters {align-items:end}
  .scope label {flex:0 1 420px}
  .filters label {flex:1 1 160px}
  .filters label:first-child {flex:2 1 240px}
  .guard,.notice,.empty,[role="alert"] {border-left:3px solid var(--admin-accent);padding:12px 16px;background:var(--admin-surface)}
  .guard :global(svg) {flex:none;color:var(--admin-accent)}
  [role="alert"] {border-color:var(--admin-error-border);color:var(--admin-error-ink)}
  .notice,.approved {color:var(--admin-success-ink)}
  p,dt {line-height:1.45;color:var(--admin-muted)}
  .views {display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:4px;background:var(--admin-surface);border:1px solid var(--admin-line);padding:4px}
  .views button {color:var(--admin-text);background:transparent;border:0;padding:8px 4px;font:700 17px/1.2 var(--admin-display)}
  .views button[aria-pressed="true"] {background:var(--admin-accent);color:var(--admin-ink)}
  .views button:hover:enabled:not([aria-pressed="true"]) {background:var(--admin-soft)}
  button {min-height:44px;cursor:pointer;white-space:normal}
  button:disabled {opacity:.55;cursor:default}
  .vat-list {grid-template-columns:repeat(auto-fit,minmax(min(100%,360px),1fr));align-items:start}
  article,fieldset {padding:12px;border:1px solid var(--admin-line);background:var(--admin-surface)}
  article {gap:10px}
  .item-title {justify-content:space-between}
  h3 {font:700 21px/1.2 var(--admin-display)}
  .state {font-weight:600;font-size:14px;background:var(--admin-soft);padding:5px 9px}
  .state.approved {background:var(--admin-success-fill)}
  .rate,legend {font-weight:700;color:var(--admin-accent)}
  dl div {display:grid;grid-template-columns:7rem minmax(0,1fr);gap:8px;padding:8px 0;border-top:1px solid var(--admin-line)}
  dd {white-space:pre-line}
  .chosen {grid-column:1/-1;border-color:var(--admin-accent)}
  .review {border-top:1px solid var(--admin-line);padding-top:16px}
  .vat-form {margin-top:8px;gap:12px}
  fieldset {margin:0;grid-template-columns:repeat(2,minmax(0,1fr))}
  legend {font:700 19px/1.2 var(--admin-display);padding:0 8px}
  .wide {grid-column:1/-1}
  label {gap:6px;font-weight:600}
  input,select,textarea {width:100%;min-width:0;min-height:44px;padding:9px 10px;background:var(--admin-ink);color:var(--admin-text);border:1px solid var(--admin-border);border-radius:var(--admin-radius);font:400 16px/1.4 var(--admin-type);color-scheme:dark}
  textarea {resize:vertical}
  .selection {color:var(--admin-accent)}
  :is(a,button,input,textarea,select):focus-visible {outline:2px solid var(--admin-accent);outline-offset:3px;scroll-margin-block:110px}
  @media(max-width:650px){
    fieldset {grid-template-columns:minmax(0,1fr)}
    .views button {font-size:clamp(14px,4vw,16px)}
    .scope label {flex:1 1 160px}
    .vat-review-actions button {flex:1 1 auto}
    dl div {grid-template-columns:6rem minmax(0,1fr)}
  }
</style>
