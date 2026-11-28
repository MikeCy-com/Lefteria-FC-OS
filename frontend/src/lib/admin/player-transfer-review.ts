export type GroupPlacement={cityId:string;locationId:string;cityName:string;locationName:string};
export type AssignmentDelta={added:string[];removed:string[];retained:string[]};
export function assignmentDelta(previous:string[],desired:string[]):AssignmentDelta{
 const before=new Set(previous),after=new Set(desired);
 return {added:[...after].filter(id=>!before.has(id)).sort(),removed:[...before].filter(id=>!after.has(id)).sort(),retained:[...before].filter(id=>after.has(id)).sort()};
}
export function assignmentReviewKey(owner:string,actor:string,player:string,delta:AssignmentDelta):string{
 return JSON.stringify([owner,actor,player,delta.added,delta.removed,delta.retained]);
}
export function readGroupPlacements(raw:unknown,visibleIds:string[]):Record<string,GroupPlacement>|null{
 if(!raw||typeof raw!=='object'||Array.isArray(raw))return null;
 const data=raw as Record<string,unknown>;
 if(data.organization_id!=='lefteria_fc_academy'||!Array.isArray(data.cities)||!Array.isArray(data.locations)||
   !Array.isArray(data.groups)||data.groups.length>3000||data.cities.length>3000||data.locations.length>3000)return null;
 const cities=new Map<string,string>(),locations=new Map<string,{cityId:string;name:string}>(),visible=new Set(visibleIds);
 for(const row of data.cities)if(row&&typeof row.id==='string'&&typeof row.name==='string'&&row.is_active===true){
   if(cities.has(row.id))return null;cities.set(row.id,row.name);
 }
 for(const row of data.locations)if(row&&typeof row.id==='string'&&typeof row.name==='string'&&typeof row.city_id==='string'&&row.is_active===true&&cities.has(row.city_id)){
   if(locations.has(row.id))return null;locations.set(row.id,{cityId:row.city_id,name:row.name});
 }
 const result:Record<string,GroupPlacement>=Object.create(null);
 for(const row of data.groups){
   if(!row||typeof row.id!=='string'||!visible.has(row.id)||typeof row.city_id!=='string'||typeof row.location_id!=='string')continue;
   const site=locations.get(row.location_id),city=cities.get(row.city_id);
   if(!site||site.cityId!==row.city_id||!city)continue;
   if(Object.hasOwn(result,row.id))return null;
   result[row.id]={cityId:row.city_id,locationId:row.location_id,cityName:city,locationName:site.name};
 }
 return result;
}
