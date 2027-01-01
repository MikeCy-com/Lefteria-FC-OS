#!/usr/bin/env node
// Explicit offline commands. No imported-artifact signing or release action.
import {realpathSync} from 'node:fs';
import {resolve} from 'node:path';
import {pathToFileURL} from 'node:url';
import {parseCanonicalJSON,readBoundedFile} from './source-evidence.mjs';
import {createNativeBuildEvidence,verifyNativeBuildEvidence} from './native-build-evidence.mjs';

function main(){
  const [operation,...args]=process.argv.slice(2);
  if(!['--create','--verify'].includes(operation)||args.length!==12)throw new Error('native_build_evidence_usage');
  const [repoPath,sourceContextPath,handoffPath,receiptPath,attestationPath,buildKeyPath,sourcePacketPath,
    sourceKeyPath,contextPath,...rest]=args;
  const sourceEvidence={repo:realpathSync(repoPath),context:parseCanonicalJSON(readBoundedFile(sourceContextPath,16384)),
    handoff:parseCanonicalJSON(readBoundedFile(handoffPath,65536)),buildReceiptBytes:readBoundedFile(receiptPath,32768),
    buildAttestationBytes:readBoundedFile(attestationPath,32768),buildPublicKeyDer:readBoundedFile(buildKeyPath,512),
    packetBytes:readBoundedFile(sourcePacketPath,65536),evidencePublicKeyDer:readBoundedFile(sourceKeyPath,512)};
  const context=parseCanonicalJSON(readBoundedFile(contextPath,16384));
  const result=operation==='--create'?
    createNativeBuildEvidence({sourceEvidence,context,compilerPath:rest[0],signingKeyPath:rest[1],outputDirectory:rest[2]}):
    verifyNativeBuildEvidence({sourceEvidence,context,artifactBytes:readBoundedFile(rest[0],1024*1024),
      packetBytes:readBoundedFile(rest[1],32768),buildPublicKeyDer:readBoundedFile(rest[2],512)});
  process.stdout.write(JSON.stringify(result)+'\n');
}
if(process.argv[1]&&pathToFileURL(resolve(process.argv[1])).href===import.meta.url){
  try{main();}catch{
    process.stderr.write('ZEV native build evidence refused or unconfirmed. No release authorized.\n');
    process.exitCode=1;
  }
}
