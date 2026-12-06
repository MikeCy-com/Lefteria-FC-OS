<script lang="ts">
  import {
    ACADEMY_EDUCATION_ARTICLES, EDUCATION_STAGES, EDUCATION_TOPICS,
    searchAcademyEducation, type EducationAudience, type EducationStage, type EducationTopic
  } from '../academy-education.ts';
  import { recommendStarterEducation } from '../education-recommendations.ts';
  import './mobile-theme.css';

  let { viewerRole = 'parent' }: { viewerRole?: 'parent' | 'player' | 'fan' } = $props();
  let stage = $state<EducationStage>('10-12');
  // Fan interest is a UI preference only; an actual parent/player role is fixed.
  // Topic interest only. 'both' does not grant parent or player authorization.
  let fanInterest = $state<EducationAudience | 'both'>('parent');
  // Fans are always blocked from starter article bodies below, regardless of interest.
  const audience = $derived<EducationAudience>(viewerRole === 'fan'
    ? (fanInterest === 'player' ? 'player' : 'parent') : viewerRole);
  let expanded = $state<string | null>(null);
  let topic = $state<EducationTopic | 'all'>('all');
  let search = $state('');
  // Session-local preference only. No child identity, roster, or analytics data
  // are sent to the AI provider or stored as part of this starter experience.
  let completedArticleIds = $state<string[]>([]);
  const cards = $derived.by(() => {
    const matching = searchAcademyEducation(stage,audience,topic,search);
    if (viewerRole === 'fan') return [];
    const recommended = recommendStarterEducation({
      role: viewerRole,
      stage,
      preferredTopics: topic === 'all' ? [] : [topic],
      completedArticleIds,
      limit: 10
    });
    const order = new Map(recommended.map((item, index) => [item.id, index]));
    return [...matching].sort((left, right) =>
      (order.get(left.id) ?? 100) - (order.get(right.id) ?? 100));
  });
  const id = $props.id();
</script>

<section class="academy-learning app-destination" aria-labelledby={id+'-title'} data-testid="parent-education-hub" data-hub-role={viewerRole}>
  <header class="app-workspace-heading">
    <h1 id={id+'-title'}>Εκπαιδευτική βιβλιοθήκη HUB</h1>
    <p>{viewerRole === 'player' ? 'Μικρά βήματα για να μαθαίνεις, να συνεργάζεσαι και να χαίρεσαι το παιχνίδι.' : 'Μικρές ιδέες για τη στήριξη των νεαρών αθλητών και την ψυχολογία κάθε ηλικίας.'}</p>
  </header>

  {#if viewerRole === 'fan'}
    <div class="education-editorial" data-testid="hub-fan-preview">
      <strong>Προεπισκόπηση HUB για φιλάθλους.</strong>
      Επίλεξε αν σε ενδιαφέρει υλικό για γονείς ή αθλητές.
      Η επιλογή ισχύει μόνο σε αυτή την οθόνη: δεν δημιουργεί συνδρομή,
      δεν αλλάζει τον ρόλο και δεν δίνει πρόσβαση σε δεδομένα παιδιών.
      Η εγγραφή θα απαιτεί ξεχωριστή επαληθευμένη υπηρεσία.
    </div>
  {/if}
  <div class="education-editorial" data-testid="education-editorial-status">
    Εκπαιδευτικό υλικό γνωριμίας του Lefteria FC OS. Δεν αποτελεί ακόμη επίσημη δημοσίευση
    ή έγκριση της Ακαδημίας. Δεν αντικαθιστά εξατομικευμένη υποστήριξη από επαγγελματία.
  </div>

  <div class="education-workspace app-split-pane">
  <aside class="education-controls app-surface" aria-label="Φίλτρα βιβλιοθήκης">
  <section class="education-filters" aria-labelledby={id+'-age'}>
    <h2 id={id+'-age'}>Επίλεξε ηλικιακή ομάδα</h2>
    <p>Η επιλογή δεν συνδέεται με τα προσωπικά στοιχεία των παιδιών σου.</p>
    <div class="education-age-tabs" role="group" aria-label="Ηλικιακή ομάδα">
      {#each EDUCATION_STAGES as option (option.id)}
        <button type="button" aria-pressed={stage === option.id}
          class:chosen={stage === option.id} data-testid="education-stage"
          onclick={() => {stage = option.id; expanded = null;}}>
          {option.title}
        </button>
      {/each}
    </div>
    <p class="education-stage-hint" aria-live="polite" aria-atomic="true">
      {EDUCATION_STAGES.find(option => option.id === stage)?.hint}
    </p>
    {#if viewerRole === 'fan'}
      <div class="education-audiences" role="group" aria-label="Ενδιαφέρον HUB">
        <button type="button" aria-pressed={fanInterest === 'parent'}
          class:chosen={fanInterest === 'parent'}
          onclick={() => {fanInterest = 'parent'; expanded = null;}}>Για γονείς</button>
        <button type="button" aria-pressed={fanInterest === 'player'}
          class:chosen={fanInterest === 'player'}
          onclick={() => {fanInterest = 'player'; expanded = null;}}>Για αθλητές</button>
        <button type="button" aria-pressed={fanInterest === 'both'}
          class:chosen={fanInterest === 'both'}
          onclick={() => {fanInterest = 'both'; expanded = null;}}>Και τα δύο</button>
      </div>
    {:else}
      <p class="education-role-scope" data-testid="education-role-scope">
        {viewerRole === 'parent'
          ? 'Εκπαιδευτικό υλικό για γονείς και κηδεμόνες'
          : 'Εκπαιδευτικό υλικό για νεαρούς αθλητές'}
      </p>
    {/if}
    <div class="education-topics" role="group" aria-label="Θέμα">
      <button type="button" aria-pressed={topic === 'all'} class:chosen={topic === 'all'}
        onclick={() => {topic = 'all'; expanded = null;}}>Όλα τα θέματα</button>
      {#each EDUCATION_TOPICS as option (option.id)}
        <button type="button" aria-pressed={topic === option.id}
          class:chosen={topic === option.id} onclick={() => {topic = option.id; expanded = null;}}>
          {option.title}
        </button>
      {/each}
    </div>
  </section>

  <div class="education-search">
    <label for={id+'-search'}>Αναζήτηση στο HUB</label>
    <input id={id+'-search'} type="search" maxlength="120" autocomplete="off"
      placeholder="Αναζήτησε άρθρα και συμβουλές" bind:value={search}
      oninput={() => {expanded = null;}} data-testid="hub-content-search" />
    {#if search}
      <button type="button" onclick={() => {search = ''; expanded = null;}}
        aria-label="Καθαρισμός αναζήτησης">Καθαρισμός</button>
    {/if}
  </div>
  </aside>
  {#if viewerRole === 'fan'}
    <section class="education-subscription-gate app-surface" aria-labelledby={id+'-subscription'} data-testid="hub-subscription-required">
      <h2 id={id+'-subscription'}>Συνδρομή HUB</h2>
      <p>Το εκπαιδευτικό περιεχόμενο για φιλάθλους παρέχεται με ξεχωριστή συνδρομή HUB. Μπορείς να επιλέξεις ενδιαφέρον για γονείς, αθλητές ή και τα δύο, χωρίς να αποκτάς αντίστοιχο ρόλο.</p>
      <p role="status">Επιλεγμένο ενδιαφέρον: {fanInterest==='both'?'Γονείς και αθλητές':fanInterest==='parent'?'Γονείς':'Αθλητές'} (μόνο σε αυτή την οθόνη).</p>
      <p>Η εγγραφή, η τιμολόγηση και η επαλήθευση ενεργής συνδρομής δεν είναι ακόμη διαθέσιμες. Δεν πραγματοποιείται χρέωση.</p>
      <p class="education-result-count" role="status">Το περιεχόμενο παραμένει κλειδωμένο έως την επιβεβαίωση ενεργής συνδρομής.</p>
    </section>
  {:else}
  <section class="education-articles" aria-labelledby={id+'-materials'} data-testid="education-materials">
    <h2 id={id+'-materials'}>Ιδέες για συζήτηση</h2>
    {#if cards.length === 0}
      <p class="education-empty" role="status">Δεν υπάρχουν άρθρα για αυτόν τον συνδυασμό. Δοκίμασε άλλο θέμα.</p>
    {/if}
    <p class="education-result-count" role="status" aria-live="polite" aria-atomic="true">
      {cards.length} {cards.length === 1 ? 'άρθρο' : 'άρθρα'} για την επιλεγμένη ομάδα
    </p>
    <div class="education-card-grid">
      {#each cards as article (article.id)}
        <article class="education-card" data-testid="education-article">
          <div class="education-card-heading">
            <span>{article.audience === 'parent' ? 'ΓΙΑ ΓΟΝΕΙΣ' : 'ΓΙΑ ΑΘΛΗΤΕΣ'}</span>
            <span>{EDUCATION_TOPICS.find(topic => topic.id === article.topic)?.title}</span>
          </div>
          <h3>{article.title}</h3>
          <p>{article.summary}</p>
          <button class="education-expand" type="button" aria-expanded={expanded === article.id}
            aria-controls={id+'-'+article.id}
            onclick={() => { expanded = expanded === article.id ? null : article.id; }}>
            {expanded === article.id ? 'Κλείσιμο' : 'Διάβασε περισσότερα'}
            <span aria-hidden="true">{expanded === article.id ? '−' : '+'}</span>
          </button>
          {#if expanded === article.id}
            <div class="education-details" id={id+'-'+article.id}>
              <h4>Τι μπορώ να δοκιμάσω</h4>
              <ul>
                {#each article.points as point (point)}<li>{point}</li>{/each}
              </ul>
              <button class="education-complete" type="button"
                aria-pressed={completedArticleIds.includes(article.id)}
                onclick={() => {
                  completedArticleIds = completedArticleIds.includes(article.id)
                    ? completedArticleIds.filter(item => item !== article.id)
                    : [...completedArticleIds, article.id];
                }}>
                {completedArticleIds.includes(article.id) ? '✓ Ολοκληρώθηκε · Αναίρεση' : 'Σημείωσε ως ολοκληρωμένο'}
              </button>
              <div class="education-conversation">
                <strong>Μια ερώτηση για συζήτηση</strong>
                <p>{article.discussion}</p>
              </div>
            </div>
          {/if}
        </article>
      {/each}
    </div>
  </section>
  {/if}
  </div>
  <aside class="education-boundary app-surface">
    <h2>Έχεις κάποια ανησυχία;</h2>
    <p>Για δυσκολίες που επιμένουν, μίλησε με έναν έμπιστο ενήλικα,
      τον προπονητή ή έναν κατάλληλο επαγγελματία. Η προσωπική εμπειρία του παιδιού έχει σημασία.</p>
    <p>Οι εικόνες του μελλοντικού Κέντρου Εκπαίδευσης και το υλικό που θα δημοσιεύει
      η Ακαδημία θα προστεθούν μετά από έλεγχο περιεχομένου και δικαιωμάτων.</p>
  </aside>
</section>

<style>
  .academy-learning { max-width:1180px; color:var(--lf-text); }
  .education-editorial { padding:13px 15px; border-left:3px solid var(--lf-brand-edge); background:var(--lf-surface); color:var(--lf-muted); font-size:14px; line-height:1.55; }
  .education-editorial strong { color:var(--lf-text); }
  .education-controls h2, .education-articles h2, .education-boundary h2, .education-subscription-gate h2 { margin:0 0 9px; font-size:25px; }
  .education-controls p, .education-subscription-gate p, .education-boundary p { margin:8px 0; color:var(--lf-muted); font-size:14px; }
  .education-age-tabs, .education-audiences, .education-topics { display:flex; flex-wrap:wrap; gap:7px; margin:9px 0 14px; }
  .education-controls button, .education-complete {
    min-height:44px;
    padding:8px 11px;
    border:1px solid var(--lf-line);
    border-radius:8px;
    background:var(--lf-bg);
    color:var(--lf-text);
    font-size:14px;
    cursor:pointer;
  }
  .education-controls button.chosen { border-color:var(--lf-accent); background:var(--lf-accent-wash); color:var(--lf-accent-bright); font-weight:700; }
  .education-controls button:hover, .education-complete:hover { border-color:var(--lf-accent); }
  .education-controls .education-stage-hint, .education-controls .education-role-scope { color:var(--lf-accent-bright); }
  .education-search { display:flex; flex-wrap:wrap; align-items:center; gap:7px; padding-top:13px; border-top:1px solid var(--lf-line); }
  .education-search label { flex:0 0 100%; color:var(--lf-text); font-size:14px; font-weight:700; }
  .education-search input { flex:1 1 165px; min-width:0; max-width:100%; min-height:44px; padding:8px 10px; border:1px solid var(--lf-brand-edge); border-radius:8px; background:var(--lf-bg); color:var(--lf-text); }
  .education-articles { min-width:0; }
  .education-result-count { margin:0 0 8px; color:var(--lf-muted); font-size:14px; }
  .education-empty { padding:12px 15px; border:1px solid var(--lf-line); border-radius:8px; color:var(--lf-text); }
  .education-card-grid { display:grid; grid-template-columns:repeat(auto-fit,minmax(min(100%,235px),1fr)); gap:11px; }
  .education-card { min-width:0; padding:18px; border:1px solid var(--lf-line); border-top:3px solid var(--lf-brand-edge); border-radius:var(--lf-radius); background:linear-gradient(150deg,#211c14,var(--lf-surface) 65%); }
  .education-card-heading { display:flex; flex-wrap:wrap; gap:7px; margin-bottom:11px; color:var(--lf-accent-bright); font-size:12px; }
  .education-card-heading > span { padding:3px 7px; border:1px solid var(--lf-line); border-radius:7px; background:var(--lf-bg); }
  .education-card h3 { margin:0 0 9px; font-size:24px; }
  .education-card > p, .education-details { margin:0; color:var(--lf-muted); font-size:14px; line-height:1.6; }
  .education-expand { display:flex; align-items:center; justify-content:space-between; gap:9px; width:100%; min-height:44px; margin-top:12px; padding:8px 0; border:0; border-top:1px solid var(--lf-line); background:transparent; color:var(--lf-accent-bright); font-weight:700; text-align:left; cursor:pointer; }
  .education-expand span { font-size:20px; }
  .education-details { padding-top:10px; border-top:1px solid var(--lf-line); }
  .education-details h4 { margin:0 0 8px; color:var(--lf-text); }
  .education-details ul { padding-left:20px; margin:0 0 11px; }
  .education-details li { margin-bottom:7px; }
  .education-complete { margin-bottom:10px; }
  .education-complete[aria-pressed='true'] { border-color:#6b976f; background:#1b2820; color:#b5e5bb; }
  .education-conversation { padding:9px 12px; border-left:3px solid var(--lf-accent); background:var(--lf-bg); }
  .education-conversation p { margin:4px 0 0; }
</style>
