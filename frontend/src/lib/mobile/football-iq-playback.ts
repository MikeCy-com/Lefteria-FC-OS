/** The transport reads source time in milliseconds. It owns no input, score
 * or renderer. A seek or visibility change cannot leave a second RAF running. */
export function createFootballPlayback(show:(at:number)=>void,complete:()=>void){
  let handle=0;
  function stop(){
    if(handle)cancelAnimationFrame(handle);
    handle=0;
  }
  function play(start:number,end:number,speed:(at:number)=>number,loop:()=>boolean=()=>false,restart=start){
    stop();
    if(!(end>start)||document.visibilityState==='hidden'){complete();return;}
    let at=start,previous=performance.now();
    function draw(now:number){
      handle=0;
      if(document.visibilityState==='hidden'){complete();return;}
      const elapsed=Math.max(0,Math.min(100,now-previous));previous=now;
      const rate=speed(at);
      at+=elapsed*(Number.isFinite(rate)?Math.max(.1,Math.min(2,rate)):1);
      if(at>=end){
        show(end);
        if(!loop()){complete();return;}
        at=restart;
      }else show(at);
      handle=requestAnimationFrame(draw);
    }
    show(at);
    handle=requestAnimationFrame(draw);
  }
  return {stop,play};
}
