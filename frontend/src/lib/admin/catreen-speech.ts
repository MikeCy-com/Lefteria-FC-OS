export type CatreenVisemeFrame={timeMs:number;a:number;e:number;i:number;o:number;u:number};
export type CatreenPlayback={speaking:boolean;jaw:number;visemeA?:number;visemeE?:number;visemeI?:number;visemeO?:number;visemeU?:number};

/** Validate optional provider-supplied speech-aligned visemes. This never
 * manufactures phonemes from PCM or transcripts. */
export function validateVisemeTimeline(value:unknown,durationSeconds:number):CatreenVisemeFrame[]{
  if(!Array.isArray(value)||value.length===0||value.length>500||!Number.isFinite(durationSeconds)||durationSeconds<=0)return [];
  const frames:CatreenVisemeFrame[]=[];
  let previous=-1;
  for(const item of value){
    if(!item||typeof item!=='object')return [];
    const row=item as Record<string,unknown>;
    const timeMs=row.timeMs;
    const values=[row.a,row.e,row.i,row.o,row.u];
    if(typeof timeMs!=='number'||!Number.isFinite(timeMs)||timeMs<0||timeMs>durationSeconds*1000||
      timeMs<=previous||values.some(v=>typeof v!=='number'||!Number.isFinite(v)||v<0||v>1))return [];
    frames.push({timeMs,a:row.a as number,e:row.e as number,i:row.i as number,o:row.o as number,u:row.u as number});
    previous=timeMs;
  }
  return frames;
}

/** Sample the real speech provider's time-aligned viseme marks. No marks means
 * no invented vowel shapes; the separate PCM jaw envelope remains available. */
export function sampleVisemeTimeline(frames:CatreenVisemeFrame[],seconds:number){
  if(!frames.length||!Number.isFinite(seconds)||seconds<0)return {visemeA:0,visemeE:0,visemeI:0,visemeO:0,visemeU:0};
  const t=seconds*1000;
  let right=frames.findIndex(frame=>frame.timeMs>=t);
  if(right<0)right=frames.length;
  const left=frames[Math.max(0,right-1)],next=frames[Math.min(frames.length-1,right)];
  if(!left||!next)return {visemeA:0,visemeE:0,visemeI:0,visemeO:0,visemeU:0};
  const span=next.timeMs-left.timeMs,ratio=span>0?Math.max(0,Math.min(1,(t-left.timeMs)/span)):0;
  const mix=(key:'a'|'e'|'i'|'o'|'u')=>left[key]+(next[key]-left[key])*ratio;
  return {visemeA:mix('a'),visemeE:mix('e'),visemeI:mix('i'),visemeO:mix('o'),visemeU:mix('u')};
}

/** Approximate mouth opening from the samples currently playing. This is not
 * phoneme/viseme alignment and retains no audio or transcript of its own. */
export function playbackJaw(buffer:Pick<AudioBuffer,'sampleRate'|'length'|'numberOfChannels'|'getChannelData'>,seconds:number):number{
  if(!Number.isFinite(seconds)||seconds<0||!Number.isFinite(buffer.sampleRate)||buffer.sampleRate<1||
    !Number.isSafeInteger(buffer.length)||buffer.length<1||buffer.numberOfChannels<1)return 0;
  const start=Math.floor(seconds*buffer.sampleRate);
  if(start>=buffer.length)return 0;
  let power=0,count=0;
  for(let channel=0;channel<Math.min(buffer.numberOfChannels,2);channel++){
    const samples=buffer.getChannelData(channel),end=Math.min(start+512,buffer.length,samples.length);
    for(let i=start;i<end;i+=4){const sample=samples[i];if(Number.isFinite(sample)){power+=sample*sample;count++;}}
  }
  return count?Math.min(1,Math.sqrt(power/count)*5):0;
}