export const educationalCatalog=[
  {code:'first_lesson',target:1,icon:'book',title:'Πρώτο μάθημα',instruction:'Ολοκλήρωσε το πρώτο σου μάθημα.'},
  {code:'first_assessment',target:1,icon:'check',title:'Πρώτη αξιολόγηση',instruction:'Ολοκλήρωσε την πρώτη σου αξιολόγηση.'},
  {code:'learning_consistency',target:4,icon:'calendar',title:'Συνέπεια στη μάθηση',instruction:'Ολοκλήρωσε 4 διαφορετικές ενότητες με αξιολόγηση.'},
  {code:'football_scholar',target:10,icon:'scholar',title:'Football Scholar',instruction:'Ολοκλήρωσε 10 διαφορετικές ενότητες με αξιολόγηση.'},
  {code:'first_football_iq',target:1,icon:'ball',title:'Πρώτο Football IQ',instruction:'Ολοκλήρωσε μια επαληθευμένη άσκηση Football IQ.'},
  {code:'football_iq_explorer',target:5,icon:'compass',title:'Football IQ Explorer',instruction:'Ολοκλήρωσε επαληθευμένες ασκήσεις σε 5 διαφορετικές ενότητες.'},
  {code:'football_iq_scholar',target:10,icon:'medal',title:'Football IQ Scholar',instruction:'Ολοκλήρωσε επαληθευμένες ασκήσεις σε 10 διαφορετικές ενότητες.'}
] as const;
export type EducationCode=(typeof educationalCatalog)[number]['code'];
export type EducationalBadge={code:EducationCode;target:number;progress:number;earned:boolean};
export type EducationalAchievements={status:'available';catalog_version:1;items:EducationalBadge[]};
const object=(x:unknown):x is Record<string,unknown>=>!!x&&typeof x==='object'&&!Array.isArray(x);
const exact=(x:Record<string,unknown>,keys:string[])=>Object.keys(x).length===keys.length&&keys.every(k=>Object.hasOwn(x,k));
export function validEducationalAchievements(x:unknown):x is EducationalAchievements{
  if(!object(x)||!exact(x,['status','catalog_version','items'])||x.status!=='available'||x.catalog_version!==1||
    !Array.isArray(x.items)||x.items.length!==educationalCatalog.length)return false;
  return x.items.every((r,i)=>{
    const def=educationalCatalog[i];
    return object(r)&&exact(r,['code','target','progress','earned'])&&r.code===def.code&&r.target===def.target&&
      typeof r.progress==='number'&&Number.isInteger(r.progress)&&r.progress>=0&&r.progress<=def.target&&r.earned===(r.progress===def.target);
  });
}

export type EducationalCelebrations={status:'available';catalog_version:1;unseen:EducationCode[]};
export function validEducationalCelebrations(x:unknown):x is EducationalCelebrations{
  if(!object(x)||!exact(x,['status','catalog_version','unseen'])||x.status!=='available'||x.catalog_version!==1||!Array.isArray(x.unseen)||x.unseen.length>educationalCatalog.length)return false;
  let previous=-1;
  return x.unseen.every(code=>{const index=educationalCatalog.findIndex(c=>c.code===code);if(index<=previous)return false;previous=index;return true;});
}
