export interface SessionMinuteRange { start:number|null; end:number|null }

/** Display the actual ordered minute allocation. An unfinished duration makes
 * subsequent positions unknown; presentation never repairs the saved plan. */
export function sessionMinuteTimeline(drills:readonly {duration_minutes:number}[]):SessionMinuteRange[] {
  let elapsed:number|null=0;
  return drills.map(({duration_minutes})=>{
    const start=elapsed;
    elapsed=elapsed!==null&&Number.isSafeInteger(duration_minutes)&&duration_minutes>=1&&duration_minutes<=120
      ?elapsed+duration_minutes:null;
    return {start,end:elapsed};
  });
}
