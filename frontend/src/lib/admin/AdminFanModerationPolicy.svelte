<script lang="ts">
  import {onMount} from 'svelte';
  import type {AdminAuthController} from './controller.ts';
  import {FAN_MODERATION_CATEGORIES,FAN_MODERATION_POLICY_PATH,FanModerationHttpError,
    readFanModerationPolicy,fanModerationCategoryLabel,fanModerationTermsFromText,fanModerationPolicyInput,
    type FanModerationPolicy,type FanModerationPolicyInput} from './fan-moderation.ts';

  let {auth}:{auth:AdminAuthController}=$props();
  let policy=$state<FanModerationPolicy|null>(null),terms=$state(''),categories=$state<string[]>([]);
  let loading=$state(true),busy=$state(false),error=$state(''),notice=$state('');
  let alive=false,generation=0,abort:AbortController;
  const dirty=$derived(!!policy&&(terms!==policy.blocked_terms.join('\n')||categories.length!==policy.review_categories.length||
    categories.some(category=>!policy?.review_categories.includes(category as typeof FAN_MODERATION_CATEGORIES[number]))));
  const date=(value:string)=>new Date(value).toLocaleString('el-CY',{timeZone:'Asia/Nicosia'});

  function apply(value:FanModerationPolicy){policy=value;terms=value.blocked_terms.join('\n');categories=[...value.review_categories];}
  function denied(status:number){policy=null;terms='';categories=[];if(status===401)auth.invalidateSession();else void auth.bootstrap();}
  async function response(method:'GET'|'PUT',body?:FanModerationPolicyInput):Promise<FanModerationPolicy>{
    const result=await fetch(FAN_MODERATION_POLICY_PATH,{method,credentials:'same-origin',cache:'no-store',signal:abort.signal,
      headers:body?{'Accept':'application/json','Content-Type':'application/json','X-Lefteria-Admin':'1'}:{'Accept':'application/json'},
      body:body?JSON.stringify(body):undefined});
    if(result.status===401||result.status===403){denied(result.status);throw new FanModerationHttpError(result.status,'Η πρόσβαση διαχείρισης δεν είναι διαθέσιμη.');}
    if(result.status===409)throw new FanModerationHttpError(409,'Οι κανόνες άλλαξαν από άλλον διαχειριστή.');
    if(!result.ok)throw new FanModerationHttpError(result.status,result.status===422?'Οι κανόνες δεν έγιναν δεκτοί. Έλεγξε τις λέξεις και τις κατηγορίες.':'Οι κανόνες ελέγχου δεν είναι διαθέσιμοι. Δοκίμασε ξανά.');
    return readFanModerationPolicy(await result.json());
  }
  async function load(){
    const current=++generation;loading=true;policy=null;error='';notice='';
    try{const value=await response('GET');if(alive&&current===generation)apply(value);}
    catch(cause){if(alive&&current===generation)error=cause instanceof Error?cause.message:'Οι κανόνες δεν φορτώθηκαν.';}
    finally{if(alive&&current===generation)loading=false;}
  }
  async function save(event:SubmitEvent){
    event.preventDefault();if(!policy||busy||loading||!dirty)return;
    notice='';error='';
    let body:FanModerationPolicyInput;
    try{body=fanModerationPolicyInput(policy.version,fanModerationTermsFromText(terms),categories);}
    catch(cause){error=cause instanceof Error?cause.message:'Έλεγξε τους κανόνες.';return;}
    busy=true;error='';notice='';const current=++generation;
    try{
      const saved=await response('PUT',body);
      if(!alive||current!==generation)return;
      if(saved.version<=body.expected_version)throw Error('Η νέα έκδοση των κανόνων δεν επιβεβαιώθηκε. Ανανέωσε πριν συνεχίσεις.');
      apply(saved);notice='Οι κανόνες ελέγχου αποθηκεύτηκαν.';
    }catch(cause){
      if(!alive||current!==generation)return;
      if(cause instanceof FanModerationHttpError&&cause.status===409){
        await load();
        if(alive&&policy)error='Οι κανόνες άλλαξαν από άλλον διαχειριστή. Φορτώθηκε η τρέχουσα έκδοση. Έλεγξέ τη πριν αποθηκεύσεις ξανά.';
      }else error=cause instanceof Error?cause.message:'Οι αλλαγές δεν αποθηκεύτηκαν.';
    }finally{if(alive)busy=false;}
  }
  onMount(()=>{alive=true;abort=new AbortController();void load();return()=>{alive=false;generation++;abort.abort();};});
</script>

<section class="moderation-policy" data-testid="admin-fan-moderation-policy" aria-labelledby="fan-moderation-policy-title">
  <header><div><span>ΠΕΡΙΕΧΟΜΕΝΟ ΚΟΙΝΟΤΗΤΑΣ</span><h2 id="fan-moderation-policy-title">Κανόνες ελέγχου περιεχομένου</h2></div>
    <button type="button" disabled={busy||loading} onclick={()=>void load()}>Ανανέωση κανόνων</button></header>
  <p>Οι κανονικές αναρτήσεις δημοσιεύονται αυτόματα. Μόνο όσες επισημαίνονται οδηγούνται για ανθρώπινο έλεγχο.</p>
  {#if error}<p class="error" role="alert">{error}</p>{/if}
  {#if notice}<p class="notice" role="status">{notice}</p>{/if}
  {#if loading}<p role="status">Φόρτωση κανόνων ελέγχου…</p>
  {:else if policy}
    <dl class="service-state"><div><dt>Σε αυτόματο έλεγχο</dt><dd>{policy.queued_count}</dd></div>
      <div><dt>Αναμένουν επανάληψη</dt><dd>{policy.unavailable_count}</dd></div>
      <div><dt>Τελευταία επικοινωνία υπηρεσίας ελέγχου</dt><dd>{policy.worker_last_seen_at?date(policy.worker_last_seen_at):'Δεν έχει καταγραφεί επικοινωνία'}</dd></div></dl>
    <p class="help">Η αναμονή ή προσωρινή διακοπή του αυτόματου ελέγχου δεν αποτελεί επισήμανση περιεχομένου. Οι αντίστοιχες αναρτήσεις παραμένουν ιδιωτικές.</p>
    <form onsubmit={save}>
      <label for="fan-moderation-terms">Λέξεις και φράσεις για έλεγχο — μία σε κάθε γραμμή</label>
      <textarea id="fan-moderation-terms" bind:value={terms} rows="7" maxlength="16100" disabled={busy} aria-describedby="fan-moderation-terms-help"></textarea>
      <small id="fan-moderation-terms-help">Έως 100 διαφορετικές λέξεις ή φράσεις, με έως 80 χαρακτήρες η καθεμία και τουλάχιστον ένα γράμμα ή ψηφίο. Οι κενές γραμμές αγνοούνται.</small>
      <fieldset disabled={busy}><legend>Κατηγορίες που χρειάζονται έλεγχο</legend><div class="category-grid">
        {#each FAN_MODERATION_CATEGORIES as category}<label><input type="checkbox" bind:group={categories} value={category} disabled={category==='sexual/minors'}/>
          <span>{fanModerationCategoryLabel(category)}{#if category==='sexual/minors'}<small>Υποχρεωτικός έλεγχος</small>{/if}</span></label>{/each}
      </div></fieldset>
      <p class="help">Στα βίντεο ελέγχονται επιλεγμένα καρέ και η αναγνωρισμένη ομιλία, όχι κάθε καρέ. Οι κατηγορίες που αφορούν σεξουαλικό περιεχόμενο με ανηλίκους, ύβρεις ή απειλές, μίσος και παράνομες δραστηριότητες ελέγχονται μόνο στη λεζάντα και στην αναγνωρισμένη ομιλία.</p>
      <p class="help">Αν επιλέξεις μόνο κατηγορίες κειμένου, οι αναρτήσεις με φωτογραφίες ή βίντεο δεν μπορούν να ολοκληρώσουν τον αυτόματο έλεγχο και παραμένουν ιδιωτικές. Για έλεγχο εικόνας χρειάζεται ενεργή κατηγορία σεξουαλικού περιεχομένου, βίας ή αυτοτραυματισμού.</p>
      <p class="help">Οι αλλαγές ισχύουν για νέες υποβολές ελέγχου. Δεν αλλάζουν τις ήδη δημοσιευμένες αναρτήσεις.</p>
      <footer><small>Έκδοση {policy.version} · Αποθηκεύτηκε {date(policy.updated_at)}</small>
        <button class="primary" disabled={busy||!dirty} type="submit">{busy?'Αποθήκευση…':'Αποθήκευση κανόνων'}</button></footer>
    </form>
  {/if}
</section>

<style>
  .moderation-policy{margin:32px 0;padding:24px;border:1px solid var(--admin-line);border-radius:12px;background:var(--admin-surface);color:var(--admin-text);min-width:0}
  header,footer{display:flex;align-items:center;justify-content:space-between;gap:16px;flex-wrap:wrap}header span{font-size:10px;letter-spacing:.08em;color:var(--admin-accent)}
  h2{font:800 clamp(26px,4vw,36px)/1.1 var(--admin-display);margin:8px 0}p,.help{font-size:13px;line-height:1.6}.help,small,dt{color:var(--admin-muted)}small{font-size:12px;line-height:1.5}
  form{display:grid;gap:12px;margin-top:20px}textarea{box-sizing:border-box;width:100%;min-width:0;resize:vertical;padding:12px;border:1px solid var(--admin-line);border-radius:var(--admin-radius);background:var(--admin-canvas);color:var(--admin-text);font:inherit}
  fieldset{margin:8px 0;padding:16px;border:1px solid var(--admin-line);min-width:0}legend{padding:0 6px;font-weight:600}.category-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,240px),1fr));gap:8px 20px}
  .category-grid label{display:flex;align-items:flex-start;gap:10px;min-height:44px;font-size:13px;line-height:1.5}.category-grid input{margin-top:4px;flex:none}.category-grid small{display:block}
  .service-state{display:flex;gap:16px 32px;flex-wrap:wrap;margin:20px 0}.service-state>div{min-width:120px}dt{font-size:11px}dd{margin:5px 0 0;font-size:14px;overflow-wrap:anywhere}
  button{min-height:44px;padding:9px 14px;border:1px solid var(--admin-line);border-radius:var(--admin-radius);background:var(--admin-canvas);color:var(--admin-text);font:inherit;cursor:pointer}button:disabled{opacity:.5}.primary{background:var(--admin-accent);color:var(--admin-ink)}
  .notice,.error{padding:12px;border-left:3px solid var(--admin-accent);background:var(--admin-canvas)}@media(max-width:767px){.moderation-policy{padding:16px}fieldset{padding:12px}}
</style>
