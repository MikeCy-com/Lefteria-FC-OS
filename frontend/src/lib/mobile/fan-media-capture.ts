import {FAN_VIDEO_INPUT_BYTES,FAN_VIDEO_SECONDS,fanSocialFileError} from './fan-social.ts';

/** Browser codecs differ: negotiate rather than assuming Chromium's WebM or Safari's MP4. */
export const fanRecordingTypes=['video/mp4;codecs=avc1.42E01E,mp4a.40.2','video/webm;codecs=vp8,opus','video/webm;codecs=vp9,opus','video/mp4','video/webm'] as const;
export function selectFanRecordingType(supported:(value:string)=>boolean):string|null {
  return fanRecordingTypes.find(type=>supported(type))??null;
}
export type FanCapture = {stream:MediaStream;stop:()=>void;cancel:()=>void;result:Promise<File|null>};
export type FanCaptureOptions = {audio:boolean;facingMode:'user'|'environment';signal:AbortSignal;onSeconds:(seconds:number)=>void};
/** Called only after an explicit record action. Every exit stops every camera/mic track. */
export async function startFanCapture(options:FanCaptureOptions):Promise<FanCapture> {
  if(!globalThis.isSecureContext||!navigator.mediaDevices?.getUserMedia||typeof MediaRecorder==='undefined')
    throw new Error('Η κάμερα δεν είναι διαθέσιμη εδώ. Χρησιμοποίησε την επιλογή αρχείου από τη συσκευή σου.');
  const mimeType=selectFanRecordingType(type=>MediaRecorder.isTypeSupported(type));
  if(!mimeType)throw new Error('Η εγγραφή δεν υποστηρίζεται σε αυτόν τον browser. Επίλεξε έτοιμο βίντεο από τη συσκευή σου.');
  const stream=await navigator.mediaDevices.getUserMedia({audio:options.audio,video:{facingMode:{ideal:options.facingMode},width:{ideal:1920},height:{ideal:1080},frameRate:{ideal:30,max:30}}});
  const closeTracks=()=>stream.getTracks().forEach(track=>track.stop());
  if(options.signal.aborted){closeTracks();throw new DOMException('Η εγγραφή ακυρώθηκε.','AbortError');}
  let recorder:MediaRecorder;
  try{recorder=new MediaRecorder(stream,{mimeType,videoBitsPerSecond:4_000_000,audioBitsPerSecond:128_000});}
  catch(error){closeTracks();throw error;}
  let cancelled=false,settled=false,bytes=0;
  const chunks:Blob[]=[];
  let resolve:(value:File|null)=>void,reject:(reason:unknown)=>void;
  const result=new Promise<File|null>((yes,no)=>{resolve=yes;reject=no;});
  const start=performance.now();
  const cleanup=()=>{clearInterval(timer);clearTimeout(deadline);options.signal.removeEventListener('abort',cancel);closeTracks();};
  const finish=(error?:unknown)=>{
    if(settled)return;settled=true;cleanup();
    if(error){reject(error);return;}
    if(cancelled){resolve(null);return;}
    const type=(recorder.mimeType||mimeType).split(';')[0];
    const file=new File(chunks,['lefteria',Date.now()].join('-')+(type==='video/mp4'?'.mp4':'.webm'),{type});
    const invalid=fanSocialFileError(file);
    if(invalid)reject(new Error(invalid));else resolve(file);
  };
  const stop=()=>{if(recorder.state!=='inactive')recorder.stop();};
  function cancel(){cancelled=true;try{stop();}finally{closeTracks();if(recorder.state==='inactive')finish();}}
  const timer=setInterval(()=>options.onSeconds(Math.min(FAN_VIDEO_SECONDS,Math.floor((performance.now()-start)/1000))),250);
  // Leave room for queued frames/audio tail; the server's actual 60s limit is authoritative.
  const deadline=setTimeout(stop,(FAN_VIDEO_SECONDS-1)*1000);
  recorder.addEventListener('dataavailable',event=>{
    if(!event.data.size||cancelled)return;
    bytes+=event.data.size;
    if(bytes>FAN_VIDEO_INPUT_BYTES){cancelled=true;stop();finish(new Error('Η εγγραφή ξεπέρασε τα 50 MiB. Δοκίμασε μικρότερο βίντεο.'));return;}
    chunks.push(event.data);
  });
  recorder.addEventListener('stop',()=>finish(),{once:true});
  recorder.addEventListener('error',()=>{cancelled=true;finish(new Error('Η εγγραφή διακόπηκε. Δοκίμασε ξανά ή επίλεξε αρχείο.'));},{once:true});
  options.signal.addEventListener('abort',cancel,{once:true});
  try{recorder.start(1000);}catch(error){finish(error);}
  options.onSeconds(0);
  return {stream,stop,cancel,result};
}
