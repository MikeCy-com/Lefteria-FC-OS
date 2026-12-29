import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { mkdir, writeFile } from 'node:fs/promises';
import { createServer } from 'node:net';
import { fileURLToPath } from 'node:url';
import { setTimeout as delay } from 'node:timers/promises';
import { randomBytes } from 'node:crypto';

const root = new URL('../../', import.meta.url);
const listener = createServer();
listener.listen(0, '127.0.0.1');
await once(listener, 'listening');
const port = listener.address().port;
await new Promise((resolve, reject) => listener.close((error) => error ? reject(error) : resolve()));
const origin = `http://127.0.0.1:${port}`;
const host = process.env.DOTNET_HOST_PATH || 'dotnet';
const dll = fileURLToPath(new URL('backend/src/LefteriaFc.Api/bin/Release/net10.0/LefteriaFc.Api.dll', root));

// This host always uses a deliberately closed loopback database port. Export
// and smoke checks must never inherit an operator's real database credentials.
const child = spawn(host, [dll, '--urls', origin, '--environment', 'Development'], {
  cwd: fileURLToPath(root),
  env: {
    ...process.env,
    ASPNETCORE_ENVIRONMENT: 'Development',
    ASPNETCORE_URLS: origin,
    DOTNET_ENVIRONMENT: 'Development',
    DOTNET_URLS: origin,
    MobileAuth__SigningKey: randomBytes(32).toString('base64'),
    MobileAuth__OtpKey: randomBytes(32).toString('base64'),
    LegacyMobileBridge__Enabled: 'false', LegacyMobileBridge__SigningSecret: '',
    LegacyMobileBridge__FingerprintKey: '', LegacyMobileBridge__StartsAt: '', LegacyMobileBridge__EndsAt: '',
    Twilio__AccountSid: '', Twilio__AuthToken: '', Twilio__FromNumber: '',
    WebAdmin__Enabled: 'false', WebAdmin__Password: '', WebAdmin__ThrottleKey: '',
    AcademySporting__PublicReadEnabled: 'false',
    ConnectionStrings__Postgres: 'Host=127.0.0.1;Port=1;Database=contract;Username=contract;Password=contract-only;Timeout=1'
  },
  stdio: ['ignore', 'pipe', 'pipe'],
  windowsHide: true
});
let logs = '';
let startupError;
child.on('error', (error) => { startupError = error; });
for (const stream of [child.stdout, child.stderr]) {
  stream.on('data', (chunk) => { logs = (logs + chunk).slice(-8000); });
}

try {
  let response;
  let lastAttempt = 'no response';
  const deadline = Date.now() + 30000;
  while (Date.now() < deadline) {
    if (startupError) throw startupError;
    if (child.exitCode !== null) throw new Error(`API exited during startup. ${logs}`);
    try {
      response = await fetch(`${origin}/api/openapi/v1.json`, { signal: AbortSignal.timeout(5000) });
      if (response.ok) break;
      lastAttempt = `HTTP ${response.status}`;
    } catch (error) {
      lastAttempt = `${error.message} (${error.cause?.code ?? error.name})`;
    }
    await delay(100);
  }
  if (!response?.ok) throw new Error(`OpenAPI endpoint was unavailable: ${lastAttempt}. ${logs}`);
  const document = await response.json();
  assert.ok(document.paths['/api/health/live']);
  // The social API uses the existing mobile and moderator identities. Preserve
  // binary ingestion and asynchronous acceptance in the generated client.
  const fanSocial = '/api/mobile/fan-community/social';
  const fanAdvertising = '/api/admin/marketing/fan-feed-placements';
  for (const [path, methods] of Object.entries(document.paths)) {
    if (path.startsWith(`${fanSocial}/`)) {
      for (const method of ['get', 'put', 'post', 'delete'])
        if (methods[method]) assert.deepEqual(methods[method].security, [{ Mobile: [] }]);
    }
    if (path.startsWith('/api/admin/social/fan-content/')) {
      for (const method of ['get', 'post', 'put'])
        if (methods[method]) assert.deepEqual(methods[method].security, [{ WebAdmin: [] }]);
    }
    if (path === fanAdvertising || path.startsWith(`${fanAdvertising}/`)) {
      for (const method of ['get', 'put', 'post', 'delete']) {
        if (!methods[method]) continue;
        assert.deepEqual(methods[method].security, [{ WebAdmin: [] }]);
        assert.equal(methods[method].parameters.filter(p => p.name === 'organization_id' && p.in === 'query' && p.required).length, 1,
          `${method.toUpperCase()} ${path} must declare the required organization query`);
      }
    }
  }
  assert.equal(document.paths[`${fanSocial}/capabilities`].get.responses['200'].content['application/json'].schema.$ref,
    '#/components/schemas/FanSocialCapabilities');
  assert.deepEqual(Object.keys(document.components.schemas.FanSocialCapabilities.properties).sort(),
    ['max_video_bytes', 'max_video_seconds', 'video_upload_enabled']);
  const fanVideoUpload = document.paths[`${fanSocial}/posts/{postId}/video/{videoId}`].put;
  assert.deepEqual(Object.keys(fanVideoUpload.requestBody.content).sort(), ['video/mp4', 'video/quicktime', 'video/webm']);
  assert.equal(document.components.schemas.FanVideoUploadBody.type, 'string');
  assert.equal(document.components.schemas.FanVideoUploadBody.format, 'binary');
  for (const status of ['202', '401', '403', '409', '413', '422', '429', '503'])
    assert.ok(fanVideoUpload.responses[status], `Fan video upload must document ${status}`);
  assert.equal(document.components.schemas.FanSocialPost.properties.own.type, 'boolean');
  assert.ok(document.components.schemas.FanSocialPost.required.includes('audience'));
  assert.ok(document.components.schemas.FanSocialPost.required.includes('state'));
  assert.deepEqual(Object.keys(document.paths[fanAdvertising]).sort(), ['get']);
  assert.deepEqual(Object.keys(document.paths[`${fanAdvertising}/{id}/image`]).sort(), ['delete', 'get', 'post']);
  assert.ok(document.paths[`${fanAdvertising}/{id}/image`].post.requestBody.content['multipart/form-data']);
  assert.deepEqual(Object.keys(document.paths[`${fanSocial}/advertisements`]), ['get']);
  assert.deepEqual(Object.keys(document.paths[`${fanSocial}/advertisements/{id}/image`]), ['get']);
  assert.deepEqual(document.paths['/api/admin/auth/me'].get.security, [{ WebAdmin: [] }]);
  assert.equal(document.components.securitySchemes.WebAdmin.in, 'cookie');
  assert.equal(document.components.securitySchemes.WebAdmin.name, '__Host-lefteria-admin');
  assert.equal(document.paths['/api/admin/auth/login'].post.security, undefined);
  const login = document.paths['/api/admin/auth/login'].post;
  const command = document.components.schemas.WebAdminLoginCommand;
  assert.equal(command.properties.sms_capable.type, 'boolean');
  assert.ok(!command.required.includes('sms_capable'));
  assert.equal(login.responses['200'].content['application/json'].schema.$ref, '#/components/schemas/WebAdminSessionDto');
  assert.equal(login.responses['202'].content['application/json'].schema.$ref, '#/components/schemas/AdminSmsPendingLogin');
  assert.deepEqual(document.components.schemas.AdminSmsPendingLogin.required, ['challenge_token']);
  const changelog = document.paths['/api/changelog'].get;
  assert.equal(changelog.operationId, 'GetPublicChangelog');
  assert.equal(changelog.security, undefined);
  assert.deepEqual(Object.keys(changelog.responses).sort(), ['200', '503']);
  assert.equal(changelog.responses['200'].content['application/json'].schema.$ref, '#/components/schemas/PublicChangelogDocument');
  assert.deepEqual(document.components.schemas.PublicChangelogDocument.required.sort(), ['items', 'version']);
  assert.deepEqual(Object.keys(document.components.schemas.PublicChangelogEntry.properties).sort(),
    ['created_at', 'id', 'items', 'released_at', 'status', 'summary', 'title', 'type', 'updated_at', 'version']);
  assert.equal(document.paths['/api/admin/changelog'], undefined);
  assert.equal(document.paths['/api/admin/system/status'], undefined);
  const liveStatus = document.paths['/api/live-status'];
  assert.deepEqual(Object.keys(liveStatus), ['get']);
  assert.equal(liveStatus.get.operationId, 'GetPublicLiveStatus');
  assert.equal(liveStatus.get.security, undefined);
  assert.deepEqual(Object.keys(liveStatus.get.responses).sort(), ['200', '503']);
  assert.deepEqual(document.components.schemas.PublicLiveStatusDocument.required, ['live']);
  assert.deepEqual(Object.keys(document.components.schemas.PublicLiveStatusFixture.properties).sort(),
    ['away_score', 'away_team', 'home_score', 'home_team', 'id', 'team_type']);
  assert.equal(document.paths['/api/live-match'], undefined);

  const sportingProfile = document.paths['/api/public/academy/player-statistics'];
  assert.deepEqual(Object.keys(sportingProfile), ['get']);
  assert.equal(sportingProfile.get.operationId, 'GetPublicAcademyPlayerStatistics');
  assert.equal(sportingProfile.get.security, undefined);
  assert.deepEqual(sportingProfile.get.parameters.map(parameter => parameter.name), ['player_id']);
  assert.deepEqual(Object.keys(sportingProfile.get.responses).sort(), ['200','400','404','503']);
  assert.equal(sportingProfile.get.responses['200'].content['application/json'].schema.$ref,
    '#/components/schemas/PublicAcademySportingProfile');
  assert.deepEqual(Object.keys(document.components.schemas.PublicAcademySportingProfile.properties).sort(),
    ['all_verified','coverage','current_season','organization_id','player_id']);
  assert.deepEqual(Object.keys(document.components.schemas.PublicAcademyOfficialTotals.properties).sort(),
    ['appearances','assists','average_minutes','closed_award_matches','goals','hat_tricks','minutes_played',
      'observed_matches','player_of_the_game','statistics_incomplete','verified_matches']);


  const trialsAdmin = document.paths['/api/admin/trials/settings'];
  assert.deepEqual(Object.keys(trialsAdmin), ['get']);
  assert.deepEqual(trialsAdmin.get.security, [{ WebAdmin: [] }]);
  assert.deepEqual(trialsAdmin.get.parameters.filter(p => p.name === 'organization_id').map(p => ({required:p.required, values:p.schema.enum})),
    [{ required: true, values: ['lefteria_fc'] }]);
  assert.deepEqual(Object.keys(trialsAdmin.get.responses).sort(), ['200','400','401','403','503']);
  assert.equal(trialsAdmin.get.responses['200'].content['application/json'].schema.$ref, '#/components/schemas/FirstTeamTrialsSettings');
  assert.equal(document.components.schemas.FirstTeamTrialAdminError.properties.code.type, 'string');

  const adminNews = document.paths['/api/admin/website/news'];
  assert.deepEqual(Object.keys(adminNews), ['get']);
  assert.deepEqual(adminNews.get.security, [{ WebAdmin: [] }]);
  assert.deepEqual(adminNews.get.parameters.filter(p => p.name === 'organization_id').map(p => ({
    required:p.required, values:p.schema.enum
  })), [{ required:true, values:['lefteria_fc','lefteria_fc_academy'] }]);
  assert.deepEqual(Object.keys(adminNews.get.responses).sort(), ['200','400','401','403','503']);
  assert.equal(adminNews.get.responses['200'].content['application/json'].schema.$ref, '#/components/schemas/PublicNewsResult');
  assert.equal(adminNews.get.responses['403'].content['application/json'].schema.$ref, '#/components/schemas/WebAdminError');

  const audience = document.paths['/api/admin/football/audiences'];
  assert.deepEqual(Object.keys(audience), ['get']);
  assert.deepEqual(audience.get.security, [{WebAdmin:[]}]);
  assert.deepEqual(audience.get.parameters.filter(p => p.name === 'organization_id').map(p =>
    ({required:p.required,values:p.schema.enum})),
    [{required:true,values:['lefteria_fc','lefteria_fc_academy']}]);
  assert.deepEqual(Object.keys(audience.get.responses).sort(), ['200','400','401','403','503']);
  assert.equal(audience.get.responses['200'].content['application/json'].schema.$ref,
    '#/components/schemas/AdminAudienceDirectoryDto');
  assert.deepEqual(document.components.schemas.AdminAudienceDirectoryDto.required,
    ['organization_id','ready','unassigned_players','groups']);
  assert.deepEqual(document.components.schemas.AdminAudienceGroupDto.required,
    ['id','name','kind','active_players']);

  const rosterPlayers = document.paths['/api/admin/football/players'];
  assert.deepEqual(Object.keys(rosterPlayers), ['get']);
  assert.deepEqual(rosterPlayers.get.security, [{WebAdmin:[]}]);
  assert.deepEqual(rosterPlayers.get.parameters.filter(p => p.name === 'organization_id')
    .map(p => ({required:p.required,values:p.schema.enum})),
    [{required:true,values:['lefteria_fc','lefteria_fc_academy']}]);
  assert.deepEqual(rosterPlayers.get.parameters.map(p => p.name),
    ['organization_id','offset','limit']);
  assert.deepEqual(Object.keys(rosterPlayers.get.responses).sort(),
    ['200','400','401','403','503']);
  assert.equal(rosterPlayers.get.responses['200'].content['application/json'].schema.$ref,
    '#/components/schemas/AdminRosterPlayersPageDto');
  assert.deepEqual(document.components.schemas.AdminRosterPlayerDto.required,
    ['id','name','team_id','academy_group_ids']);
  assert.deepEqual(document.components.schemas.AdminRosterPlayersPageDto.required,
    ['organization_id','ready','offset','limit','total','players']);

  const createGroup = document.paths['/api/admin/football/groups'];
  assert.deepEqual(Object.keys(createGroup), ['post']);
  assert.deepEqual(createGroup.post.security, [{WebAdmin:[]}]);
  assert.deepEqual(createGroup.post.parameters.filter(p => p.name === 'organization_id')
    .map(p => ({required:p.required,values:p.schema.enum})),
    [{required:true,values:['lefteria_fc','lefteria_fc_academy']}]);
  assert.equal(createGroup.post.requestBody.content['application/json'].schema.$ref,
    '#/components/schemas/AdminCreateGroupCommand');
  assert.equal(createGroup.post.responses['200'].content['application/json'].schema.$ref,
    '#/components/schemas/AdminAudienceGroupDto');
  assert.deepEqual(Object.keys(createGroup.post.responses).sort(),
    ['200','400','401','403','409','413','415','422','503']);

  const adminPos = document.paths['/api/admin/pos/catalog'];
  assert.deepEqual(Object.keys(adminPos), ['get']);
  assert.deepEqual(adminPos.get.security, [{ WebAdmin: [] }]);
  assert.deepEqual(adminPos.get.parameters.filter(parameter => parameter.name === 'organization_id').map(parameter => ({
    required: parameter.required, values: parameter.schema.enum
  })), [{ required:true, values:['lefteria_fc','lefteria_fc_academy'] }]);
  assert.deepEqual(Object.keys(adminPos.get.responses).sort(), ['200','400','401','403','503']);
  assert.equal(adminPos.get.responses['200'].content['application/json'].schema.$ref, '#/components/schemas/AdminPosCatalogDto');
  assert.equal(adminPos.get.responses['403'].content['application/json'].schema.$ref, '#/components/schemas/WebAdminError');
  assert.deepEqual(document.components.schemas.AdminPosCatalogDto.required,
    ['organization_id','categories','products']);

  const createPosCategory = document.paths['/api/admin/pos/categories'];
  assert.deepEqual(Object.keys(createPosCategory), ['post']);
  const updatePosCategory = document.paths['/api/admin/pos/categories/{id}'];
  assert.deepEqual(Object.keys(updatePosCategory), ['put']);
  for(const [operation,schema] of [
    [createPosCategory.post, 'AdminPosCategoryCreateCommand'],
    [updatePosCategory.put, 'AdminPosCategoryUpdateCommand']
  ]) {
    assert.deepEqual(operation.security, [{ WebAdmin: [] }]);
    assert.deepEqual(operation.parameters.filter(p => p.name === 'organization_id').map(p => ({
      required:p.required, values:p.schema.enum
    })), [{required:true, values:['lefteria_fc','lefteria_fc_academy']}]);
    assert.equal(operation.requestBody.content['application/json'].schema.$ref, '#/components/schemas/' + schema);
    assert.equal(operation.responses['200'].content['application/json'].schema.$ref, '#/components/schemas/AdminPosCategoryDto');
    assert.deepEqual(Object.keys(operation.responses).sort(), ['200','400','401','403','409','413','415','422','503']);
  }
  const createPosProduct = document.paths['/api/admin/pos/products'];
  const updatePosProduct = document.paths['/api/admin/pos/products/{id}'];
  assert.deepEqual(Object.keys(createPosProduct), ['post']);
  assert.deepEqual(Object.keys(updatePosProduct), ['put']);
  for (const [operation, command] of [
    [createPosProduct.post, 'AdminPosProductCreateCommand'],
    [updatePosProduct.put, 'AdminPosProductUpdateCommand']
  ]) {
    assert.deepEqual(operation.security, [{WebAdmin:[]}]);
    assert.deepEqual(operation.parameters.filter(p => p.name === 'organization_id')
      .map(p => ({required:p.required,values:p.schema.enum})),
      [{required:true,values:['lefteria_fc','lefteria_fc_academy']}]);
    assert.equal(operation.requestBody.content['application/json'].schema.$ref,
      '#/components/schemas/' + command);
    assert.equal(operation.responses['200'].content['application/json'].schema.$ref,
      '#/components/schemas/AdminPosProductDto');
    assert.deepEqual(Object.keys(operation.responses).sort(),
      ['200','400','401','403','409','413','415','422','503']);
  }

  assert.deepEqual(updatePosCategory.put.parameters.filter(p => p.name === 'id')
    .map(p => ({in:p.in,required:p.required})), [{in:'path',required:true}]);



  for (const method of ['get', 'put']) {
    const operation = document.paths['/api/admin/club'][method];
    assert.deepEqual(operation.security, [{ WebAdmin: [] }]);
    assert.ok(operation.parameters.some(parameter => parameter.name === 'organization_id' && parameter.in === 'query' && parameter.required === true));
    assert.ok(operation.responses['401'] && operation.responses['403'] && operation.responses['409'] && operation.responses['422']);
  }
  assert.equal(document.components.schemas.AdminClubUpdateCommand.additionalProperties, false);
  assert.equal(document.components.schemas.AdminClubEditable.additionalProperties, false);
  assert.equal(document.components.schemas.AdminClubEditable.properties.history.maxLength, 100000);
  const clubUpload = document.paths['/api/admin/club/media/{slot}'].post;
  assert.deepEqual(clubUpload.security, [{ WebAdmin: [] }]);
  const requiredClubParam = (name, location) =>
    clubUpload.parameters.find(p => p.name === name && p.in === location && p.required)?.schema;
  assert.deepEqual(requiredClubParam('slot', 'path')?.enum, ['logo', 'stadium']);
  assert.deepEqual(requiredClubParam('organization_id', 'query')?.enum, ['lefteria_fc', 'lefteria_fc_academy']);
  assert.deepEqual(requiredClubParam('X-Lefteria-Admin', 'header')?.enum, ['1']);
  assert.equal(requiredClubParam('Idempotency-Key', 'header')?.format, 'uuid');
  assert.equal(clubUpload.requestBody.required, true);
  const clubForm = clubUpload.requestBody.content['multipart/form-data'].schema;
  assert.deepEqual(clubForm.required, ['alt', 'file']);
  assert.equal(clubForm.properties.alt.maxLength, 500);
  assert.equal(clubForm.properties.file.format, 'binary');
  assert.equal(clubForm.additionalProperties, false);
  const stagedImage = clubUpload.responses['200'].content['application/json'].schema;
  assert.deepEqual([...stagedImage.required].sort(), ['asset_id', 'content_type', 'height', 'url', 'variant', 'variants', 'width']);
  assert.equal(stagedImage.properties.asset_id.format, 'uuid');
  assert.equal(stagedImage.properties.variants.items.properties.bytes.type, 'integer');
  const posUpload = document.paths['/api/admin/pos/products/{id}/media'].post;
  assert.deepEqual(posUpload.security, [{ WebAdmin: [] }]);
  const productId = posUpload.parameters.find(p => p.name === 'id' && p.in === 'path' && p.required);
  assert.equal(productId?.schema.pattern, '^[A-Za-z0-9_-]{1,80}$');
  assert.deepEqual(posUpload.parameters.find(p => p.name === 'organization_id' && p.in === 'query' && p.required)?.schema.enum,
    ['lefteria_fc', 'lefteria_fc_academy']);
  assert.deepEqual(posUpload.parameters.filter(p => p.in === 'header'), clubUpload.parameters.filter(p => p.in === 'header'));
  assert.deepEqual(posUpload.requestBody, clubUpload.requestBody);
  assert.deepEqual(posUpload.responses['200'].content['application/json'].schema, stagedImage);
  const shopList = document.paths['/api/admin/website/shop-products'].get;
  const shopSave = document.paths['/api/admin/website/shop-products/{id}/image'].put;
  const shopUpload = document.paths['/api/admin/website/shop-products/{id}/media'].post;
  for (const operation of [shopList, shopSave, shopUpload]) {
    assert.deepEqual(operation.security, [{ WebAdmin: [] }]);
    assert.deepEqual(operation.parameters.find(p => p.name === 'organization_id' && p.in === 'query' && p.required)?.schema.enum,
      ['lefteria_fc', 'lefteria_fc_academy']);
    if (operation !== shopList) {
      assert.equal(operation.parameters.find(p => p.name === 'id' && p.in === 'path' && p.required)?.schema.maxLength, 128);
      assert.deepEqual(operation.parameters.find(p => p.name === 'X-Lefteria-Admin' && p.in === 'header' && p.required)?.schema.enum, ['1']);
    }
  }
  assert.deepEqual(shopUpload.parameters.filter(p => p.in === 'header'), clubUpload.parameters.filter(p => p.in === 'header'));
  assert.deepEqual(shopUpload.requestBody, clubUpload.requestBody);
  assert.deepEqual(shopUpload.responses['200'].content['application/json'].schema, stagedImage);
  const shopItem = shopList.responses['200'].content['application/json'].schema.properties.products.items;
  assert.deepEqual([...shopItem.required].sort(), ['has_override', 'id', 'image_url', 'imported_image_url', 'name', 'version']);
  assert.equal(shopSave.requestBody.required, true);
  const imageAction = shopSave.requestBody.content['application/json'].schema;
  assert.equal(imageAction.additionalProperties, false);
  assert.deepEqual([...imageAction.required].sort(), ['asset_id', 'expected_version', 'variant']);
  assert.equal(imageAction.properties.expected_version.maximum, 9007199254740990);
  assert.equal(imageAction.properties.asset_id.format, 'uuid');
  assert.equal(imageAction.properties.variant.pattern, '^(original|large|medium|small)$');
  for (const field of ['asset_id', 'variant']) {
    assert.deepEqual([...imageAction.properties[field].type].sort(), ['null', 'string']);
  }
  assert.equal(imageAction.not.oneOf.length, 2);
  assert.equal(imageAction.not.oneOf[0].properties.asset_id.type, 'null');
  assert.equal(imageAction.not.oneOf[1].properties.variant.type, 'null');
  assert.deepEqual([...shopSave.responses['200'].content['application/json'].schema.required].sort(),
    ['has_override', 'image_url', 'organization_id', 'product_id', 'version']);
  assert.equal(document.paths['/api/public/site'].get.security, undefined);
  const publicSections = document.paths['/api/public/sections'].get;
  assert.equal(publicSections.security, undefined);
  assert.ok(publicSections.responses['400'] && publicSections.responses['503']);
  assert.ok(publicSections.parameters.some(parameter => parameter.name === 'organization_id' && parameter.in === 'query'));
  assert.deepEqual(Object.keys(document.components.schemas.PublicSectionStatistics.properties).sort(),
    ['appearances', 'assists', 'clean_sheets', 'goals', 'minutes_played', 'red_cards', 'yellow_cards']);
  assert.deepEqual(Object.keys(document.components.schemas.WebAdminIdentityDto.properties).sort(),
    ['id', 'name', 'organizations', 'permissions', 'role', 'username']);
  assert.ok(document.paths['/api/health/ready'].get.responses['503']);
  assert.deepEqual(document.paths['/api/mobile/auth/me'].get.security, [{ Mobile: [] }]);
  assert.equal(document.paths['/api/mobile/auth/request-otp'].post.security, undefined);
  const legacyExchange = document.paths['/api/mobile/auth/exchange-legacy'].post;
  assert.deepEqual(legacyExchange.security, [{ LegacyMobile: [] }]);
  assert.equal(legacyExchange.requestBody, undefined);
  assert.ok(legacyExchange.responses['200'] && legacyExchange.responses['401'] && legacyExchange.responses['503']);
  const potm = document.paths['/api/mobile/potm/ballot'];
  assert.deepEqual(Object.keys(potm).sort(), ['get','put']);
  for (const operation of [potm.get,potm.put]) {
    assert.deepEqual(operation.security, [{ Mobile: [] }]);
    assert.equal(operation.parameters, undefined);
    assert.equal(operation.responses['200'].content['application/json'].schema.$ref, '#/components/schemas/MobilePotmBallot');
  }
  assert.deepEqual(document.components.schemas.MobilePotmBallotCommand.required, ['month_key','expected_revision','player_id']);
  assert.deepEqual(Object.keys(document.components.schemas.MobilePotmBallot.properties).sort(), ['month_key','my_vote_player_id','revision','voting_open']);
  assert.ok(potm.put.responses['409'] && potm.put.responses['413']);
  const avatarUpload = document.paths['/api/mobile/profile/avatar'].post;
  assert.deepEqual(avatarUpload.security, [{ Mobile: [] }]);
  const multipart = avatarUpload.requestBody.content['multipart/form-data'].schema;
  const uploadSchema = multipart.$ref
    ? document.components.schemas[multipart.$ref.split('/').at(-1)] : multipart;
  assert.ok(uploadSchema.required?.includes('file'));
  assert.equal(uploadSchema.properties.file.format, 'binary');
  assert.equal(uploadSchema.properties.file.type, 'string');
  const avatarRead = document.paths['/api/uploads/avatars/{fileName}'];
  assert.ok(avatarRead.get && avatarRead.head);
  assert.equal(avatarRead.get.security, undefined);
  const playerPicker = document.paths['/api/mobile/players-list'].get;
  assert.deepEqual(playerPicker.security, [{ Mobile: [] }]);
  assert.ok(playerPicker.responses['503'], 'An uninitialized roster must remain unavailable.');
  assert.deepEqual(Object.keys(document.components.schemas.MobilePlayerOptionDto.properties).sort(),
    ['id', 'image_url', 'name', 'number', 'position']);
  assert.ok(document.components.schemas.MobileVerificationResult.anyOf?.length === 2 ||
    document.components.schemas.MobileVerificationResult.oneOf?.length === 2);
  for (const [path, method] of [
    ['/api/mobile/calendar', 'get'], ['/api/mobile/availability', 'post'],
    ['/api/mobile/my-availability', 'get'],
    ['/api/mobile/family/availability', 'post'],
    ['/api/mobile/calendar/{event_type}/{event_id}/responses', 'get']
  ]) {
    const operation = document.paths[path][method];
    assert.deepEqual(operation.security, [{ Mobile: [] }]);
    assert.ok(operation.responses['503'], 'An uninitialized calendar must remain unavailable.');
  }
  const responseParameters = document.paths['/api/mobile/calendar/{event_type}/{event_id}/responses'].get.parameters;
  assert.ok(responseParameters.some(parameter => parameter.name === 'event_type' && parameter.in === 'path' && parameter.required));
  assert.equal(document.paths['/api/mobile/events/{event_id}/attendance'], undefined,
    'The legacy attendance/MVP contract must not be replaced by a different RSVP shape.');

  // The disabled sporting profile route must return before accessing the
  // deliberately closed database and must not cache or index youth records.
  const sportingUrl = origin + '/api/public/academy/player-statistics?player_id=synthetic-fixture';
  const sportingDisabled = await fetch(sportingUrl);
  assert.equal(sportingDisabled.status, 503);
  assert.match(sportingDisabled.headers.get('cache-control') ?? '', /no-store/);
  assert.equal(sportingDisabled.headers.get('x-robots-tag'), 'noindex, nofollow, noarchive');
  assert.equal((await sportingDisabled.json()).code, 'public_academy_statistics_unavailable');
  const sportingDuplicate = await fetch(sportingUrl + '&player_id=other');
  assert.equal(sportingDuplicate.status, 400);
  const sportingExtra = await fetch(sportingUrl + '&season=guessed');
  assert.equal(sportingExtra.status, 400);

  const live = await fetch(`${origin}/api/health/live`);
  assert.equal(live.status, 200);
  assert.deepEqual(await live.json(), { status: 'live' });
  const ready = await fetch(`${origin}/api/health/ready`, { signal: AbortSignal.timeout(5000) });
  assert.equal(ready.status, 503);
  assert.deepEqual(await ready.json(), { status: 'unavailable' });

  // Runtime URLs vary by environment and are not part of the client contract.
  delete document.servers;
  const canonical = (value) => Array.isArray(value)
    ? value.map(canonical)
    : value && typeof value === 'object'
      ? Object.fromEntries(Object.keys(value).sort().map((key) => [key, canonical(value[key])]))
      : value;
  const directory = new URL('contracts/', root);
  await mkdir(directory, { recursive: true });
  await writeFile(new URL('openapi.json', directory), JSON.stringify(canonical(document), null, 2) + '\n');
  console.log('API smoke checks passed: liveness 200, unavailable database 503, typed OpenAPI exported.');
} finally {
  if (child.pid && child.exitCode === null && child.signalCode === null) {
    const exited = once(child, 'exit');
    child.kill();
    await Promise.race([exited, delay(5000, undefined, { ref: false }).then(() => child.kill('SIGKILL'))]);
  }
}
