// Only the preview API may share a private link with each reviewed interface.
// The operator pins identities independently. Never infer trust from Docker names.
import {createHash} from 'node:crypto';
import {basename,dirname} from 'node:path/posix';
import {PREVIEW_TARGET} from './release-control.mjs';

const proxy=['/usr/local/etc/haproxy/haproxy.cfg'];
const hostMetrics=Object.freeze({
  '/run/zev-host/meminfo':'/proc/meminfo',
  '/run/zev-host/stat':'/proc/stat'
});
const services={
  zev_reader:{project:'lf-zev-research-local',service:'zev-reader',alias:'zev-web',other:['inference','outbound'],bind:[]},
  zev_repair:{project:'lf-zev-research-local',service:'zev-code',alias:'zev-repair',other:['inference'],bind:[]},
  zev_voice:{project:'lf-zev-private',service:'zev-private',other:['inference'],
    bind:['/models','/opt/worker.py','/opt/arithmetic.py','/opt/reasoning.py']},
  zev_pmc:{project:'lf-zev-research',service:'zev-pmc',other:['external'],bind:proxy},
  zev_github:{project:'lf-zev-github',service:'zev-github',other:['outbound'],bind:proxy}
};
export const links=Object.freeze(Object.keys(services));
const full=name=>PREVIEW_TARGET+'_'+name;
const id=v=>typeof v==='string'&&/^[0-9a-f]{64}$/.test(v);
const exact=(obj,keys)=>obj!==null&&typeof obj==='object'&&!Array.isArray(obj)&&
  Object.keys(obj).length===keys.length&&keys.every(k=>Object.hasOwn(obj,k));
const empty=v=>v==null||Object.keys(v).length===0;
const refuse=()=>{throw new Error('preview_worker_identity_mismatch');};
const apiAddress='172.30.92.3';
const apiUrls='http://'+apiAddress+':8080;http://127.0.0.1:8080';
function assertListener(env){
  if(env?.ASPNETCORE_URLS!==apiUrls||Object.keys(env).some(k=>k!=='ASPNETCORE_URLS'&&
    /^(?:(?:ASPNETCORE|DOTNET)_)?(?:urls$|kestrel__endpoints__)/i.test(k)))refuse();
}

export function assertWorkerCompose({networks,services:app}){
  if(!exact(networks,['app','data','public',...links])||app.api.networks?.app?.ipv4_address!==apiAddress||
    !empty(app.api.extra_hosts)||app.api.command!=null||app.api.entrypoint!=null)refuse();
  assertListener(app.api.environment);
  for(const name of links){
    const net=networks[name];
    if(net?.internal!==true||net.name!==full(name)||net.external||net.attachable||net.enable_ipv6||
      (net.driver!=null&&net.driver!=='bridge')||!empty(net.driver_opts))refuse();
  }
  for(const [service,allowed] of Object.entries({api:['app','data',...links],web:['app'],edge:['app','public'],
    postgres:['data'],migrate:['data'],import:['data']})){
    if(!exact(app[service].networks,allowed))refuse();
  }
}

function validatePins(pins){
  if(!exact(pins,['schema_version','workers'])||pins.schema_version!==1||!pins.workers||
    typeof pins.workers!=='object'||Array.isArray(pins.workers))refuse();
  const seen=new Set();
  for(const [name,v] of Object.entries(pins.workers)){
    if(!links.includes(name)||!exact(v,['container_id','image_id'])||!id(v.container_id)||seen.has(v.container_id)||
      typeof v.image_id!=='string'||!/^sha256:[0-9a-f]{64}$/.test(v.image_id))refuse();
    seen.add(v.container_id);
  }
  return pins;
}
export function parseWorkerPins(bytes){
  if(!Buffer.isBuffer(bytes)||bytes.length>4096)refuse();
  let pins;
  try{pins=JSON.parse(bytes.toString('utf8'));}catch{refuse();}
  // Compact JSON with a single LF also rejects duplicate properties.
  if(!bytes.equals(Buffer.from(JSON.stringify(pins)+'\n')))refuse();
  return validatePins(pins);
}

function assertMounts(row,spec){
  if(!Array.isArray(row.Mounts))refuse();
  // Keep the exact older pinned reader layout available for rollback. If either
  // host metric is installed, require the complete reviewed read-only pair.
  const metrics=spec.service==='zev-reader'&&row.Mounts.some(m=>m&&Object.hasOwn(hostMetrics,m.Destination));
  const speech=spec.service==='zev-private'&&row.Mounts.some(m=>m?.Destination==='/opt/speech_runtime.py');
  const controller=speech?row.Mounts.find(m=>m?.Destination==='/opt/worker.py'):null;
  const binds=new Set([...spec.bind,...(metrics?Object.keys(hostMetrics):[]),...(speech?['/opt/speech_runtime.py']:[])]);
  // Only the manual voice overlay gets a read-only socket and its matching client.
  const mode=(row.Config.Env??[]).filter(value=>value.startsWith('ZEV_PUBLIC_ANSWERS='));
  let socket=speech&&mode.length===1&&mode[0]==='ZEV_PUBLIC_ANSWERS=socket';
  if(mode.length&&!socket)refuse();
  if(socket)binds.add('/opt/public_questions.py');
  let journal=spec.service==='zev-reader';
  for(const m of row.Mounts){
    if(m.Type==='tmpfs'&&m.Destination==='/tmp')continue;
    if(socket&&m.Type==='volume'&&m.Name===spec.project+'_astra_socket'&&m.RW===false&&
      m.Destination==='/run/zev-astra'){socket=false;continue;}
    if(journal&&m.Type==='volume'&&m.Name===spec.project+'_creations'&&m.RW===true&&
      m.Destination==='/opt/zev/proposals'){journal=false;continue;}
    if(m.Type!=='bind'||m.RW!==false||!binds.delete(m.Destination)||typeof m.Source!=='string'||
      !m.Source.startsWith('/')||basename(m.Source)!==basename(m.Destination)||
      Object.hasOwn(hostMetrics,m.Destination)&&m.Source!==hostMetrics[m.Destination]||
      ['/opt/speech_runtime.py','/opt/public_questions.py'].includes(m.Destination)&&(typeof controller?.Source!=='string'||
        dirname(m.Source)!==dirname(controller.Source)))refuse();
  }
  if(journal||socket||binds.size)refuse();
}
function assertWorker(row,pin,spec,net){
  const host=row?.HostConfig,config=row?.Config,labels=config?.Labels,attached=row?.NetworkSettings?.Networks;
  const name=spec.project+'-'+spec.service+'-1';
  if(row?.Id!==pin.container_id||row.Image!==pin.image_id||row.Name!=='/'+name||
    labels?.['com.docker.compose.project']!==spec.project||labels?.['com.docker.compose.service']!==spec.service||
    row.State?.Running!==true||row.State.Paused||row.State.Restarting||config.User!=='65534:65534'||
    host?.ReadonlyRootfs!==true||host.Privileged!==false||!empty(host.PortBindings)||host.PublishAllPorts||
    !empty(host.CapAdd)||!Array.isArray(host.CapDrop)||!host.CapDrop.includes('ALL')||
    !Array.isArray(host.SecurityOpt)||!host.SecurityOpt.some(s=>['no-new-privileges','no-new-privileges:true'].includes(s))||
    !exact(attached,[net.Name,...spec.other.map(k=>spec.project+'_'+k)]))refuse();
  const endpoint=attached[net.Name],allowed=[name,spec.service,spec.alias??spec.service,row.Id.slice(0,12)];
  if(endpoint?.NetworkID!==net.Id||!id(endpoint.EndpointID)||net.Containers[row.Id]?.EndpointID!==endpoint.EndpointID||
    net.Containers[row.Id]?.Name!==name||!Array.isArray(endpoint.Aliases)||!endpoint.Aliases.includes(spec.alias??spec.service)||
    ![...endpoint.Aliases,...(endpoint.DNSNames??[])].every(a=>allowed.includes(a)))refuse();
  assertMounts(row,spec);
}

export function assertWorkerLinks(by,networks,apiEnv,{pins,workers}){
  validatePins(pins);
  if(!Array.isArray(workers)||workers.length!==Object.keys(pins.workers).length)refuse();
  const api=by.api,attached=api.NetworkSettings.Networks,app=attached[full('app')];
  assertListener(apiEnv);
  if(typeof api.State?.Running!=='boolean'||!empty(api.HostConfig.ExtraHosts)||app?.IPAMConfig?.IPv4Address!==apiAddress||
    api.State.Running&&app.IPAddress!==apiAddress||
    !exact(by.edge.NetworkSettings?.Networks,[full('app'),full('public')]))refuse();
  for(const [key,rows] of [['app',[api,by.edge,by.web]],['data',[api,by.postgres]]]){
    const net=networks.find(n=>n.Name===full(key));
    if(!exact(net.Containers,rows.filter(r=>r.State?.Running===true).map(r=>r.Id)))refuse();
  }
  // Refuse a core service also answering under a worker hostname.
  const reserved=new Set(Object.values(services).flatMap(s=>[s.service,s.alias].filter(Boolean)));
  for(const row of Object.values(by)){
    for(const endpoint of Object.values(row.NetworkSettings.Networks)){
      if([...(endpoint.Aliases??[]),...(endpoint.DNSNames??[])].some(a=>reserved.has(a.toLowerCase())))refuse();
    }
  }
  // A stopped API may have lost its live endpoints. Keep it observable for
  // rollback, but only with the exact configured networks and static app IP.
  const snapshot=[];
  for(const key of links){
    const name=full(key),net=networks.find(n=>n.Name===name),pin=pins.workers[key];
    const expected=api.State?.Running===true?[api.Id]:[];
    if(pin)expected.push(pin.container_id);
    if(!net||!id(net.Id)||snapshot.some(([network])=>network===net.Id)||net.Driver!=='bridge'||
      net.Internal!==true||net.Attachable||net.EnableIPv6||
      net.Labels?.['com.docker.compose.project']!==PREVIEW_TARGET||net.Labels?.['com.docker.compose.network']!==key||
      !exact(net.Containers,expected))refuse();
    const endpoint=attached[name];
    if(api.State?.Running===true&&(endpoint?.NetworkID!==net.Id||!id(endpoint.EndpointID)||
      net.Containers[api.Id]?.EndpointID!==endpoint.EndpointID))refuse();
    if(pin){
      if(Object.values(by).some(row=>row.Id===pin.container_id))refuse();
      assertWorker(workers.find(row=>row.Id===pin.container_id),pin,services[key],net);
    }
    snapshot.push([net.Id,pin?.container_id,pin?.image_id,pin&&net.Containers[pin.container_id].EndpointID]);
  }
  // Exclude the API endpoint ID, which changes when that application is replaced.
  return createHash('sha256').update(JSON.stringify(snapshot)).digest('hex');
}
