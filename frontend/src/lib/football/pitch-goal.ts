/** Small-sided goal in metres. The positive end attacks along +X, centred at Z=0.
 * The line is measured to the centre of the posts and the painted end line. */
export function footballGoal(width:number,depth:number){
  return {line:width/2-.27,width:Math.min(5.2,depth*.33),height:2.05};
}
