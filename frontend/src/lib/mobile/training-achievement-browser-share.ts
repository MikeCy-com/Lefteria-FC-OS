import {authorizedEducationalShareCard,renderAuthorizedEducationalSharePng,type ShareCardFormat} from './training-achievement-share-card.ts';
import type {EducationCode} from './training-achievements.ts';

type ShareAction='share'|'download'|'copy';
export type ShareResult='share-sheet-completed'|'download-requested'|'caption-copied'|'cancelled'|'unsupported'|'gesture-expired'|'denied'|'failed';
export type ShareCapability={
  isCurrent:()=>boolean;
  authorize:(code:EducationCode,format:ShareCardFormat)=>Promise<unknown>;
};

// The caller supplies a session-bound server capability. No authorization
// is persisted locally and no export is initiated by preparation alone.
// This helper must only be wired to the reviewed private export API.
export async function prepareEducationalShare(capability:ShareCapability,code:EducationCode,format:ShareCardFormat){
  if(typeof document==='undefined'||typeof navigator==='undefined'||!capability.isCurrent())return null;
  let response:unknown;
  try{response=await capability.authorize(code,format);}catch{return null;}
  if(!capability.isCurrent())return null;
  const card=authorizedEducationalShareCard(response,code,format);
  if(!card)return null;
  let png:Blob|null;
  try{png=await renderAuthorizedEducationalSharePng(response,code,format);}catch{return null;}
  if(!png||png.size===0||png.type!=='image/png'||!capability.isCurrent())return null;
  const {filename,caption,width,height}=card;
  const file=new File([png],filename,{type:'image/png',lastModified:0});
  const hidden=()=>document.visibilityState==='hidden';
  const previewUrl=URL.createObjectURL(file);
  let disposed=false,busy=false;
  function dispose(){
    if(!disposed){disposed=true;URL.revokeObjectURL(previewUrl);}
  }
  async function perform(action:ShareAction):Promise<ShareResult>{
    if(disposed||busy||!capability.isCurrent()||hidden())return 'denied';
    if(action!=='share'&&action!=='download'&&action!=='copy')return 'denied';
    busy=true;
    try{
      // Revalidate immediately before EVERY outward action, even if a
      // previous preview was authorized. Withdrawal or a role switch wins.
      const current=await capability.authorize(code,format);
      if(disposed||!capability.isCurrent()||hidden()||
        !authorizedEducationalShareCard(current,code,format)){dispose();return 'denied';}
      if(action==='share'){
        const data:ShareData={files:[file],text:caption};
        if(typeof navigator.share!=='function'||typeof navigator.canShare!=='function'||!navigator.canShare(data))return 'unsupported';
        // Fresh authorization can outlast the click's transient activation.
        // Never bypass it or infer activation from a native denial.
        if(navigator.userActivation?.isActive===false)return 'gesture-expired';
        await navigator.share(data);
        // This is completion of the native sheet, not proof of publication.
        return 'share-sheet-completed';
      }
      if(action==='copy'){
        if(!navigator.clipboard?.writeText)return 'unsupported';
        await navigator.clipboard.writeText(caption);
        return 'caption-copied';
      }
      const link=document.createElement('a');
      link.href=previewUrl;link.download=filename;
      link.rel='noopener';link.click();
      return 'download-requested';
    }catch(error){
      if(error instanceof Error&&error.name==='AbortError')return 'cancelled';
      return 'failed';
    }finally{busy=false;}
  }
  // The host must dispose on unmount, session/role change or navigation.
  // Never auto-download after a cancelled/unsupported native share.
  return Object.freeze({previewUrl,caption,width,height,perform,dispose});
}
