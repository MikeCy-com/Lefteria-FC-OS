const uuid=/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/;
const record=(x:unknown):x is Record<string,unknown>=>x!==null&&typeof x==='object'&&!Array.isArray(x);
const validId=(x:unknown):x is string=>typeof x==='string'&&uuid.test(x);
export const MAX_DRILL_IMAGE_BYTES=5*1024*1024;
export const validDrillImageFile=(file:{type:string;size:number})=>
  ['image/jpeg','image/png','image/webp'].includes(file.type)&&Number.isSafeInteger(file.size)&&file.size>0&&file.size<=MAX_DRILL_IMAGE_BYTES;
export function drillImagePath(drillId:string,version:number,imageId?:string):string {
  if(!validId(drillId)||!Number.isSafeInteger(version)||version<1||version>10000||
     (imageId!==undefined&&!validId(imageId)))throw Error('Invalid drill image identity');
  return '/api/admin/academy/drills/'+drillId+'/versions/'+version+'/images'+(imageId?'/'+imageId:'');
}
export type DrillImagePage={drill_id:string;drill_version:number;images:{image_id:string}[];next_offset:number|null};
export function validDrillImagePage(x:unknown,drillId:string,version:number,offset:number):x is DrillImagePage {
  if(!record(x)||Object.keys(x).length!==4||x.drill_id!==drillId||x.drill_version!==version||
     !Number.isSafeInteger(offset)||offset<0||offset>100000||!Array.isArray(x.images)||x.images.length>20||
     !(x.next_offset===null||(x.images.length===20&&x.next_offset===offset+20&&offset<=99980)))return false;
  const seen=new Set<string>();
  for(const image of x.images){if(!record(image)||Object.keys(image).length!==1||!validId(image.image_id)||seen.has(image.image_id))return false;seen.add(image.image_id);}
  return true;
}
export function validDrillImageUpload(x:unknown,drillId:string,version:number):boolean {
  return record(x)&&Object.keys(x).length===6&&x.drill_id===drillId&&x.drill_version===version&&validId(x.image_id)&&
    x.image_url===drillImagePath(drillId,version,x.image_id)&&
    [x.width,x.height].every(v=>Number.isSafeInteger(v)&&(v as number)>=1&&(v as number)<=1024);
}
