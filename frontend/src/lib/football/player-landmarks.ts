/**
 * One stride, centred on the loaded left foot. The eight samples run from
 * compression through push, flight, right landing, then the opposite side.
 * The elbow folds before the hand rises and opens as the shoulder drives back.
 * The other arm samples the same performance half a cycle later.
 */
type Track=readonly [number,number,number,number,number,number,number,number];
const shift:Track=[-.038,-.023,.001,.025,.038,.023,-.001,-.025]; // metres
const rise:Track=[-.027,-.004,.026,.008,-.027,-.004,.026,.008];
const lean:Track=[.018,.012,-.018,-.012,.018,.012,-.018,-.012]; // radians
const ribs:Track=[-.052,.135,.225,.185,.052,-.135,-.225,-.185];
const drive:Track=[.21,-.57,-1.08,-.83,-.18,.59,.98,.89];
const bend:Track=[1.43,1.66,1.69,1.56,1.33,1.12,1.05,1.21];
const spread:Track=[.26,.17,.13,.16,.22,.29,.26,.23];

/** Grade the same support clock from a tall, low-heeled walk to a sprint.
 * The shoulders can open up beyond running pace while the toe still arrives
 * at exactly the same point in the measured stride. */
export function footballGait(speed:number,control:number){
  const ramp=(a:number,b:number)=>{
    const t=Math.max(0,Math.min(1,(speed-a)/(b-a)));
    return t*t*(3-2*t);
  };
  const walk=1-ramp(1.65,2.95),run=ramp(3.1,5.1),sprint=ramp(5.5,7.35);
  return {
    gather:Math.max(.7*walk,.37*control),heel:.045*sprint,
    lean:-.074*walk-.022*(1-run)+.056*sprint+.024*control,
    drive:.9-.18*walk+.1*run+.074*sprint-.21*control,
    lift:.72-.27*walk+.28*run-.32*control,
    shoulder:.8-.16*walk+.2*run+.12*sprint-.18*control,
    height:.027*walk-.033*control
  };
}

// Periodic Catmull–Rom preserves the poses and matches velocity across the
// wrap. Even at a slow walk the timing follows the actual support interval.
function sample(track:Track,i:number,t:number){
  const a=track[(i+7)&7],b=track[i&7],c=track[(i+1)&7],d=track[(i+2)&7];
  return b+.5*t*(c-a+t*(2*a-5*b+4*c-d+t*(3*(b-c)+d-a)));
}

export function footballLandmarks(phase:number,pace:number){
  const frame=8*(phase/(Math.PI*2)-(.56-.27*pace)/2);
  const i=Math.floor(frame),t=frame-i;
  return {
    shift:sample(shift,i,t),rise:sample(rise,i,t),lean:sample(lean,i,t),ribs:sample(ribs,i,t),
    leftDrive:sample(drive,i,t),leftBend:sample(bend,i,t),leftSpread:sample(spread,i,t),
    rightDrive:sample(drive,i+4,t),rightBend:sample(bend,i+4,t),rightSpread:sample(spread,i+4,t)
  };
}
