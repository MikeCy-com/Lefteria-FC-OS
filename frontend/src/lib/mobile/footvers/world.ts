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
