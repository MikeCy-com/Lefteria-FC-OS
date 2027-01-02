export const speechRate=16000;
export const captureSeconds=20;

/** Downsample as audio arrives. Keep one bounded PCM16 buffer, regardless of
 * the microphone's native sample rate. Fractional intervals cross callbacks. */
export class PcmCapture {
  private readonly data=new Int16Array(speechRate*captureSeconds);
  private sourceCount=0;
  private count=0;
  private sum=0;
  private interval=0;
  private boundary:number;
  readonly sourceRate:number;
  constructor(sourceRate:number){
    if(!Number.isFinite(sourceRate)||sourceRate<speechRate||sourceRate>192000)throw Error('Unsupported sample rate');
    this.sourceRate=sourceRate;
    this.boundary=Math.floor(sourceRate/speechRate);
  }
  get sourceLength(){return this.sourceCount;}
  get byteLength(){return this.data.byteLength;}
  append(input:Float32Array){
    if(this.sourceCount+input.length>this.sourceRate*captureSeconds)return false;
    for(const sample of input){
      this.sum+=Number.isFinite(sample)?sample:0;this.interval++;this.sourceCount++;
      if(this.sourceCount>=this.boundary){
        this.data[this.count++]=Math.max(-32768,Math.min(32767,Math.round(this.sum*32768/this.interval)));
        this.sum=0;this.interval=0;
        this.boundary=Math.floor((this.count+1)*this.sourceRate/speechRate);
      }
    }
    return true;
  }
  private begin(sourceStart:number){return Math.max(0,Math.min(this.count,Math.floor(sourceStart*speechRate/this.sourceRate)));}
  base64(sourceStart:number){
    const first=this.begin(sourceStart),bytes=new Uint8Array((this.count-first)*2),view=new DataView(bytes.buffer);
    for(let i=first;i<this.count;i++)view.setInt16((i-first)*2,this.data[i],true);
    let binary='';
    for(let i=0;i<bytes.length;i+=8192)binary+=String.fromCharCode(...bytes.subarray(i,i+8192));
    return btoa(binary);
  }
  floats(sourceStart:number){
    return Float32Array.from(this.data.subarray(this.begin(sourceStart),this.count),sample=>sample/32768);
  }
  clear(){this.data.fill(0);this.sourceCount=0;this.count=0;this.sum=0;this.interval=0;this.boundary=Math.floor(this.sourceRate/speechRate);}
}

/** Preserve every word, with a small first request and at most one prepared
 * next chunk in the caller. Sentence boundaries win over word boundaries. */
export function speechChunks(text:string):string[]{
  let rest=text.replace(/\s+/gu,' ').trim();
  if(!rest||rest.length>800)throw Error('Speech text limit');
  const chunks:string[]=[];
  while(rest.length>220){
    const window=rest.slice(0,221);
    const ends=[...window.matchAll(/[.!?;·…](?:\s|$)/gu)].map(match=>match.index+1).filter(index=>index>=60&&index<=220);
    const space=window.lastIndexOf(' ',220);
    let end=ends.at(-1)??(space>=60?space:220);
    // Avoid splitting a UTF-16 surrogate pair when a single token is long.
    if(/[\uD800-\uDBFF]/u.test(rest[end-1]))end--;
    chunks.push(rest.slice(0,end).trim());rest=rest.slice(end).trim();
  }
  if(rest)chunks.push(rest);
  return chunks;
}
