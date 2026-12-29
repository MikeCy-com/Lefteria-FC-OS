<script lang="ts">
  import ContextHint from '../../../../lib/ui/ContextHint.svelte';
 import {getContext} from 'svelte';
 import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../../lib/admin/controller.ts';
 import AdminFrame from '../../../../lib/admin/AdminFrame.svelte';
 import AdminSessionStatus from '../../../../lib/admin/AdminSessionStatus.svelte';
 import {footballNavigationFor} from '../../../../lib/admin/football-navigation.ts';
 import {hasAdminPermission} from '../../../../lib/admin/permissions.ts';
 import {canReadCoachingMethodology,coachingMethods,coachingPrinciples,methodologySources,methodologyAges,methodologyVersion,coachingMethod,type MethodologyAge} from '../../../../lib/admin/coaching-methodology.ts';
 const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
 let age=$state<MethodologyAge>('U8');
 const selected=$derived(coachingMethod(age)!);
 const allowed=$derived($auth.status==='authenticated'&&canReadCoachingMethodology($auth.session?.user));
 const user=$derived(allowed?$auth.session?.user:null);
 const canDrills=$derived(!!user&&footballNavigationFor(user).academyDrills);
 const canPlans=$derived(!!user&&hasAdminPermission(user.permissions,user.role==='coach'?'training:read_assigned':'training:read'));
</script>
<svelte:head><title>Προπονητική μεθοδολογία | ΛΕΥΤΕΡΙΑ FC Academy</title><meta name="robots" content="noindex, nofollow"/></svelte:head>
{#if $auth.status==='authenticated'&&$auth.session}
 <AdminFrame user={$auth.session.user} active="academy-methodology" workspaceOwner={allowed?'lefteria_fc_academy':null} busy={$auth.busy} onLogout={()=>void auth.logout()}>
  {#if allowed}
   <section class="admin-route-workspace methodology" data-testid="academy-coaching-methodology" aria-labelledby="methodology-title">
    <header class="admin-workspace-intro">
     <h1 class="admin-repeat-title" id="methodology-title">Προπονητική μεθοδολογία</h1>
    </header>
    <div class="method-nav">{#if canDrills}<a class="admin-secondary" href="/admin/drills">Βιβλιοθήκη ασκήσεων</a>{/if}{#if canPlans}<a class="admin-secondary" href="/admin/schedule">Πλάνα προπόνησης</a>{/if}
      <ContextHint label="Πηγές και προέλευση της μεθοδολογίας" context={$auth.session?.user.id}>
        <small>{methodologyVersion} · Οδηγός εφαρμογής και σχεδιασμού προπόνησης</small>
        <p>Δημιουργούμε συνθήκες για να κατανοούν οι παίκτες τι κάνουν, πότε, πού και γιατί. Ενιαία κατεύθυνση, διαφορετικές ανάγκες ανά ηλικία.</p>
        <p>Οι τρεις βασικές μέθοδοι προέρχονται από το FIFA Training Centre. Οι επιμέρους χρόνοι, οι προσαρμογές και οι επεκτάσεις U16/U18 αποτελούν προπονητική κατεύθυνση ΛΕΥΤΕΡΙΑ.</p>
        <ul>{#each methodologySources as source}<li><a href={source.href}>{source.title}</a></li>{/each}</ul>
      </ContextHint>
    </div>
    <nav class="admin-section-links" aria-label="Ενότητες μεθοδολογίας">
     <a href="#age-title">Ηλικίες</a>
     <a href="#compare">Σύγκριση</a>
     <a href="#principles">Αρχές</a>
     <a href="#practice">Εφαρμογή</a>
    </nav>
    <section class="panel" aria-labelledby="age-title">
     <div class="admin-hint-row">
       <h2 class="admin-section-target" id="age-title" tabindex="-1">Επιλέξτε ηλικιακή ομάδα</h2>
       <ContextHint label="Επιλογή ηλικιακής ομάδας" context={$auth.session.user.id}
         text="Η ηλικία είναι αφετηρία, όχι αξιολόγηση ικανότητας. Στα όρια δύο ομάδων, προσαρμόστε τη δυσκολία στην ετοιμότητα των παιδιών."/>
     </div>
     <div class="ages" role="group" aria-label="Ηλικιακή ομάδα">{#each methodologyAges as item}<button type="button" aria-pressed={age===item} onclick={()=>age=item} data-testid={'methodology-age-'+item}>{item}</button>{/each}</div>
     <div class="method-heading"><div><p class="eyebrow">{selected.age} · {selected.source}</p><h3 data-testid="methodology-method">{selected.method}</h3><p>{selected.purpose}</p></div>
       {#if selected.duration}<strong class="total" data-testid="methodology-total">{selected.duration.reduce((a,b)=>a+b,0)}′</strong>{/if}</div>
     <div class="phases" data-testid="methodology-phases">
      {#each [{title:'01 · Έναρξη',subtitle:'Ανακάλυψη / ενεργοποίηση',description:selected.opening},{title:'02 · Εξάσκηση',subtitle:'Ανάπτυξη',description:selected.practice},{title:'03 · Παιχνίδι',subtitle:'Εφαρμογή',description:selected.final}] as phase,i}
       <article><p class="eyebrow">{phase.title}</p><h4>{phase.subtitle}</h4>{#if selected.duration}<strong>{selected.duration[i]}′</strong>{/if}<p>{phase.description}</p></article>
      {/each}
     </div>
     <p class="note">Οι χρόνοι είναι επιλογή της Ακαδημίας, όχι κανονισμός της FIFA. Για U14–U18 δεν έχει οριστεί σταθερή διάρκεια. Προσαρμόζουμε ένταση, χώρο, αριθμούς και διαλείμματα· δεν συνεχίζουμε άσκηση όταν δεν είναι ασφαλής.</p>
     <div class="guided"><div><h4>Ερώτηση καθοδήγησης</h4><p>{selected.question}</p></div><div><h4>Τι παρατηρούμε</h4><p>{selected.observe}</p></div></div>
    </section>
    <section class="panel"><h2 class="admin-section-target" id="compare" tabindex="-1">Πώς, πότε και γιατί</h2>
     <div class="table-wrap"><table><thead><tr><th>Ομάδα</th><th>Μέθοδος</th><th>Έναρξη / εξάσκηση / παιχνίδι</th></tr></thead><tbody>
      {#each coachingMethods as method}<tr><th scope="row">{method.age}</th><td>{method.method}</td><td>{method.duration?method.duration.map(n=>n+'′').join(' / '):'Προσαρμόζεται στον στόχο και το φορτίο'}</td></tr>{/each}
     </tbody></table></div>
    </section>
    <section class="panel"><h2 class="admin-section-target" id="principles" tabindex="-1">Έξι αρχές σε κάθε προπόνηση</h2><div class="principles">{#each coachingPrinciples as principle,i}<article><span class="number">{i+1}</span><div><h3>{principle.title}</h3><p>{principle.body}</p></div></article>{/each}</div></section>
    <section class="panel"><h2 class="admin-section-target" id="practice" tabindex="-1">Πρακτική εφαρμογή από τον προπονητή</h2>
     <ol class="workflow"><li><strong>Πριν:</strong> επιλέξτε στόχο, ηλικία, μέγεθος ομάδων και γήπεδο. Προβλέψτε νερό, αλλαγές, κατάλληλα σημεία έναρξης και πιο εύκολη/δύσκολη εκδοχή.</li>
     <li><strong>Στην έναρξη:</strong> παρατηρήστε ποια δυσκολία εμφανίζεται στο παιχνίδι. Μία μικρή ερώτηση μπορεί να κατευθύνει την προσοχή.</li>
     <li><strong>Στην εξάσκηση:</strong> σύντομη επίδειξη, πολλές δοκιμές, προοδευτική δυσκολία. Αν η ποιότητα χαθεί, μειώστε την πίεση ή διευρύνετε τον χώρο.</li>
     <li><strong>Στο τέλος:</strong> ελεύθερη εφαρμογή και παρατήρηση. Μην διακόπτετε κάθε φάση για να διορθώσετε την τεχνική.</li>
     <li><strong>Μετά:</strong> κρατήστε πραγματικές, συγκεκριμένες παρατηρήσεις στον υπάρχοντα εξουσιοδοτημένο χώρο αξιολόγησης. Όχι δημόσιες συγκρίσεις ή αυτόματα συμπεράσματα για παιδιά.</li></ol>
     <p class="note">Οδηγός για τη φυσική προπόνηση της Ακαδημίας. Η ψηφιακή Σχολή Ποδοσφαίρου έχει ανεξάρτητο εκπαιδευτικό πρόγραμμα και αξιολόγηση.</p>
    </section>
   </section>
  {:else}
   <p role="alert" data-testid="academy-methodology-denied">Η προπονητική μεθοδολογία είναι διαθέσιμη μόνο στο εξουσιοδοτημένο τεχνικό προσωπικό και τη διοίκηση της Ακαδημίας.</p>
  {/if}
 </AdminFrame>
{:else}
 <AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy} error={$auth.error} onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>
{/if}
<style>
 .methodology{display:grid;gap:12px;min-width:0;max-width:100%;color:var(--admin-text)}
 .methodology h2,.methodology h3,.methodology h4,.methodology p{margin:0}.methodology p{line-height:1.55}
 .eyebrow,.note,small{font-size:.8rem;color:var(--admin-muted)}.eyebrow{font-weight:700;letter-spacing:.035em}
 .method-nav,.ages{display:flex;flex-wrap:wrap;gap:8px}.method-nav a{min-width:0;text-align:center}.ages{display:grid;grid-template-columns:repeat(auto-fit,minmax(44px,1fr));gap:4px}.ages button{min-height:44px;min-width:44px;padding:8px 0;border:1px solid var(--admin-line);border-radius:8px;background:var(--admin-soft);color:var(--admin-text);font:inherit;cursor:pointer}
 @media(max-width:415px){.ages{grid-template-columns:repeat(4,minmax(0,1fr))}}
 .ages button[aria-pressed=true]{background:var(--admin-gold);color:#141414;font-weight:700}.panel{display:grid;gap:12px;padding:12px;border:1px solid var(--admin-line);border-radius:var(--admin-radius);min-width:0}
 .method-heading{display:flex;gap:16px;justify-content:space-between;align-items:flex-start}.method-heading>div{min-width:0}.total{font-size:2rem;color:var(--admin-accent);white-space:nowrap}
 .phases,.principles,.guided{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,220px),1fr));gap:12px}.phases article,.guided>div{min-width:0;display:grid;gap:8px;padding:14px;background:var(--admin-soft);border-radius:8px}.phases strong{font-size:1.6rem;color:var(--admin-accent)}
 .principles article{display:flex;gap:10px;align-items:flex-start;min-width:0}.number{font-weight:800;color:var(--admin-accent);font-size:1.3rem}
 .table-wrap{overflow:auto;max-width:100%}table{width:100%;border-collapse:collapse;font-size:.88rem}th,td{text-align:start;padding:9px 10px;border-bottom:1px solid var(--admin-line);vertical-align:top}th{font-weight:650}
 .workflow{margin:0;padding-inline-start:1.3rem;display:grid;gap:12px;line-height:1.55}.methodology a:focus-visible,.ages button:focus-visible{outline:2px solid var(--admin-accent-border);outline-offset:3px}
 @media(max-width:500px){.method-nav a{flex:1 1 0;padding-inline:6px}.panel{padding:13px}.method-heading{flex-wrap:wrap}th,td{padding:8px 6px}}
</style>
