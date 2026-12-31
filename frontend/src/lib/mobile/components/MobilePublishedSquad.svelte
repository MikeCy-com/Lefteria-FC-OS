<script lang="ts">
  import ExpandableText from '../../ui/ExpandableText.svelte';
  import type {MobilePublicView} from '../../server/mobile-public-content';
  import type {MobileAuthController} from '../controller.ts';
  import {positionLabel} from '../../player-position';
  import {recordedNumber,statColumns} from '../../public/team-tables';
  import {searchKey} from '../../public/fixture-month';
  import {clubRouteSegment} from '../../public/public-urls';
  import {academyGroupSegment} from '../../public/academy-group-urls';
  import {publicAppHref} from '../navigation.ts';
  import MobilePlayerConnection from './MobilePlayerConnection.svelte';
  import PublicImage from '../../public/PublicImage.svelte';
  import MobileIcon from './MobileIcon.svelte';
  let {view,controller}:{view:Extract<MobilePublicView,{kind:'football'}>;controller?:MobileAuthController}=$props();
  const academy=$derived(view.organization==='lefteria_fc_academy');
  const scope=$derived<Record<string,string>>(academy?{organization_id:'lefteria_fc_academy'}:{});
  const roster=$derived(view.roster);
  const squad=$derived(roster?.group??roster?.squad);
  const person=$derived(roster?.person);
  const portraitTeam=$derived(squad??(person?(academy?
    roster?.groups.find(team=>person?.academy_group_ids.includes(team.id)):
    view.teams.find(team=>team.id===person?.team_id)):null));
  const params=$derived.by(()=>{
    const values:Record<string,string>={...scope};
    if(roster?.group)values.group=academyGroupSegment(roster.group);
    const key=roster?.squad&&clubRouteSegment('team',roster.squad);
    if(key)values.squad=key;
    return values;
  });
  const base=$derived(publicAppHref('team',params));
  const teams=$derived(academy?(roster?.groups??[]).map(group=>({name:group.name,href:publicAppHref('team',{...scope,group:academyGroupSegment(group)})}))
    :view.teams.flatMap(team=>{const key=clubRouteSegment('team',team);return key?[{name:team.name,href:publicAppHref('team',{squad:key})}]:[];}));
  let term=$state(''),position=$state('');
  const choices=$derived([...new Set(view.players.map(row=>row.position?positionLabel(row.position):'').filter(Boolean))]);
  const selected=$derived(choices.includes(position)?position:'');
  const items=$derived(view.players.filter(row=>(!selected||row.position&&positionLabel(row.position)===selected)&&
    searchKey([row.name,row.number,row.position&&positionLabel(row.position)].join(' ')).includes(searchKey(term.replace(/^#/,'')))));
  const stats=$derived(statColumns.flatMap(([key,label])=>{
    const value=recordedNumber(person?.statistics?.[key]);
    return value===null?[]:[{key,label,value}];
  }));
  function shirt(number:number|string){return (recordedNumber(number)??0)>0?'#'+number:'';}
</script>

<section class="squad" aria-label="Δημοσιευμένο ρόστερ">
  {#if !view.sectionsAvailable}
    <p role="status">Το ρόστερ δεν είναι διαθέσιμο.</p><a class="back" href={base}>Επαναφόρτωση ρόστερ</a>
  {:else if roster?.missing}
    <p role="status">Αυτό το προφίλ δεν είναι διαθέσιμο.</p><a class="back" href={base}>Πίσω στο ρόστερ</a>
  {:else if person}
    <a class="back" href={base}><MobileIcon name="back" size={18}/>{squad?.name??'Ρόστερ'}</a>
    <article class="dossier">
      <div class="banner">
        {#if portraitTeam?.banner_url}<PublicImage src={portraitTeam.banner_url} eager/>{/if}
        <span aria-hidden="true">{shirt(person.number)}</span>
      </div>
      <header>
        <div class="portrait"><PublicImage src={person.image_url} eager/></div>
        <div>
          <small>{portraitTeam?.name??(academy?'Ακαδημία':'ΛΕΥΤΕΡΙΑ FC')}</small>
          <h2>{person.name}</h2>
          <strong>{[shirt(person.number),person.position&&positionLabel(person.position)].filter(Boolean).join(' · ')}</strong>
        </div>
      </header>
      {#if controller&&!academy}
        {#key person.id}<MobilePlayerConnection {controller} player={person}/>{/key}
      {/if}
      {#if person.bio}<p class="bio"><ExpandableText text={person.bio} context={person.name}/></p>{/if}
      {#if stats.length}
        <h3>{academy?'Δημοσιευμένα ιστορικά στοιχεία':'Στατιστικά παίκτη'}</h3>
        <dl>{#each stats as stat (stat.key)}<div><dt>{stat.label}</dt><dd>{stat.value}</dd></div>{/each}</dl>
      {/if}
      {#if roster?.gallery.length}
        <h3>Φωτογραφίες</h3>
        <div class="gallery">
          {#each roster.gallery as image (image.id)}
            <figure><PublicImage src={image.image_url} alt={image.title}/>{#if image.description}<figcaption>{image.description}</figcaption>{/if}</figure>
          {/each}
        </div>
      {/if}
    </article>
    <a class="back" href={base}><MobileIcon name="users" size={18}/>Όλοι οι παίκτες</a>
  {:else}
    {#if teams.length}
      <nav class="selector" aria-label={academy?'Τμήματα Ακαδημίας':'Ομάδες'}>
        <a href={publicAppHref('team',scope)} aria-current={!squad?'page':undefined}>Όλοι</a>
        {#each teams as team}<a href={team.href} aria-current={team.href===base?'page':undefined}>{team.name}</a>{/each}
      </nav>
    {/if}
    {#each squad?[squad]:!academy?view.teams:[] as team}
      <div class="team">
        {#if team.banner_url}<PublicImage src={team.banner_url} eager/>{/if}
        <div><h2>{team.name}</h2>{#if team.description}<p><ExpandableText text={team.description} context={team.name}/></p>{/if}</div>
      </div>
    {/each}
    {#if view.players.length}
      <div class="controls">
        <label>Αναζήτηση παίκτη<input type="search" bind:value={term} aria-label="Όνομα ή αριθμός φανέλας" placeholder="Όνομα ή αριθμός"/></label>
        {#if choices.length>1}<label>Θέση<select aria-label="Θέση" value={selected} onchange={event=>position=event.currentTarget.value}>
          <option value="">Όλες οι θέσεις</option>{#each choices as item}<option>{item}</option>{/each}
        </select></label>{/if}
      </div>
      <strong aria-live="polite">Ρόστερ · {items.length}</strong>
      <div class="grid">
        {#each items as player,index (player.id)}
          {@const segment=clubRouteSegment('player',player)}
          <article class="tile">
            <PublicImage src={player.image_url} eager={index<2}/>
            <span>{shirt(player.number)}</span>
            <div>
              {#if player.position}<small>{positionLabel(player.position)}</small>{/if}
              <h3>{#if segment}<a href={publicAppHref('team',{...params,player:segment})}>{player.name} <MobileIcon name="arrow" size={16}/></a>{:else}{player.name}{/if}</h3>
            </div>
          </article>
        {:else}
          <button type="button" onclick={()=>{term='';position='';}}>Καθαρισμός φίλτρων</button>
        {/each}
      </div>
    {:else}<p role="status">Δεν έχουν δημοσιευτεί παίκτες σε αυτή την ομάδα.</p>{/if}
  {/if}
  <a class="back" href={publicAppHref('academy')}>Τμήματα Ακαδημίας <MobileIcon name="arrow" size={18}/></a>
</section>
<style>
  .squad,.dossier{display:grid;min-width:0;gap:16px;overflow-wrap:anywhere;grid-template-columns:minmax(0,1fr)}
  a,button{color:inherit;text-decoration:none}
  .back,.selector a,button,input,select{display:flex;align-items:center;gap:8px;min-height:46px;color:var(--lf-accent);font-weight:700}
  .selector,.controls{display:flex;overflow:auto;gap:8px}
  .selector a,input,select,button{padding:8px 12px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);background:var(--lf-surface);color:var(--lf-text);flex:none}
  .selector a[aria-current]{background:var(--lf-accent);color:var(--lf-on-accent)}
  .controls{flex-wrap:wrap;overflow:visible;gap:12px}
  .controls label{display:grid;flex:1 1 12rem;gap:6px;min-width:0;font-weight:650}
  .controls input,.controls select{min-width:0;width:100%;font:400 16px/1.2 var(--lf-body)}
  .grid{display:grid;gap:10px;grid-template-columns:repeat(auto-fill,minmax(min(100%,185px),1fr))}
  .tile,.team,.banner,.portrait{position:relative;overflow:hidden;border-radius:var(--lf-radius);isolation:isolate;background:linear-gradient(115deg,var(--lf-bg),var(--lf-accent-wash))}
  .tile,.team{display:flex;align-items:end;min-height:180px}
  .tile{width:100%;min-width:0;box-sizing:border-box;aspect-ratio:3/4;border-bottom:3px solid var(--lf-accent)}
  .team{min-height:clamp(160px,24vw,300px)}
  .tile :global(img),.team :global(img),.banner :global(img),.portrait :global(img){position:absolute;inset:0;width:100%;height:100%;object-fit:cover;object-position:center 20%;z-index:-2}
  .squad :global(img[data-fallback=true]){object-fit:contain;opacity:.5;padding:20%;box-sizing:border-box}
  .tile::before,.team::before,.banner::before{content:'';position:absolute;inset:0;z-index:-1;background:linear-gradient(transparent 25%,var(--lf-bg) 99%)}
  .team>div,.tile>div{padding:clamp(12px,2.4vw,24px);width:100%;min-width:0}
  .tile>span{position:absolute;top:8px;left:8px;padding:4px 8px;background:var(--lf-bg);color:var(--lf-accent);font:800 24px/1 var(--lf-heading)}
  .tile>span:empty{display:none}
  h2,h3,p{margin:0}h2,h3{font:800 clamp(26px,4.2vw,40px)/1.04 var(--lf-heading)}
  .tile h3{font-size:clamp(19px,3vw,26px)}
  .tile h3 a::after{content:'';position:absolute;inset:0}
  .tile:focus-within{outline:2px solid var(--lf-accent);outline-offset:2px}
  small,.dossier strong,.tile :global(svg){color:var(--lf-accent);font-weight:700}
  .banner{height:clamp(132px,32vw,290px)}
  .banner span{position:absolute;right:16px;bottom:0;color:var(--lf-accent);font:800 clamp(68px,16vw,144px)/1 var(--lf-heading)}
  .dossier header{display:grid;grid-template-columns:clamp(90px,24vw,180px) minmax(0,1fr);align-items:end;gap:16px}
  .portrait{aspect-ratio:4/5;margin-top:-72px;margin-left:12px;border:3px solid var(--lf-accent);background:var(--lf-surface)}
  .bio,.team p,figcaption{white-space:pre-line;line-height:1.55;font-size:15px;max-width:70ch;margin-top:8px}
  dl{display:grid;grid-template-columns:repeat(auto-fit,minmax(96px,1fr));gap:4px;margin:0}
  dl div{display:flex;flex-direction:column-reverse;align-items:center;gap:4px;padding:12px 4px;background:var(--lf-surface)}
  dt{font-size:13px}dd{font:800 34px/1 var(--lf-heading);color:var(--lf-accent);margin:0}
  .gallery{display:flex;gap:8px;overflow:auto;scroll-snap-type:x proximity}
  figure{margin:0;flex:0 0 min(90%,420px);scroll-snap-align:start}
  figure :global(img){width:100%;aspect-ratio:4/5;object-fit:contain;background:var(--lf-surface)}
  @media(max-width:580px){.grid{grid-template-columns:repeat(2,minmax(0,1fr))}}
</style>
