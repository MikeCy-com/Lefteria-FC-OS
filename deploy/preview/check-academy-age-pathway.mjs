import { createHash } from 'node:crypto';
import { readFile } from 'node:fs/promises';
import { pathToFileURL } from 'node:url';
import { generateEdge } from './generate-edge.mjs';

const webKey = 'ACADEMY_MOBILE_AGE_PATHWAY_ENABLED';
const operatorUiKey = 'ACADEMY_WEBADMIN_AGE_OPERATOR_ENABLED';
const apiKeys = [
  'AcademyAgePathwayEnabled',
  'AcademyAdultPathwayReadEnabled',
  'AcademyLessonStartEnabled',
  'AcademyLessonStateEnabled',
  'AcademyLessonContinuationReadEnabled',
  'AcademyLessonContinuationFinishEnabled',
  'AcademyLessonContinuationStateEnabled'
].map(key => 'TrainingHub__' + key);
const reminderKey = 'TrainingHub__AcademyLessonRemindersExactEnabled';
const deliveryKey = 'TrainingHub__DeliveryEnabled';
const editorKeys = ['TrainingHub__AcademyAdultEditorialAdminEnabled', 'TrainingHub__AcademyAdultEditorialPublishEnabled'];
const adminKey = 'WebAdmin__Enabled';
const learnerReleaseKeys = [
  'TrainingHub__AcademyAdultLearnerReleaseAdminEnabled', 'TrainingHub__AcademyAdultLearnerReleaseEnableEnabled'
];
const pairedCutoffKeys = [
  'TrainingHub__AcademyPairedCutoffAdminEnabled', 'TrainingHub__AcademyContinuationPrepareEnabled',
  'TrainingHub__AcademyPairedCutoffEnableEnabled'
];
const composeBound = 2 * 1024 * 1024;
const edgeBound = 4 * 1024 * 1024;

function flags(config, service, keys) {
  const values = config?.services?.[service]?.environment;
  if (!values || typeof values !== 'object' || Array.isArray(values)) throw new Error();
  return Object.fromEntries(keys.map(key => {
    const present = Object.hasOwn(values, key);
    const value = present ? values[key] : undefined;
    return [key, { present, literal: !present || value === 'true' || value === 'false', enabled: value === 'true' }];
  }));
}

export function inspectPreviewWiring(config, contractBytes, suppliedEdge, host) {
  const web = flags(config, 'web', [webKey, operatorUiKey]);
  const api = flags(config, 'api', [...apiKeys, deliveryKey, ...editorKeys, adminKey, reminderKey, ...learnerReleaseKeys, ...pairedCutoffKeys]);
  if (!Buffer.isBuffer(contractBytes) || contractBytes.length > edgeBound || suppliedEdge.length > edgeBound) throw new Error();
  const contract = JSON.parse(new TextDecoder('utf-8', { fatal: true }).decode(contractBytes));
  const digest = createHash('sha256').update(contractBytes).digest('hex');
  // Read only exact generated marker lines as hints; the complete byte
  // comparison remains the trust decision and rejects any edited route.
  const proposal = Object.fromEntries([
    ['academyAgePathwayMobile', 'academy_age_mobile_get'],
    ['adultEditorial', 'adult_editorial_post'],
    ['academyExactReminder', 'academy_exact_reminder_mobile_get'],
    ['academyAdultLearnerRelease', 'academy_adult_learner_release_post'],
    ['academyPairedCutoff', 'academy_paired_cutoff_post']
  ].map(([option, marker]) => [option, suppliedEdge.includes(`\n  @${marker} {\n`)]));
  const edgeMatch = suppliedEdge === generateEdge(contract, host, digest, proposal) ? proposal : undefined;

  const mobileObserved = edgeMatch?.academyAgePathwayMobile === true;
  const adminObserved = edgeMatch?.adultEditorial === true;
  const mobileRequested = web[webKey].enabled || apiKeys.some(key => api[key].enabled) || mobileObserved;
  const mobileCoherent = mobileObserved && web[webKey].enabled &&
    apiKeys.every(key => api[key].enabled) && api[deliveryKey].enabled;
  // Retaining the verified admin edge with WebAdmin auth and both write switches
  // off is intentional: an authenticated operator can still inspect/withdraw.
  const editorialDependency = (!adminObserved || api[adminKey].enabled) &&
    (!editorKeys.some(key => api[key].enabled) || (adminObserved && api[adminKey].enabled));
  const reminderObserved = edgeMatch?.academyExactReminder === true;
  const reminderHost = api[reminderKey].enabled;
  const reminderCoherent = reminderObserved === reminderHost;
  const learnerReleaseObserved = edgeMatch?.academyAdultLearnerRelease === true;
  const pairedCutoffObserved = edgeMatch?.academyPairedCutoff === true;
  const operatorCoherent = (observed, [master, ...writes]) => {
    const reachable = observed && api[master].enabled && api[adminKey].enabled;
    const requested = observed || api[master].enabled || writes.some(key => api[key].enabled);
    return !requested || reachable;
  };
  const learnerReleaseCoherent = operatorCoherent(learnerReleaseObserved, learnerReleaseKeys);
  const pairedCutoffCoherent = operatorCoherent(pairedCutoffObserved, pairedCutoffKeys);
  const operatorUiCoherent = !web[operatorUiKey].enabled ||
    (learnerReleaseObserved && pairedCutoffObserved && learnerReleaseCoherent && pairedCutoffCoherent);
  const literalFlags = [...Object.values(web), ...Object.values(api)].every(value => value.literal);
  return {
    accepted: Boolean(edgeMatch && literalFlags && (!mobileRequested || mobileCoherent) && editorialDependency &&
      reminderCoherent && learnerReleaseCoherent && pairedCutoffCoherent && operatorUiCoherent),
    web,
    api,
    edge: { exactGeneratedFile: Boolean(edgeMatch), mobileRoutes: mobileObserved, adminRoutes: adminObserved,
      exactReminderRoutes: reminderObserved, adultLearnerReleaseRoute: learnerReleaseObserved, pairedCutoffRoute: pairedCutoffObserved },
    checks: {
      literalFlags, mobileRequested, mobileCoherent, editorialDependency, reminderCoherent,
      learnerReleaseCoherent, pairedCutoffCoherent, operatorUiCoherent,
      reminderPreferenceWiring: reminderObserved && reminderHost,
      reminderLessonWiring: reminderObserved && reminderHost && api[deliveryKey].enabled,
      runningImagesVerified: false, runningContainersVerified: false, databaseReleaseVerified: false,
      editorialApprovalVerified: false, activationVerified: false
    }
  };
}

async function main(args) {
  if (args.length !== 3) throw new Error();
  const [contractPath, edgePath, host] = args;
  const chunks = [];
  let length = 0;
  for await (const chunk of process.stdin) {
    length += chunk.length;
    if (length > composeBound) throw new Error();
    chunks.push(chunk);
  }
  const config = JSON.parse(new TextDecoder('utf-8', { fatal: true }).decode(Buffer.concat(chunks)));
  const contract = await readFile(contractPath);
  const caddy = await readFile(edgePath, 'utf8');
  const result = inspectPreviewWiring(config, contract, caddy, host);
  process.stdout.write(JSON.stringify(result) + '\n');
  if (!result.accepted) process.exitCode = 1;
}

if (process.argv[1] && pathToFileURL(process.argv[1]).href === import.meta.url) {
  main(process.argv.slice(2)).catch(() => {
    // The full effective config may contain credentials. No values/errors are emitted.
    console.error('Preview wiring preflight refused.');
    process.exitCode = 1;
  });
}
