// One position per mounted app. No history URLs or private notification data
// are written to storage. Only currently rendered, published cards can resume.
const links = '[data-mobile-public-card]';
const cardFor = (href: string) => Array.from(document.querySelectorAll<HTMLAnchorElement>(links))
  .find(card => card.href === href);
const selector = (url: URL) => {
  const tab=url.searchParams.get('tab');
  return tab==='matches' ? url.searchParams.get('match') : tab==='news' ? url.searchParams.get('article') : null;
};

export function publicCardReturn() {
  let origin: { list:string; detail:string; top:number; scope:string } | undefined;
  let frame:number|undefined;
  return {
    leave(from:URL, to:URL, scope:string) {
      if(frame!==undefined)cancelAnimationFrame(frame);
      const card=selector(to) && cardFor(to.href);
      if(card)origin={list:from.href,detail:to.href,top:card.getBoundingClientRect().top,scope};
      else if(origin && (origin.detail!==from.href || origin.list!==to.href || origin.scope!==scope))origin=undefined;
    },
    arrive(from:URL,to:URL,scope:string) {
      if(!origin || origin.detail!==from.href || origin.list!==to.href || origin.scope!==scope)return;
      const {detail,top}=origin;
      origin=undefined;
      // Let the shell padding and browser scroll anchoring settle after a tab change.
      frame=requestAnimationFrame(()=>{ frame=requestAnimationFrame(()=>{
        frame=undefined;
        const card=cardFor(detail);
        if(!card || location.href!==to.href)return;
        card.focus({preventScroll:true});
        const bounds=card.getBoundingClientRect();
        // Re-anchor to the card even when a new story has changed its row.
        if(top>=0 && top<innerHeight-60)window.scrollBy({top:bounds.top-top,behavior:'instant'});
        else card.scrollIntoView({block:'center',behavior:'instant'});
      }); });
    },
    clear(){
      origin=undefined;
      if(frame!==undefined)cancelAnimationFrame(frame);
      frame=undefined;
    }
  };
}
