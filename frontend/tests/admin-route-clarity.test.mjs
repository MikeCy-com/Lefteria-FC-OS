import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import test from 'node:test';
import {workspaceDirectoryFor} from '../src/lib/admin/workspace-directory.ts';
import {currentWorkspaceDestination} from '../src/lib/admin/workspace-navigation.ts';

const page = name => readFileSync(new URL('../src/routes/admin/'+name+'/+page.svelte',import.meta.url),'utf8');
const directory = role => workspaceDirectoryFor({
  role,permissions:['*:*'],organizations:[{id:'lefteria_fc'},{id:'lefteria_fc_academy'}]
});

test('compact admin page titles agree with the authorized destination and preserve distinct editor titles',()=>{
  const areas=directory('super_admin');
  for(const name of ['news','media','sponsors','leads','referrals','marketing/contact-inbox','staff','users','settings/pos-vat']){
    const destination=currentWorkspaceDestination(areas,'/admin/'+name);
    assert.ok(destination,name);
    assert.ok(page(name).includes('<h1 class="admin-repeat-title">'+destination.link.name+'</h1>'),name);
  }
  assert.equal(currentWorkspaceDestination(areas,'/admin/social'),null);
  const alias=page('social');
  assert.ok(alias.includes("const destination = '/footvers-admin?section=members'"));
  assert.ok(alias.includes('goto(destination, {replace:true})'));
  assert.ok(alias.includes('href={destination}'));
  assert.equal(currentWorkspaceDestination(directory('coach'),'/admin/marketing/contact-inbox'),null);
  assert.ok(page('drills').includes('class:admin-repeat-title={!editorOpen}'));
  assert.match(page('groups'),/<h1 id="admin-focused-group-heading">\{focusedGroup\.name\}/);
});

test('failed attendance reads and empty leads pages avoid contradictory status and ranges',()=>{
  assert.ok(page('attendance').includes('{:else if !loadingGroups&&!error}'));
  assert.match(page('leads'),/\{#if page\.leads\.length\}\{offset\+1\}–[^<]*\{:else\}0\{\/if\} \/ \{page\.total\}/);
});

test('Hub keeps one authorized creation control and member communications count verified results',()=>{
  const hub=page('hub');
  assert.match(hub,/canWrite\?\['hub-create'/);
  assert.match(hub,/href=\{'#'\+section\}[\s\S]*?selectSection\(event,section\)/);
  assert.doesNotMatch(hub,/href="#hub-create"/);
  assert.match(page('communications'),/\{:else if counts\}[\s\S]*?<AdminStatTile [^>]+value=\{counts\.drafts\}[\s\S]*?<AdminStatTile [^>]+value=\{counts\.published\}/);
});

test('section shortcuts lead to unique focusable targets in the same workspace',()=>{
  const component = name => readFileSync(new URL('../src/lib/admin/'+name+'.svelte',import.meta.url),'utf8');
  const dashboard=component('AdminWorkspace');
  assert.match(dashboard,/\{#if showCalendar\}<a href="#overview-calendar"/);
  assert.match(dashboard,/\{#if organizations\.length\}<a href="#overview-metrics"/);
  for(const source of [
    dashboard+component('AdminRoleWorkboard'),page('academy/methodology'),page('onboarding'),page('settings/providers')
  ]){
    const nav=source.match(/<nav class="admin-section-links"[^>]*>([\s\S]*?)<\/nav>/)?.[1];
    assert.ok(nav);
    const targets=Array.from(nav.matchAll(/href="#([\w-]+)"/g),match=>match[1]);
    assert.ok(targets.length>=2);
    assert.equal(new Set(targets).size,targets.length);
    for(const id of targets){
      const elements=source.match(new RegExp('<[^>]*\\bid="'+id+'"[^>]*>','g'));
      assert.equal(elements?.length,1,id);
      assert.match(elements[0],/tabindex="-1"/,id);
    }
  }
});

test('optional help stays separate from safety notices and permission restrictions',()=>{
  const cases=[
    ['academy/methodology','Επιλογή ηλικιακής ομάδας','δεν συνεχίζουμε άσκηση όταν δεν είναι ασφαλής'],
    ['communications','Τρόποι συνομιλίας','Καμία προβολή ιδιωτικού ιστορικού'],
    ['hub/subscriptions','Πώς επιβεβαιώνεται η συνδρομή','Δεν προσμετρώνται στην έγκυρη πρόσβαση'],
    ['website-pages','Εξαιρέσεις από τις γενικές ρυθμίσεις','Αποθηκεύστε και εγκρίνετε'],
    ['pos','Δεκαδικά ψηφία','Η αποθήκευση αντικαθιστά ολόκληρο τον κατάλογο'],
    ['documents','Τύποι εγγράφων','σε καραντίνα μέχρι τον απαιτούμενο έλεγχο']
  ];
  for(const [route,label,notice] of cases){
    const source=page(route);
    assert.ok(source.includes('<ContextHint label="'+label+'" context='),route);
    const inline=source.replace(/<ContextHint\b[^>]*\/>|<ContextHint\b[^>]*>[\s\S]*?<\/ContextHint>/g,'');
    assert.ok(inline.includes(notice),route);
    if(route==='communications')
      assert.ok(inline.includes('<p>Η παράδοση Web Push απαιτεί συγκατάθεση στη συσκευή και ενεργό πάροχο.</p>'),'Web Push consent must stay visible');
  }
});
