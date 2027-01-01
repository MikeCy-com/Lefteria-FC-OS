// Owner-only append/replace journal for an independently provisioned Linux
// release controller. A crash may leave a lock: reconcile manually, never
// auto-delete it or replay a write-ahead deployment/rollback intent.
import {closeSync,fsyncSync,lstatSync,mkdirSync,openSync,readFileSync,readdirSync,renameSync,rmdirSync,unlinkSync,writeFileSync} from 'node:fs';
import {join,resolve} from 'node:path';
import {randomUUID} from 'node:crypto';
import {validateReleaseRecord} from './release-control.mjs';
const id=v=>typeof v==='string'&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(v);
const fail=()=>{throw new Error('release_journal_refused');};
export function openReleaseJournal(directory,targetId){
  return openJournal(directory,targetId,false);
}
// Only the explicitly installed root-owned preview helper may use this fixed
// directory. No root-owned production journal or arbitrary path is exposed.
export function openPreviewReleaseJournal(){
  return openJournal('/srv/lefteria-os-preview/release-control/journal','lefteria-os-preview',true);
}
function openJournal(directory,targetId,previewRoot){
  const dir=resolve(directory),s=lstatSync(dir);
  if(process.platform!=='linux'||typeof process.getuid!=='function'||(previewRoot?process.getuid()!==0:process.getuid()===0)||
    typeof targetId!=='string'||!/^[a-z0-9][a-z0-9_-]{2,63}$/.test(targetId)||
    !s.isDirectory()||s.uid!==process.getuid()||(s.mode&0o077)!==0)fail();
  const file=release=>{if(!id(release))fail();return join(dir,release+'.json');};
  function read(release){
    const path=file(release);let s;
    try{s=lstatSync(path);}catch(e){if(e?.code==='ENOENT')return null;throw e;}
    if(!s.isFile()||s.uid!==process.getuid()||(s.mode&0o077)!==0||s.size<1||s.size>16384)fail();
    const bytes=readFileSync(path);if(bytes.length<1||bytes.length>16384)fail();
    const result=validateReleaseRecord(JSON.parse(new TextDecoder('utf-8',{fatal:true}).decode(bytes)));
    if(result.release_id!==release||result.target_id!==targetId)fail();return result;
  }
  function syncDir(){const fd=openSync(dir,'r');try{fsyncSync(fd);}finally{closeSync(fd);}}
  function change(release,expected,next){
    validateReleaseRecord(next);
    if(next.release_id!==release||next.target_id!==targetId||next.revision!==(expected===null?0:expected.revision+1)||
      (expected!==null&&(next.plan_sha256!==expected.plan_sha256||next.rollback_until!==expected.rollback_until)))fail();
    const path=file(release),lock=join(dir,'.release-target.lock'),temp=path+'.'+randomUUID()+'.tmp';
    try{mkdirSync(lock,{mode:0o700});}catch(e){if(e?.code==='EEXIST')return false;throw e;}
    let created=false;
    try{
      const current=read(release);
      if(JSON.stringify(current)!==JSON.stringify(expected))return false;
      // The directory is provisioned for exactly one target. Do not start a
      // second release while an earlier one may still deploy or roll back.
      // An ambiguous hold or unconsumed ready record requires reconciliation.
      if(expected===null){
        for(const entry of readdirSync(dir)){
          if(!entry.endsWith('.json'))continue;
          const other=read(entry.slice(0,-5));
          if(!other||other.release_id===release)continue;
          if(other.state!=='rolled_back'&&!(other.state==='healthy'&&Date.now()>=Date.parse(other.rollback_until)))
            return false;
        }
      }
      const fd=openSync(temp,'wx',0o600);created=true;
      try{writeFileSync(fd,JSON.stringify(next)+'\n');fsyncSync(fd);}finally{closeSync(fd);}
      renameSync(temp,path);created=false;syncDir();
      return true;
    }finally{
      if(created)unlinkSync(temp);
      rmdirSync(lock);syncDir();
    }
  }
  return Object.freeze({read,create:record=>change(record.release_id,null,record),
    compareAndSet:(expected,next)=>change(expected.release_id,expected,next)});
}
