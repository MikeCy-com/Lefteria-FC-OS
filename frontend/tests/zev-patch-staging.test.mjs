import test from 'node:test';
import assert from 'node:assert/strict';
import {spawnSync} from 'node:child_process';
import {createHash} from 'node:crypto';
import {chmodSync, mkdirSync, mkdtempSync, readFileSync, rmSync, symlinkSync, writeFileSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {prepareCandidate,stagePatch,validateBundle} from '../../ops/zev/prepare-patch.mjs';

const path='backend/src/Foo.cs',base=Buffer.from('one\nold\nline\nfour\nfive\n');
const fixture=(extra={})=>({schema_version:1,repository:'MikeCy-com/Lefteria-FC-OS',head_sha:'a'.repeat(40),
  check_id:'2',path,start_line:2,original_lines:['old','line'],replacement_lines:['new line'],error_codes:['CS0712'],...extra});
const hash=b=>createHash('sha256').update(b).digest('hex');
function git(dir,...args){
  const r=spawnSync('git',['-C',dir,...args],{encoding:'utf8',timeout:8000,
    env:{PATH:process.env.PATH??'/usr/bin:/bin',LANG:'C',GIT_CONFIG_NOSYSTEM:'1',GIT_CONFIG_GLOBAL:'/dev/null',
      GIT_AUTHOR_NAME:'Synthetic Fixture',GIT_AUTHOR_EMAIL:'fixture@example.invalid',
      GIT_COMMITTER_NAME:'Synthetic Fixture',GIT_COMMITTER_EMAIL:'fixture@example.invalid'}});
  assert.equal(r.status,0,r.stderr);return r.stdout.trim();
}
function repository(t){
  const dir=mkdtempSync(join(tmpdir(),'zev-fixture-'));
  t.after(()=>rmSync(dir,{recursive:true,force:true}));
  mkdirSync(join(dir,'backend/src'),{recursive:true});
  writeFileSync(join(dir,path),base);
  writeFileSync(join(dir,'backend/src/Other.cs'),'untouched\n');
  writeFileSync(join(dir,'backend/src/Exec.cs'),base);
  chmodSync(join(dir,'backend/src/Exec.cs'),0o755);
  symlinkSync('Foo.cs',join(dir,'backend/src/Link.cs'));
  git(dir,'init','--initial-branch=main');git(dir,'add','.');git(dir,'commit','-m','synthetic source');
  return {dir,head:git(dir,'rev-parse','HEAD')};
}

test('bundle rejects unknown fields, wrong repository, unsafe paths and oversized/untrusted replacement',()=>{
  assert.equal(validateBundle(fixture()).path,path);
  for(const b of [
    fixture({approved:true}),fixture({schema_version:2}),fixture({repository:'other/repo'}),
    fixture({head_sha:'main'}),fixture({head_sha:'a'.repeat(40)+'\n'}),fixture({check_id:'02'}),
    fixture({check_id:'9223372036854775808'}),fixture({check_id:'2\n'}),
    ...['../Foo.cs','backend/src/../Other.cs','backend/src/.env.ts','backend/src/Auth/Foo.cs','backend/src/ZevFoo.cs',
      'backend/src/Payment.cs','frontend/src/lib/api/schema.ts','backend/src/Foo.cs\n','backend/src/Foo.cs?x','backend/src//Foo.cs'].map(path=>fixture({path})),
    fixture({start_line:0}),fixture({original_lines:[]}),fixture({original_lines:Array(6).fill('old')}),
    fixture({replacement_lines:[]}),fixture({replacement_lines:['old','line']}),fixture({replacement_lines:['  ']}),
    fixture({replacement_lines:['foo\nbar']}),fixture({replacement_lines:['x\uD800']}),
    fixture({replacement_lines:['password = "example"']}),fixture({replacement_lines:Array(10).fill('x'.repeat(400))}),
    fixture({error_codes:['TS2322']}),fixture({error_codes:['CS9999']}),fixture({error_codes:['CS0712','CS0712']})
  ])assert.throws(()=>validateBundle(b),/invalid_bundle/);
});

test('candidate has one deterministic contextual hunk, exact surrounding bytes and no implicit normalization',()=>{
  const result=prepareCandidate(base,fixture());
  assert.equal(result.bytes.toString(),'one\nnew line\nfour\nfive\n');
  assert.match(result.patch,/^diff --git a\/backend\/src\/Foo\.cs b\/backend\/src\/Foo\.cs\n/);
  assert.match(result.patch,/@@ -1,5 \+1,4 @@\n one\n-old\n-line\n\+new line\n four\n five\n$/);
  for(const input of [Buffer.from('one\r\nold\r\nline\r\nfour\r\n'),Buffer.from('one\nold\nline'),Buffer.from([0xff,10]),
    Buffer.from('one\nold\nline\n\u202efour\n')])assert.throws(()=>prepareCandidate(input,fixture()),/unsupported_source/);
  assert.throws(()=>prepareCandidate(base,fixture({original_lines:['different','line']})),/original_lines_mismatch/);
  assert.throws(()=>prepareCandidate(base,fixture({start_line:999})),/original_lines_mismatch/);
  assert.throws(()=>prepareCandidate(Buffer.from('old\nline\n'),fixture({start_line:1})),/insufficient_patch_context/);
});

test('actual Git patch is applied to an isolated file from the exact object, leaving checkout and index untouched',{skip:process.platform==='win32'},t=>{
  const {dir,head}=repository(t);
  // A modified worktree must not become the base of the operation.
  writeFileSync(join(dir,path),'dirty working copy\n');
  const status=git(dir,'status','--porcelain');
  const {directory,receipt}=stagePatch(dir,fixture({head_sha:head}));
  t.after(()=>rmSync(directory,{recursive:true,force:true}));
  const patched=readFileSync(join(directory,'workspace',path));
  assert.equal(patched.toString(),'one\nnew line\nfour\nfive\n');
  assert.equal(receipt.head_sha,head);assert.equal(receipt.base_blob_sha,git(dir,'rev-parse',head+':'+path));
  assert.equal(receipt.candidate_sha256,hash(patched));assert.equal(receipt.base_sha256,hash(base));
  assert.equal(receipt.patch_sha256,hash(readFileSync(join(directory,'candidate.patch'))));
  assert.equal(receipt.state,'patch_applied_untested');assert.equal(receipt.repository_modified,false);
  assert.equal(receipt.tests_executed,false);assert.equal(receipt.release_authorized,false);
  assert.deepEqual(JSON.parse(readFileSync(join(directory,'receipt.json'),'utf8')),receipt);
  assert.equal(git(dir,'status','--porcelain'),status);assert.equal(git(dir,'rev-parse','HEAD'),head);
  assert.equal(readFileSync(join(dir,path),'utf8'),'dirty working copy\n');
  assert.equal(readFileSync(join(dir,'backend/src/Other.cs'),'utf8'),'untouched\n');
});

test('staging rejects missing commit, missing path, symlink and executable modes, and stale original lines',{skip:process.platform==='win32'},t=>{
  const {dir,head}=repository(t);
  assert.throws(()=>stagePatch(dir,fixture()),/git_operation_failed/);
  for(const p of ['backend/src/Missing.cs','backend/src/Link.cs','backend/src/Exec.cs'])
    assert.throws(()=>stagePatch(dir,fixture({head_sha:head,path:p})),/not_regular_tracked_file/);
  assert.throws(()=>stagePatch(dir,fixture({head_sha:head,original_lines:['stale']})),/original_lines_mismatch/);
  assert.equal(git(dir,'status','--porcelain'),'');
});
