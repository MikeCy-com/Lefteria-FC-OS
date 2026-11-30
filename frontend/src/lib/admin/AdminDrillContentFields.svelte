<script lang="ts">
  import type {CoachingTextKey,DrillCoachingContent,DrillStep} from './drill-coaching-content.ts';
  let {content=$bindable(),section,disabled=false}:{content:DrillCoachingContent;section:'setup'|'coaching'|'steps'|'media';disabled?:boolean}=$props();
  const setupFields:{key:CoachingTextKey;label:string}[]=[
    {key:'setup',label:'Οργάνωση / στήσιμο'},{key:'equipment',label:'Εξοπλισμός'},
    {key:'pitch_dimensions',label:'Διαστάσεις γηπέδου'},{key:'pitch_area',label:'Περιοχή γηπέδου'},
    {key:'phase',label:'Φάση παιχνιδιού'},{key:'work_rest',label:'Χρόνος άσκησης / ανάπαυσης'}
  ];
  const coachingFields:{key:CoachingTextKey;label:string}[]=[
    {key:'technical_principles',label:'Τεχνικές αρχές'},{key:'tactical_principles',label:'Τακτικές αρχές'},
    {key:'key_points',label:'Βασικά σημεία'},{key:'common_errors',label:'Συχνά λάθη'},
    {key:'success_criteria',label:'Κριτήρια επιτυχίας'},{key:'safety',label:'Ασφάλεια & χώρος'},
    {key:'regressions',label:'Απλοποίηση'},{key:'progressions',label:'Αύξηση δυσκολίας'},
    {key:'variations',label:'Παραλλαγές'},{key:'topic_tags',label:'Θεματολογία / ετικέτες'}
  ];
  const levels=[['foundation','Εισαγωγικό'],['youth','Ανάπτυξη νέων'],['intermediate','Μεσαίο επίπεδο'],['advanced','Προχωρημένο'],['performance','Αγωνιστική απόδοση']];
  function add(){if(disabled||(content.steps?.length??0)>=20)return;content.steps=[...(content.steps??[]),{title:'',difficulty:'beginner',instructions:''}];}
  function move(index:number,offset:number){if(disabled)return;const next=[...(content.steps??[])],target=index+offset;if(target<0||target>=next.length)return;[next[index],next[target]]=[next[target],next[index]];content.steps=next;}
  function remove(index:number){if(!disabled)content.steps=(content.steps??[]).filter((_,i)=>i!==index);}
  function update(index:number,key:keyof DrillStep,value:string){
    if(disabled)return;
    const steps=content.steps??[];
    content.steps=steps.map((step,i)=>i===index?{...step,[key]:value}:step);
  }
</script>

{#if section==='setup'}
  <div class="content-grid">
    <label>Επίπεδο ανάπτυξης<select bind:value={content.development_level} {disabled}><option value="">—</option>{#each levels as [id,label]}<option value={id}>{label}</option>{/each}</select></label>
    <label>Ένταση<select bind:value={content.intensity} {disabled}><option value="">—</option><option value="low">Χαμηλή</option><option value="medium">Μέτρια</option><option value="high">Υψηλή</option></select></label>
    <label class="wide">Προτεινόμενες ηλικίες<input bind:value={content.age_bands} maxlength="2000" {disabled} placeholder="U8, U10, U12"/></label>
    {#each [{key:'min_players' as const,label:'Ελάχιστοι παίκτες'},{key:'recommended_players' as const,label:'Προτεινόμενοι παίκτες'},{key:'max_players' as const,label:'Μέγιστοι παίκτες'}] as field}
      <label>{field.label}<input type="number" min="1" max="99" bind:value={content[field.key]} {disabled}/></label>
    {/each}
    {#each setupFields as field (field.key)}
      <label>{field.label}<textarea rows="2" maxlength="2000" bind:value={content[field.key]} {disabled}></textarea></label>
    {/each}
  </div>
{:else if section==='coaching'}
  <div class="content-grid">
    {#each coachingFields as field (field.key)}
      <label>{field.label}<textarea rows="3" maxlength="2000" bind:value={content[field.key]} {disabled}></textarea></label>
    {/each}
  </div>
{:else if section==='steps'}
  <div class="step-header"><h3>Βήματα & επίπεδα δυσκολίας</h3><button type="button" class="admin-secondary" disabled={disabled||(content.steps?.length??0)>=20} onclick={add}>+ Βήμα</button></div>
  {#each content.steps??[] as step,i}
    <fieldset class="step" {disabled}>
      <legend>Βήμα {i+1}</legend>
      <div class="step-actions">
        <button type="button" aria-label={'Μετακίνηση βήματος '+(i+1)+' επάνω'} disabled={disabled||i===0} onclick={()=>move(i,-1)}>↑</button>
        <button type="button" aria-label={'Μετακίνηση βήματος '+(i+1)+' κάτω'} disabled={disabled||i===(content.steps?.length??0)-1} onclick={()=>move(i,1)}>↓</button>
        <button type="button" class="admin-secondary" onclick={()=>remove(i)}>Αφαίρεση</button>
      </div>
      <div class="content-grid">
        <label>Τίτλος<input value={step.title} maxlength="180" oninput={e=>update(i,'title',e.currentTarget.value)}/></label>
        <label>Δυσκολία<select value={step.difficulty} onchange={e=>update(i,'difficulty',e.currentTarget.value)}><option value="beginner">Αρχικό</option><option value="intermediate">Μεσαίο</option><option value="advanced">Προχωρημένο</option></select></label>
        <label class="wide">Οδηγίες<textarea value={step.instructions} rows="3" maxlength="2000" oninput={e=>update(i,'instructions',e.currentTarget.value)}></textarea></label>
        <label>Εικόνα / διάγραμμα (HTTPS URL)<input type="url" value={step.image_url??''} maxlength="2000" oninput={e=>update(i,'image_url',e.currentTarget.value)}/></label>
        <label>Βίντεο (HTTPS URL)<input type="url" value={step.video_url??''} maxlength="2000" oninput={e=>update(i,'video_url',e.currentTarget.value)}/></label>
      </div>
    </fieldset>
  {:else}
    <p class="admin-muted">Δεν υπάρχουν βήματα.</p>
  {/each}
{:else}
  <div class="content-grid">
    <label>Εικόνα / διάγραμμα (HTTPS URL)<input type="url" maxlength="2000" bind:value={content.image_url} {disabled}/></label>
    <label>Βίντεο (HTTPS URL)<input type="url" maxlength="2000" bind:value={content.video_url} {disabled}/></label>
  </div>
{/if}
<style>
  .content-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,240px),1fr));gap:12px;min-width:0}
  .content-grid label{display:grid;gap:6px;min-width:0}
  .content-grid :is(input,textarea,select){width:100%;min-width:0;box-sizing:border-box;font:inherit}
  .wide{grid-column:1/-1}
  .step-header,.step-actions{display:flex;align-items:center;justify-content:space-between;gap:8px;flex-wrap:wrap}
  .step-actions{justify-content:flex-end;margin-bottom:8px}
  .step{margin:12px 0;padding:12px;border:1px solid var(--admin-ui-line);border-radius:8px;min-width:0}
  .step legend{font-weight:650}
</style>
