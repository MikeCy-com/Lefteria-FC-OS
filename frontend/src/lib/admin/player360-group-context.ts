// The player membership list and visible group directory are both server
// responses. Their intersection is the only permitted UI selection set.
// Actual attendance requests are still authorized by the existing API.
export function player360GroupChoices(membership:readonly string[],visible:readonly string[],fixedGroup:string|null):string[]{
 const allowed=new Set(visible);
 return [...new Set(membership)].filter(id=>allowed.has(id)&&(fixedGroup===null||fixedGroup===id));
}
export function player360ActiveGroup(choices:readonly string[],selected:string|null):string|null{
 if(selected!==null&&choices.includes(selected))return selected;
 return choices.length===1?choices[0]:null;
}
