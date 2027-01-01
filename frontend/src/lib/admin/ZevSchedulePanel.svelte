<script lang="ts">
  import AdminAssistantSchedule from './AdminAssistantSchedule.svelte';
  import {assistantScheduleIntents,type AssistantScheduleIntent} from './assistant-schedule.ts';
  import type {AdminAuthController,WebAdminSession} from './controller.ts';
  import type {ActionSelection} from './zev-actions.ts';
  import type {WorkspaceLink} from './workspace-directory.ts';

  let {auth,user,selection,onChange}:{auth:AdminAuthController;user:WebAdminSession['user'];
    selection:ActionSelection|null;onChange:()=>void}=$props();
  let prompt=$state(''),appliedPrompt=$state(''),intent=$state<AssistantScheduleIntent|null>(null);
  let busy=$state(false),notice=$state(''),link=$state<WorkspaceLink|undefined>();
  let previous:ActionSelection|null=null;
  const allowed=$derived(assistantScheduleIntents(user));
  const tools:readonly {intent:AssistantScheduleIntent;title:string;description:string}[]=[
    {intent:'match',title:'Νέος αγώνας',description:'Ομάδα, αντίπαλος, γήπεδο, ημέρα και ώρα.'},
    {intent:'training',title:'Νέα προπόνηση',description:'Ομάδα, διάρκεια, τίτλος και ώρα.'},
    {intent:'cancel',title:'Ακύρωση προπόνησης',description:'Επιλογή δημοσιευμένων προπονήσεων και λόγος ακύρωσης.'}
  ];
  function open(next:AssistantScheduleIntent){
    if(busy||intent!==null||!allowed.includes(next))return;
    appliedPrompt=prompt.trim();intent=next;notice='';link=undefined;
  }
  function finish(message:string,changed:boolean,next?:WorkspaceLink){
    intent=null;busy=false;notice=message;link=next;
    if(changed)onChange();
  }
  function close(){if(!busy){intent=null;appliedPrompt='';}}
  function denied(){intent=null;busy=false;notice='Η πρόσβαση ή η ομάδα άλλαξε.';link=undefined;void auth.bootstrap();}
  $effect(()=>{
    const next=selection;
    if(next===previous)return;
    previous=next;
    if(next?.goal!=='club_match')return;
    if(intent!==null||busy){notice='Ολοκλήρωσε πρώτα την ανοιχτή εργασία προγράμματος.';return;}
    if(allowed.includes('match')){appliedPrompt='';intent='match';notice='';link=undefined;}
  });
</script>
<section class="admin-panel scheduling" aria-labelledby="zev-schedule-title" data-testid="zev-schedule-panel">
  <header><p class="eyebrow">ZEV CLUB OPERATIONS</p><h2 id="zev-schedule-title">Αγώνες & προπονήσεις</h2>
    <p>Ο ZEV χρησιμοποιεί το υπάρχον πρόγραμμα και τους καταλόγους του συλλόγου. Οι νέοι αγώνες και προπονήσεις αποθηκεύονται ως ιδιωτικά προσχέδια.</p></header>
  {#if notice}<p role="status">{notice}</p>{/if}
  {#if link}<a href={link.href}>{link.name}</a>{/if}
  {#if intent}
    <AdminAssistantSchedule {user} {intent} prompt={appliedPrompt}
      onDone={finish} onDismiss={close} onDenied={denied} onBusyChange={value=>busy=value}/>
  {:else}
    <label>Περιγραφή (προαιρετική)
      <textarea rows="3" maxlength="500" bind:value={prompt} placeholder="Π.χ. Φιλικός αγώνας U10 στις 2027-01-09, 10:00"></textarea>
    </label>
    <p>Συμπληρώνει μόνο ημερομηνίες, ώρες και ακριβείς αντιστοιχίσεις από τα δικά σου λόγια. Επιβεβαιώνεις την ομάδα και τα στοιχεία πριν από κάθε αλλαγή.</p>
    <div class="tools">
      {#each tools.filter(t=>allowed.includes(t.intent)) as tool (tool.intent)}
        <button class="admin-secondary" type="button" onclick={()=>open(tool.intent)}>
          <strong>{tool.title}</strong><small>{tool.description}</small>
        </button>
      {/each}
    </div>
  {/if}
  <p>Η δημοσίευση προσχεδίου και οι ειδοποιήσεις παραμένουν ξεχωριστές. Αν μια απάντηση χαθεί, έλεγξε το πραγματικό πρόγραμμα πριν από επανάληψη.</p>
</section>
<style>
  .scheduling,header,label{display:grid;gap:10px;min-width:0}
  .eyebrow{font-size:.7rem;letter-spacing:.13em;color:var(--admin-gold);font-weight:650}
  h2,p{margin:0}h2{font:650 1.15rem/1.35 var(--admin-type)}p,small{font-size:.875rem;line-height:1.55;color:var(--admin-muted)}
  label{font-size:.85rem;font-weight:600}textarea{width:100%;resize:vertical;min-height:70px}
  .tools{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:10px}
  .tools button{display:grid;gap:5px;text-align:start;white-space:normal;min-height:80px;padding:12px}
  @media(max-width:680px){.tools{grid-template-columns:minmax(0,1fr)}}
</style>
