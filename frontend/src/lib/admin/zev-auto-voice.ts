import {hasNativeVoiceBridge,nativeVoiceRoute} from './zev-native-route.ts';
import {canOpenZev,type ZevUser} from './zev-access.ts';
import type {VoiceLanguage} from './zev-voice.ts';

type Session={user:ZevUser & {id:string};expires_at:string};
export const preferenceKey=(userId:string)=>'zev.auto.voice.v1.'+userId;

/** No credentials, transcripts or recordings. Absence, invalid values and
 * storage failures must always mean no permission to start automatically. */
export function rememberedLanguage(w:Window,userId:string):VoiceLanguage|null{
  try{
    const value=userId&&w.localStorage.getItem(preferenceKey(userId));
    return value==='el-GR'||value==='en-US'?value:null;
  }catch{return null;}
}
export function rememberVoice(w:Window,userId:string,language:VoiceLanguage|null){
  if(!userId)return false;
  try{
    if(language)w.localStorage.setItem(preferenceKey(userId),language);
    else w.localStorage.removeItem(preferenceKey(userId));
    return true;
  }catch{return false;}
}

export function validVoiceSession(userId:string,session:Session|null|undefined,now=Date.now()){
  return !!userId&&session?.user?.id===userId&&Date.parse(session.expires_at)>now&&canOpenZev(session.user);
}

/** A return visit must never cause a browser or OS permission prompt. The
 * Android bridge independently checks the saved grant and current OS state. */
export async function canResumeVoice(w:Window):Promise<boolean>{
  if(w.document.hidden||w.top!==w||!w.isSecureContext)return false;
  if(hasNativeVoiceBridge(w)){
    const bridge=(w as Window & {LefteriaZevAuto?:{postMessage?:unknown}}).LefteriaZevAuto;
    return nativeVoiceRoute(w)&&typeof bridge?.postMessage==='function';
  }
  try{
    const mic=await w.navigator.permissions.query({name:'microphone' as PermissionName});
    return mic.state==='granted'&&!w.document.hidden;
  }catch{return false;}
}
