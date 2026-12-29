<script lang="ts">
  import PublicIcon from '../../../lib/public/PublicIcon.svelte';
</script>

<svelte:head>
  <title>Σύνδεση με τον σύλλογο | ΛΕΥΤΕΡΙΑ FC OS</title>
  <meta name="robots" content="noindex, nofollow" />
</svelte:head>

<main>
  <div class="entry">
    <header>
      <img src="/os/crest-192.png" alt="" width="80" height="80" />
      <h1>ΛΕΥΤΕΡΙΑ FC <span>OS</span></h1>
    </header>
    <p>Αν η εφαρμογή δεν άνοιξε, συνέχισε από τον περιηγητή σου.</p>
    <nav aria-label="Πρόσβαση στον σύλλογο">
      <a class="members" href="/app/login">
        <PublicIcon name="calendar" size={28} />
        <span><strong>Σύνδεση με κινητό</strong>Πρόγραμμα και ανακοινώσεις για παίκτες, γονείς, προπονητές και διοίκηση</span>
      </a>
      <a class="browser" href="/app">
        <PublicIcon name="users" size={26} />
        <span><strong>Συνέχεια στον ιστό</strong>Δες τα νέα και τους αγώνες του συλλόγου.</span>
      </a>
      <a class="website" href="/"><PublicIcon name="home" size={20} />Ιστοσελίδα συλλόγου</a>
    </nav>
  </div>
</main>

<style>
  main {
    min-height:100dvh;
    display:grid;
    place-items:center;
    padding:clamp(1rem,5vw,3rem);
    background:var(--club-ink);
    color:var(--club-paper);
  }
  .entry {width:min(100%,32rem);min-width:0;}
  header {display:flex;gap:1rem;align-items:center;}
  img {width:clamp(3.25rem,16vw,5rem);height:auto;object-fit:contain;}
  h1 {margin:0;font:700 clamp(1.75rem,7vw,2.75rem)/1.1 var(--club-font-display);}
  h1 span {color:var(--club-accent);}
  p {margin:1.5rem 0;font-size:1.0625rem;line-height:1.5;text-wrap:pretty;}
  nav {display:grid;gap:.875rem;}
  a {
    display:flex;gap:1rem;align-items:center;
    min-height:3rem;padding:1.125rem;
    color:inherit;text-decoration:none;line-height:1.45;overflow-wrap:anywhere;
  }
  a :global(svg) {flex-shrink:0;}
  strong {display:block;font:700 var(--club-title-size)/1.2 var(--club-font-body);margin-bottom:.25rem;}
  .members {color:var(--club-ink);background:var(--club-accent);}
  .browser {border:1px solid var(--club-paper);}
  .browser :global(svg),.website {color:var(--club-accent);}
  .website {justify-content:center;gap:.5rem;padding:.75rem;font-weight:600;}
  a:focus-visible {outline:3px solid var(--club-paper);outline-offset:4px;}
  a:hover strong,.website:hover {text-decoration:underline;text-underline-offset:.2em;}
</style>
