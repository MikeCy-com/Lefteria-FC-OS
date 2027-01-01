// This function runs inside the existing observer container. Keep it self-contained:
// only fixed reads on the private bridge, no links, redirects, cookies or outside traffic.
export async function simulateUsers(markers,request=fetch,now=()=>performance.now()){
  if(!Array.isArray(markers)||![1,2].includes(markers.length)||new Set(markers).size!==markers.length||
     markers.some(m=>typeof m!=='string'||!/^[0-9a-f]{32}$/.test(m)))return 'fixture';
  const start=now(),suite=AbortSignal.timeout(20000),stop=new AbortController();
  let step='home',signal;
  const check=ok=>{if(!ok)throw Error('Unconfirmed user journey');};
  async function read(name,url,type,limit,status=200){
    step=name;
    const began=now();
    signal=AbortSignal.any([suite,stop.signal,AbortSignal.timeout(6000)]);
    const response=await request(url,{method:'GET',credentials:'omit',redirect:'error',signal});
    const mime=response.headers.get('content-type')?.split(';')[0].trim();
    check(response.status===status&&!response.redirected&&type.includes(mime)&&response.body);
    if(status===401){
      check(!response.headers.has('set-cookie')&&
        response.headers.get('cache-control')?.split(',').some(v=>v.trim().toLowerCase()==='no-store'));
    }
    // Count decoded bytes even for compressed or chunked responses. Never log response bodies.
    let size=0;
    const chunks=[];
    for await(const chunk of response.body){
      size+=chunk.byteLength;
      check(size<=limit);
      chunks.push(chunk);
    }
    const text=new TextDecoder('utf-8',{fatal:true}).decode(Buffer.concat(chunks));
    const end=now();
    if(signal.aborted||end-began>=6000||end-start>=20000){
      step='slow';
      throw Error('Journey deadline exceeded');
    }
    return mime==='application/json'?JSON.parse(text):text;
  }
  try{
    const home=await read('home','http://web:3000/',['text/html'],1024*1024);
    check(/<main\b[^>]*\bid="public-main"/.test(home)&&home.includes('data-testid="home-page"'));
    const worker=await read('install','http://web:3000/app-service-worker.js',
      ['application/javascript','text/javascript'],65536);
    check(/self\.addEventListener\(['"]fetch['"]/.test(worker));
    for(const [index,org] of ['lefteria_fc','lefteria_fc_academy'].entries()){
      const polls=await read(index?'academy':'club','http://api:8080/api/public/polls?organization_id='+org,
        ['application/json'],16384);
      check(Array.isArray(polls)&&polls.length===(markers[index]?1:0));
      if(!polls.length)continue;
      const [poll]=polls;
      check(poll.organization_id===org&&poll.question==='Twin kit '+markers[index]&&
        poll.is_active===true&&poll.total_votes===0&&poll.user_vote===null&&
        Array.isArray(poll.options)&&poll.options.length===2&&
        poll.options.every((choice,i)=>choice.label===['Gold','Black'][i]&&choice.votes===0));
    }
    for(const [name,path] of [['mobile','mobile/polls?organization_id=lefteria_fc'],['admin','admin/auth/me']]){
      const denial=await read(name,'http://api:8080/api/'+path,['application/json'],2048,401);
      check(Object.keys(denial).sort().join(',')==='code,detail'&&denial.code==='not_authenticated'&&
        typeof denial.detail==='string'&&denial.detail.trim());
    }
    return 'verified';
  }catch{
    return signal?.aborted?'slow':step;
  }finally{stop.abort();}
}

// The observer has only the prior web image. Pass this fixed implementation as code
// and the synthetic identifiers separately on stdin. The host accepts a single label.
export const scenarioScript=`
import {readFileSync} from 'node:fs';
const markers=JSON.parse(readFileSync(0,'utf8'));
console.log(await (${simulateUsers.toString()})(markers));
`;
