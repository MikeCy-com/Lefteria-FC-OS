import {catalogListHref,type CatalogScope} from './PublicCatalog.ts';

// A combined list needs both feeds. Offer explicit, independently loaded scopes
// without presenting a partial schedule as the complete club calendar.
export function eventRecovery(url:{pathname:string;searchParams:Pick<URLSearchParams,'get'|'getAll'>},status:number) {
  if(status!==503||url.pathname!=='/events')return null;
  const query=url.searchParams;
  if(['scope','when','type'].some(key=>query.getAll(key).length>1))return null;
  const scope=query.get('scope')??'all';
  const when=query.get('when')??'upcoming';
  const type=query.get('type')??'all';
  if(!['all','first_team','academy'].includes(scope)||
    (when!=='upcoming'&&when!=='past'&&when!=='all')||
    !/^[a-zA-Z0-9_-]{1,64}$/.test(type))return null;
  const options:{scope:CatalogScope;label:string}[]=[
    {scope:'first_team',label:'Εκδηλώσεις πρώτης ομάδας'},
    {scope:'academy',label:'Εκδηλώσεις Ακαδημίας'},
    {scope:null,label:'Εκδηλώσεις όλου του συλλόγου'}
  ];
  return options.filter(option=>(option.scope??'all')!==scope)
    .map(option=>({label:option.label,href:catalogListHref('events',option.scope,when,type)}));
}
