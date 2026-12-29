<script lang="ts">
  import ImageResolutionHint from '../ui/ImageResolutionHint.svelte';
  import ImageFilePicker from '../ui/ImageFilePicker.svelte';
  import AdminStatTile from './AdminStatTile.svelte';
  import {browser} from '$app/env';
  import IconAction from '../public/IconAction.svelte';
  import RecordActions from '../public/RecordActions.svelte';
  import {untrack,onDestroy} from 'svelte';
  import {beforeNavigate} from '$app/navigation';
  import {profileEditState,mayLeaveProfile,profileRequestCurrent,confirmedProfileWrite,type ProfileEditState,type ProfileRequestScope} from './player360-edit-guard.ts';
  import AcademyGuardianProofReview from './AcademyGuardianProofReview.svelte';
  import AdminSportingPublicationReview from './AdminSportingPublicationReview.svelte';
  import ContextHint from '../ui/ContextHint.svelte';
  import {validVerifiedMatchStatistics,type VerifiedMatchStatistics} from '../mobile/matchday.ts';

  type RegistrationSource={
    id:string;applicant_first_name:string;applicant_last_name:string;applicant_birth_date:string;
    guardian_name:string;guardian_relationship:string;guardian_phone:string;guardian_email:string;
    submitted_at:string;approved_at:string;
  };
  function validRegistration(value:unknown):value is RegistrationSource{
    if(!value||typeof value!=='object'||Array.isArray(value))return false;
    const r=value as Record<string,unknown>;
    return typeof r.id==='string'&&/^[0-9a-f-]{36}$/i.test(r.id)&&
      typeof r.applicant_birth_date==='string'&&/^\d{4}-\d{2}-\d{2}$/.test(r.applicant_birth_date)&&
      Object.entries({applicant_first_name:100,applicant_last_name:100,guardian_name:200,
        guardian_relationship:80,guardian_phone:32,guardian_email:254,submitted_at:64,approved_at:64})
        .every(([key,max])=>typeof r[key]==='string'&&(r[key] as string).length<=max);
  }
  type CurrentContact={name:string;relationship:string;phone:string;email:string;revision:number;updated_at:string};
  function validContact(value:unknown):value is CurrentContact{
    if(!value||typeof value!=='object'||Array.isArray(value))return false;
    const c=value as Record<string,unknown>;
    return Number.isInteger(c.revision)&&(c.revision as number)>=1&&
      Object.entries({name:200,relationship:80,phone:32,email:254,updated_at:64})
        .every(([key,max])=>typeof c[key]==='string'&&(c[key] as string).length>0&&(c[key] as string).length<=max);
  }
  type Profile={
    organization_id:'lefteria_fc_academy';player_id:string;official_name:string;
    official_number:number|null;official_position:string|null;
    biography:string;preferred_position:string;preferred_number:number|null;
    has_portrait:boolean;revision:number;updated_at:string|null;
    registration_number?:string|null;nationality?:string|null;birth_date?:string|null;birth_date_override?:string|null;
    preferred_foot?:'Right'|'Left'|'Both'|null;height_cm?:number|null;weight_kg?:number|null;
    registration?:RegistrationSource|null;
    current_contact?:CurrentContact|null;
    verified_match_statistics?:VerifiedMatchStatistics;
  };

  let {playerId,playerName,actorId,allowWrite=false,allowGuardianReview=false,section='all',onNameChanged=()=>{},onEditState=()=>{},manageNavigationGuard=true,onExpired,onRevoked}:{
    playerId:string;playerName:string;actorId:string;allowWrite?:boolean;allowGuardianReview?:boolean;
    section?:'all'|'profile'|'guardians'|'registration';
    onNameChanged?:(name:string)=>void;onEditState?:(state:ProfileEditState)=>void;manageNavigationGuard?:boolean;onExpired:()=>void;onRevoked:()=>void;
  }=$props();
  let profile=$state<Profile|null>(null);
  let biography=$state('');
  let preferredPosition=$state('');
  let preferredNumber=$state('');
  let registrationNumber=$state(''),nationality=$state(''),birthDate=$state(''),preferredFoot=$state('');
  let heightCm=$state<number|undefined>(undefined),weightKg=$state<number|undefined>(undefined);
  const effectiveBirth=(p:Profile)=>p.birth_date??p.registration?.applicant_birth_date??'';
  const today=new Intl.DateTimeFormat('sv-SE',{timeZone:'Asia/Nicosia',year:'numeric',month:'2-digit',day:'2-digit'}).format(new Date());
  const age=$derived(/^\d{4}-\d{2}-\d{2}$/.test(birthDate)&&birthDate<=today ? Number(today.slice(0,4))-Number(birthDate.slice(0,4))-(today.slice(5)<birthDate.slice(5)?1:0):null);
  let selectedFile=$state<File|null>(null);
  let loading=$state(false),saving=$state(false),uploading=$state(false);
  let notice=$state(''),error=$state(''),revision=$state(0);
  let photoLoaded=$state(false);
  let showGuardianReview=$state(false);
  let editingContact=$state(false),savingContact=$state(false),contactConfirmation=$state('');
  let editingName=$state(false),savingName=$state(false),newName=$state('');
  let editingOfficialSporting=$state(false),savingOfficialSporting=$state(false);
  let officialPosition=$state(''),officialNumber=$state('');
  const positionLabels:Record<string,string>={Goalkeeper:'Τερματοφύλακας',Defender:'Αμυντικός',Midfielder:'Μέσος',Forward:'Επιθετικός'};
  const officialEditBusy=$derived(editingOfficialSporting||savingOfficialSporting);
  const officialSportingValid=$derived(Object.hasOwn(positionLabels,officialPosition)&&
    /^[1-9][0-9]?$/.test(officialNumber));
  const sportingDirty=$derived(!!profile&&(biography!==profile.biography||preferredPosition!==profile.preferred_position||preferredNumber!==(profile.preferred_number?.toString()??'')||registrationNumber!==(profile.registration_number??'')||nationality!==(profile.nationality??'')||birthDate!==effectiveBirth(profile)||preferredFoot!==(profile.preferred_foot??'')||(heightCm??null)!==(profile.height_cm??null)||(weightKg??null)!==(profile.weight_kg??null)));
  let contactName=$state(''),contactRelationship=$state(''),contactPhone=$state(''),contactEmail=$state('');
  const currentContact=$derived(profile?.current_contact??(profile?.registration?{
    name:profile.registration.guardian_name,relationship:profile.registration.guardian_relationship,
    phone:profile.registration.guardian_phone,email:profile.registration.guardian_email,revision:0,updated_at:''
  }:null));
  const contactValid=$derived(contactName.trim().length>0&&contactName.trim().length<=200&&
    contactRelationship.trim().length>0&&contactRelationship.trim().length<=80&&
    /^\+?[0-9 ()-]{7,32}$/.test(contactPhone.trim())&&
    /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(contactEmail.trim())&&contactEmail.trim().length<=254);
  const contactDraft=$derived({name:contactName.trim(),relationship:contactRelationship.trim(),phone:contactPhone.trim(),email:contactEmail.trim()});
  const contactFields=['name','relationship','phone','email'] as const;
  const contactLabels={name:'Ονοματεπώνυμο',relationship:'Σχέση',phone:'Τηλέφωνο',email:'Email'};
  const contactChanges=$derived(contactFields.filter(field=>contactDraft[field]!==(currentContact?.[field]??'')));
  const contactReviewKey=$derived(JSON.stringify([playerId,actorId,profile?.current_contact?.revision??0,contactDraft]));
  const contactConfirmed=$derived(contactConfirmation!==''&&contactConfirmation===contactReviewKey);
  const editState=$derived(profileEditState(allowWrite,!!profile&&(sportingDirty||editingName||editingContact||editingOfficialSporting||selectedFile!==null),saving||uploading||savingName||savingContact||savingOfficialSporting));
  $effect(()=>{const state=editState;untrack(()=>onEditState(state));});
  function confirmDiscard(){return window.confirm('Να απορριφθούν οι μη αποθηκευμένες αλλαγές του παίκτη;');}
  beforeNavigate(navigation=>{if(!manageNavigationGuard||!browser||navigation.willUnload||navigation.to?.url.pathname==='/admin/login')return;if(!mayLeaveProfile(editState,confirmDiscard))navigation.cancel();});
  function handleUnload(event:BeforeUnloadEvent){if(manageNavigationGuard&&editState!=='clean'){event.preventDefault();event.returnValue='';}}
  function cancelContact(){if(!savingContact){editingContact=false;contactConfirmation='';}}
  const base=$derived('/api/admin/football/players/'+encodeURIComponent(playerId)+
    '/private-profile');
  const url=$derived(base+'?organization_id=lefteria_fc_academy');
  const photoUrl=$derived(base+'/photo?organization_id=lefteria_fc_academy&revision='+
    (profile?.revision??0));
  $effect(()=>{if(!allowWrite)selectedFile=null;});
  const photoBusy=$derived(officialEditBusy||saving||uploading||editingName||editingContact||sportingDirty||savingName||savingContact||loading);
  const canUpload=$derived(allowWrite&&selectedFile!==null&&
    selectedFile.size>0&&selectedFile.size<=5*1024*1024);

  function valid(value:unknown,id:string):value is Profile {
    if(!value||typeof value!=='object'||Array.isArray(value))return false;
    const p=value as Record<string,unknown>;
    return p.organization_id==='lefteria_fc_academy'&&p.player_id===id&&
      typeof p.official_name==='string'&&p.official_name.length<=240&&
      (p.official_number===null||Number.isInteger(p.official_number))&&
      (p.official_position===null||typeof p.official_position==='string')&&
      typeof p.biography==='string'&&p.biography.length<=1000&&
      typeof p.preferred_position==='string'&&p.preferred_position.length<=80&&
      (p.preferred_number===null||(Number.isInteger(p.preferred_number)&&
        (p.preferred_number as number)>=1&&(p.preferred_number as number)<=99))&&
      typeof p.has_portrait==='boolean'&&Number.isInteger(p.revision)&&
      (p.revision as number)>=0&&
      (p.updated_at===null||typeof p.updated_at==='string')&&
      ['registration_number','nationality'].every(key=>p[key]==null||(typeof p[key]==='string'&&(p[key] as string).length<=80))&&
      ['birth_date','birth_date_override'].every(key=>p[key]==null||(typeof p[key]==='string'&&/^\d{4}-\d{2}-\d{2}$/.test(p[key] as string)))&&
      (p.preferred_foot==null||['Right','Left','Both'].includes(String(p.preferred_foot)))&&
      (p.height_cm==null||(typeof p.height_cm==='number'&&Number.isInteger(p.height_cm)&&p.height_cm>=30&&p.height_cm<=250))&&
      (p.weight_kg==null||(typeof p.weight_kg==='number'&&Number.isFinite(p.weight_kg)&&p.weight_kg>=2&&p.weight_kg<=300))&&
      (p.registration===undefined||p.registration===null||validRegistration(p.registration))&&
      (p.current_contact===undefined||p.current_contact===null||validContact(p.current_contact))&&
      (p.verified_match_statistics===undefined||validVerifiedMatchStatistics(p.verified_match_statistics));
  }

  let disposed=false;
  onDestroy(()=>{disposed=true;});
  const scope=():ProfileRequestScope=>({player:playerId,actor:actorId,section});
  const current=(expected:ProfileRequestScope,signal?:AbortSignal|null)=>profileRequestCurrent(expected,scope(),disposed,signal?.aborted===true);
  async function request(target:string,options?:RequestInit):Promise<Response> {
    const expected=scope();
    const response=await fetch(target,{
      credentials:'same-origin',cache:'no-store',...options
    });
    if(!current(expected,options?.signal))throw new Error('Η ενέργεια δεν είναι πλέον ενεργή.');
    if(response.status===401){profile=null;selectedFile=null;onExpired();throw new Error('Η σύνδεση έληξε.');}
    if(response.status===403){profile=null;selectedFile=null;onRevoked();throw new Error('Η πρόσβαση στο προφίλ άλλαξε.');}
    if(!response.ok)throw new Error(response.status===409
      ?'Το προφίλ άλλαξε από άλλον διαχειριστή. Ανανεώστε πριν αποθηκεύσετε.'
      :'Δεν ολοκληρώθηκε η ενέργεια στο ιδιωτικό προφίλ.');
    return response;
  }

  $effect(()=>{
    const id=playerId,actor=actorId,refresh=revision,activeSection=section,expectedScope=scope();
    void refresh;void activeSection;
    profile=null;selectedFile=null;loading=false;saving=false;uploading=false;savingContact=false;savingName=false;savingOfficialSporting=false;error='';photoLoaded=false;showGuardianReview=false;editingContact=false;contactConfirmation='';editingName=false;editingOfficialSporting=false;
    if(!browser||!id||!actor)return;
    const abort=new AbortController();
    loading=true;
    untrack(()=>void(async()=>{
      try{
        const response=await request(url,{signal:abort.signal});
        const data:unknown=await response.json();
        if(!valid(data,id))throw new Error('Το προφίλ δεν επαληθεύτηκε.');
        if(!current(expectedScope,abort.signal))return;
        profile=data;biography=data.biography;preferredPosition=data.preferred_position;
        preferredNumber=data.preferred_number?.toString()??'';
        registrationNumber=data.registration_number??'';nationality=data.nationality??'';
        birthDate=effectiveBirth(data);preferredFoot=data.preferred_foot??'';
        heightCm=data.height_cm??undefined;weightKg=data.weight_kg??undefined;
      }catch(e){if(current(expectedScope,abort.signal))error=e instanceof Error?e.message:'Το προφίλ δεν είναι διαθέσιμο.';}
      finally{if(current(expectedScope,abort.signal))loading=false;}
    })());
    return()=>abort.abort();
  });

  function editOfficialSporting(){
    if(!profile||!allowWrite||loading||saving||uploading||editingName||savingName||
      editingContact||savingContact||sportingDirty||officialEditBusy)return;
    officialPosition=profile.official_position??'';
    officialNumber=profile.official_number?.toString()??'';
    editingOfficialSporting=true;error='';notice='';
  }

  async function saveOfficialSporting(){
    if(!profile||!allowWrite||!editingOfficialSporting||savingOfficialSporting||
      loading||saving||uploading||editingName||savingName||editingContact||savingContact||
      sportingDirty||!officialSportingValid)return;
    const id=playerId,expectedScope=scope(),position=officialPosition,number=Number(officialNumber);
    if(position===profile.official_position&&number===profile.official_number)return;
    const expectedPosition=profile.official_position,expectedNumber=profile.official_number;
    savingOfficialSporting=true;error='';notice='';
    try{
      const response=await request(url,{method:'PUT',headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({sportingCorrection:{expectedPosition,expectedNumber,position,number}})});
      const value:unknown=await response.json();
      if(!value||typeof value!=='object'||Array.isArray(value))throw Error('Η αλλαγή δεν επιβεβαιώθηκε.');
      const result=value as Record<string,unknown>;
      if(result.organization_id!=='lefteria_fc_academy'||result.player_id!==id||
        result.official_position!==position||result.official_number!==number||result.updated!==true)
        throw Error('Η αλλαγή δεν επιβεβαιώθηκε.');
      if(!current(expectedScope)||!allowWrite)return;
      editingOfficialSporting=false;notice='Τα επίσημα αθλητικά στοιχεία ενημερώθηκαν.';revision++;
    }catch(e){if(current(expectedScope))error=e instanceof Error?e.message:'Η αλλαγή απέτυχε.';}
    finally{if(current(expectedScope))savingOfficialSporting=false;}
  }

  async function correctName(){
    if(officialEditBusy||!profile||!allowWrite||!editingName||savingName||savingContact||saving||uploading||loading||sportingDirty)return;
    const expected=profile.official_name,name=newName.trim(),id=playerId,expectedScope=scope();
    if(!name||name.length>200||/[\x00-\x1f\x7f]/.test(name)||name===expected)return;
    savingName=true;error='';notice='';
    try{
      const response=await request(url,{method:'PUT',headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({nameCorrection:{expectedName:expected,name}})});
      const value:unknown=await response.json();
      if(!value||typeof value!=='object'||Array.isArray(value))throw Error('Η αλλαγή δεν επιβεβαιώθηκε.');
      const result=value as Record<string,unknown>;
      if(result.organization_id!=='lefteria_fc_academy'||result.player_id!==id||result.official_name!==name||result.updated!==true)
        throw Error('Η αλλαγή δεν επιβεβαιώθηκε.');
      if(!current(expectedScope)||!allowWrite)return;
      editingName=false;notice='Το όνομα ενημερώθηκε.';onNameChanged(name);revision++;
    }catch(e){if(current(expectedScope))error=e instanceof Error?e.message:'Η αλλαγή απέτυχε.';}
    finally{if(current(expectedScope))savingName=false;}
  }

  function editContact(){
    if(officialEditBusy||!profile||!allowWrite||saving||uploading||savingContact||savingName||editingName||sportingDirty||loading)return;
    contactName=currentContact?.name??'';contactRelationship=currentContact?.relationship??'';
    contactPhone=currentContact?.phone??'';contactEmail=currentContact?.email??'';
    editingContact=true;contactConfirmation='';showGuardianReview=false;error='';notice='';
  }
  async function saveContact(){
    if(officialEditBusy||!profile||!allowWrite||!editingContact||!contactValid||!contactChanges.length||
      !contactConfirmed||savingContact||saving||uploading||loading||savingName||editingName||sportingDirty)return;
    const id=playerId,expectedScope=scope(),expected=profile.current_contact?.revision??0;
    const submitted={...contactDraft};
    savingContact=true;error='';notice='';
    try{
      const response=await request(url,{
        method:'PUT',headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({expectedRevision:expected,contact:submitted})
      });
      const value:unknown=await response.json();
      if(!value||typeof value!=='object'||Array.isArray(value))throw Error('Η αποθήκευση δεν επιβεβαιώθηκε.');
      const result=value as Record<string,unknown>;
      if(result.organization_id!=='lefteria_fc_academy'||result.player_id!==id||
        result.revision!==expected+1||result.updated!==true)throw Error('Η αποθήκευση δεν επιβεβαιώθηκε.');
      if(!current(expectedScope)||!allowWrite)return;
      editingContact=false;contactConfirmation='';notice='Τα στοιχεία επικοινωνίας αποθηκεύτηκαν. Η πρόσβαση κηδεμόνα δεν άλλαξε.';revision++;
    }catch(e){if(current(expectedScope)){contactConfirmation='';error=e instanceof Error?e.message:'Η αποθήκευση απέτυχε.';}}
    finally{if(current(expectedScope))savingContact=false;}
  }

  async function save(){
    if(!profile||!allowWrite||saving||uploading||savingContact||editingContact||savingName||editingName||loading)return;
    const bio=biography.trim(),position=preferredPosition.trim();
    const number=preferredNumber.trim()?Number(preferredNumber):null;
    if(bio.length>1000||position.length>80||bio.includes('\r')||
      (number!==null&&(!Number.isInteger(number)||number<1||number>99))){
      error='Ελέγξτε το κείμενο, τη θέση και τον αριθμό 1–99.';return;
    }
    if(registrationNumber.trim().length>80||nationality.trim().length>80||/[\x00-\x1f\x7f]/.test(registrationNumber+nationality)||
      (birthDate!==''&&(!/^\d{4}-\d{2}-\d{2}$/.test(birthDate)||birthDate<'1900-01-01'||birthDate>today))||
      (preferredFoot!==''&&!['Right','Left','Both'].includes(preferredFoot))||
      (heightCm!==undefined&&(!Number.isInteger(heightCm)||heightCm<30||heightCm>250))||
      (weightKg!==undefined&&(!Number.isFinite(weightKg)||weightKg<2||weightKg>300||Math.abs(weightKg*10-Math.round(weightKg*10))>1e-8))){error='Ελέγξτε τα στοιχεία αθλητή.';return;}
    const expectedScope=scope(),expectedRevision=profile.revision;
    saving=true;error='';notice='';
    try{
      const response=await request(url,{
        method:'PUT',headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({expectedRevision:profile.revision,biography:bio,
          preferredPosition:position,preferredNumber:number,details:{registrationNumber:registrationNumber.trim()||null,nationality:nationality.trim()||null,
            birthDateOverride:birthDate===effectiveBirth(profile)?profile.birth_date_override??null:birthDate||null,
            preferredFoot:preferredFoot||null,heightCm:heightCm??null,weightKg:weightKg??null}})
      });
      const json:unknown=await response.json();
      if(!current(expectedScope)||!allowWrite)return;
      if(!confirmedProfileWrite(json,expectedScope.player,expectedRevision))
        throw new Error('Η αποθήκευση δεν επιβεβαιώθηκε.');
      notice='Το ιδιωτικό προφίλ αποθηκεύτηκε.';
      revision++;
    }catch(e){if(current(expectedScope))error=e instanceof Error?e.message:'Η αποθήκευση απέτυχε.';}
    finally{if(current(expectedScope))saving=false;}
  }

  function choosePortrait(file:File){
    if(!allowWrite||photoBusy||selectedFile||!profile)return;
    selectedFile=file;
    void changePortrait();
  }
  async function changePortrait(remove=false){
    if(!allowWrite||photoBusy||!profile||(remove?!!selectedFile||!profile.has_portrait:!canUpload))return;
    if(remove&&!window.confirm('Να αφαιρεθεί η ιδιωτική φωτογραφία αυτού του παιδιού;'))return;
    const expectedScope=scope();
    uploading=true;error='';notice='';
    try{
      let options:RequestInit;
      if(remove)options={method:'DELETE',headers:{'X-Lefteria-Admin':'1','Content-Type':'application/json'},body:JSON.stringify({})};
      else {
        const body=new FormData();
        body.append('file',selectedFile!);
        options={method:'POST',headers:{'X-Lefteria-Admin':'1'},body};
      }
      const response=await request(base+'/photo?organization_id=lefteria_fc_academy',options);
      if(!current(expectedScope)||!allowWrite)return;
      if(response.status!==204)throw Error('Η αλλαγή φωτογραφίας δεν επιβεβαιώθηκε.');
      selectedFile=null;
      notice=remove?'Η φωτογραφία αφαιρέθηκε.':'Η ιδιωτική φωτογραφία αποθηκεύτηκε χωρίς EXIF.';
      revision++;
    }catch(e){if(current(expectedScope))error=e instanceof Error?e.message:'Η εικόνα δεν αποθηκεύτηκε.';}
    finally{if(current(expectedScope))uploading=false;}
  }
</script>
<svelte:window onbeforeunload={handleUnload}/>

<section class="admin-player-private-profile admin-panel"
  data-testid="admin-player-private-profile" aria-label={'Ιδιωτικό προφίλ '+playerName}>
  <header class="admin-player-private-head">
    <div>
      <p class="admin-eyebrow">ΑΚΑΔΗΜΙΑ · ΙΔΙΩΤΙΚΟ ΠΡΟΦΙΛ ΑΘΛΗΤΗ</p>
      <h3>{section==='guardians'?'Γονείς & κηδεμόνες':section==='registration'?'Αρχική εγγραφή':playerName}</h3>
      <p class="admin-muted">Ιδιωτικός φάκελος <ContextHint label="Ορατότητα" text="Ορατός μόνο σε εξουσιοδοτημένο προσωπικό. Δεν δημοσιεύει φωτογραφία, βιογραφικό ή προσωπικά στοιχεία στο κοινό."/></p>
    </div>
    <button type="button" class="admin-secondary" disabled={loading||saving||uploading||savingName||savingContact||savingOfficialSporting}
      onclick={()=>{if((sportingDirty||editingName||editingContact||editingOfficialSporting)&&!window.confirm("Να απορριφθούν οι μη αποθηκευμένες αλλαγές;"))return;revision++;}}>Ανανέωση προφίλ</button>
  </header>
  {#if loading}
    <p role="status">Επαλήθευση δικαιωμάτων και φόρτωση στοιχείων…</p>
  {:else if error && !profile}
    <p role="alert">{error}</p>
  {:else if profile}
    {#if section==='all'||section==='profile'}
    {#if profile.verified_match_statistics}
      {@const totals=profile.verified_match_statistics}
      <section class="registration-source-card" data-testid="admin-player-verified-statistics" aria-label="Επιβεβαιωμένα στατιστικά αγώνων">
        <div class="admin-with-hint"><h3>Επιβεβαιωμένα στατιστικά αγώνων</h3><ContextHint label="Πηγή στατιστικών" text="Επαληθευμένες καταχωρίσεις της Λευτεριάς FC. Τα παλαιότερα εισαγόμενα σύνολα δεν προστίθενται αυτόματα."/></div>
        {#if totals.verified_matches>0}
          <div class="verified-match-totals admin-stat-grid">
            <AdminStatTile icon="calendar" label="Συμμετοχές" value={totals.appearances}/>
            <AdminStatTile icon="clock" label="Λεπτά" value={totals.minutes_played}/>
            <AdminStatTile icon="target" label="Γκολ" value={totals.goals}/>
            <AdminStatTile icon="users" label="Ασίστ" value={totals.assists}/>
          </div>
          <p class="admin-muted">{totals.verified_matches} εγκεκριμένες καταχωρίσεις · {totals.first_match_date} – {totals.last_match_date}</p>
        {:else}<p class="admin-muted">Δεν υπάρχουν ακόμη εγκεκριμένα στατιστικά αγώνων.</p>{/if}
      </section>
    {/if}
    <div class="admin-private-profile-grid">
      <div class="admin-player-portrait-editor">
        <div class="admin-player-private-portrait" aria-label="Φωτογραφία αθλητή">
          {#if !photoLoaded}<span aria-hidden="true">{profile.official_name.slice(0,1)}</span>{/if}
          {#if profile.has_portrait}
            {#key photoUrl}
              <img alt={'Ιδιωτική φωτογραφία '+profile.official_name}
                src={photoUrl} hidden={!photoLoaded}
                onload={()=>photoLoaded=true} onerror={()=>photoLoaded=false}/>
            {/key}
          {/if}
        </div>
        {#if allowWrite}
          {#key selectedFile}
          <ImageFilePicker kind="portrait" label="Ανέβασμα ιδιωτικής φωτογραφίας"
            acceptedTypes={['image/jpeg','image/png','image/gif','image/webp']} maxBytes={5*1024*1024}
            disabled={photoBusy||!!selectedFile}
            uploadDetails="JPEG, PNG, GIF ή WebP · έως 5 MiB. Προτιμήστε κατακόρυφο πορτρέτο 800 × 1000 px. Η φωτογραφία παραμένει ιδιωτική και αφαιρούνται τα EXIF."
            onConfirm={choosePortrait}/>
          {/key}
          <div class="admin-muted">Η φωτογραφία είναι ορατή μόνο σε εξουσιοδοτημένο προσωπικό. <ContextHint label="Φωτογραφία" text="Το αρχείο απολυμαίνεται και αποθηκεύεται ιδιωτικά σε JPEG χωρίς μεταδεδομένα EXIF. Δεν δημιουργείται δημόσιο URL."/></div>
          {#if selectedFile}
            <p class="admin-muted" role="status">{selectedFile.name} · {(selectedFile.size/1024/1024).toFixed(2)} MiB</p>
          {/if}
          {#if selectedFile||profile.has_portrait}
          <RecordActions label={'Ενέργειες φωτογραφίας: '+playerName} context={JSON.stringify([actorId,'lefteria_fc_academy',playerId,allowWrite,profile.revision,profile.has_portrait])}>
            {#snippet primary()}
              {#if selectedFile&&!uploading}
                <button type="button" class="admin-secondary" disabled={officialEditBusy||uploading||saving||sportingDirty||editingName||editingContact||savingName||savingContact}
                  data-testid="admin-player-upload-private-photo" onclick={()=>void changePortrait()}>
                  Επανάληψη μεταφόρτωσης
                </button>
                <button type="button" class="admin-secondary" onclick={()=>{selectedFile=null;error='';}}>Ακύρωση επιλογής</button>
              {/if}
            {/snippet}
            {#snippet more()}
              {#if profile?.has_portrait&&allowWrite}
                <button type="button" data-danger disabled={photoBusy||!!selectedFile} onclick={()=>void changePortrait(true)}>Αφαίρεση φωτογραφίας</button>
              {/if}
            {/snippet}
          </RecordActions>
          {/if}
        {/if}
      </div>
      <div class="admin-player-private-fields">
        <div class="admin-player-official">
          <strong>Τρέχοντα επίσημα στοιχεία ρόστερ</strong>
          <span>{profile.official_name}</span>
          {#if allowWrite&&!editingName}
            <RecordActions label={'Ενέργειες ονόματος: '+playerName} context={JSON.stringify([actorId,'lefteria_fc_academy',playerId,allowWrite,profile.revision])}>
              {#snippet primary()}
                <IconAction action="edit" label="Διόρθωση ονόματος" type="button" class="admin-secondary" disabled={officialEditBusy||saving||uploading||savingContact||editingContact||sportingDirty} onclick={()=>{newName=profile?.official_name??'';editingName=true;error='';notice='';}}/>
              {/snippet}
            </RecordActions>
          {/if}
          {#if allowWrite&&editingName}
            <form class="name-correction" onsubmit={event=>{event.preventDefault();void correctName();}}>
              <label>Τρέχον επίσημο όνομα <input bind:value={newName} maxlength="200" required disabled={savingName}/></label>
              <p class="admin-muted">Η αλλαγή αφορά το τρέχον ρόστερ. Η αρχική υπογεγραμμένη αίτηση διατηρείται.</p>
              <div class="contact-actions">
                <button type="submit" class="admin-primary" disabled={savingName||!newName.trim()||newName.trim()===profile.official_name}>Αποθήκευση ονόματος</button>
                <button type="button" class="admin-secondary" disabled={savingName} onclick={()=>editingName=false}>Ακύρωση</button>
              </div>
            </form>
          {/if}
          <span>Αριθμός: {profile.official_number??'—'} · Θέση: {positionLabels[profile.official_position??'']??profile.official_position??'—'}</span>
          {#if allowWrite&&!editingOfficialSporting}
            <RecordActions label={'Ενέργειες αγωνιστικών στοιχείων: '+playerName} context={JSON.stringify([actorId,'lefteria_fc_academy',playerId,allowWrite,profile.revision])}>
              {#snippet primary()}
                <IconAction action="edit" label="Επεξεργασία θέσης & αριθμού" type="button" class="admin-secondary" disabled={saving||uploading||editingName||savingName||editingContact||savingContact||sportingDirty||savingOfficialSporting} onclick={editOfficialSporting}/>
              {/snippet}
            </RecordActions>
          {/if}
          {#if allowWrite&&editingOfficialSporting}
            <form class="name-correction" data-testid="admin-player-official-sporting-form" onsubmit={event=>{event.preventDefault();void saveOfficialSporting();}}>
              <label>Επίσημη θέση
                <select bind:value={officialPosition} required disabled={savingOfficialSporting}>
                  <option value="">Επιλέξτε θέση</option>
                  {#each Object.entries(positionLabels) as [value,label]}<option {value}>{label}</option>{/each}
                </select>
              </label>
              <label>Αριθμός φανέλας
                <input bind:value={officialNumber} inputmode="numeric" pattern="[1-9][0-9]?" maxlength="2" required disabled={savingOfficialSporting}/>
              </label>
              <p class="admin-muted">Αφορά την τρέχουσα αγωνιστική θέση και τον αριθμό 1–99, όχι την προτίμηση ή την αρχική αίτηση.</p>
              <div class="contact-actions">
                <button type="submit" class="admin-primary" disabled={savingOfficialSporting||!officialSportingValid||(officialPosition===profile.official_position&&Number(officialNumber)===profile.official_number)}>Αποθήκευση αγωνιστικών στοιχείων</button>
                <button type="button" class="admin-secondary" disabled={savingOfficialSporting} onclick={()=>editingOfficialSporting=false}>Ακύρωση</button>
              </div>
            </form>
          {/if}
          <small>Η αρχική εγγραφή διατηρείται χωριστά. Οι αλλαγές στο ρόστερ δεν μεταβάλλουν το υπογεγραμμένο έντυπο.</small>
        </div>
        <fieldset class="player-details-fields" disabled={officialEditBusy||!allowWrite||saving||uploading||editingName||editingContact||savingName||savingContact}>
          <legend>Στοιχεία αθλητή</legend>
          <label>Αριθμός μητρώου<input bind:value={registrationNumber} maxlength="80"/></label>
          <label>Εθνικότητα<input bind:value={nationality} maxlength="80"/></label>
          <div class="player-detail-field"><div class="player-detail-label"><label for="player-birth-date">Ημ. γέννησης</label><ContextHint label="Ημερομηνία γέννησης" text="Προέρχεται από την εγκεκριμένη εγγραφή όταν υπάρχει. Η διόρθωση δεν τροποποιεί το αρχικό υπογεγραμμένο έντυπο."/></div>
            <input id="player-birth-date" type="date" min="1900-01-01" max={today} bind:value={birthDate}/>
            {#if age!==null}<small>Ηλικία: {age} ετών</small>{/if}
          </div>
          <label>Πόδι<select bind:value={preferredFoot}><option value="">—</option><option value="Right">Δεξί</option><option value="Left">Αριστερό</option><option value="Both">Αμφίπλευρο</option></select></label>
          <label>Ύψος (cm)<input type="number" min="30" max="250" step="1" bind:value={heightCm}/></label>
          <label>Βάρος (kg)<input type="number" min="2" max="300" step="0.1" bind:value={weightKg}/></label>
        </fieldset>
        <label>Αθλητικό βιογραφικό
          <textarea bind:value={biography} maxlength="1000" rows="5"
            disabled={officialEditBusy||!allowWrite||saving||uploading||editingName||editingContact||savingName||savingContact}
            placeholder="Σύντομη παρουσίαση, δυνατά σημεία και στόχοι ανάπτυξης"></textarea>
        </label>
        <div class="admin-player-preferences">
          <label>Προτιμώμενη θέση
            <input bind:value={preferredPosition} maxlength="80"
              disabled={officialEditBusy||!allowWrite||saving||uploading||editingName||editingContact||savingName||savingContact} placeholder="Π.χ. Επιθετικός"/>
          </label>
          <label>Προτιμώμενος αριθμός
            <input bind:value={preferredNumber} inputmode="numeric"
              pattern="[0-9][0-9]?" maxlength="2"
              disabled={officialEditBusy||!allowWrite||saving||uploading||editingName||editingContact||savingName||savingContact} placeholder="1–99"/>
          </label>
        </div>
        {#if profile.updated_at}
          <small>Τελευταία ενημέρωση: {new Date(profile.updated_at).toLocaleString('el-CY')}</small>
        {/if}
        {#if allowWrite}
          <button type="button" class="admin-primary"
            data-testid="admin-player-save-private-profile"
            disabled={officialEditBusy||saving||uploading||loading||editingName||editingContact||savingName||savingContact} onclick={()=>void save()}>
            {saving?'Αποθήκευση…':'Αποθήκευση προφίλ'}
          </button>
        {/if}
      </div>
    </div>
    {/if}
    {#if sportingDirty}<p class="admin-muted" role="status">Αποθηκεύστε τις αθλητικές προτιμήσεις πριν αλλάξετε όνομα, φωτογραφία ή στοιχεία επικοινωνίας.</p>{/if}
    {#if section==='all'||section==='guardians'}
    <section class="registration-source-card" data-testid="admin-player-current-contact">
      <div class="contact-header">
        <h3>Τρέχοντα στοιχεία επικοινωνίας γονέα / κηδεμόνα</h3>
        {#if allowWrite&&!editingContact}
          <RecordActions label={'Ενέργειες επικοινωνίας κηδεμόνα: '+playerName} context={JSON.stringify([actorId,'lefteria_fc_academy',playerId,allowWrite,profile.revision,currentContact?.revision])}>
            {#snippet primary()}
              <IconAction action="edit" label="Επεξεργασία επικοινωνίας" type="button" class="admin-secondary" disabled={officialEditBusy||saving||uploading||savingContact||editingName||savingName||sportingDirty} onclick={editContact}/>
            {/snippet}
          </RecordActions>
        {/if}
      </div>
      <p class="admin-muted">Οι διορθώσεις αφορούν μόνο την επικοινωνία της Ακαδημίας. Δεν αλλάζουν την αρχική αίτηση, την ταυτοποίηση, την πρόσβαση στην εφαρμογή ή τα οικονομικά στοιχεία.</p>
      {#if editingContact&&allowWrite}
        <form class="contact-edit" onsubmit={event=>{event.preventDefault();void saveContact();}}>
          <label>Ονοματεπώνυμο <input bind:value={contactName} required maxlength="200" disabled={savingContact}/></label>
          <label>Σχέση <input bind:value={contactRelationship} required maxlength="80" disabled={savingContact}/></label>
          <label>Τηλέφωνο <input type="tel" bind:value={contactPhone} required maxlength="32" disabled={savingContact}/></label>
          <label>Email <input type="email" bind:value={contactEmail} required maxlength="254" disabled={savingContact}/></label>
          {#if contactChanges.length}
            <section class="contact-review" data-testid="admin-guardian-contact-review">
              <h4>Έλεγχος αλλαγών επικοινωνίας</h4>
              <dl>{#each contactChanges as field (field)}
                <div><dt>{contactLabels[field]}</dt><dd><span>Πριν: {currentContact?.[field]||'—'}</span><span>Μετά: {contactDraft[field]||'—'}</span></dd></div>
              {/each}</dl>
              <p class="admin-muted">Επιβεβαιώστε ότι τα νέα στοιχεία ανήκουν στον σωστό γονέα ή κηδεμόνα. Η διόρθωση δεν αλλάζει το συνδεδεμένο τηλέφωνο εισόδου ή τα δικαιώματα.</p>
              <label class="contact-confirm"><input type="checkbox" checked={contactConfirmed} disabled={!contactValid||savingContact}
                onchange={event=>contactConfirmation=event.currentTarget.checked?contactReviewKey:''}/> Επιβεβαιώνω τις παραπάνω αλλαγές.</label>
            </section>
          {/if}
          <div class="contact-actions">
            <button type="submit" class="admin-primary" disabled={!contactValid||!contactChanges.length||!contactConfirmed||savingContact}>{savingContact?'Αποθήκευση…':'Αποθήκευση επικοινωνίας'}</button>
            <button type="button" class="admin-secondary" disabled={savingContact} onclick={cancelContact}>Ακύρωση</button>
          </div>
        </form>
      {:else if currentContact}
        <dl>
          <div><dt>Ονοματεπώνυμο</dt><dd>{currentContact.name}</dd></div>
          <div><dt>Σχέση</dt><dd>{currentContact.relationship}</dd></div>
          <div><dt>Τηλέφωνο</dt><dd>{currentContact.phone}</dd></div>
          <div><dt>Email</dt><dd>{currentContact.email}</dd></div>
        </dl>
        <p class="admin-muted">{currentContact.revision>0?'Τελευταία ενημέρωση: '+new Date(currentContact.updated_at).toLocaleString('el-CY'):'Πηγή: αρχική εγκεκριμένη αίτηση'}</p>
      {:else}
        <p class="admin-muted">Δεν έχουν καταχωριστεί τρέχοντα στοιχεία επικοινωνίας.</p>
      {/if}
    </section>
    {/if}
    {#if (section==='all'||section==='guardians')&&allowGuardianReview}
      {#key JSON.stringify([actorId,playerId])}
        <AdminSportingPublicationReview {actorId} {playerId} {onExpired}/>
      {/key}
    {/if}
    {#if section==='all'||section==='registration'}
    <section class="registration-source-card" data-testid="admin-player-registration-source">
      <h3>Αρχική εγγραφή · αμετάβλητο ιστορικό</h3>
      {#if profile.registration}
        <p class="admin-muted">Αρχικά στοιχεία από την εγκεκριμένη αίτηση. Τα στοιχεία επικοινωνίας δεν αποτελούν από μόνα τους επαλήθευση πρόσβασης γονέα στην εφαρμογή.</p>
        <dl>
          <div><dt>Όνομα εγγραφής</dt><dd>{profile.registration.applicant_first_name} {profile.registration.applicant_last_name}</dd></div>
          <div><dt>Ημερομηνία γέννησης</dt><dd>{profile.registration.applicant_birth_date}</dd></div>
          <div><dt>Κηδεμόνας</dt><dd>{profile.registration.guardian_name}</dd></div>
          <div><dt>Σχέση</dt><dd>{profile.registration.guardian_relationship}</dd></div>
          <div><dt>Τηλέφωνο εγγραφής</dt><dd>{profile.registration.guardian_phone}</dd></div>
          <div><dt>Email εγγραφής</dt><dd>{profile.registration.guardian_email}</dd></div>
          <div><dt>Αριθμός αίτησης</dt><dd>{profile.registration.id}</dd></div>
          <div><dt>Ημερομηνία έγκρισης</dt><dd>{new Date(profile.registration.approved_at).toLocaleDateString('el-CY')}</dd></div>
        </dl>
        {#if allowGuardianReview}
          <RecordActions label={'Ενέργειες ελέγχου κηδεμόνα: '+playerName} context={JSON.stringify([actorId,'lefteria_fc_academy',playerId,profile.registration.id,allowGuardianReview])}>
            {#snippet more()}
              <button type="button" class="admin-secondary" disabled={editingContact||savingContact} aria-expanded={showGuardianReview} onclick={()=>showGuardianReview=!showGuardianReview}>{showGuardianReview?'Κλείσιμο ελέγχου':'Έλεγχος ταυτότητας κηδεμόνα'}</button>
            {/snippet}
          </RecordActions>
          {#if showGuardianReview}
            {#key actorId+':'+playerId+':'+profile.registration.id}
              <AcademyGuardianProofReview registrationId={profile.registration.id} guardianPhone={profile.registration.guardian_phone} expectedPlayerId={playerId}/>
            {/key}
          {/if}
        {/if}
      {:else}
        <p class="admin-muted">Δεν υπάρχει επαληθευμένη σύνδεση με εγκεκριμένη ηλεκτρονική αίτηση. Δεν δημιουργούνται υποθετικά στοιχεία γονέων.</p>
      {/if}
    </section>
    {/if}
    {#if error}<p role="alert">{error}</p>{/if}
    {#if notice}<p role="status">{notice}</p>{/if}
  {/if}
</section>

<style>
  .admin-player-private-profile{display:grid;gap:15px}
  .admin-player-private-head{display:flex;flex-wrap:wrap;align-items:start;
    justify-content:space-between;gap:12px}
  .admin-player-private-head h3{margin:4px 0}
  .admin-player-private-head .admin-muted,.admin-player-portrait-editor .admin-muted{position:relative}
  .admin-player-private-profile .admin-muted{font-size:12px;margin:0;line-height:1.5}
  .admin-private-profile-grid{display:grid;grid-template-columns:minmax(170px,220px) 1fr;
    gap:20px;align-items:start}
  .admin-player-portrait-editor{display:grid;gap:12px}
  .admin-player-private-portrait{height:156px;width:156px;border-radius:18px;
    display:grid;place-items:center;overflow:hidden;background:var(--admin-surface,var(--admin-soft));
    border:1px solid var(--admin-accent,var(--admin-accent-border))}
  .admin-player-private-portrait span{font-size:54px;font-weight:800;color:var(--admin-accent,var(--admin-accent))}
  .admin-player-private-portrait img{grid-area:1/1;width:100%;height:100%;object-fit:cover}
  .admin-player-private-portrait img[hidden]{display:none}
  .admin-player-portrait-editor label,.admin-player-private-fields label{display:grid;gap:7px;
    font-size:13px}
  .admin-player-portrait-editor input[type="file"]{width:100%;max-width:100%}
  .admin-player-private-fields{display:grid;gap:15px}
  .admin-player-private-fields textarea,.admin-player-private-fields input,.admin-player-private-fields select{width:100%;
    min-height:42px;background:var(--admin-surface,var(--admin-surface));color:inherit;
    border:1px solid var(--admin-border,var(--admin-line));border-radius:8px;padding:10px}
  .admin-player-official{display:grid;gap:6px;padding:12px;
    border:1px solid var(--admin-border,var(--admin-line));border-radius:10px}
  .admin-player-official small{font-size:11px;opacity:.8}
  .admin-player-preferences,.player-details-fields{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:12px}
  .player-details-fields{border:0;padding:0;margin:0;min-width:0}
  .player-details-fields legend{font-weight:750;margin:0 0 8px}
  .player-detail-field{position:relative;display:grid;gap:7px;min-width:0}
  .player-detail-label{display:flex;align-items:center;gap:6px}
  @media(max-width:650px){.player-details-fields{grid-template-columns:1fr}}
  .admin-player-private-fields button{justify-self:start;min-height:43px}
  @media(max-width:650px){.admin-private-profile-grid{grid-template-columns:1fr}
    .admin-player-preferences{grid-template-columns:1fr}}
  .registration-source-card{display:grid;gap:12px;border-top:1px solid var(--admin-line);padding-top:16px;min-width:0}
  .registration-source-card h3,.registration-source-card dl,.registration-source-card dd{margin:0}
  .registration-source-card dl{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,210px),1fr));gap:10px}
  .registration-source-card dl>div{padding:10px;border:1px solid var(--admin-line);border-radius:8px;overflow-wrap:anywhere;min-width:0}
  .registration-source-card dt{font-size:12px;color:var(--admin-muted)}
  .registration-source-card dd{font-weight:600}
  .contact-header,.contact-actions{display:flex;flex-wrap:wrap;align-items:center;gap:12px}
  .contact-header{justify-content:space-between}
  .contact-edit{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,210px),1fr));gap:12px;min-width:0}
  .contact-edit label{display:grid;gap:6px;min-width:0}
  .contact-edit input{width:100%;min-width:0}
  .contact-actions{grid-column:1/-1}
  .contact-review{grid-column:1/-1;display:grid;gap:8px;padding:12px;border:1px solid var(--admin-line);border-radius:8px;min-width:0}
  .contact-review h4{margin:0}
  .contact-review dd{display:grid;gap:4px;overflow-wrap:anywhere}
  .contact-edit .contact-confirm{display:flex;align-items:center;gap:8px;flex-wrap:wrap}
  .contact-edit .contact-confirm input{width:auto;min-width:16px}
  .name-correction{display:grid;gap:8px;min-width:0}
</style>
