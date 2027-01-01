// A short, speaker-dependent template, never used as proof of identity.
// Keep only quantized spectral shapes. No audio, words or network calls.
type Pattern=number[][];
const key=(id:string)=>'zev.wake.v1.'+id;
const size=320,hop=160,bands=20;
const windowing=Array.from({length:size},(_,i)=>0.5-0.5*Math.cos(2*Math.PI*i/(size-1)));
const coefficients=Array.from({length:bands},(_,i)=>Array.from({length:4},(_,j)=>{
  const hz=700*(Math.pow(10,(i+(j+0.5)/4)*1.02/bands)-1)+110;
  return 2*Math.cos(2*Math.PI*hz/16000);
}));
export function pattern(samples:Float32Array,hz:number):Pattern|null{
  if(hz<16000||hz>192000||samples.length>4*hz)return null;
  const signal=new Float32Array(Math.floor(samples.length*16000/hz));
  for(let i=0,j=0;i<signal.length;i++){
    const end=Math.floor((i+1)*hz/16000),begin=j;
    let sum=0;
    for(;j<end;j++)sum+=samples[j];
    signal[i]=sum/(end-begin);
  }
  const powers:number[]=[];
  for(let i=0;i+size<=signal.length;i+=hop){
    let energy=0;
    for(let j=i;j<i+size;j++)energy+=signal[j]*signal[j];
    powers.push(energy/size);
  }
  const threshold=Math.max(0.000012,Math.max(...powers)*0.0015);
  const first=powers.findIndex(x=>x>=threshold),last=powers.findLastIndex(x=>x>=threshold);
  if(first<0||last-first<16||last-first>105)return null;
  const frames:Pattern=[],frame=new Float32Array(size);
  let gap=0;
  for(let i=Math.max(0,first-3);i<=Math.min(powers.length-1,last+3);i++){
    gap=powers[i]<threshold?gap+1:0;
    if(gap>12)return null;
    for(let j=0;j<size;j++){
      const n=i*hop+j;
      frame[j]=(signal[n]-0.88*(signal[n-1]??0))*windowing[j];
    }
    const logs=coefficients.map(group=>{
      let power=0;
      for(const c of group){
        let a=0,b=0;
        for(let j=0;j<size;j++){
          const next=frame[j]+c*a-b;
          b=a;a=next;
        }
        power+=a*a+b*b-c*a*b;
      }
      return Math.log(1e-8+power);
    });
    const mean=logs.reduce((a,b)=>a+b)/bands;
    const norm=Math.hypot(...logs.map(x=>x-mean));
    if(!Number.isFinite(norm))return null;
    if(norm<0.01)continue;
    frames.push(logs.map(x=>Math.round(32*(x-mean)/norm)));
  }
  return frames.length>=17?frames:null;
}

// Dynamic time warping tolerates modest changes in speaking speed.
export function distance(a:Pattern,b:Pattern){
  if(Math.min(a.length,b.length)<0.63*Math.max(a.length,b.length))return Infinity;
  let previous=new Float64Array(b.length+1).fill(Infinity);
  previous[0]=0;
  for(const x of a){
    const row=new Float64Array(b.length+1).fill(Infinity);
    for(let j=1;j<=b.length;j++){
      const y=b[j-1];
      let d=0;
      for(let k=0;k<bands;k++)d+=(x[k]-y[k])**2;
      row[j]=d/2048+Math.min(previous[j-1],previous[j]+0.08,row[j-1]+0.08);
    }
    previous=row;
  }
  return previous[b.length]/Math.max(a.length,b.length);
}

export function forgetWake(w:Window,userId:string){
  try{w.localStorage.removeItem(key(userId));return true;}catch{return false;}
}

function valid(value:unknown):value is Pattern{
  return Array.isArray(value)&&value.length>=17&&value.length<=112&&value.every(row=>
    Array.isArray(row)&&row.length===bands&&row.every(x=>Number.isInteger(x)&&Math.abs(x)<=32));
}

export function createWakeDetector(w:Window,userId:string,returning:boolean,hint:(s:string)=>void){
  if(!userId)return null;
  let reference:Pattern|null=null;
  try{
    if(returning){
      const stored=w.localStorage.getItem(key(userId));
      if(!stored||stored.length>12000)return null;
      const parsed:unknown=JSON.parse(stored);
      if(!valid(parsed))return null;
      reference=parsed;
    }else{
      w.localStorage.removeItem(key(userId));
      hint('Σε ήσυχο χώρο, πες μόνο «Zev» μία φορά για να μάθω τη φωνή σου.');
    }
  }catch{return null;}
  return (samples:Float32Array,hz:number)=>{
    const candidate=pattern(samples,hz);
    if(!candidate){
      if(!reference)hint('Δεν ξεχώρισα τη λέξη. Πες ξανά μόνο «Zev» σε ήσυχο χώρο.');
      return false;
    }
    if(reference)return distance(reference,candidate)<0.18;
    try{w.localStorage.setItem(key(userId),JSON.stringify(candidate));}
    catch{
      hint('Δεν αποθηκεύτηκε το μοτίβο σε αυτή τη συσκευή.');
      throw Error('Wake preference unavailable');
    }
    reference=candidate;
    hint('');
    return true;
  };
}
