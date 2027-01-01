#!/usr/bin/env node
// Trusted host entry point; no signing of imported native receipts, publication,
// database operation, remote request or candidate-code execution.
import {realpathSync,writeFileSync} from 'node:fs';
import {dirname,isAbsolute,relative,resolve} from 'node:path';
import {pathToFileURL} from 'node:url';
import {createSourceEvidence,verifySourceEvidence,readBoundedFile,parseCanonicalJSON} from './source-evidence.mjs';

function main(){
  const [operation,...args]=process.argv.slice(2);
  if(!['--create','--verify'].includes(operation)||args.length!==(operation==='--create'?10:8))
    throw new Error('source_evidence_usage');
  const [repoPath,contextPath,handoffPath,receiptPath,attestationPath,buildKeyPath,...rest]=args;
  const repo=realpathSync(repoPath);
  const options={repo,context:parseCanonicalJSON(readBoundedFile(contextPath,16384)),
    handoff:parseCanonicalJSON(readBoundedFile(handoffPath,65536)),
    buildReceiptBytes:readBoundedFile(receiptPath,32768),buildAttestationBytes:readBoundedFile(attestationPath,32768),
    buildPublicKeyDer:readBoundedFile(buildKeyPath,512)};
  if(operation==='--verify'){
    const result=verifySourceEvidence({...options,packetBytes:readBoundedFile(rest[0],65536),
      evidencePublicKeyDer:readBoundedFile(rest[1],512)});
    process.stdout.write(JSON.stringify(result)+'\n');
    return;
  }
  const [verifierPath,solverPath,signingKeyPath,outputPath]=rest;
  const output=resolve(outputPath),parent=realpathSync(dirname(output)),rel=relative(repo,parent);
  if(!rel||(!rel.startsWith('..'+(process.platform==='win32'?'\\':'/'))&&rel!=='..'&&!isAbsolute(rel)))
    throw new Error('evidence_output_must_be_outside_repository');
  const packet=createSourceEvidence({...options,verifierPath,solverPath,signingKeyPath});
  writeFileSync(output,JSON.stringify(packet,null,2)+'\n',{flag:'wx',mode:0o600});
  process.stdout.write(JSON.stringify({status:'source_evidence_signed',candidate_commit_sha:options.context.candidate_commit_sha,
    source_path:options.context.source_path,artifact_kind:'source_blob',evidence_file:output,release_authorized:false})+'\n');
}
if(process.argv[1]&&pathToFileURL(resolve(process.argv[1])).href===import.meta.url){
  try{main();}catch{
    process.stderr.write('ZEV source evidence refused or unconfirmed. No release authorized.\n');
    process.exitCode=1;
  }
}
