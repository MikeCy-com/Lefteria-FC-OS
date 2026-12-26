// Stable same-origin asset references only. Never accept arbitrary URLs returned
// by an upload response; the server remains the source of ownership and visibility.
const assetId=/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/;
const variants=['original','large','medium','small'];
export function managedWebsiteMediaUrl(value:unknown):string|null {
  if(typeof value!=='string'||value.trim()!==value)return null;
  return /^\/api\/media\/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\/(original|large|medium|small)$/.test(value)?value:null;
}
export function validWebsiteMediaAlt(value:unknown):value is string {
  return typeof value==='string'&&value.length<=500&&!!value.trim()&&!/[\u0000-\u001f\u007f-\u009f]/.test(value);
}
export function parseWebsiteMediaUpload(value:unknown):{url:string;asset_id:string;variant:string}|null {
  if(!value||typeof value!=='object'||Array.isArray(value))return null;
  const item=value as Record<string,unknown>;
  if(typeof item.asset_id!=='string'||!assetId.test(item.asset_id)||typeof item.variant!=='string'||
     !variants.includes(item.variant)||item.url!=='/api/media/'+item.asset_id+'/'+item.variant||
     !['image/jpeg','image/png','image/webp'].includes(String(item.content_type))||
     !Number.isSafeInteger(item.width)||!Number.isSafeInteger(item.height)||
     Number(item.width)<1||Number(item.height)<1||Number(item.width)>8192||Number(item.height)>8192||
     Number(item.width)*Number(item.height)>16_000_000)return null;
  return {url:item.url as string,asset_id:item.asset_id,variant:item.variant};
}
export function websiteMediaUploadError(status:number):string {
  if(status===413)return 'Η εικόνα ή ο διαθέσιμος χώρος υπερβαίνει το επιτρεπόμενο όριο.';
  if(status===422)return 'Η εικόνα ή η περιγραφή δεν είναι έγκυρη. Επιλέξτε JPEG, PNG ή WebP.';
  if(status===409)return 'Η μεταφόρτωση συγκρούστηκε με προηγούμενη ενέργεια. Ακυρώστε και επιλέξτε ξανά.';
  if(status===404)return 'Η σελίδα δεν βρέθηκε. Ανανεώστε τη λίστα.';
  return 'Η μεταφόρτωση δεν ολοκληρώθηκε. Μπορείτε να δοκιμάσετε ξανά.';
}
