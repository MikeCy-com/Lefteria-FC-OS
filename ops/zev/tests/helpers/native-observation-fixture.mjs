// Synthetic repair/DB lineage, actual source proof and actual retained archive.
// This does not claim that a real remote repair build or PR was executed.
import {generateKeyPairSync,randomUUID} from 'node:crypto';
import {readFileSync} from 'node:fs';
import {join} from 'node:path';
import {fixture,hash,pretty,tools,write,outputPath} from './native-build-fixture.mjs';
import {buildAttestation} from '../../run-cycle.mjs';
import {createSourceEvidence} from '../../source-evidence.mjs';
import {createNativeBuildEvidence} from '../../native-build-evidence.mjs';
import {observeNativeEvidence} from '../../native-evidence-observation.mjs';

export function nativeObservationFixture(t,options={}){
  const f=fixture(t,options);
  if(options.cycleId||options.checkId){
    if(options.checkId){
      f.bundle={...f.bundle,check_id:options.checkId};
      f.receipt={...f.receipt,check_id:options.checkId};f.buildReceiptBytes=pretty(f.receipt);
    }
    f.handoff={...f.handoff,cycle_id:options.cycleId??f.handoff.cycle_id,
      bundle_json:JSON.stringify(f.bundle),bundle_sha256:hash(JSON.stringify(f.bundle))};
    f.buildAttestationBytes=pretty(buildAttestation(f.handoff,f.buildReceiptBytes,f.buildFinishedAt,f.buildKeys.privateKey).envelope);
    f.sourceContext={...f.sourceContext,cycle_id:f.handoff.cycle_id,bundle_sha256:f.handoff.bundle_sha256,
      build_attestation_sha256:hash(f.buildAttestationBytes)};
    f.sourceInputs={...f.sourceInputs,context:f.sourceContext,handoff:f.handoff,buildReceiptBytes:f.buildReceiptBytes,
      buildAttestationBytes:f.buildAttestationBytes};
    f.sourcePacket=createSourceEvidence({...f.sourceInputs,verifierPath:tools.verifierPath,solverPath:tools.solverPath,
      signingKeyPath:f.sourceSigningKeyPath});
    f.sourcePacketBytes=pretty(f.sourcePacket);
    f.sourceEvidence={...f.sourceInputs,packetBytes:f.sourcePacketBytes,evidencePublicKeyDer:f.sourcePublicKeyDer};
    f.context={...f.context,source_evidence_sha256:hash(f.sourcePacketBytes),requested_at:new Date().toISOString()};
  }
  f.native=createNativeBuildEvidence({sourceEvidence:f.sourceEvidence,context:f.context,compilerPath:tools.compilerPath,
    signingKeyPath:f.nativeSigningKeyPath,outputDirectory:outputPath(f)});
  f.observerKeys=generateKeyPairSync('ec',{namedCurve:'prime256v1'});
  f.observerDer=f.observerKeys.publicKey.export({format:'der',type:'spki'});
  f.observerKeyPath=join(f.root,'observation-private.pem');
  write(f.observerKeyPath,f.observerKeys.privateKey.export({format:'pem',type:'pkcs8'}));
  f.observerPin=hash(f.observerDer);
  f.readEvidence=()=>({sourceEvidence:f.sourceEvidence,context:f.context,
    packetBytes:readFileSync(f.native.evidence_file),artifactBytes:readFileSync(f.native.artifact_file),buildPublicKeyDer:f.nativePublicKeyDer});
  const envelope=JSON.parse(f.buildAttestationBytes.toString('utf8'));
  f.dossier={schema_version:1,repository:f.bundle.repository,cycle_id:f.handoff.cycle_id,revision:f.handoff.revision,
    source_pull_number:1078,source_head_sha:f.baseCommit,check_id:f.bundle.check_id,path:f.repairedPath,draft_pull_number:1079,
    draft_head_sha:f.candidateCommit,base_branch:'main',branch:'zev/synthetic-'+randomUUID(),bundle_sha256:f.handoff.bundle_sha256,
    attestation_sha256:hash(envelope.payload),report_sha256:hash(envelope.payload+'\n'+envelope.signature),
    signer_sha256:hash(f.buildPublicKeyDer),payload:envelope.payload,signature:envelope.signature,reconciled_at:new Date().toISOString()};
  f.observe=(changes={})=>observeNativeEvidence({readDossier:()=>f.dossier,readEvidence:f.readEvidence,
    signingKeyPath:f.observerKeyPath,signerSha256:f.observerPin,...changes});
  return f;
}
