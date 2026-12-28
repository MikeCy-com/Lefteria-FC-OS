import type { components } from '../../api/schema';
type S=components['schemas'];
export type Business=S['FootVersBusiness'];
export type Campaign=S['FootVersCampaign'];
export type World=S['FootVersWorldView'];
export type Presence=S['FootVersPresence'];
export type Review=S['FootVersReviewRequest'];
export type Settings=S['FootVersSettings'];
export type AlertStatus=S['FootVersAlertStatus'];

export const categories={cafe:'Καφέ',restaurant:'Εστιατόριο',sport:'Αθλητισμός',other:'Άλλο'} as const;
export const category=(key:string)=>categories[key as keyof typeof categories]??categories.other;
const labels:Record<string,string>={
  pending:'Σε αναμονή',approved:'Εγκεκριμένη',rejected:'Απορρίφθηκε',revoked:'Αποσύρθηκε',
  quoted:'Αναμονή πληρωμής',active:'Ενεργή',expired:'Έληξε',accepted:'Επιβεβαιώθηκε',cancelled:'Ακυρώθηκε',declined:'Δεν έγινε δεκτή'
};
export const stateLabel=(key:string)=>labels[key]??'Μη διαθέσιμη';
export const money=(cents:number|string)=>new Intl.NumberFormat('el-CY',{currency:'EUR',style:'currency'}).format(Number(cents)/100);
export const when=(date:string)=>new Date(date).toLocaleString('el-CY',{dateStyle:'medium',timeStyle:'short'});
export const promotion=(key:string)=>key==='listing'?'Προβολή στον χάρτη':'Διαφήμιση';
export const running=(c:Campaign,now:number)=>c.sponsored===true && c.state==='active' &&
  !!c.expires_at && Date.parse(c.expires_at)>now;

// Keep the owner's non-public controls, including withdrawal. Never turn an
// expired venue or meeting into an invitation. Only a fresh server projection
// can authorize a participant to decline or cancel during a temporary hold.
export function withoutPlacements(world:World, allowHeld=false):World {
  const held=allowHeld && world.paid_delivery_until===null && world.meetups_enabled && world.paid_listings
    && Array.isArray(world.held_meetups) ? world.held_meetups : [];
  return {
    ...world,paid_delivery_until:null,meetups:[],
    businesses:world.businesses.filter(b=>b.mine).map(b=>({...b,
      campaigns:b.campaigns.map(c=>({...c,sponsored:false}))
    })),
    held_meetups:held.filter(row=>row && (row.state==='pending'||row.state==='accepted') &&
        typeof row.incoming==='boolean' && row.id && row.member_id && row.display_name)
      .map(({id,member_id,display_name,starts_at,incoming,state})=>({id,member_id,display_name,starts_at,incoming,state}))
  };
}
