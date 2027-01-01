#!/usr/bin/env node
// Trusted operator tool, offline Git object reads and one isolated file patch.
// Never execute candidate code, check out a branch, or write to the source repo.
import {spawnSync} from 'node:child_process';
import {createHash} from 'node:crypto';
import {chmodSync, lstatSync, mkdirSync, mkdtempSync, readFileSync, realpathSync, rmSync, writeFileSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {dirname, isAbsolute, join, relative, resolve} from 'node:path';
import {pathToFileURL} from 'node:url';

const repository='MikeCy-com/Lefteria-FC-OS';
const maxFile=131072, maxBundle=32768;
const curated=new Set(['CS0712','CS0103','CS0246','CS0029','CS1503','CS0120','CS0117','CS1061','CS8602',
  'TS2322','TS2307','TS2339','TS2345','TS2554','TS7006']);
const protectedName=/auth|identity|security|secret|credential|password|token|apikey|privatekey|keystore|certificate|payment|billing|migration|config|generated|schema|zev/i;
const sensitive=/-----BEGIN |github_pat_|gh[pousr]_[A-Za-z0-9]|sk-[A-Za-z0-9_-]{12,}|AKIA[A-Z0-9]{16}|Bearer\s+\S+|https?:\/\/[^/\s]+:[^/\s]+@|(?:password|secret|token|api[_-]?key|connection[_-]?string|private[_-]?key)\s*[:=]\s*["'][^"']+|[A-Za-z0-9+/=_-]{40,}/i;
const sha=v=>typeof v==='string'&&v.length===40&&!/[^0-9a-f]/.test(v);
const checkId=v=>typeof v==='string'&&v.length>=1&&v.length<=19&&v[0]!=='0'&&!/[^0-9]/.test(v)&&(v.length<19||v<='9223372036854775807');
const keys=['schema_version','repository','head_sha','check_id','path','start_line','original_lines','replacement_lines','error_codes'];
const exact=(v,k)=>v!==null&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).length===k.length&&k.every(x=>Object.hasOwn(v,x));
const textAllowed=(v,max)=>typeof v==='string'&&v.length<=max&&!/[\x00-\x08\x0a-\x1f\x7f-\x9f\p{Cf}\p{Cs}]/u.test(v)&&!sensitive.test(v);
const safePath=v=>typeof v==='string'&&v.length<=200&&['backend/src/','backend/tests/','frontend/src/','frontend/tests/'].some(root=>v.startsWith(root))&&
  v.split('/').every(s=>s.length>0&&!/[^A-Za-z0-9._-]/.test(s)&&!s.startsWith('.')&&!protectedName.test(s))&&/\.(cs|ts|tsx|svelte)$/i.test(v);
const fail=code=>{throw new Error(code);};

export {safePath as isRepairPath};

export function validateBundle(v){
  if(!exact(v,keys)||v.schema_version!==1||v.repository!==repository||!sha(v.head_sha)||!checkId(v.check_id)||!safePath(v.path)||
    !Number.isSafeInteger(v.start_line)||v.start_line<1||v.start_line>2147483647||
    !Array.isArray(v.original_lines)||v.original_lines.length<1||v.original_lines.length>5||!v.original_lines.every(l=>textAllowed(l,500))||
    !Array.isArray(v.replacement_lines)||v.replacement_lines.length<1||v.replacement_lines.length>10||
    !v.replacement_lines.every(l=>textAllowed(l,400))||v.replacement_lines.reduce((n,l)=>n+l.length,0)>3000||
    !v.replacement_lines.some(l=>l.trim())||JSON.stringify(v.replacement_lines)===JSON.stringify(v.original_lines)||
    !Array.isArray(v.error_codes)||!v.error_codes.length||v.error_codes.length>10||
    !v.error_codes.every(c=>curated.has(c)&&c.startsWith(/\.cs$/i.test(v.path)?'CS':'TS'))||
    new Set(v.error_codes).size!==v.error_codes.length)fail('invalid_bundle');
  return v;
}

const digest=(bytes,algorithm='sha256')=>createHash(algorithm).update(bytes).digest('hex');
const blobSha=bytes=>digest(Buffer.concat([Buffer.from('blob '+bytes.length+'\0'),bytes]),'sha1');
function git(dir,args,ceiling){
  // Do not inherit credentials, Git overrides, proxy settings or user config.
  // The local clone and executable must be trusted by the operator.
  const env={PATH:process.env.PATH??'/usr/bin:/bin',LANG:'C',LC_ALL:'C',
    GIT_CONFIG_NOSYSTEM:'1',GIT_CONFIG_GLOBAL:'/dev/null',GIT_OPTIONAL_LOCKS:'0',
    GIT_NO_REPLACE_OBJECTS:'1',GIT_NO_LAZY_FETCH:'1',GIT_TERMINAL_PROMPT:'0',GIT_PROTOCOL_FROM_USER:'0',
    GIT_CONFIG_COUNT:'1',GIT_CONFIG_KEY_0:'protocol.allow',GIT_CONFIG_VALUE_0:'never',
    ...(ceiling?{GIT_CEILING_DIRECTORIES:ceiling}:{})};
  const r=spawnSync('git',['--no-pager','--literal-pathspecs','-C',dir,...args],{
    env,encoding:null,timeout:8000,maxBuffer:256*1024,stdio:['ignore','pipe','pipe']});
  if(r.error||r.status!==0)fail('git_operation_failed');
  return r.stdout;
}

function readBase(repo,b){
  const head=git(repo,['rev-parse','--verify',b.head_sha+'^{commit}']).toString('ascii').trim();
  if(head!==b.head_sha)fail('commit_mismatch');
  const raw=git(repo,['ls-tree','-z',head,'--',b.path]).toString('utf8');
  // One non-executable regular tracked file; no symlinks, submodules or modes.
  const match=/^100644 blob ([0-9a-f]{40})\t([A-Za-z0-9._/-]+)\0$/.exec(raw);
  if(!match||match[2]!==b.path)fail('not_regular_tracked_file');
  const size=Number(git(repo,['cat-file','-s',match[1]]).toString('ascii').trim());
  if(!Number.isSafeInteger(size)||size<=0||size>maxFile)fail('source_size');
  const bytes=git(repo,['cat-file','blob',match[1]]);
  if(bytes.length!==size||blobSha(bytes)!==match[1])fail('blob_mismatch');
  return {bytes,blob:match[1]};
}

export function prepareCandidate(base,bundle){
  const b=validateBundle(bundle);
  if(!Buffer.isBuffer(base)||!base.length||base.length>maxFile)fail('source_size');
  let source;
  try{source=new TextDecoder('utf-8',{fatal:true,ignoreBOM:true}).decode(base);}
  catch{fail('unsupported_source_encoding');}
  // First version deliberately requires canonical LF and final newline, so
  // previews normalized by the API cannot silently alter original line endings.
  if(source.startsWith('\uFEFF')||!source.endsWith('\n')||/[\x00-\x08\x0b-\x1f\x7f-\x9f\p{Cf}]/u.test(source))fail('unsupported_source_format');
  const lines=source.slice(0,-1).split('\n'),start=b.start_line-1,end=start+b.original_lines.length;
  if(end>lines.length||!b.original_lines.every((l,i)=>l===lines[start+i]))fail('original_lines_mismatch');
  const from=Math.max(0,start-3),to=Math.min(lines.length,end+3);
  const before=lines.slice(from,start),after=lines.slice(end,to);
  // Preserve actual context in the patch; no fuzzy/zero-context application.
  if(before.length+after.length===0)fail('insufficient_patch_context');
  const replacement=[...lines.slice(0,start),...b.replacement_lines,...lines.slice(end)];
  const bytes=Buffer.from(replacement.join('\n')+'\n','utf8');
  if(bytes.length>maxFile+12000)fail('candidate_size');
  const oldCount=to-from,newCount=before.length+b.replacement_lines.length+after.length;
  const patch=['diff --git a/'+b.path+' b/'+b.path,'--- a/'+b.path,'+++ b/'+b.path,
    '@@ -'+(from+1)+','+oldCount+' +'+(from+1)+','+newCount+' @@',
    ...before.map(l=>' '+l),...b.original_lines.map(l=>'-'+l),...b.replacement_lines.map(l=>'+'+l),...after.map(l=>' '+l)].join('\n')+'\n';
  return {bytes,patch};
}

export function stagePatch(localRepo,bundle){
  const b=validateBundle(bundle);
  const repo=realpathSync(localRepo);
  const {bytes:base,blob}=readBase(repo,b);
  const prepared=prepareCandidate(base,b);
  const root=mkdtempSync(join(tmpdir(),'zev-patch-'));
  try{
    chmodSync(root,0o700);
    const rel=relative(repo,root);
    if(!rel||(!rel.startsWith('..'+(process.platform==='win32'?'\\':'/'))&&rel!=='..'&&!isAbsolute(rel)))fail('workspace_inside_repository');
    const workspace=join(root,'workspace'),file=join(workspace,b.path),patchPath=join(root,'candidate.patch');
    mkdirSync(dirname(file),{recursive:true,mode:0o700});
    writeFileSync(file,base,{flag:'wx',mode:0o600});
    writeFileSync(patchPath,prepared.patch,{flag:'wx',mode:0o600});
    // Real Git application in the fresh, non-repository directory. Only the
    // generated one-file patch is passed, not arbitrary supplied diff text.
    git(workspace,['apply','--no-index','--check','--whitespace=nowarn','--',patchPath],root);
    git(workspace,['apply','--no-index','--whitespace=nowarn','--',patchPath],root);
    if(!lstatSync(file).isFile()||!readFileSync(file).equals(prepared.bytes))fail('candidate_verification_failed');
    const receipt={schema_version:1,repository,head_sha:b.head_sha,check_id:b.check_id,path:b.path,
      base_blob_sha:blob,candidate_blob_sha:blobSha(prepared.bytes),base_sha256:digest(base),candidate_sha256:digest(prepared.bytes),
      patch_sha256:digest(Buffer.from(prepared.patch,'utf8')),state:'patch_applied_untested',
      repository_modified:false,tests_executed:false,release_authorized:false};
    writeFileSync(join(root,'receipt.json'),JSON.stringify(receipt,null,2)+'\n',{flag:'wx',mode:0o600});
    return {directory:root,receipt};
  }catch(error){rmSync(root,{recursive:true,force:true});throw error;}
}

function main(){
  // Operator supplies a trusted local repository and explicitly exported bundle.
  // No network access, Git push, arbitrary commands, or production integrations.
  if(process.platform==='win32')fail('linux_or_unix_required');
  if(process.argv.length!==4)fail('usage: node ops/zev/prepare-patch.mjs LOCAL_REPOSITORY BUNDLE_JSON');
  const input=resolve(process.argv[3]),stat=lstatSync(input);
  if(!stat.isFile()||stat.size<1||stat.size>maxBundle)fail('invalid_bundle_file');
  const bytes=readFileSync(input);
  if(bytes.length>maxBundle)fail('invalid_bundle_file');
  const result=stagePatch(process.argv[2],JSON.parse(new TextDecoder('utf-8',{fatal:true}).decode(bytes)));
  // Never print source or raw Git output. This is staging, not authorization.
  process.stdout.write(JSON.stringify(result)+'\n');
}
if(process.argv[1]&&pathToFileURL(resolve(process.argv[1])).href===import.meta.url){
  try{main();}catch{process.stderr.write('ZEV patch staging refused or failed. No release authorized.\n');process.exitCode=1;}
}
