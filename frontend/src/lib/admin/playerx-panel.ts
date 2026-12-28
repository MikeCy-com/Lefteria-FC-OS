// The server independently checks the school action and organization.
export function schoolManagerPath(pathname:string):boolean{
  return ['/admin/playerx','/admin/playerx/quizzes','/admin/hub','/admin/hub/player-quizzes','/admin/profile']
    .includes(pathname.replace(/\/$/,''));
}

export type SchoolProgress={
  organization_id:'lefteria_fc_academy';
  learners:number;
  assigned_units:number;
  completed_lessons:number;
  assessments:number;
};

export function schoolProgress(data:unknown):SchoolProgress|null{
  if(!data||typeof data!=='object'||Array.isArray(data))return null;
  const record=data as Record<string,unknown>;
  if(record.organization_id!=='lefteria_fc_academy'||Object.keys(record).length!==5)return null;
  for(const key of ['learners','assigned_units','completed_lessons','assessments']){
    const count=record[key];
    if(typeof count!=='number'||!Number.isSafeInteger(count)||count<0)return null;
  }
  return data as SchoolProgress;
}
