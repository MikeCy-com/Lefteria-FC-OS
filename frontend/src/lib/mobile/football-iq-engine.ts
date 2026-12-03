// Rule V1 client preview only. The server independently replays the commands
// and is the sole authority for recorded results. Coordinates are integer cm.
export type Point={x:number;y:number};
export type Actor={id:number;attacker:boolean;start:Point};
export type PassingScenario={rule_version:1;width:number;height:number;tick_limit:number;move_speed:number;
  pressure_speed:number;ball_speed:number;contact_radius:number;initial_carrier:number;actors:Actor[]};
export type PassingCommand={tick:number;action:'wait'|'move'|'pass';x:number;y:number;target:number};
export type PassingFrame={tick:number;carrier:number|null;ball:Point;actors:{id:number;position:Point}[];finished:boolean};
export type PassingEvidence={started_tick:number;ended_tick:number;from:number;to:number;origin:Point;destination:Point;
  lane_clear:boolean;other_clear_targets:number[];outcome:'received'|'intercepted';decision_points:number;execution_points:number;feedback_code:string};
export type PassingReplay={rule_version:1;frames:PassingFrame[];evidence:PassingEvidence[];finished:boolean};
type Obj=Record<string,unknown>;
type Flight={from:number;to:number;started_tick:number;origin:Point;destination:Point;duration:number;lane_clear:boolean;
  other_clear_targets:number[];decision_points:number};
const shape=(x:unknown,keys:string[]):x is Obj=>!!x&&typeof x==='object'&&!Array.isArray(x)&&
  Object.keys(x).length===keys.length&&keys.every(k=>Object.hasOwn(x,k));
const integer=(x:unknown,min:number,max:number):x is number=>typeof x==='number'&&Number.isInteger(x)&&x>=min&&x<=max;
const square=(n:number)=>n*n;
const distance=(a:Point,b:Point)=>square(a.x-b.x)+square(a.y-b.y);
const div=(a:number,b:number)=>Math.trunc(a/b)||0;
const copy=(p:Point):Point=>({x:p.x,y:p.y});
function invalid():never{throw new Error('Invalid Football IQ preview');}
export function validPassingScenario(s:unknown):s is PassingScenario{
  if(!shape(s,['rule_version','width','height','tick_limit','move_speed','pressure_speed','ball_speed','contact_radius','initial_carrier','actors'])||
    s.rule_version!==1||!integer(s.width,1200,6000)||!integer(s.height,800,4000)||!integer(s.tick_limit,10,1200)||
    !integer(s.move_speed,20,100)||!integer(s.pressure_speed,10,80)||!integer(s.ball_speed,150,500)||
    !integer(s.contact_radius,30,100)||!integer(s.initial_carrier,1,100)||!Array.isArray(s.actors)||s.actors.length<4||s.actors.length>8)return false;
  const radius=s.contact_radius,width=s.width,height=s.height;
  const actors:Actor[]=[];
  for(const a of s.actors){
    if(!shape(a,['id','attacker','start'])||!integer(a.id,1,100)||typeof a.attacker!=='boolean'||
      !shape(a.start,['x','y'])||!integer(a.start.x,radius,width-radius)||!integer(a.start.y,radius,height-radius))return false;
    const point={x:a.start.x,y:a.start.y};
    if(actors.some(p=>p.id===a.id||distance(p.start,point)<square(radius*2)))return false;
    actors.push({id:a.id,attacker:a.attacker,start:point});
  }
  return actors.filter(a=>a.attacker).length>=3&&actors.some(a=>!a.attacker)&&actors.some(a=>a.attacker&&a.id===s.initial_carrier);
}
function near(p:Point,a:Point,b:Point,r:number,touch=true):boolean{
  const dx=b.x-a.x,dy=b.y-a.y,px=p.x-a.x,py=p.y-a.y;
  const length=dx*dx+dy*dy,projection=px*dx+py*dy;
  const within=(d:number,l:number)=>touch?d<=l:d<l;
  if(length===0||projection<=0)return within(distance(p,a),square(r));
  if(projection>=length)return within(distance(p,b),square(r));
  return within(square(px*dy-py*dx),square(r)*length);
}
function stepTowards(p:Point,target:Point,speed:number):Point{
  const dx=target.x-p.x,dy=target.y-p.y,d=Math.max(Math.abs(dx),Math.abs(dy));
  return d<=speed?copy(target):{x:p.x+div(dx*speed,d),y:p.y+div(dy*speed,d)};
}
function validCommand(c:unknown,tick:number):c is PassingCommand{
  if(!shape(c,['tick','action','x','y','target'])||c.tick!==tick||!integer(c.x,-1,1)||!integer(c.y,-1,1))return false;
  return (c.action==='wait'&&c.x===0&&c.y===0&&c.target===0)||
    (c.action==='move'&&Math.abs(c.x)+Math.abs(c.y)===1&&c.target===0)||
    (c.action==='pass'&&c.x===0&&c.y===0&&integer(c.target,1,100));
}
// Pure replay keeps UI state reconstructible from the exact command stream.
// All geometry is bounded below Number.MAX_SAFE_INTEGER; division truncates
// toward zero just like C# integer division, including negative movement.
export function replayPassing(s:PassingScenario,commands:readonly PassingCommand[]):PassingReplay{
  if(!validPassingScenario(s)||!Array.isArray(commands)||commands.length>s.tick_limit)invalid();
  const actors=[...s.actors].sort((a,b)=>a.id-b.id);
  const attackers=actors.filter(a=>a.attacker).map(a=>a.id),defenders=actors.filter(a=>!a.attacker).map(a=>a.id);
  const positions=new Map(actors.map(a=>[a.id,copy(a.start)]));
  const pos=(id:number):Point=>positions.get(id)??invalid();
  let carrier:number|null=s.initial_carrier,ball=copy(pos(carrier)),flight:Flight|null=null,finished=false;
  const frames:PassingFrame[]=[],evidence:PassingEvidence[]=[];
  const frame=(tick:number)=>frames.push({tick,carrier,ball:copy(ball),
    actors:actors.map(a=>({id:a.id,position:copy(pos(a.id))})),finished});
  const free=(id:number,from:Point,to:Point)=>actors.every(a=>a.id===id||!near(pos(a.id),from,to,s.contact_radius*2,false));
  const nearest=(ids:number[])=>[...ids].sort((a,b)=>distance(pos(a),ball)-distance(pos(b),ball)||a-b)[0];
  const clamp=(n:number,min:number,max:number)=>Math.min(max,Math.max(min,n));
  frame(0);
  for(let i=0;i<commands.length;i++){
    const c=commands[i];
    if(finished||!validCommand(c,i+1)||(flight!==null&&c.action!=='wait'))invalid();
    if(c.action==='move'){
      if(carrier===null)invalid();
      const p=pos(carrier);
      const next={x:clamp(p.x+c.x*s.move_speed,s.contact_radius,s.width-s.contact_radius),
        y:clamp(p.y+c.y*s.move_speed,s.contact_radius,s.height-s.contact_radius)};
      if(free(carrier,p,next))positions.set(carrier,next);
      ball=copy(pos(carrier));
    }else if(c.action==='pass'){
      if(carrier===null||c.target===carrier||!attackers.includes(c.target))invalid();
      const from=carrier,origin=copy(pos(from)),destination=copy(pos(c.target));
      const clear=(id:number)=>defenders.every(d=>!near(pos(d),origin,pos(id),s.contact_radius));
      const lane=clear(c.target),alternatives=attackers.filter(a=>a!==from&&a!==c.target&&clear(a));
      const decision=lane?(destination.x>origin.x+s.contact_radius?2:1):(alternatives.length===0?1:0);
      flight={from,to:c.target,started_tick:c.tick,origin,destination,
        duration:Math.ceil(Math.max(Math.abs(destination.x-origin.x),Math.abs(destination.y-origin.y))/s.ball_speed),
        lane_clear:lane,other_clear_targets:alternatives,decision_points:decision};
      carrier=null;
    }
    const press=nearest(defenders),start=pos(press),proposed=stepTowards(start,ball,s.pressure_speed);
    if(free(press,start,proposed))positions.set(press,proposed);
    if(flight!==null){
      const p:Flight=flight;
      const n=Math.min(c.tick-p.started_tick+1,p.duration);
      const next={x:p.origin.x+div((p.destination.x-p.origin.x)*n,p.duration),
        y:p.origin.y+div((p.destination.y-p.origin.y)*n,p.duration)};
      const intercept=nearest(defenders.filter(d=>near(pos(d),ball,next,s.contact_radius)));
      const record=(outcome:PassingEvidence['outcome'],execution:number,feedback:string)=>evidence.push({
        started_tick:p.started_tick,ended_tick:c.tick,from:p.from,to:p.to,origin:copy(p.origin),destination:copy(p.destination),
        lane_clear:p.lane_clear,other_clear_targets:[...p.other_clear_targets],outcome,decision_points:p.decision_points,
        execution_points:execution,feedback_code:feedback});
      if(intercept!==undefined){
        ball=copy(pos(intercept));carrier=intercept;finished=true;flight=null;
        record('intercepted',0,p.other_clear_targets.length>0?'try_clear_passing_lane':'move_to_create_angle');
      }else{
        ball=next;
        if(n===p.duration){
          carrier=p.to;flight=null;
          record('received',2,p.lane_clear?'keep_supporting_angle':'pass_received_under_pressure');
        }
      }
    }
    if(c.tick===s.tick_limit)finished=true;
    frame(c.tick);
  }
  return {rule_version:1,frames,evidence,finished};
}
