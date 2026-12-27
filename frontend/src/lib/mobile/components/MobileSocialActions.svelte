<script lang="ts">
  import {fanCreatorHref,type FanSocialPost} from '../fan-social.ts';

  let {post,busy,onLike,onComments,onFollow,onMark,onShare}:{
    post:FanSocialPost;busy:boolean;onLike:()=>void;onComments:()=>void;onFollow:()=>void;
    onMark:(kind:'save'|'repost')=>void;onShare:()=>void;
  }=$props();
  let failed=$state('');
  const signals=$derived(post.signals);
  const follows=$derived(signals?.relationship??'none');
  const pending=$derived(follows==='pending');
  const canFollow=$derived(!post.own&&!!post.author.member_id&&!!signals&&(signals.can_follow||follows!=='none'));
  const name=$derived(post.author.display_name);
  const initials=$derived(name.trim().split(/\s+/).slice(0,2).map(item=>item[0]).join('').toLocaleUpperCase('el-GR'));
  const title=$derived(pending?'Ακύρωση αιτήματος':follows==='active'?'Διακοπή ακολούθησης':'Ακολούθησε');
  const count=new Intl.NumberFormat('el-CY',{notation:'compact',maximumFractionDigits:1});
</script>

<div class="rail" role="group" aria-label="Ενέργειες ανάρτησης">
  <div class="identity" class:with-follow={canFollow}>
    <a class="portrait" href={post.own?'/app?tab=profile':fanCreatorHref(post.author.member_id)} aria-label={'Προφίλ · '+name}>
      {#if post.author.avatar_url&&post.author.avatar_url!==failed}
        <img src={post.author.avatar_url} alt="" width="50" height="50" loading="lazy" onerror={()=>failed=post.author.avatar_url??''}/>
      {:else}{initials||'Λ'}{/if}
    </a>
    {#if canFollow}
      <button type="button" class="follow" class:pending class:active={follows==='active'}
        disabled={busy} title={title} aria-label={title+' · '+name} onclick={onFollow}>
        <span aria-hidden="true">{pending?'…':follows==='active'?'✓':'+'}</span>
      </button>
    {/if}
  </div>
  <button type="button" class="action" disabled={busy} class:selected={post.liked} aria-pressed={post.liked}
    aria-label={'Μου αρέσει · '+post.likes_count} title="Μου αρέσει" onclick={onLike}>
    <svg aria-hidden="true" viewBox="0 0 24 24" fill={post.liked?'currentColor':'none'}>
      <path d="M12 21 3.6 12.7C-2 6.8 5.7-.9 11.4 4.8l.6.7.6-.7C18.3-.9 26 6.8 20.4 12.7Z"/>
    </svg>
    <small>{count.format(post.likes_count)}</small>
  </button>
  <button type="button" class="action" aria-label={'Σχόλια · '+post.comments_count} title="Σχόλια" onclick={onComments}>
    <svg aria-hidden="true" viewBox="0 0 24 24">
      <path d="M5 17a8 8 0 0 1-3-6C2 6 6.5 2.5 12 2.5S22 6 22 11s-4.5 8.5-10 8.5c-1.3 0-2.2-.1-3.1-.4L4 22Z"/>
      <path d="M7.5 11h.1m4.4 0h.1m4.4 0h.1" stroke-width="2.6"/>
    </svg>
    <small>{count.format(post.comments_count)}</small>
  </button>
  {#if signals?.can_repost||signals?.reposted}
    <button type="button" class="action" disabled={busy} class:selected={signals.reposted} aria-pressed={signals.reposted}
      title={signals.reposted?'Αναίρεση αναδημοσίευσης':'Αναδημοσίευση'}
      aria-label={(signals.reposted?'Αναίρεση αναδημοσίευσης':'Αναδημοσίευση')+' · '+signals.reposts_count}
      onclick={()=>onMark('repost')}>
      <svg aria-hidden="true" viewBox="0 0 24 24"><path d="m3 9 4-4 4 4M7 5v10a3 3 0 0 0 3 3h2m9-3-4 4-4-4m4 4V9a3 3 0 0 0-3-3h-2"/></svg>
      <small>{count.format(signals.reposts_count)}</small>
    </button>
  {/if}
  {#if signals}
    <button type="button" class="action bookmark" disabled={busy} class:selected={signals.saved} aria-pressed={signals.saved}
      aria-label={signals.saved?'Αφαίρεση από τα αποθηκευμένα':'Αποθήκευση μόνο για εμένα'}
      title={signals.saved?'Αφαίρεση από τα αποθηκευμένα':'Αποθήκευση μόνο για εμένα'} onclick={()=>onMark('save')}>
      <svg aria-hidden="true" viewBox="0 0 24 24" fill={signals.saved?'currentColor':'none'}><path d="M5 21.5V5c0-1.5.7-2.5 2-2.5h10c1.3 0 2 1 2 2.5v16.5l-7-5Z"/></svg>
    </button>
  {/if}
  {#if signals?.can_share}
    <button type="button" class="action" disabled={busy} aria-label="Κοινοποίηση σε φίλο ή άλλη εφαρμογή" title="Κοινοποίηση" onclick={onShare}>
      <svg aria-hidden="true" viewBox="0 0 24 24"><path d="m13 3 9 8-9 8v-4c-4.5 0-8.5 1-11 5C2.5 13 6 8 13 7Z"/></svg>
    </button>
  {/if}
</div>

<style>
  .rail{flex:none;display:flex;align-items:center;justify-content:space-evenly;gap:2px;box-sizing:border-box;min-height:62px;padding:2px 6px 6px;max-width:100%;overflow-x:auto;scrollbar-width:thin}
  button,.portrait{display:inline-flex;align-items:center;justify-content:center;box-sizing:border-box;border:0;font:inherit;color:var(--lf-text);background:transparent;cursor:pointer;text-decoration:none;touch-action:manipulation}
  button:disabled{opacity:.6;cursor:progress}
  .identity{position:relative;flex:none;width:48px;display:grid;place-items:center}
  .with-follow{padding-bottom:13px}
  .portrait{width:44px;height:44px;overflow:hidden;border-radius:50%;border:2px solid var(--lf-text);font:800 21px/1 var(--lf-heading);background:var(--lf-bg);box-shadow:0 0 0 2px var(--lf-brand-edge)}
  img{width:100%;height:100%;object-fit:cover}
  .follow{position:absolute;left:50%;transform:translateX(-50%);bottom:-8px;width:44px;height:44px;padding:0;align-items:center}
  .follow span{border-radius:50%;background:var(--lf-accent);color:var(--lf-on-accent);display:grid;place-items:center;width:25px;height:25px;font:800 22px/1 var(--lf-heading);border:2px solid var(--lf-bg)}
  .follow.active span,.follow.pending span{background:var(--lf-bg);border-color:var(--lf-accent);color:var(--lf-accent);font-size:16px}
  .action{flex:none;flex-direction:column;gap:3px;min-width:44px;min-height:46px;padding:4px}
  svg{width:25px;height:25px;stroke:currentColor;stroke-width:1.9;stroke-linecap:round;stroke-linejoin:round}
  svg:not([fill]){fill:none}
  .action.selected,button:hover{color:var(--lf-accent)}
  small{font-weight:750;font-size:12px;line-height:1;font-variant-numeric:tabular-nums}
  :focus-visible{outline:2px solid var(--lf-accent);outline-offset:2px}
  @container moment (min-height:480px) and (min-width:315px){
    .rail{position:absolute;inset:auto 7px max(16%,66px) auto;flex-direction:column;gap:5px;padding:6px;overflow:visible;z-index:2}
    .action{width:48px;min-height:46px;border-radius:var(--lf-radius);background:color-mix(in srgb,var(--lf-bg) 76%,transparent);box-shadow:0 1px 5px color-mix(in srgb,var(--lf-bg) 35%,transparent)}
    .identity{margin-bottom:5px}
    .action.selected{background:color-mix(in srgb,var(--lf-bg) 92%,transparent)}
  }
  @container moment (min-height:600px) and (min-width:350px){
    .rail{gap:10px;bottom:19%}.action{width:52px;min-height:50px}svg{width:28px;height:28px}
    .portrait{width:50px;height:50px}
  }
  @media(prefers-reduced-motion:no-preference){
    button{transition:transform .16s ease,color .16s ease}.action:active{transform:scale(.88)}
  }
</style>
