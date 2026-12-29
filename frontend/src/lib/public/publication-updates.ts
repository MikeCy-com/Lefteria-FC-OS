// Same-origin tabs receive a hint only after the backend confirms a public
// change. There is no payload containing a record, organization or user.
// Other devices and browsers without this API use the ordinary read cycle.
const channelName='lf-publication';
export function publicationChanged(){
  if(typeof window==='undefined'||!window.BroadcastChannel)return;
  try{
    const channel=new window.BroadcastChannel(channelName);
    channel.postMessage('refresh');
    channel.close();
  }catch{ /* Optional browser capability. A completed save stays successful. */ }
}

export function followPublications(read:()=>void){
  if(typeof window==='undefined'||!window.BroadcastChannel)return ()=>{};
  try{
    const channel=new window.BroadcastChannel(channelName);
    let timer:number|undefined;
    channel.onmessage=event=>{
      if(event.data!=='refresh'||document.hidden||!navigator.onLine)return;
      window.clearTimeout(timer);
      timer=window.setTimeout(read,300);
    };
    return ()=>{window.clearTimeout(timer);channel.close();};
  }catch{return ()=>{};}
}
