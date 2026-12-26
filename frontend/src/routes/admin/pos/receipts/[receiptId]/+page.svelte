<script lang="ts">
  import {browser} from '$app/env';
  import RecordActions from '../../../../../lib/public/RecordActions.svelte';
  import {page} from '$app/state';
  import {goto} from '$app/navigation';
  import {getContext} from 'svelte';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../../../lib/admin/controller.ts';
  import {hasAdminPermission} from '../../../../../lib/admin/permissions.ts';
  import AdminFrame from '../../../../../lib/admin/AdminFrame.svelte';
  import AdminSessionStatus from '../../../../../lib/admin/AdminSessionStatus.svelte';

  type Org='lefteria_fc'|'lefteria_fc_academy';
  type Line={line_number:number;product_name:string;variant_name:string;
    quantity:number;unit_price_cents:number;line_total_cents:number;
    vat_treatment_code?:'exempt';vat_policy_revision?:number;
    vat_basis_points?:null;vat_net_cents?:number;vat_tax_cents?:number};
  type ReceiptPayload={
    schema_version:number;receipt_kind:string;currency:string;
    organization_id:Org;receipt_number:number;total_cents:number;
    subtotal_cents:number;tax_cents:number;discount_cents:number;
    fiscal_policy_version:string;lines:Line[];
  };
  type Receipt={
    organization_id:Org;receipt_id:string;register_id:string;
    receipt_number:number;issued_at:string;payload_sha256:string;
    receipt:ReceiptPayload;
  };
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const isUnavailable=$derived($auth.status === 'unavailable');
  const assigned=$derived($auth.session?.user.organizations.filter(o=>
    o.id==='lefteria_fc'||o.id==='lefteria_fc_academy').map(o=>o.id as Org)??[]);
  const allowed=$derived($auth.status==='authenticated'&&!!$auth.session&&
    ($auth.session.user.role==='cashier'
      ? hasAdminPermission($auth.session.user.permissions,'shop:operate')
      : ['manager','super_admin'].includes($auth.session.user.role)&&
        hasAdminPermission($auth.session.user.permissions,'shop:write')));
  // A checkout link must never fall back to a different granted organization.
  const owner=$derived.by(()=>{
    const requested=page.url.searchParams.getAll('organization_id');
    if(!requested.length)return assigned.find(org=>org==='lefteria_fc')??assigned[0]??null;
    return requested.length===1?assigned.find(org=>org===requested[0])??null:null;
  });
  let retry=$state(0);
  function selectOwner(value:string){
    if(!assigned.some(org=>org===value)||!allowed||value===owner)return;
    const url=new URL(page.url.href);
    url.searchParams.set('organization_id',value);
    void goto(url.href);
  }
  let receipt=$state<Receipt|null>(null);
  let loading=$state(false);
  let error=$state('');
  const euros=(cents:number)=>new Intl.NumberFormat('el-CY',{
    style:'currency',currency:'EUR'}).format(cents/100);
  function safeReceipt(raw:unknown,org:Org,id:string):raw is Receipt{
    if(!raw||typeof raw!=='object'||Array.isArray(raw))return false;
    const r=raw as Record<string,unknown>;
    if(r.organization_id!==org||r.receipt_id!==id||
      typeof r.register_id!=='string'||r.register_id.length>80||
      !Number.isSafeInteger(r.receipt_number)||
      typeof r.issued_at!=='string'||Number.isNaN(Date.parse(r.issued_at))||
      typeof r.payload_sha256!=='string'||!/^[a-f0-9]{64}$/.test(r.payload_sha256)||
      !r.receipt||typeof r.receipt!=='object'||Array.isArray(r.receipt))return false;
    const p=r.receipt as Record<string,unknown>;
    const lineNumbers=new Set<number>();
    return (p.schema_version===1||p.schema_version===2)&&p.receipt_kind==='pos_sale'&&
      (p.schema_version!==2||(p.tax_cents===0&&p.discount_cents===0))&&
      p.organization_id===org&&p.currency==='EUR'&&
      p.receipt_number===r.receipt_number&&
      typeof p.fiscal_policy_version==='string'&&p.fiscal_policy_version.length<=80&&
      ['total_cents','subtotal_cents','tax_cents','discount_cents'].every(k=>
        Number.isSafeInteger(p[k])&&(p[k] as number)>=0&&
        (p[k] as number)<=100000000)&&
      Array.isArray(p.lines)&&p.lines.length>=1&&p.lines.length<=30&&
      p.lines.reduce((sum:number,v:unknown)=>
        sum+(typeof v==='object'&&v!==null&&
          Number.isSafeInteger((v as Record<string,unknown>).line_total_cents)
            ?(v as Line).line_total_cents:0),0)===p.subtotal_cents&&
      (p.subtotal_cents as number)-(p.discount_cents as number)+
        (p.tax_cents as number)===p.total_cents&&
      p.lines.every((v:unknown)=>{
        if(!v||typeof v!=='object'||Array.isArray(v))return false;
        const l=v as Record<string,unknown>;
        // Match the POS sale line key and price bounds before rendering or printing.
        if(typeof l.line_number!=='number'||!Number.isSafeInteger(l.line_number)||
          l.line_number<1||l.line_number>30||lineNumbers.has(l.line_number))return false;
        lineNumbers.add(l.line_number);
        return typeof l.product_name==='string'&&l.product_name.length<=100&&
          typeof l.variant_name==='string'&&l.variant_name.length<=80&&
          Number.isSafeInteger(l.quantity)&&(l.quantity as number)>=1&&
          (l.quantity as number)<=99&&
          typeof l.unit_price_cents==='number'&&Number.isSafeInteger(l.unit_price_cents)&&
          l.unit_price_cents>=1&&l.unit_price_cents<=10000000&&
          Number.isSafeInteger(l.line_total_cents)&&
          l.line_total_cents===(l.quantity as number)*(l.unit_price_cents as number)&&
          (p.schema_version!==2||(l.vat_treatment_code==='exempt'&&
            Number.isSafeInteger(l.vat_policy_revision)&&
            (l.vat_policy_revision as number)>=1&&(l.vat_policy_revision as number)<=1000000&&
            l.vat_basis_points===null&&l.vat_net_cents===l.line_total_cents&&l.vat_tax_cents===0));
      });
  }
  $effect(()=>{
    const org=owner,user=$auth.session?.user.id;
    void retry;
    const id=page.params.receiptId;
    receipt=null;error='';loading=false;
    if(!browser||!allowed||!org||!assigned.includes(org)||!user)return;
    if(typeof id!=='string'||!/^[0-9a-f-]{36}$/.test(id)){
      error='Ο σύνδεσμος απόδειξης δεν είναι έγκυρος.';return;
    }
    let active=true;const controller=new AbortController();
    loading=true;
    void(async()=>{
      try{
        const response=await fetch(
          '/api/admin/pos/cashier/receipts/'+encodeURIComponent(id)+'?'+
          new URLSearchParams({organization_id:org}),{
          credentials:'same-origin',cache:'no-store',
          headers:{Accept:'application/json'},signal:controller.signal});
        if(!active)return;
        if(response.status===401||response.status===403){
          void auth.bootstrap();
          throw Error('Η συνεδρία ή η πρόσβαση στα έγγραφα άλλαξε.');
        }
        if(!response.ok)throw Error('Δεν είναι διαθέσιμη αυτή η απόδειξη.');
        const value:unknown=await response.json();
        if(!safeReceipt(value,org,id))throw Error('Μη επαληθευμένη απόδειξη.');
        if(active)receipt=value;
      }catch(e){if(active)error=e instanceof Error?e.message:'Σφάλμα ανάγνωσης.';}
      finally{if(active)loading=false;}
    })();
    return()=>{active=false;controller.abort();};
  });
</script>

<svelte:head><title>Εκδοθείσα απόδειξη | ΛΕΥΤΕΡΙΑ FC</title></svelte:head>
{#if $auth.status==='authenticated'&&$auth.session}
<AdminFrame user={$auth.session.user} active="pos" busy={$auth.busy}
  onLogout={()=>void auth.logout()}>
  <section class="pos-receipt-page admin-record-workspace">
    <header class="admin-workspace-intro no-print">
      <h1>Εκδοθείσα απόδειξη</h1>
      <a href="/admin/pos">← Επιστροφή στο POS</a>
    </header>
    {#if !allowed||!assigned.length}
      <p class="admin-error no-print" role="alert">Δεν έχετε πρόσβαση σε αποδείξεις POS.</p>
    {:else}
      <div class="receipt-tools no-print">
        <label>Οργανισμός
          <select value={owner??''} onchange={event=>selectOwner(event.currentTarget.value)}>
            {#if !owner}<option disabled value="">Επιλέξτε οργανισμό</option>{/if}
            {#each assigned as org}
              <option value={org}>{org==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία'}</option>
            {/each}
          </select>
        </label>
        {#if receipt&&receipt.organization_id===owner&&receipt.receipt_id===page.params.receiptId}
          <RecordActions label={'Ενέργειες απόδειξης: #'+receipt.receipt_number} context={JSON.stringify([$auth.session?.user.id,owner,receipt.receipt_id,allowed])}>
            {#snippet more()}
              <button type="button" class="no-print admin-secondary" onclick={()=>window.print()}>Εκτύπωση</button>
            {/snippet}
          </RecordActions>
        {/if}
      </div>
      {#if !owner}
        <p role="alert" class="admin-error no-print">Δεν είναι διαθέσιμος ο οργανισμός του συνδέσμου.</p>
      {:else if loading}
        <p role="status" class="no-print">Φόρτωση απόδειξης…</p>
      {:else if error}
        <p role="alert" class="admin-error no-print">{error}</p>
        <button type="button" class="admin-secondary no-print" onclick={()=>retry++}>Δοκιμή ξανά</button>
      {:else if receipt&&receipt.organization_id===owner&&receipt.receipt_id===page.params.receiptId}
        <article class="pos-print-receipt" aria-label="Εκδοθείσα απόδειξη">
          <div class="receipt-head">
            <h2>ΛΕΥΤΕΡΙΑ FC</h2>
            <strong>Απόδειξη #{receipt.receipt_number}</strong>
          </div>
          <div class="receipt-meta">
            <span>{owner==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία'} · Ταμείο {receipt.register_id}</span>
            <time datetime={receipt.issued_at}>{new Date(receipt.issued_at).toLocaleString('el-CY',{timeZone:'Asia/Nicosia'})} (Κύπρος)</time>
          </div>
          <ol>
            {#each receipt.receipt.lines as line (line.line_number)}
              <li>
                <div>
                  <strong>{line.product_name} · {line.variant_name}</strong>
                  <span>{line.quantity} × {euros(line.unit_price_cents)}</span>
                  {#if receipt.receipt.schema_version===2}
                    <span>Απαλλαγή ΦΠΑ · έκδοση {line.vat_policy_revision}</span>
                  {/if}
                </div>
                <strong>{euros(line.line_total_cents)}</strong>
              </li>
            {/each}
          </ol>
          <dl>
            <div><dt>Υποσύνολο</dt><dd>{euros(receipt.receipt.subtotal_cents)}</dd></div>
            <div><dt>ΦΠΑ</dt><dd>{euros(receipt.receipt.tax_cents)}</dd></div>
            {#if receipt.receipt.schema_version===2}
              <div><dt>Καθαρή αξία</dt><dd>{euros(receipt.receipt.subtotal_cents)}</dd></div>
            {/if}
            <div><dt>Έκπτωση</dt><dd>{euros(receipt.receipt.discount_cents)}</dd></div>
            <div class="total"><dt>Πληρωτέο</dt><dd>{euros(receipt.receipt.total_cents)}</dd></div>
          </dl>
          <div class="audit">
            <p>Έκδοση φορολογικού κανόνα · {receipt.receipt.fiscal_policy_version}</p>
            <p>Ακεραιότητα · SHA-256</p>
            <span>{receipt.payload_sha256}</span>
          </div>
        </article>
      {/if}
    {/if}
  </section>
</AdminFrame>
{:else}
<AdminSessionStatus unavailable={isUnavailable} busy={$auth.busy} error={$auth.error}
    onRetry={() => void auth.bootstrap()} onLogout={() => void auth.logout()}/>
{/if}

<style>
  .pos-receipt-page{max-width:48rem;min-width:0;overflow-wrap:anywhere}
  header a{color:var(--admin-accent);display:inline-flex;align-items:center;min-height:44px}
  .receipt-tools{display:flex;flex-wrap:wrap;gap:12px;align-items:end}
  label{display:grid;gap:6px;flex:auto;min-width:0;max-width:22rem;color:var(--admin-muted)}
  select,button{min-height:44px}
  .pos-print-receipt{padding:clamp(14px,3vw,26px);background:var(--admin-soft);border:1px solid var(--admin-line);
    border-top:3px solid var(--admin-gold);font-size:15px;line-height:1.45;font-variant-numeric:tabular-nums}
  .receipt-head,.receipt-meta,li,dl div{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:baseline;gap:4px 12px}
  .receipt-head h2{margin:0;font:700 23px/1.2 var(--admin-display)}
  .receipt-meta,li span,.audit{color:var(--admin-muted);font-size:14px}
  .receipt-meta{margin-top:8px}
  ol{list-style:none;padding:0;border-bottom:1px solid var(--admin-line)}
  li{padding:12px 0;border-top:1px solid var(--admin-line);break-inside:avoid}
  li div{flex:1 1 50%;min-width:0}
  li span{display:block}
  dd{margin:0}
  dl,.audit{break-inside:avoid}
  dl div{margin-top:6px}
  .total{margin-top:12px;padding-top:12px;border-top:1px dashed var(--admin-line);font:700 22px/1.2 var(--admin-display);color:var(--admin-accent)}
  .audit p{margin:4px 0}
  .audit span{display:block;font:12px/1.45 monospace}
  @media(max-width:540px){.audit span{max-width:32ch}}
  @media print{
    :global(body){background:white!important;color:black!important}
    :global(header),:global(nav),:global(aside),:global(footer){display:none!important}
    :global(.admin-workspace:has(.pos-receipt-page) .admin-brand),:global(.admin-workspace:has(.pos-receipt-page) .admin-skip){display:none!important}
    :global(.admin-workspace:has(.pos-receipt-page)),:global(.admin-workspace:has(.pos-receipt-page) .admin-workspace-body){display:block!important;background:white!important}
    :global(.admin-workspace:has(.pos-receipt-page) .admin-content){padding:0!important}
    .no-print{display:none!important}
    .pos-receipt-page{display:block!important;padding:0!important;max-width:none!important}
    .pos-print-receipt{border:0;padding:0;font:14px/1.4 system-ui;background:white}
    .pos-print-receipt,.pos-print-receipt :global(*){color:black!important;border-color:#777}
    .receipt-head,.receipt-meta{break-after:avoid}
  }
</style>
