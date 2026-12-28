<script lang="ts">
  let {origin,role}:{origin:string;role:'player'|'fan'}=$props();
</script>
<section class="app-surface">
  <div>
    <h2>Player<span>X</span></h2>
    <p>{role==='player'?'Η σχολή ποδοσφαίρου περιλαμβάνεται στη συμμετοχή σου στη ΛΕΥΤΕΡΙΑ.':'Πρόσβαση στα μαθήματα ποδοσφαίρου με συνδρομή.'}</p>
  </div>
  <a href={origin+'/auth/start'} rel="noreferrer">Άνοιγμα PlayerX</a>
</section>
<style>
  section{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:16px;border-inline-start:var(--lf-title-mark) solid var(--lf-accent);padding:20px}
  h2{margin:0;font:italic 800 2rem/1 var(--lf-heading)}
  span{color:var(--lf-accent)}
  p{margin:8px 0 0;max-width:48ch;line-height:1.55}
  a{display:inline-flex;align-items:center;padding:12px 18px;min-height:48px;text-decoration:none;color:var(--lf-on-accent);background:var(--lf-accent);font-weight:700}
</style>
