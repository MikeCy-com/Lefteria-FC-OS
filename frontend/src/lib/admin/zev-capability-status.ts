const labels={
  private_voice:['Private conversation and speech','Ιδιωτική συνομιλία και φωνή'],
  web_research:['Public web research','Έρευνα δημόσιου ιστού'],
  public_cycle:['Idle research and improvement','Έρευνα και βελτίωση σε αδράνεια'],
  engineering:['Engineering inspection','Τεχνικός έλεγχος'],
  source_inspection:['Source inspection','Έλεγχος πηγαίου κώδικα'],
  diagnostics:['Diagnostics','Διαγνωστικοί έλεγχοι'],
  local_repair:['Local code repair','Τοπική διόρθωση κώδικα'],
  engineering_cycles:['Reviewed engineering queue','Ουρά τεχνικών εργασιών με έλεγχο'],
  pmc_research:['Europe PMC research','Έρευνα Europe PMC'],
  scheduled_research:['Scheduled metadata research','Προγραμματισμένη έρευνα μεταδεδομένων'],
  schema_monitor:['Database schema monitor','Παρακολούθηση δομής βάσης'],
  hosted_models:['Hosted models','Μοντέλα εξωτερικού παρόχου']
} as const;
const reasons={
  not_requested:['Not selected.','Δεν έχει επιλεγεί.'],
  feature_disabled:['Disabled in deployment settings.','Κλειστό στις ρυθμίσεις εγκατάστασης.'],
  configuration_missing:['Required settings are missing.','Λείπουν απαιτούμενες ρυθμίσεις.'],
  local_provider_required:['The local provider must be selected.','Χρειάζεται επιλογή του τοπικού παρόχου.'],
  worker_configuration_unverified:['Worker configuration is unverified.','Οι ρυθμίσεις της υπηρεσίας δεν έχουν επαληθευτεί.'],
  runtime_unverified:['Runtime is unverified.','Η λειτουργία δεν έχει επαληθευτεί.'],
  hosted_not_selected:['Not selected.','Δεν έχει επιλεγεί.'],
  invalid_profile:['The deployment profile needs correction.','Χρειάζεται διόρθωση του προφίλ εγκατάστασης.']
} as const;
type Row={id:keyof typeof labels;requested:boolean;configured:boolean|null;
  runtime_state:'unknown'|'blocked';reason_code:keyof typeof reasons};
const record=(v:unknown):v is Record<string,unknown>=>!!v&&typeof v==='object'&&!Array.isArray(v);

// This endpoint proves configuration only. A future runtime-evidence contract
// needs its own validation; a "ready" string or timestamp cannot upgrade this one.
export function capabilityStatus(report:unknown,el:boolean):{summary:string;details:string}|null{
  if(!record(report)||typeof report.deployment_profile!=='string'||!['manual','full-local','invalid'].includes(report.deployment_profile)||
    !Array.isArray(report.capabilities)||report.capabilities.length!==Object.keys(labels).length)return null;
  const rows:Row[]=[],seen=new Set<string>();
  for(const item of report.capabilities){
    if(!record(item)||typeof item.id!=='string'||!Object.hasOwn(labels,item.id)||seen.has(item.id)||
      typeof item.requested!=='boolean'||!(typeof item.configured==='boolean'||item.configured===null)||
      typeof item.runtime_state!=='string'||!['unknown','blocked'].includes(item.runtime_state)||item.verification!=='unverified'||
      item.evidence_scope!=='configuration_only'||item.evidence_revision!=null||item.observed_at!=null||
      item.expires_at!=null||typeof item.reason_code!=='string'||!Object.hasOwn(reasons,item.reason_code))return null;
    if(item.runtime_state==='blocked'&&(!item.requested||item.configured!==false))return null;
    seen.add(item.id);rows.push(item as Row);
  }
  if(report.deployment_profile==='full-local'&&rows.some(r=>r.id==='hosted_models'?r.requested:!r.requested))return null;
  const index=el?1:0,say=(en:string,gr:string)=>el?gr:en;
  const requested=rows.filter(r=>r.requested),configured=requested.filter(r=>r.configured===true).length;
  const profile=report.deployment_profile==='full-local'?say('Full local profile','Πλήρες τοπικό προφίλ'):
    say('Manual profile','Χειροκίνητο προφίλ');
  const summary=report.deployment_profile==='invalid'?reasons.invalid_profile[index]:profile+' · '+
    (requested.length?say(`${configured} of ${requested.length} requested capabilities have valid API settings.`,
      `${configured} από ${requested.length} επιλεγμένες δυνατότητες έχουν έγκυρες ρυθμίσεις API.`):
      say('No capabilities selected.','Δεν έχουν επιλεγεί δυνατότητες.'))+' '+reasons.runtime_unverified[index];
  const details=rows.map(row=>{
    const state=!row.requested?say('Not selected.','Δεν έχει επιλεγεί.'):
      row.configured===true?say('Configured. ','Έχει ρυθμιστεί. ')+reasons.runtime_unverified[index]:
      (row.runtime_state==='blocked'?say('Blocked: ','Δεν ενεργοποιείται: '):'')+reasons[row.reason_code][index];
    return labels[row.id][index]+' · '+state;
  }).join('\n');
  return {summary,details};
}
