export type Column<T> = {label:string; by?:(item:T)=>string|number};
export type ListOrder<T> = Required<Column<T>> & {descending?:boolean};
export type Facet<T> = {label:string; values:readonly (readonly [string,string])[]; by:(item:T)=>string};
const fold=(s:string)=>s.normalize('NFD').replace(/\p{M}/gu,'').toLocaleUpperCase('el').trim();
const collator=new Intl.Collator('el-CY',{numeric:true,sensitivity:'base'});

// All operations apply to the bounded, already authorized response. Never mutate the caller's order.
export function matchRecords<T>(rows:readonly T[], text:(item:T)=>string, query:string,
  facets:readonly Facet<T>[], filters:readonly string[], column?:Column<T>, descending=false){
  const words=fold(query).split(/\s+/).filter(Boolean);
  const matches=rows.filter(row=>{
    if(!facets.every((f,i)=>!filters[i]||f.by(row)===filters[i]))return false;
    if(!words.length)return true;
    const label=fold(text(row));
    return words.every(word=>label.includes(word));
  });
  const by=column?.by;
  if(by)matches.sort((a,b)=>{
    const x=by(a),y=by(b);
    const order=typeof x==='number'&&typeof y==='number'?x-y:collator.compare(String(x),String(y));
    return descending?-order:order;
  });
  return matches;
}

// For directories with server paging, operate on just this page and preserve its cursor.
export function orderRecords<T>(rows:readonly T[],order:ListOrder<T>|undefined,query='',text:(row:T)=>string=()=>''){
  return matchRecords(rows,text,query,[],[],order,order?.descending);
}

export function clearOnLeave(reset:()=>void){
  const hide=()=>{if(document.hidden)reset();};
  document.addEventListener('visibilitychange',hide);
  window.addEventListener('pagehide',reset);
  window.addEventListener('offline',reset);
  return ()=>{
    document.removeEventListener('visibilitychange',hide);
    window.removeEventListener('pagehide',reset);
    window.removeEventListener('offline',reset);
  };
}

export function recordsPage<T>(rows:readonly T[],page:number,size:10|20|40){
  const count=rows.length;
  const last=Math.max(0,Math.ceil(count/size)-1);
  const index=Math.max(0,Math.min(page,last));
  const offset=index*size;
  return {index,last,count,offset,items:rows.slice(offset,offset+size)};
}
