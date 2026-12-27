<script lang="ts">
  import {onMount} from 'svelte';
  import {createApiClient} from '../api/client';
  import type {components} from '../api/schema';
  import {publicationChanged} from '../public/publication-updates';

  type Approval=components['schemas']['FirstTeamDescriptionState'];
  let {actorId,teamId,revision,description,dirty,saving,onExpired,onRevoked,
    publishing=$bindable(false),activeApproval=$bindable(false)}:{
    actorId:string;teamId:string;revision:number;description:string;dirty:boolean;saving:boolean;
    onExpired:()=>void;onRevoked:()=>void;publishing?:boolean;activeApproval?:boolean
  }=$props();

  let record=$state<Approval|null>(null);
  let pending=$state(false),problem=$state(''),notice=$state('');
  const endpoint='/api/admin/football/first-team-profiles/{teamId}/publication';
  const heading=$props.id();
  let active:AbortController|undefined;
  const valid=(data:Approval|undefined):data is Approval=>!!data&&data.team_id===teamId&&data.organization_id==='lefteria_fc'&&
    data.profile_revision===revision&&typeof data.approval_revision==='number'&&Number.isSafeInteger(data.approval_revision)&&
    data.approval_revision>=0&&typeof data.mapped==='boolean'&&typeof data.approved==='boolean'&&typeof data.visible==='boolean'&&
    (!data.mapped||!!data.public_name&&!!data.public_slug&&typeof data.public_name==='string'&&typeof data.public_slug==='string')&&
    (!data.visible||data.approved&&data.mapped&&data.public_description===description)&&
    (data.public_description===null||typeof data.public_description==='string');

  async function request(publish?:boolean){
    const previous=record,actor=actorId,id=teamId,version=revision;
    if(pending||saving||publishing)return;
    if(publish!==undefined){
      if(!previous||dirty||(publish?(!previous.mapped||!description.trim()||previous.visible):!previous.approved))return;
      if(!window.confirm(publish?'Να δημοσιευτεί η αποθηκευμένη περιγραφή για «'+previous.public_name+'» στην ιστοσελίδα και την εφαρμογή;':
        'Να αποσυρθεί η έγκριση της περιγραφής και να εμφανίζεται η αρχική δημόσια περιγραφή;'))return;
    }
    const controller=new AbortController();
    active=controller;
    const current=()=>active===controller&&!controller.signal.aborted&&teamId===id&&revision===version&&actorId===actor;
    pending=true;publishing=publish!==undefined;problem='';notice='';
    const api=createApiClient({baseUrl:window.location.origin});
    const options={params:{path:{teamId:id},query:{organization_id:'lefteria_fc'}},
      credentials:'same-origin' as const,signal:controller.signal};
    try{
      const result=publish===undefined||!previous?await api.GET(endpoint,options):
        await api.PUT(endpoint,{...options,headers:{'X-Lefteria-Admin':'1'},body:{
          expected_revision:version,expected_approval:previous.approval_revision,publish,
          public_slug:publish?previous.public_slug:null,public_name:publish?previous.public_name:null
        }});
      if(!current())return;
      if(result.response.status===401){onExpired();return;}
      if(result.response.status===403){onRevoked();return;}
      if(result.response.status===409||result.data&&result.data.profile_revision!==version){
        record=null;problem='Η έκδοση ή ο προορισμός άλλαξε. Επαναφόρτωσε το προφίλ πριν συνεχίσεις.';return;
      }
      const next=result.data;
      if(!result.response.ok||!valid(next)||publish!==undefined&&
        (!previous||next.approval_revision!==Number(previous.approval_revision)+1||next.approved!==publish||next.visible!==publish))
        throw Error();
      record=next;activeApproval=next.visible;
      if(publish!==undefined){
        publicationChanged();
        notice=publish?'Η περιγραφή δημοσιεύτηκε.':'Η έγκριση αποσύρθηκε.';
      }
    }catch{
      if(current()){record=null;problem='Δεν επιβεβαιώθηκε η κατάσταση δημοσίευσης. Έλεγξε ξανά πριν συνεχίσεις.';}
    }finally{
      if(current()){pending=false;publishing=false;active=undefined;}
    }
  }

  onMount(()=>{
    void request();
    return ()=>{active?.abort();publishing=false;activeApproval=false;};
  });
</script>

<section class="publication" aria-labelledby={heading} aria-busy={pending}>
  <h4 id={heading}>Δημόσια περιγραφή ομάδας</h4>
  {#if problem}
    <p role="alert">{problem}</p>
    <button class="admin-secondary" type="button" disabled={pending||saving} onclick={()=>void request()}>Έλεγχος κατάστασης</button>
  {:else if record}
    {#if record.mapped}
      <strong>{record.public_name} · Ιστοσελίδα και εφαρμογή</strong>
      <p>Δημόσιο κείμενο</p>
      <blockquote>{record.public_description||'Δεν υπάρχει δημόσια περιγραφή.'}</blockquote>
      {#if !record.visible}
        <p>Προεπισκόπηση αποθηκευμένης περιγραφής · Έκδοση {revision}</p>
        <blockquote>{description||'Συμπλήρωσε περιγραφή και αποθήκευσε τα στοιχεία.'}</blockquote>
      {/if}
    {:else}
      <p>Δεν υπάρχει ενεργή αντιστοίχιση με δημόσια ομάδα. Η δημοσίευση δεν είναι διαθέσιμη.</p>
    {/if}
    <small>Μόνο η περιγραφή αυτής της έκδοσης μπορεί να δημοσιευτεί. Η δημόσια εικόνα και η αγωνιστική κατηγορία παραμένουν ίδιες.</small>
    {#if dirty}<p>Αποθήκευσε τις αλλαγές πριν επιλέξεις δημόσια έκδοση.</p>{/if}
    {#if record.approved&&!record.visible}<p>Η προηγούμενη έγκριση δεν είναι πλέον ενεργή.</p>{/if}
    <div class="actions">
      {#if record.mapped&&!record.visible}
        <button type="button" class="admin-primary" disabled={dirty||saving||pending||!description.trim()}
          onclick={()=>void request(true)}>Δημοσίευση αυτής της έκδοσης</button>
      {/if}
      {#if record.approved}
        <button type="button" class="admin-secondary" disabled={dirty||saving||pending}
          onclick={()=>void request(false)}>Απόσυρση έγκρισης</button>
      {/if}
    </div>
  {:else if pending}
    <p role="status">Φόρτωση δημόσιας περιγραφής…</p>
  {/if}
  {#if notice}<p role="status">{notice}</p>{/if}
</section>

<style>
  .publication{display:grid;gap:12px;border:1px solid var(--admin-line);border-radius:var(--admin-radius);padding:16px;min-width:0;overflow-wrap:anywhere}
  h4,p,blockquote{margin:0}
  blockquote{border-inline-start:3px solid var(--admin-gold);padding:12px 16px;background:var(--admin-rail)}
  small{color:var(--admin-muted);line-height:1.55}
  .actions{display:flex;flex-wrap:wrap;gap:10px}
  button{min-height:44px}
</style>
