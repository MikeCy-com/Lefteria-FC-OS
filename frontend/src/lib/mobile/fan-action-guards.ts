import type {FanSocialPost, FanTarget} from './fan-social.ts';

export function confirmFollowChange(relationship:FanTarget['relationship']){
  if(relationship==='none')return true;
  return window.confirm(relationship==='pending'
    ?'Να ακυρωθεί το αίτημα ακολούθησης;'
    :'Να σταματήσεις να ακολουθείς αυτό το προφίλ;');
}

// A refreshed feed may reuse the same post ID with a different revision or owner.
export function deletionKey(actor:string|undefined,post:Pick<FanSocialPost,'id'|'revision'|'own'>){
  return actor&&post.own?JSON.stringify([actor,post.id,post.revision]):null;
}
