export type CatreenPlayback={speaking:boolean;jaw:number};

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
