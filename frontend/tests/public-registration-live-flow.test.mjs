import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { compile } from 'svelte/compiler';
import {cyprusRegistrationDate,firstRegistrationBirthDate,lastRegistrationBirthDate,validRegistrationBirthDate,validRegistrationDate,emergencyRelationshipValue,validSignatureData,signaturePoint,validRegistrationPhone} from '../src/lib/academy/registration-form.ts';

const load = (path) => readFileSync(new URL(path,import.meta.url),'utf8');
const page=load('../src/routes/academy/registration/+page.svelte');
const proxy=load('../src/routes/api/public/academy/registration/+server.ts');
const api=load('../../backend/src/LefteriaFc.Api/Marketing/AcademyRegistrationEndpoints.cs');
const migration=load('../../backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/20261115140000_AcademyPublicRegistrationSubmission.cs');
const program=load('../../backend/src/LefteriaFc.Api/Program.cs');

test('Svelte academy registration compiles and has all original five functional steps',()=>{
  assert.doesNotThrow(()=>compile(page,{filename:'academy/registration/+page.svelte',generate:'server'}));
  for(let index=1;index<=5;index++) assert.match(page,new RegExp('data-testid="step-'+index+'"'));
  for(const id of ['player-first-name','player-last-name','player-dob','player-gender',
    'parent-name','parent-phone','parent-email','emergency-name','emergency-phone',
    'allergies-details','conditions-details','medication-details',
    'consent-participation','consent-medical','consent-gdpr','media-yes','media-no',
    'consent-liability','consent-financial','payment-cash','payment-card',
    'payment-transfer','signature-canvas','signature-date','next-step-btn',
    'prev-step-btn','submit-btn','registration-submit-error','registration-success'])
    assert.ok(page.includes('data-testid="'+id+'"'),id);
  assert.doesNotMatch(page,/<fieldset disabled(?:\s|>)/);
  assert.match(page,/if\(response\.status===202 && typeof result\?\.receipt/);
  assert.doesNotMatch(page,/https:\/\/lefteriafc\.cy\/academy\/registration/);
});

test('public intake only creates pending Academy records with encrypted evidence and separate consent decisions',()=>{
  assert.match(program,/app\.MapAcademyRegistration\(\)/);
  assert.match(migration,/VALUES\(_id,'lefteria_fc_academy'/);
  assert.match(migration,/INSERT INTO academy_intake\.registration_sealed_evidence/);
  assert.match(migration,/INSERT INTO academy_intake\.registration_consents/);
  assert.match(migration,/registration_rate_buckets/);
  assert.match(migration,/SECURITY DEFINER/);
  assert.match(migration,/REVOKE ALL ON FUNCTION academy_intake\.submit_public_registration/);
  assert.doesNotMatch(migration,/GRANT EXECUTE|GRANT (?:INSERT|UPDATE|SELECT)/);
  assert.doesNotMatch(migration,/INSERT INTO club\.players|INSERT INTO finance\./);
  assert.match(api,/new AesGcm\(key,tag\.Length\)/);
  assert.match(api,/CryptographicOperations\.ZeroMemory/);
  assert.match(api,/AcademyRegistration:Enabled/);
  assert.match(api,/AcademyRegistration:PolicyVersion/);
  assert.match(api,/AcademyEnquiryActivationGate\.TryCreateFingerprint/);
  assert.match(api,/Duplicate|duplicate_field/);
  assert.match(api,/receipt=receipts\[0\],receipts/);
  assert.doesNotMatch(api,/console\.log|logger\.LogInformation\(.*[Bb]ody/);
});

test('family registration preserves per-child medical details and mandatory printing',()=>{
  assert.match(page,/data-testid="add-player"/);
  assert.match(page,/data-testid="additional-player"/);
  assert.match(page,/data-testid="additional-medical"/);
  assert.match(page,/preferred_number/);
  assert.match(page,/preferred_print_name/);
  assert.match(page,/Υποχρεωτική εκτύπωση/);
  assert.match(page,/quotes\?\.\[playerCount - 1\]/);
  assert.match(page,/additional_players:additionalPlayers/);
  assert.match(api,/quote.PrintingFeeEur/);
  assert.match(api,/quote.KitFeeEur/);
  assert.match(api,/AcademyRegistrationPdf.Render\(child,id,policy,quote,/);
  assert.ok(api.indexOf('pricing.Matches(body.QuoteVersion, quote)') > 0);
  assert.ok(api.indexOf('pricing.Matches(body.QuoteVersion, quote)') > api.indexOf('BeginTransactionAsync'));
  assert.ok(api.indexOf('pricing.Matches(body.QuoteVersion, quote)') < api.indexOf('submit_public_registration_with_upload'));
  assert.match(api,/CurrentAsync\(connection, transaction,/);
  assert.match(api,/OfficialKitMandatory=true,PrintingMandatory=true/);
  assert.match(api,/BeginTransactionAsync/);
  assert.match(api,/CommitAsync/);
  assert.doesNotMatch(api,/KitPrintingRequested|OfficialKitRequested/);
});

test('same-origin SvelteKit proxy strips credentials and bounds upload payload',()=>{
  assert.match(proxy,/request\.headers\.get\('origin'\) !== url\.origin/);
  assert.match(proxy,/size > 131072/);
  assert.match(proxy,/credentials: 'omit'/);
  assert.match(proxy,/cache: 'no-store'/);
  assert.match(proxy,/response\.status === 202/);
  assert.match(proxy,/parseAcademyRegistrationReceipts/);
  assert.match(proxy,/status: 503/);
  assert.doesNotMatch(proxy,/request\.headers\.get\('cookie'\)|request\.headers\.get\('authorization'\)/i);
});

test('one CRM list covers public and manual registrations with SQL-enforced row audiences',()=>{
  const endpoint=load('../../backend/src/LefteriaFc.Api/Marketing/AcademyIntakeAdminEndpoints.cs');
  const office=load('../src/routes/admin/academy-office/+page.svelte');
  const migration=load('../../backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/20261115140000_AcademyPublicRegistrationSubmission.cs');
  const unified=load('../../backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/20261115910000_CrmUnifiedAcademyRegistrationInbox.cs');
  const catalog=load('../src/lib/admin/module-catalog.ts');
  assert.match(program,/app\.MapAcademyIntakeAdmin\(\)/);
  assert.match(endpoint,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(endpoint,/session\.User\.Role!="super_admin"/);
  assert.match(endpoint,/read_admin_registration_queue/);
  assert.match(migration,/identity\.lock_admin_club_authority/);
  assert.match(migration,/v_role<>'super_admin'/);
  assert.match(migration,/REVOKE ALL ON FUNCTION academy_intake\.read_admin_registration_queue/);
  assert.match(office,/data-testid="academy-registration-unified-inbox"/);
  assert.match(office,/api \+ collection/);
  assert.doesNotMatch(office,/fetch\('\/api\/admin\/academy\/intake/);
  assert.doesNotMatch(office,/data-testid="academy-public-intake"/);
  assert.match(unified,/actor_role='super_admin' OR recorded_by=actor/g);
  assert.match(unified,/AS submission_source/);
  assert.match(unified,/CREATE OR REPLACE FUNCTION identity\.admin_academy_office/);
  assert.match(catalog,/name: 'Εγγραφές Ακαδημίας'/);
  assert.doesNotMatch(endpoint,/evidence_ciphertext|signature_data|allergies_details/);
  assert.doesNotMatch(migration,/jsonb_build_object\([^)]*evidence_ciphertext/);
});

test('registration shows backend quotes before documents and financial consent, and on signature',()=>{
 const first=page.slice(page.indexOf('data-testid="step-1"'),page.indexOf('data-testid="step-2"'));
 const last=page.slice(page.indexOf('data-testid="step-5"'));
 assert.ok(first.includes('{@render feeSummary(true)}'));
 assert.ok(first.indexOf('feeSummary(true)') < first.indexOf('child-document-picker'));
 const terms=page.slice(page.indexOf('data-testid="step-4"'),page.indexOf('data-testid="step-5"'));
 assert.ok(terms.includes('{@render feeSummary()}') && terms.indexOf('feeSummary()') < terms.indexOf('consent-financial'));
 assert.ok(last.includes('{@render feeSummary()}'));
 assert.doesNotMatch(page,/€[0-9]|playerCount\s*\*/);
 assert.match(page,/quote_version:quote.version/);
 assert.match(page,/response.status===409[\s\S]*?refreshQuotes\(true\)[\s\S]*?goToStep\(4\)/);
 assert.match(page,/form.consent_financial = false;\s*clearSignature\(\)/);
 assert.match(proxy,/response.status === 409/);
 assert.match(first,/Παίκτης 1/);
 assert.match(first,/<details class="registration-full registration-hint">/);
 assert.match(page,/Επίσημη στολή · €\{quote.kit_fee_eur\}/);
 assert.match(page,/Υποχρεωτική εκτύπωση · €\{quote.printing_fee_eur\}/);
 assert.match(page,/<details class="registration-hint">/);
 assert.match(page,/Ιατρικές Πληροφορίες ανά Παίκτη/);
 assert.equal((page.match(/class="registration-medical-detail"/g)||[]).length,6);
 assert.match(page,/grid-column:1\/-1;display:grid;gap:8px/);
 assert.match(page,/Υποχρεωτικές δηλώσεις/);
 assert.match(page,/Προαιρετική συγκατάθεση/);
});
test('emergency relationship and Cyprus signature date preserve the submission contract',()=>{
 assert.equal(emergencyRelationshipValue('Παππούς',''), 'Παππούς');
 assert.equal(emergencyRelationshipValue('other','  Γείτονας  '),'Γείτονας');
 assert.equal(emergencyRelationshipValue('other',' '),null);
 assert.equal(emergencyRelationshipValue('other','x'.repeat(81)),null);
 assert.equal(emergencyRelationshipValue('',''), '');
 assert.equal(emergencyRelationshipValue('unexpected',''),null);
 assert.equal(cyprusRegistrationDate(new Date('2026-11-30T22:30:00Z')),'2026-12-01');
 assert.equal(cyprusRegistrationDate(new Date('2026-07-01T21:30:00Z')),'2026-07-02');
 assert.equal(validRegistrationDate('2026-02-29'),false);
 assert.equal(validRegistrationDate('2028-02-29'),true);
 assert.match(page,/if\(!signatureDateChosen\)form.signature_date=cyprusRegistrationDate\(\)/);
 assert.match(page,/onchange=\{\(\)=>signatureDateChosen=true\}/);
 assert.match(page,/validRegistrationDate\(docs.expiry\)/);
 const latest=lastRegistrationBirthDate(new Date('2026-07-01T21:30:00Z'));
 assert.equal(latest,'2026-06-30');
 assert.equal(lastRegistrationBirthDate(new Date('2024-03-01T00:00:00Z')),'2024-02-29');
 for (const date of [firstRegistrationBirthDate, latest, '2024-02-29']) assert.equal(validRegistrationBirthDate(date,latest),true);
 for (const date of ['1999-12-31','2026-07-01','2024-02-30','']) assert.equal(validRegistrationBirthDate(date,latest),false);
 assert.match(page,/emergencyRelationshipValue\(emergencyChoice,emergencyOther\)/);
});

test('mobile signature uses a bounded fixed bitmap and respects backend size limits',()=>{
 const prefix='data:image/png;base64,';
 assert.equal(validSignatureData(prefix+'x'.repeat(100)),false);
 assert.equal(validSignatureData(prefix+'x'.repeat(300)),true);
 assert.equal(validSignatureData(prefix+'x'.repeat(20000)),false);
 assert.deepEqual(signaturePoint(180,85,{left:20,top:10,width:320,height:150},600,150),{x:300,y:75});
 assert.deepEqual(signaturePoint(600,0,{left:20,top:10,width:320,height:150},600,150),{x:600,y:0});
 assert.equal(signaturePoint(0,0,{left:0,top:0,width:0,height:150},600,150),null);
 assert.match(page,/use:restoreSignature width="600" height="150"/);
 assert.doesNotMatch(page,/devicePixelRatio/);
 assert.match(page,/validSignatureData\(form.signature_data\)/);
 assert.match(api,/ValidMedicalDescription\(b.AllergiesDetails\)/);
 assert.match(api,/ValidMedicalDescription\(b.ConditionsDetails\)/);
 assert.match(api,/ValidMedicalDescription\(b.MedicationDetails\)/);
});


test('stale signature image errors cannot invalidate a changed signature',()=>{
 assert.match(page,/image\.onerror=\(\)=>\{if\(active\)\{restoringSignature=false;if\(form\.signature_data===value\)/);
});

test('registration phone input matches the OTP identity boundary',()=>{
 for(const value of ['99123456','99 123 456','+357 (99) 123-456','0035799123456','+359888123456'])
   assert.equal(validRegistrationPhone(value),true);
 for(const value of [null,'','1234567','000000000','99x123456','+0035799123456','99+123456','99\n123456','1'.repeat(16),' '.repeat(25)+'99123456'])
   assert.equal(validRegistrationPhone(value),false);
 assert.match(page,/validRegistrationPhone\(form\[key\]\)/);
 assert.match(api,/ValidRegistrationPhone\(b\.ParentPhone\)/);
 assert.match(api,/ValidRegistrationPhone\(b\.EmergencyPhone\)/);
});
