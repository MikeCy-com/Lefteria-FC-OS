export const speechRate=16000;
export const captureSeconds=20;
const captureBytes=speechRate*captureSeconds*2;
const pageBytes=12288;
const encodingBytes=3072;

/** Downsample as audio arrives, allocating PCM pages only when used. A turn
 * owns at most 640 KB, regardless of microphone rate or session duration.
 * Fractional sample intervals cross both callbacks and storage pages. */
export class PcmCapture {
  private readonly pages:(Uint8Array|undefined)[]=[];
  private readonly views:(DataView|undefined)[]=[];
  private firstPage=0;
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
  get byteLength(){return this.pages.reduce((bytes,page)=>bytes+(page?.byteLength??0),0);}
  append(input:Float32Array){
    if(this.sourceCount+input.length>this.sourceRate*captureSeconds)return false;
    for(const sample of input){
      this.sum+=Number.isFinite(sample)?sample:0;this.interval++;this.sourceCount++;
      if(this.sourceCount>=this.boundary){
        const offset=this.count*2,page=Math.floor(offset/pageBytes);
        if(!this.pages[page]){
          const bytes=new Uint8Array(Math.min(pageBytes,captureBytes-page*pageBytes));
          this.pages[page]=bytes;this.views[page]=new DataView(bytes.buffer);
        }
        this.views[page]!.setInt16(offset%pageBytes,
          Math.max(-32768,Math.min(32767,Math.round(this.sum*32768/this.interval))),true);
        this.count++;
        this.sum=0;this.interval=0;
        this.boundary=Math.floor((this.count+1)*this.sourceRate/speechRate);
      }
    }
    return true;
  }
  /** While waiting for the existing speech gate, retain only the needed
   * pre-roll. Preserve absolute offsets and fractional resampling state. */
  retainFrom(sourceStart:number){
    if(!Number.isFinite(sourceStart))throw Error('Invalid capture offset');
    const sample=Math.max(0,Math.min(this.count,Math.floor(sourceStart*speechRate/this.sourceRate)));
    const first=Math.max(this.firstPage,Math.floor(sample*2/pageBytes));
    for(let page=this.firstPage;page<first;page++){
      this.pages[page]?.fill(0);this.pages[page]=undefined;this.views[page]=undefined;
    }
    this.firstPage=first;
  }
  private begin(sourceStart:number){
    return Math.max(this.firstPage*pageBytes/2,Math.min(this.count,Math.floor(sourceStart*speechRate/this.sourceRate)));
  }
  base64(sourceStart:number){
    // Encode directly from the stored little-endian bytes. Do not construct
    // another whole PCM buffer or a whole-clip binary string. Keep intermediate
    // blocks divisible by three so padding appears only at the end, including
    // when the requested start or final sample crosses a page boundary.
    const end=this.count*2,parts:string[]=[];
    let position=this.begin(sourceStart)*2,binary='';
    while(position<end){
      const page=this.pages[Math.floor(position/pageBytes)]!,offset=position%pageBytes;
      const take=Math.min(encodingBytes-binary.length,page.length-offset,end-position);
      binary+=String.fromCharCode(...page.subarray(offset,offset+take));
      position+=take;
      if(binary.length===encodingBytes){parts.push(btoa(binary));binary='';}
    }
    if(binary)parts.push(btoa(binary));
    // The existing JSON API still requires a complete base64 string. This is
    // a bounded transport allocation, not part of the retained PCM byte count.
    return parts.join('');
  }
  floats(sourceStart:number){
    const first=this.begin(sourceStart),samples=new Float32Array(this.count-first);
    for(let i=first;i<this.count;i++){
      const offset=i*2;
      samples[i-first]=this.views[Math.floor(offset/pageBytes)]!.getInt16(offset%pageBytes,true)/32768;
    }
    return samples;
  }
  clear(){
    for(const page of this.pages)page?.fill(0);
    this.pages.length=0;this.views.length=0;this.firstPage=0;
    this.sourceCount=0;this.count=0;this.sum=0;this.interval=0;this.boundary=Math.floor(this.sourceRate/speechRate);
  }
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
