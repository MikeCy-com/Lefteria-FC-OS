// Required real Compose renderer check. Synthetic config only; never build, run, or contact a daemon.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtemp, readFile, rm, writeFile } from 'node:fs/promises';
import { createHash } from 'node:crypto';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { generateEdge } from './generate-edge.mjs';

const fromHere = name => fileURLToPath(new URL(name, import.meta.url));
const contractPath = fromHere('../../contracts/openapi.json');
const preview = 'srv1649602.hstgr.cloud';
const webKey = 'PREVIEW_ACADEMY_MOBILE_AGE_PATHWAY_ENABLED';
const operatorUi = 'PREVIEW_ACADEMY_WEBADMIN_AGE_OPERATOR_ENABLED';
const allMobile = [
  'ACADEMY_AGE_PATHWAY', 'ACADEMY_ADULT_PATHWAY_READ', 'ACADEMY_LESSON_START', 'ACADEMY_LESSON_STATE',
  'ACADEMY_LESSON_CONTINUATION_READ', 'ACADEMY_LESSON_CONTINUATION_FINISH', 'ACADEMY_LESSON_CONTINUATION_STATE',
  'DELIVERY'
].map(key => 'PREVIEW_TRAINING_HUB_' + key + '_ENABLED');
const adminFlags = [
  'PREVIEW_WEB_ADMIN_ENABLED', 'PREVIEW_TRAINING_HUB_ACADEMY_ADULT_EDITORIAL_ADMIN_ENABLED',
  'PREVIEW_TRAINING_HUB_ACADEMY_ADULT_EDITORIAL_PUBLISH_ENABLED'
];

const reminder = 'PREVIEW_TRAINING_HUB_ACADEMY_LESSON_REMINDERS_EXACT_ENABLED';
const adultMaster = 'PREVIEW_TRAINING_HUB_ACADEMY_ADULT_LEARNER_RELEASE_ADMIN_ENABLED';
const adultEnable = 'PREVIEW_TRAINING_HUB_ACADEMY_ADULT_LEARNER_RELEASE_ENABLE_ENABLED';
const pairedMaster = 'PREVIEW_TRAINING_HUB_ACADEMY_PAIRED_CUTOFF_ADMIN_ENABLED';
const pairedPrepare = 'PREVIEW_TRAINING_HUB_ACADEMY_CONTINUATION_PREPARE_ENABLED';
const pairedEnable = 'PREVIEW_TRAINING_HUB_ACADEMY_PAIRED_CUTOFF_ENABLE_ENABLED';
const webAdmin = 'PREVIEW_WEB_ADMIN_ENABLED';
const fanVideoInput = 'PREVIEW_FAN_COMMUNITY_VIDEO_PROCESSING_ENABLED';
const fanVideoApi = 'FanCommunity__VideoProcessingEnabled';
const apiEnv = key => key === 'WebAdmin__Enabled' ? webAdmin
  : 'PREVIEW_' + key.replace('TrainingHub__', 'TRAINING_HUB_').replace(/([a-z])([A-Z])/g, '$1_$2').toUpperCase();
const modes = [
  { label: 'adult learner-release edge only', learnerRelease: true, enabled: [webAdmin], accepted: false },
  { label: 'Web operator panel only', enabled: [operatorUi], accepted: false },
  { label: 'Web operator panel with one edge', learnerRelease: true, enabled: [operatorUi, webAdmin, adultMaster], accepted: false },
  { label: 'Web operator panel with both maintenance edges', learnerRelease: true, paired: true,
    enabled: [operatorUi, webAdmin, adultMaster, pairedMaster], accepted: true },
  { label: 'adult learner-release maintenance', learnerRelease: true, enabled: [webAdmin, adultMaster], accepted: true },
  { label: 'adult learner-release writer only', enabled: [webAdmin, adultEnable], accepted: false },
  { label: 'paired cutoff auth missing', paired: true, enabled: [pairedMaster, pairedPrepare], accepted: false },
  { label: 'paired cutoff missing master', paired: true, enabled: [webAdmin, pairedEnable], accepted: false },
  { label: 'paired cutoff writer needs edge', enabled: [webAdmin, pairedMaster, pairedEnable], accepted: false },
  { label: 'independent private operator edges', learnerRelease: true, paired: true,
    enabled: [webAdmin, adultMaster, adultEnable, pairedMaster, pairedPrepare, pairedEnable], accepted: true },
  { label: 'reminder edge only', exact: true, enabled: [], accepted: false },
  { label: 'reminder API only', enabled: [reminder], accepted: false },
  { label: 'reminder preference wiring only', exact: true, enabled: [reminder], accepted: true },
  { label: 'all dark', mobile: false, admin: false, enabled: [], accepted: true, coherent: false },
  { label: 'edge only', mobile: true, admin: false, enabled: [], accepted: false, coherent: false },
  { label: 'Web only', mobile: false, admin: false, enabled: [webKey], accepted: false, coherent: false },
  { label: 'joint with independent admin', mobile: true, admin: true,
    enabled: [webKey, ...allMobile, ...adminFlags], accepted: true, coherent: true },
  { label: 'fan video empty input stays disabled', enabled: [], accepted: true,
    variables: { [fanVideoInput]: '' }, fanOnly: true },
  { label: 'fan video explicit false stays disabled', enabled: [], accepted: true,
    variables: { [fanVideoInput]: 'false' }, fanOnly: true },
  { label: 'fan video explicit preview opt-in', enabled: [], accepted: true,
    variables: { [fanVideoInput]: 'true' }, fanOnly: true, fanAdmission: true },
  { label: 'root fan video opt-in does not enable preview', enabled: [], accepted: true,
    variables: { FAN_COMMUNITY_VIDEO_PROCESSING_ENABLED: 'true' }, fanOnly: true }
];

async function main() {
  const temp = await mkdtemp(join(tmpdir(), 'academy-age-compose-ci-'));
  try {
    const source = await readFile(contractPath);
    const contract = JSON.parse(source);
    const digest = createHash('sha256').update(source).digest('hex');
    // No inherited Compose settings, credentials, contexts or profile variables.
    const environment = { PATH: process.env.PATH ?? '/usr/bin:/bin', HOME: temp };
    const fixtures = {
      PREVIEW_HOST: preview, PREVIEW_CERT_DIRECTORY: temp, PREVIEW_MANIFEST_DIRECTORY: temp,
      PREVIEW_API_IMAGE: 'preview-api:ci', PREVIEW_WEB_IMAGE: 'preview-web:ci', PREVIEW_IMPORT_IMAGE: 'preview-import:ci',
      PREVIEW_APP_PASSWORD: 'synthetic-only', PREVIEW_OWNER_PASSWORD: 'synthetic-only',
      PREVIEW_SIGNING_KEY: 'synthetic-only', PREVIEW_OTP_KEY: 'synthetic-only', PREVIEW_GATE_HASH: 'synthetic-only'
    };
    let fanBaseline;
    for (const mode of modes) {
      const flags = Object.fromEntries(mode.enabled.map(key => [key, 'true']));
      const envFile = join(temp, 'preview.env');
      const edgeFile = join(temp, 'Caddyfile');
      await writeFile(envFile, Object.entries({ ...fixtures, ...flags, ...(mode.variables ?? {}) }).map(([k, v]) => k + '=' + v).join('\n') + '\n', { mode: 0o600 });
      await writeFile(edgeFile, generateEdge(contract, preview, digest, {
        academyAgePathwayMobile: mode.mobile ?? false, adultEditorial: mode.admin ?? false, academyExactReminder: mode.exact ?? false,
        academyAdultLearnerRelease: mode.learnerRelease ?? false, academyPairedCutoff: mode.paired ?? false
      }), { mode: 0o600 });

      const rendered = spawnSync('docker', ['compose', '--env-file', envFile, '-f', fromHere('./compose.yaml'),
        '-f', fromHere('./compose.academy-age-pathway.yaml'), 'config', '--format', 'json'],
      { env: environment, maxBuffer: 2 * 1024 * 1024, timeout: 30000 });
      // Never print renderer stdout/stderr, even if a fixture is malformed.
      assert.equal(rendered.status, 0);
      assert.ok(rendered.stdout?.length > 0);
      const renderedConfig = JSON.parse(rendered.stdout);
      assert.equal(renderedConfig.services.api.environment[fanVideoApi], mode.fanAdmission ? 'true' : 'false');
      for (const [serviceName, service] of Object.entries(renderedConfig.services)) {
        if (serviceName !== 'api') assert.equal(Object.hasOwn(service.environment ?? {}, fanVideoApi), false);
      }
      if (mode.label === 'all dark' || mode.fanOnly) {
        const withoutFanAdmission = structuredClone(renderedConfig);
        delete withoutFanAdmission.services.api.environment[fanVideoApi];
        if (mode.label === 'all dark') fanBaseline = withoutFanAdmission;
        else assert.deepEqual(withoutFanAdmission, fanBaseline, 'Fan admission must not change any other preview configuration');
      }
      const checked = spawnSync(process.execPath, [fromHere('./check-academy-age-pathway.mjs'), contractPath, edgeFile, preview],
        { input: rendered.stdout, encoding: 'utf8', env: environment, maxBuffer: 64 * 1024, timeout: 30000 });
      assert.equal(checked.status, mode.accepted ? 0 : 1);
      const result = JSON.parse(checked.stdout);
      assert.equal(result.accepted, mode.accepted);
      assert.equal(result.edge.exactGeneratedFile, true);
      assert.equal(result.edge.mobileRoutes, mode.mobile ?? false);
      assert.equal(result.edge.adminRoutes, mode.admin ?? false);
      assert.equal(result.web.ACADEMY_MOBILE_AGE_PATHWAY_ENABLED.enabled, mode.enabled.includes(webKey));
      assert.equal(result.checks.mobileCoherent, mode.coherent ?? false);
      assert.equal(result.checks.literalFlags, true);
      assert.equal(result.web.ACADEMY_MOBILE_AGE_PATHWAY_ENABLED.present, true);
      assert.equal(result.web.ACADEMY_WEBADMIN_AGE_OPERATOR_ENABLED.present, true);
      assert.equal(result.web.ACADEMY_WEBADMIN_AGE_OPERATOR_ENABLED.enabled, mode.enabled.includes(operatorUi));
      assert.equal(result.edge.exactReminderRoutes, mode.exact ?? false);
      assert.equal(result.edge.adultLearnerReleaseRoute, mode.learnerRelease ?? false);
      assert.equal(result.edge.pairedCutoffRoute, mode.paired ?? false);
      for (const [key, flag] of Object.entries(result.api)) {
        assert.equal(flag.present, true);
        assert.equal(flag.enabled, mode.enabled.includes(apiEnv(key)), key);
      }
      assert.equal(result.checks.databaseReleaseVerified, false);
      assert.equal(result.checks.editorialApprovalVerified, false);
      assert.equal(result.checks.activationVerified, false);
      console.log('Verified synthetic Compose mode: ' + mode.label);
    }
  } finally { await rm(temp, { recursive: true, force: true }); }
}

main().catch(() => {
  // Captured Compose output can contain credentials. Emit only a fixed failure.
  console.error('Required synthetic Docker Compose wiring verification failed.');
  process.exitCode = 1;
});
