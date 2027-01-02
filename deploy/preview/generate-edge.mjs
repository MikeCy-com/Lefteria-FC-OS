import { createHash } from 'node:crypto';
import { readFile, writeFile } from 'node:fs/promises';
import { pathToFileURL } from 'node:url';

const methods = new Set(['get', 'post', 'put', 'patch', 'delete', 'head', 'options', 'trace']);
const supportedHost = 'srv1649602.hstgr.cloud';
const publicApiPaths = ['/api/current-season', '/api/public/site', '/api/public/birthdays', '/api/public/news', '/api/public/news/{id}', '/api/public/sections', '/api/public/website/pages', '/api/public/polls', '/api/public/fan-feed-mix'];
const publicMediaPath = '/api/uploads/{folder}/{fileName}';
const publicMediaFolders = ['players', 'staff', 'news', 'partners', 'sponsors', 'gallery', 'opponent',
  'groups', 'academy', 'products', 'venues', 'club', 'teams', 'events', 'reels', 'standings'];
export const publicMediaExpression = '^/api/uploads/(?:' + publicMediaFolders.join('|') + ')/[^/]+$';
export function reviewedPublicMedia(document) {
  const operations = document?.paths?.[publicMediaPath];
  for (const method of ['get', 'head']) {
    const operation = operations?.[method];
    if (!operation || (operation.security !== undefined &&
      (!Array.isArray(operation.security) || operation.security.length !== 0)))
      throw new Error('Reviewed public media must remain anonymous.');
    for (const key of ['folder', 'fileName']) {
      if (![...(operations.parameters ?? []), ...(operation.parameters ?? [])]
        .some(value => value?.in === 'path' && value.name === key && value.required === true))
        throw new Error('Reviewed public media requires path parameters.');
    }
  }
  return publicMediaExpression;
}

// Managed website media is a separate GET/HEAD-only lane. Unlike imported
// public folders, it may carry the WebAdmin cookie for an authorized draft
// preview. The API independently checks publication or current authority.
export const websiteMediaExpression = '^/api/media/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/(?:original|large|medium|small)$';
export function reviewedWebsiteMedia(document) {
  const item=document?.paths?.['/api/media/{assetId}/{variant}'];
  if (!item || Object.keys(item).some(method=>methods.has(method)&&method!=='get'&&method!=='head'))
    throw new Error('Website media preview requires exact GET and HEAD review.');
  for (const [method,operationId] of [['get','GetWebsiteMediaAsset'],['head','HeadWebsiteMediaAsset']]) {
    const operation=item[method];
    if (!operation || operation.operationId!==operationId || JSON.stringify(operation.security??[])!=='[]')
      throw new Error('Website media preview contract changed.');
    const parameters=[...(item.parameters??[]),...(operation.parameters??[])];
    if (!parameters.some(p=>p?.in==='path'&&p.name==='assetId'&&p.required===true&&p.schema?.format==='uuid') ||
        !parameters.some(p=>p?.in==='path'&&p.name==='variant'&&p.required===true))
      throw new Error('Website media requires exact asset and variant parameters.');
  }
  return websiteMediaExpression;
}

const entryOperations = [
  ['post', '/api/admin/auth/login', []], ['post', '/api/admin/auth/logout', []],
  ['get', '/api/admin/auth/setup', []], ['post', '/api/admin/auth/setup', []],
  ['get', '/api/admin/academy/office/{collection}', [{ WebAdmin: [] }]],
  ['post', '/api/admin/academy/office/registrations', [{ WebAdmin: [] }]],
  ['post', '/api/admin/academy/office/registrations/review', [{ WebAdmin: [] }]],
  // Exact reviewed enrollment POST; the API and SQL independently check authorization.
  ['post', '/api/admin/academy/office/registrations/enroll', [{ WebAdmin: [] }]],
  ['post', '/api/admin/academy/office/orders', [{ WebAdmin: [] }]],
  ['post', '/api/admin/academy/office/orders/status', [{ WebAdmin: [] }]],
  ['get', '/api/admin/auth/me', [{ WebAdmin: [] }]],
  ['get', '/api/admin/club', [{ WebAdmin: [] }]], ['put', '/api/admin/club', [{ WebAdmin: [] }]],
  // Reviewed admin announcement operations only. Caddy still defers every
  // session, permission and organization check to the secured ASP.NET API.
  ['get','/api/admin/communications/announcement-drafts',[{ WebAdmin: [] }]],
  ['post','/api/admin/communications/announcement-drafts',[{ WebAdmin: [] }]],
  ['post','/api/admin/communications/announcement-drafts/{id}/publish',[{ WebAdmin: [] }]],
  ['post','/api/admin/communications/announcement-drafts/{id}/media',[{ WebAdmin: [] }]],
  ['delete','/api/admin/communications/announcement-drafts/{id}/media/{mediaId}',[{ WebAdmin: [] }]],
  ['get','/api/admin/communications/app-announcements',[{ WebAdmin: [] }]],
  ['get','/api/admin/communications/app-announcements/{id}/readers',[{ WebAdmin: [] }]],
  ['delete','/api/admin/communications/app-announcements/{id}',[{ WebAdmin: [] }]],
  ['post', '/api/mobile/auth/request-otp', []], ['post', '/api/mobile/auth/verify-otp', []],
  ['post', '/api/mobile/auth/register-fan', []],
  ['post', '/api/mobile/auth/exchange-legacy', [{ LegacyMobile: [] }]],
  ['get', '/api/uploads/avatars/{fileName}', []], ['head', '/api/uploads/avatars/{fileName}', []]
];

// A fixed reviewed snapshot, not automatic publication of all future APIs.
// This explicit, reviewed WebAdmin-only inventory includes the new sponsorship APIs;
// edge list, so even healthy APIs failed with an edge 404. Every entry's exact
// method, path, mandatory parameters and WebAdmin security is rechecked
// against the immutable contract; new routes must be explicitly reviewed.
export const reviewedAdminEntries = [
  ['get','/api/admin/hub/playerx-progress'],
  ['get','/api/admin/playerx/reading'],
  ['put','/api/admin/playerx/reading'],
  ['post','/api/admin/playerx/reading/weeks'],
  ['post','/api/admin/playerx/reading/studio'],
  ['post','/api/admin/playerx/catalog/search'],
  ['post','/api/admin/playerx/learners/search'],
  ['get','/api/admin/playerx/learners/{learner_id}'],
  ['post','/api/admin/playerx/learners/{learner_id}/access'],
  ['get','/api/admin/playerx/agents'],
  ['post','/api/admin/playerx/agents/{agent}/settings'],
  ['post','/api/admin/playerx/agents/{agent}/runs'],
  ['get','/api/admin/settings/providers/playerx'],
  ['put','/api/admin/settings/providers/playerx'],
  ['get','/api/admin/settings/providers/playerx/plans'],
  ['post','/api/admin/settings/providers/playerx/plans'],
  ['get','/api/admin/academy/registration-pricing'],
  ['post','/api/admin/academy/registration-pricing'],
  ['get','/api/admin/fan-reels'],['put','/api/admin/fan-reels/{id}'],
  ['post','/api/admin/fan-reels/{id}/publication'],['get','/api/admin/fan-reels/{id}/comments'],
  ['post','/api/admin/fan-reels/{id}/comments/{comment}'],
  ['get','/api/admin/social/fan-profiles'],['post','/api/admin/social/fan-profiles'],
  ['get','/api/admin/social/fan-profiles/messaging'],['put','/api/admin/social/fan-profiles/messaging'],
  ['get','/api/admin/social/fan-content/posts'],
  ['get','/api/admin/social/fan-content/policy'],['put','/api/admin/social/fan-content/policy'],
  ['post','/api/admin/social/fan-content/posts/{postId}/review'],
  ['get','/api/admin/social/fan-content/comments'],
  ['post','/api/admin/social/fan-content/comments/{commentId}/review'],
  ['get','/api/admin/social/fan-content/posts/{postId}/images/{slot}'],
  ['get','/api/admin/social/fan-content/posts/{postId}/video/{videoId}/{kind}'],
  ['get','/api/admin/marketing/fan-feed-placements'],
  ['get','/api/admin/marketing/fan-feed-placements/sources'],
  ['get','/api/admin/marketing/fan-feed-placements/mix'],
  ['put','/api/admin/marketing/fan-feed-placements/mix'],
  ['post','/api/admin/marketing/fan-feed-placements/mix/publication'],
  ['put','/api/admin/marketing/fan-feed-placements/{id}'],
  ['post','/api/admin/marketing/fan-feed-placements/{id}/publication'],
  ['post','/api/admin/marketing/fan-feed-placements/{id}/image'],
  ['delete','/api/admin/marketing/fan-feed-placements/{id}/image'],
  ['get','/api/admin/marketing/fan-feed-placements/{id}/image'],
  ['get','/api/admin/academy/drills'],
  ['post','/api/admin/academy/drills'],
  ['get','/api/admin/academy/drills/proposals'],
  ['post','/api/admin/academy/drills/proposals'],
  ['post','/api/admin/academy/drills/proposals/linked'],
  ['post','/api/admin/academy/drills/proposals/{drillId}/apply-revision'],
  ['put','/api/admin/academy/drills/{drillId}'],
  ['get','/api/admin/academy/training'],
  ['get','/api/admin/academy/training/plans'],
  ['post','/api/admin/academy/training/plans'],
  ['get','/api/admin/academy/training/plans/approvals'],
  ['get','/api/admin/academy/training/plans/assigned-groups'],
  ['post','/api/admin/academy/training/plans/{planId}/submit'],
  ['get','/api/admin/academy/training/plans/publications'],
  ['put','/api/admin/academy/training/plans/{planId}'],
  ['post','/api/admin/academy/training/plans/{planId}/approve'],
  ['post','/api/admin/academy/training/plans/{planId}/cancel'],
  ['get','/api/admin/academy/training/plans/{planId}/publication-preview'],
  ['get','/api/admin/academy/training/plans/{planId}/drills'],
  ['put','/api/admin/academy/training/plans/{planId}/drills'],
  ['get','/api/admin/academy/training/plans/{planId}/delivery'],
  ['put','/api/admin/academy/training/plans/{planId}/delivery'],
  ['post','/api/admin/academy/training/plans/{planId}/drills/approve'],
  ['post','/api/admin/academy/training/plans/{planId}/publish'],
  ['get','/api/admin/academy/training/{eventId}/attendance'],
  ['post','/api/admin/academy/training/{eventId}/attendance'],
  ['get','/api/admin/club/players/{playerId}/documents'],
  ['post','/api/admin/club/players/{playerId}/documents'],
  ['get','/api/admin/club/family-report-players'],
  ['post','/api/admin/club/players/{playerId}/family-reports'],
  ['get','/api/admin/club/players/{playerId}/evaluations'],
  ['post','/api/admin/club/players/{playerId}/evaluations'],
  ['get','/api/admin/crm/academy/leads'],
  ['get','/api/admin/crm/academy/leads/referrals/report'],
  ['post','/api/admin/crm/academy/leads/{leadId}/status'],
  ['get','/api/admin/finance/payabl/invoices/multi.pdf'],
  ['get','/api/admin/finance/payabl/invoices/{invoiceId}.pdf'],
  ['get','/api/admin/finance/payabl/payment-requests'],
  ['post','/api/admin/finance/payabl/payment-requests'],
  ['get','/api/admin/finance/payabl/status'],
  ['get','/api/admin/finance/payabl/training-fees'],
  ['post','/api/admin/finance/payabl/training-fees'],
  ['post','/api/admin/finance/payabl/training-fees/{feeId}/cash'],
  ['post','/api/admin/finance/payabl/training-fees/{feeId}/sms'],
  ['get','/api/admin/football/academy-group-profiles/{groupId}'],
  ['put','/api/admin/football/academy-group-profiles/{groupId}'],
  ['get','/api/admin/football/academy-group-profiles/{groupId}/photo'],
  ['put','/api/admin/football/academy-group-profiles/{groupId}/photo'],
  ['post','/api/admin/football/academy-group-profiles/{groupId}/media'],
  ['put','/api/admin/football/academy-group-profiles/{groupId}/visibility'],
  ['put','/api/admin/football/assignments'],
  ['get','/api/admin/football/audiences'],
  ['get','/api/admin/football/calendar'],
  ['get','/api/admin/health'],
  ['post','/api/admin/assistant/intent'],
  // ZEV's fixed monitor only; backend rechecks live super-admin scope.
  ['get','/api/admin/zev/monitor'],
  ['get','/api/admin/zev/activity'],
  ['get','/api/admin/zev/release-status'],
  ['get','/api/admin/zev/cycle-history'],
  ['get','/api/admin/zev/native-evidence'],
  ['get','/api/admin/zev/release-requests'],
  ['post','/api/admin/zev/release-requests'],
  ['post','/api/admin/zev/release-requests/cancel'],
  ['put','/api/admin/zev/monitor/settings'],
  ['post','/api/admin/zev/monitor/jobs'],
  ['post','/api/admin/zev/monitor/jobs/{id}/cancel'],
  ['get','/api/admin/zev/team'],
  ['put','/api/admin/zev/team'],
  ['post','/api/admin/zev/team/meetings'],
  ['get','/api/admin/zev/brain'],
  ['get','/api/admin/zev/self-check'],
  ['post','/api/admin/zev/private-voice/transcribe'],
  ['post','/api/admin/zev/private-voice/answer'],
  ['post','/api/admin/zev/private-voice/speak'],
  ['put','/api/admin/zev/brain/knowledge'],
  ['post','/api/admin/zev/brain/plans'],
  ['post','/api/admin/zev/brain/web'],
  ['get','/api/admin/zev/brain/creations'],
  ['get','/api/admin/zev/actions'],
  ['post','/api/admin/zev/actions'],
  ['get','/api/admin/zev/actions/debtors'],
  ['get','/api/admin/zev/research'],
  ['post','/api/admin/zev/research/search'],
  ['post','/api/admin/zev/research/drafts'],
  ['get','/api/admin/zev/research/schedule'],
  ['put','/api/admin/zev/research/schedule'],
  ['get','/api/admin/zev/engineering'],
  ['get','/api/admin/zev/engineering/cycles'],
  ['post','/api/admin/zev/engineering/cycles'],
  ['get','/api/admin/zev/engineering/cycles/builds'],
  ['post','/api/admin/zev/engineering/cycles/builds'],
  ['post','/api/admin/zev/engineering/cycles/control'],
  ['post','/api/admin/zev/engineering/cycles/dispatch'],
  ['post','/api/admin/zev/engineering/cycles/follow-up'],
  ['post','/api/admin/zev/engineering/cycles/publication-approvals'],
  ['get','/api/admin/zev/engineering/cycles/publications'],
  ['post','/api/admin/zev/engineering/cycles/publications'],
  ['post','/api/admin/zev/engineering/diagnose'],
  ['post','/api/admin/zev/engineering/inspect'],
  ['post','/api/admin/zev/engineering/repair'],
  ['post','/api/admin/zev/engineering/source'],
  ['put','/api/admin/football/coach-assignments'],
  ['get','/api/admin/football/coaches'],
  ['get','/api/admin/football/first-team-profiles/{teamId}/publication'],
  ['put','/api/admin/football/first-team-profiles/{teamId}/publication'],
  ['get','/api/admin/footvers/advertising'],
  ['put','/api/admin/footvers/advertising'],
  ['post','/api/admin/footvers/advertising/verify'],
  ['get','/api/admin/footvers/business-verification'],
  ['put','/api/admin/footvers/business-verification'],
  ['get','/api/admin/footvers/finance'],
  ['put','/api/admin/footvers/finance'],
  ['get','/api/admin/footvers/finance/subscription-plans'],
  ['put','/api/admin/footvers/finance/subscription-plans'],
  ['get','/api/admin/footvers/finance/subscription-history'],
  ['get','/api/admin/footvers/moderation/comments'],
  ['post','/api/admin/footvers/moderation/comments/{commentId}/review'],
  ['get','/api/admin/footvers/moderation/policy'],
  ['put','/api/admin/footvers/moderation/policy'],
  ['get','/api/admin/footvers/moderation/posts'],
  ['get','/api/admin/footvers/moderation/posts/{postId}/images/{slot}'],
  ['post','/api/admin/footvers/moderation/posts/{postId}/review'],
  ['get','/api/admin/footvers/moderation/posts/{postId}/video/{videoId}/{kind}'],
  ['get','/api/admin/footvers/moderation/profiles'],
  ['post','/api/admin/footvers/moderation/profiles'],
  ['get','/api/admin/footvers/moderation/profiles/messaging'],
  ['put','/api/admin/footvers/moderation/profiles/messaging'],
  ['get','/api/admin/footvers/moderation/reports'],
  ['post','/api/admin/footvers/moderation/reports/{postId}/dismiss'],
  ['get','/api/admin/footvers/moderation/safety-cases'],
  ['post','/api/admin/footvers/moderation/safety-cases/inbox'],
  ['post','/api/admin/footvers/moderation/safety-cases/{caseId}/actions'],
  ['get','/api/admin/footvers/pages'],
  ['put','/api/admin/footvers/pages'],
  ['get','/api/admin/footvers/settings'],
  ['put','/api/admin/footvers/settings'],
  ['get','/api/admin/footvers/world'],
  ['post','/api/admin/footvers/world/review'],
  ['get','/api/admin/football/first-team-profiles/{teamId}'],
  ['put','/api/admin/football/first-team-profiles/{teamId}'],
  ['post','/api/admin/football/groups'],
  ['post','/api/admin/football/groups/with-profile'],
  ['get','/api/admin/football/players'],
  ['get','/api/admin/football/players/{playerId}/birthday-preferences'],
  ['put','/api/admin/football/players/{playerId}/birthday-preferences'],
  ['get','/api/admin/football/players/{playerId}/birthday-publication'],
  ['put','/api/admin/football/players/{playerId}/birthday-publication'],
  ['post','/api/admin/hub/ai/education-briefs'],
  ['get','/api/admin/hub/editorial'],
  ['post','/api/admin/hub/editorial'],
  ['get','/api/admin/hub/editorial/{id}'],
  ['post','/api/admin/hub/editorial/{id}/final-approve'],
  ['post','/api/admin/hub/editorial/{id}/images/quarantine'],
  ['get','/api/admin/hub/editorial/{id}/images/{mediaId}/preview'],
  ['post','/api/admin/hub/editorial/{id}/images/{mediaId}/reject'],
  ['post','/api/admin/hub/editorial/{id}/publish'],
  ['post','/api/admin/hub/editorial/{id}/return-for-revision'],
  ['post','/api/admin/hub/editorial/{id}/revise'],
  ['post','/api/admin/hub/editorial/{id}/submit-review'],
  ['post','/api/admin/hub/editorial/{id}/text-review'],
  ['post','/api/admin/hub/editorial/{id}/visual-approve'],
  ['get','/api/admin/hub/player-quizzes'],
  ['post','/api/admin/hub/player-quizzes'],
  ['get','/api/admin/hub/player-quizzes/{id}'],
  ['post','/api/admin/hub/player-quizzes/{id}/approve'],
  ['post','/api/admin/hub/player-quizzes/{id}/publish'],
  ['post','/api/admin/hub/player-quizzes/{id}/withdraw'],
  ['get','/api/admin/pos/cashier/finance-handoff'],
  ['get','/api/admin/pos/cashier/receipts/{receiptId}'],
  ['get','/api/admin/pos/cashier/registers'],
  // Read-only shift-scoped stock: API + private SQL reauthorize the named cashier.
  // NO grants to tender, receipt writer, card capture or arbitrary stock updates.
  ['get','/api/admin/pos/cashier/registers/{registerId}/sellable-stock'],
  ['post','/api/admin/pos/cashier/registers/{registerId}/sales/prepare'],
  ['post','/api/admin/pos/cashier/registers/{registerId}/shifts'],
  ['post','/api/admin/pos/cashier/returns/{returnId}/refund-requests'],
  ['post','/api/admin/pos/cashier/returns/{returnId}/review'],
  ['post','/api/admin/pos/cashier/sales/{saleId}/cancel'],
  ['post','/api/admin/pos/cashier/sales/{saleId}/returns'],
  ['post','/api/admin/pos/cashier/sales/{saleId}/tender-cash'],
  ['post','/api/admin/pos/cashier/shifts/{shiftId}/close'],
  ['get','/api/admin/pos/cashier/shifts/{shiftId}/reconciliation'],
  ['get','/api/admin/pos/catalog'],
  ['post','/api/admin/pos/categories'],
  ['put','/api/admin/pos/categories/{id}'],
  ['post','/api/admin/pos/cities'],
  ['get','/api/admin/pos/locations'],
  ['post','/api/admin/pos/locations'],
  ['put','/api/admin/pos/locations/{locationId}/products/{productId}'],
  ['post','/api/admin/pos/locations/{locationId}/stock'],
  ['post','/api/admin/pos/products'],
  ['put','/api/admin/pos/products/{id}'],
  ['post','/api/admin/pos/products/{id}/media'],
  ['post','/api/admin/club/media/{slot}'],
  ['get','/api/admin/trials/settings'],
  // Native CMS: only these exact per-organization draft and approval operations.
  ['get','/api/admin/website/pages'],
  ['post','/api/admin/website/pages'],
  ['put','/api/admin/website/pages/{slug}'],
  ['post','/api/admin/website/pages/{slug}/publication'],
  ['post','/api/admin/website/pages/{slug}/media'],
  ['get','/api/admin/website/shop-products'],
  ['put','/api/admin/website/shop-products/{id}/image'],
  ['post','/api/admin/website/shop-products/{id}/media'],
  // Exact sponsor/partner draft and manager-publication APIs. Never wildcard.
  ['get','/api/admin/website/sponsorships'],
  ['post','/api/admin/website/sponsorships/draft'],
  // Native creation can only produce an unpublished, owner-scoped draft.
  ['post','/api/admin/website/sponsorships/native'],
  ['post','/api/admin/website/sponsorships/publication'],
  ['post','/api/admin/website/sponsorships/{kind}/{id}/media'],
  ['get','/api/admin/website/news'],
  ['get','/api/admin/website/news-drafts'],
  ['post','/api/admin/website/news-drafts'],
  ['put','/api/admin/website/news-drafts/{id}'],
  ['post','/api/admin/website/news-drafts/{id}/media'],
  ['get','/api/admin/website/news/{id}'],
  ['put','/api/admin/website/news/{id}'],
  ['post','/api/admin/website/news/{id}/media'],
  ['get','/api/admin/polls'],
  ['post','/api/admin/polls'],
  ['get','/api/admin/polls/{pollId}'],
  ['put','/api/admin/polls/{pollId}'],
  ['delete','/api/admin/polls/{pollId}']
];

// These private endpoints are intentionally excluded from the public OpenAPI
// inventory. Each one has an explicit WebAdmin authorization guard in source,
// and the preview routing review test pins that source policy. No wildcards.
const drillImages='/api/admin/academy/drills/{drillId}/versions/{version}/images';
export const reviewedHiddenAdminEntries = [
  // Private, version-bound Academy media. Upload authority stays on the server.
  ['get',drillImages],['post',drillImages],['get',drillImages+'/{imageId}'],
  // Private exact-child goals: GET is territory-scoped, mutations Super Admin only.
  ['get','/api/admin/club/players/{playerId}/development-goals'],
  ['post','/api/admin/club/players/{playerId}/development-goals'],
  ['patch','/api/admin/club/players/{playerId}/development-goals/{goalId}'],
  ['get','/api/admin/club/players/{playerId}/development-goals/family-sharing'],
  ['put','/api/admin/club/players/{playerId}/development-goals/{goalId}/family-sharing'],
  // Previously merged private APIs, individually reviewed against their WebAdmin endpoints.
  ['get','/api/admin/football/players/archived'],
  ['get','/api/admin/football/players/{playerId}/private-profile'],
  ['get','/api/admin/academy/training/players/{playerId}/history'],
  ['get','/api/admin/football/players/{playerId}/sporting-publication'],
  ['post','/api/admin/football/players/{playerId}/sporting-publication'],
  ['put','/api/admin/football/players/{playerId}/private-profile'],
  ['get','/api/admin/football/players/{playerId}/private-profile/lifecycle'],
  ['post','/api/admin/football/players/{playerId}/private-profile/lifecycle'],
  ['get','/api/admin/football/players/{playerId}/private-profile/photo'],
  ['post','/api/admin/football/players/{playerId}/private-profile/photo'],
  ['delete','/api/admin/football/players/{playerId}/private-profile/photo'],
  // Private Academy coach portraits; no public gallery or avatar delivery.
  ['get','/api/admin/football/coaches/{staffId}/photo'],
  ['post','/api/admin/football/coaches/{staffId}/photo'],
  ['delete','/api/admin/football/coaches/{staffId}/photo'],
  ['get','/api/admin/auth/profile/photo'],
  ['post','/api/admin/auth/profile/photo'],
  ['delete','/api/admin/auth/profile/photo'],
  ['get','/api/admin/settings/providers/twilio'],
  ['get','/api/admin/finance/supplier-payments'],
  ['post','/api/admin/finance/supplier-payments'],
  ['post','/api/admin/finance/supplier-payments/{requestId}/review'],
  ['get','/api/admin/football/territories/finance'],
  ['get','/api/admin/football/territories/finance/unallocated'],
  ['post','/api/admin/football/territories/finance/allocate'],
  ['post','/api/admin/finance/supplier-reversals'],
  ['post','/api/admin/finance/supplier-reversals/{reversalId}/review'],
  ['post','/api/admin/finance/supplier-credits'],
  ['post','/api/admin/finance/supplier-credits/{requestId}/review'],
  ['get','/api/admin/finance/supplier-bills'],
  ['post','/api/admin/finance/supplier-bills'],
  ['get','/api/admin/football/territories/finance/supplier-bills'],
  ['get','/api/admin/football/territories/finance/supplier-payables'],
  ['get','/api/admin/finance/overview'],
  ['get','/api/admin/pos/sites'],
  ['get','/api/admin/pos/sites/{locationId}/finance'],
  ['get','/api/admin/pos/sites/{locationId}/sales'],
  ['post','/api/admin/pos/sites/academy-locations'],
  ['get','/api/admin/pos/sites/terminal-setup'],
  ['post','/api/admin/pos/sites/terminals'],
  ['put','/api/admin/pos/sites/terminals/{registerId}/operators'],
  ['post','/api/admin/pos/sites/shifts/{shiftId}/recover-close'],
  ['get','/api/admin/pos/sites/recovery-review-queue'],
  ['post','/api/admin/pos/sites/shifts/{shiftId}/independent-count'],
  ['get','/api/admin/finance/pos-vat'],
  ['get','/api/admin/finance/pos-vat/assignments'],
  ['post','/api/admin/finance/pos-vat/proposals'],
  ['get','/api/admin/finance/pos-vat/reviews'],
  ['post','/api/admin/finance/pos-vat/proposals/{proposalId}/review'],
  ['post','/api/admin/finance/payabl/training-fees/{feeId}/cancel'],
  ['post','/api/admin/finance/payabl/training-fees/cancel-player-future'],
  ['get','/api/admin/hub/fan-subscriptions/overview'],
  ['post','/api/admin/hub/fan-subscription-age'],
  ['post','/api/admin/hub/training-reviews'],
  ['post','/api/admin/hub/training-educational-release'],
  ['post','/api/admin/hub/training-staff-release'],
  ['post','/api/admin/hub/training-cohort-release'],
  ['post','/api/admin/hub/training-cohort-schedule'],
  ['get','/api/admin/hub/school-calendar'],
  ['post','/api/admin/hub/school-calendar'],
  ['get','/api/admin/hub/school-cadence'],
  ['post','/api/admin/hub/school-cadence'],
  ['get','/api/admin/hub/school-assessment'],
  ['post','/api/admin/hub/school-assessment'],
  ['get','/api/admin/hub/school-settings-history'],
  ['get','/api/admin/hub/school-group-calendar'],
  ['post','/api/admin/hub/school-group-calendar'],
  ['get','/api/admin/hub/school-group-calendar-history'],
  ['post','/api/admin/hub/training-cohort-brief'],
  ['get','/api/admin/hub/players/{playerId}/training-progress'],
  ['get','/api/admin/hub/players/{playerId}/training-unit-timing'],
  ['get','/api/admin/hub/players/{playerId}/training-unit-history'],
  ['get','/api/admin/hub/players/{playerId}/school-calendar'],
  ['post','/api/admin/hub/players/{playerId}/school-calendar'],
  ['get','/api/admin/hub/players/{playerId}/school-calendar-history'],
  ['get','/api/admin/hub/groups/{groupId}/players/{playerId}/training-progress'],
  ['get','/api/admin/hub/classroom-curriculum'],
  ['put','/api/admin/hub/classroom-curriculum/{contentId}'],
  ['get','/api/admin/hub/players/{playerId}/learning-position'],
  ['put','/api/admin/hub/players/{playerId}/learning-position'],
  ['get','/api/admin/football/territories'],
  ['post','/api/admin/football/territories'],
  ['get','/api/admin/football/territories/access'],
  ['put','/api/admin/football/territories/access'],
  ['get','/api/admin/football/territories/metrics'],
  ['get','/api/admin/football/group-players'],
  ['post','/api/admin/football/players/search'],
  ['put','/api/admin/football/groups/{groupId}/name'],
  // Read-only named Academy site inventory evidence; no stock mutation route.
  ['get','/api/admin/pos/sites/{locationId}/stock-reconciliation'],
  ['get','/api/admin/access/users'],
  ['post','/api/admin/access/users'],
  ['post','/api/admin/access/users/status'],
  ['post','/api/admin/access/users/role'],
  ['post','/api/admin/access/users/password'],
  ['get','/api/admin/marketing/campaign-plans'],
  ['post','/api/admin/marketing/campaign-plans'],
  ['get','/api/admin/website/contact-inbox'],
  ['post','/api/admin/website/contact-inbox'],
  ['get','/api/admin/settings/social'],
  ['post','/api/admin/settings/social/meta/start'],
  ['get','/api/admin/settings/social/meta/callback'],
  ['post','/api/admin/settings/social/meta/select'],
  ['post','/api/admin/settings/social/disconnect'],
  ['get','/api/admin/marketing/social-plans'],
  ['post','/api/admin/marketing/social-plans'],
  ['get','/api/admin/marketing/social-delivery'],
  ['post','/api/admin/marketing/social-delivery'],
  ['post','/api/admin/staff/coaches'],
  ['get','/api/admin/academy/intake'],
  // Explicit private review routes; API and SQL independently require Academy Super Admin.
  ['get','/api/admin/academy/office/guardians'],
  ['post','/api/admin/academy/office/guardians/verify'],
  ['post','/api/admin/academy/office/guardians/revoke'],
  ['post','/api/admin/auth/profile/name'],
  ['post','/api/admin/auth/profile/password'],
  ['get','/api/admin/auth/profile/sms-2fa'],
  ['post','/api/admin/auth/profile/sms-2fa/request'],
  ['post','/api/admin/auth/profile/sms-2fa/confirm'],
  // Future self-service contact address is still an admin-cookie operation;
  // it does not enable auth/recovery email use.
  ['get','/api/admin/auth/profile/contact-email'],
  ['post','/api/admin/auth/profile/contact-email']
];

const reelUuid='[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}';

function fanSocialParameter(path, parameter) {
  if (parameter === 'id' && (path.startsWith('/api/admin/marketing/fan-feed-placements/') ||
      path.startsWith('/api/mobile/fan-community/social/advertisements/'))) return reelUuid;
  if (!path.startsWith('/api/mobile/fan-community/social/') &&
      !path.startsWith('/api/admin/social/fan-content/')) return null;
  if (['postId','videoId','commentId'].includes(parameter)) return reelUuid;
  if (parameter === 'slot') return '[1-4]';
  if (parameter === 'kind' && path.includes('/video/')) return '(?:content|thumbnail)';
  if (parameter === 'kind' && path.includes('/targets/')) return '(?:fan|official|player)';
  if (parameter === 'targetId' || parameter === 'playerId') return '[^/]{1,128}';
  return null;
}

function entryPattern(path,operation) {
  if(!path.startsWith('/api/') || path.includes('//') || path.endsWith('/'))
    throw new Error('Unsafe preview entry route');
  const params=[...(operation?.parameters??[])];
  return path.split('/').slice(1).map(segment=>{
    const variable=/^\{([A-Za-z_][A-Za-z0-9_]*)\}$/.exec(segment);
    const pdf=/^\{([A-Za-z_][A-Za-z0-9_]*)\}[.]pdf$/.exec(segment);
    if(variable||pdf){
      const parameter=(variable??pdf)[1];
      if(operation&&!params.some(p=>p?.in==='path'&&p.name===parameter&&p.required===true))
        throw new Error('Reviewed entry route requires a declared path parameter');
      if((path==='/api/admin/football/academy-group-profiles/{groupId}/photo'||path==='/api/admin/football/academy-group-profiles/{groupId}/media')&&parameter==='groupId')return '[A-Za-z0-9_-]{1,128}';
      if(path==='/api/admin/football/coaches/{staffId}/photo'&&parameter==='staffId')return '[^/]{1,128}';
      if((path==='/api/admin/website/shop-products/{id}/media'||path==='/api/admin/website/shop-products/{id}/image')&&parameter==='id')return '[^/]{1,128}';
      if(path==='/api/admin/pos/products/{id}/media'&&parameter==='id')return '[A-Za-z0-9_-]{1,80}';
      if(path==='/api/admin/club/media/{slot}'&&parameter==='slot')return '(?:logo|stadium)';
      if(path==='/api/admin/website/pages/{slug}/media'&&parameter==='slug')return '[a-z0-9]+(?:-[a-z0-9]+)*';
      if(path==='/api/admin/website/news-drafts/{id}/media'&&parameter==='id')return 'draft_[0-9a-f]{32}';
      if(path==='/api/admin/website/news/{id}/media'&&parameter==='id')return '[^/]{1,128}';
      if(path==='/api/admin/website/sponsorships/{kind}/{id}/media'){
        if(parameter==='kind')return '(?:sponsor|partner)';
        if(parameter==='id')return '[^/]{1,128}';
      }
      if(path==='/api/admin/football/first-team-profiles/{teamId}/publication' && parameter==='teamId')return '[A-Za-z0-9_-]{1,128}';
      if(path.startsWith('/api/admin/footvers/moderation/')){
        if(['postId','videoId','commentId','caseId'].includes(parameter))return reelUuid;
        if(parameter==='slot')return '[1-4]';
        if(parameter==='kind')return '(?:content|thumbnail)';
        throw new Error('Unreviewed FootVers moderation parameter.');
      }
      if(path.startsWith('/api/admin/fan-reels/'))return reelUuid;
      if(path==='/api/admin/zev/monitor/jobs/{id}/cancel'&&parameter==='id')return reelUuid;
      if(path.startsWith('/api/admin/playerx/learners/')&&parameter==='learner_id')return reelUuid;
      if(path.startsWith('/api/admin/playerx/agents/')&&parameter==='agent')
        return '(?:confidence|teamwork|resilience|learning|wellbeing|passing_decisions|passing_execution)';
      const social = fanSocialParameter(path, parameter);
      if (social) return social;
      if(path===drillImages || path===drillImages+'/{imageId}')
        return parameter==='version'?'(?:[1-9][0-9]{0,3}|10000)':reelUuid;
      return pdf?'[0-9a-fA-F-]{36}[.]pdf':'[^/]+';
    }
    if(!/^[A-Za-z0-9_-]+(?:[.]pdf)?$/.test(segment))
      throw new Error('Unsafe preview route segment');
    return segment.replaceAll('.', '[.]');
  }).join('/');
}


export const publicWebExpression = '^/(?:$|__data[.]json$|(?:team(?:/standings)?|about|contact|privacy|terms|fixtures|calendar|venues)(?:/__data[.]json)?$|(?:academy/[^/]+/(?:training|matches|results|statistics|gallery|roster))(?:/__data[.]json)?$|(?:news|academy|match|player|staff|events|partners|sponsors|seasons|pages|polls)(?:/[^/]+)?(?:/__data[.]json)?$|(?:_app|club|mobile)/(?:[A-Za-z0-9_-][A-Za-z0-9_.-]*/)*[A-Za-z0-9_-][A-Za-z0-9_.-]*$|favicon[.]ico$|robots[.]txt$)';
export const publicApiExpression = '^/api/(?:current-season|public/(?:site|birthdays|sections|news(?:/[^/]+)?|website/pages|polls|fan-feed-mix))$';

export function reviewedPublicReads(document) {
  // This curated list never opens a newly added anonymous API automatically.
  for (const path of publicApiPaths) {
    const operation = document?.paths?.[path]?.get;
    if (!operation || (operation.security !== undefined &&
        (!Array.isArray(operation.security) || operation.security.length !== 0))) {
      throw new Error('Reviewed public reads must remain explicitly anonymous.');
    }
  }
  const parameter = document.paths['/api/public/news/{id}'].get.parameters;
  if (!parameter?.some(value => value.in === 'path' && value.name === 'id' && value.required === true)) {
    throw new Error('The public article path parameter must remain required.');
  }
  return publicApiPaths;
}

// Shared learning endpoints retain the Mobile scheme. A PlayerX bearer
// is an explicit alternative only on these reviewed operation triples.
const schoolBearers = new Set([
  'post /api/mobile/hub/learning/complete CompleteMobileHubLesson',
  'get /api/mobile/hub/learning/deliveries GetMobilePersonalLessonDeliveries',
  'get /api/mobile/hub/learning/next GetMobileHubNextLesson',
  'post /api/mobile/hub/learning/schedule EnrollMobilePersonalLessonSchedule',
  'get /api/mobile/hub/player-quizzes/next GetMobilePlayerWeeklyQuiz',
  'post /api/mobile/hub/player-quizzes/start StartMobilePlayerQuizTrack',
  'post /api/mobile/hub/player-quizzes/submit SubmitMobilePlayerWeeklyQuiz'
]);

export function protectedOperations(document) {
  if (!document || typeof document !== 'object' || Array.isArray(document) ||
      !document.paths || typeof document.paths !== 'object' || Array.isArray(document.paths) ||
      document.security !== undefined) throw new Error('Explicit operation security is required.');
  const operations = [];
  for (const [path, item] of Object.entries(document.paths)) {
    if (!item || typeof item !== 'object' || Array.isArray(item)) throw new Error('Invalid path item.');
    for (const [method, operation] of Object.entries(item)) {
      if (!methods.has(method)) continue;
      if (!operation || typeof operation !== 'object' || Array.isArray(operation)) throw new Error('Invalid operation.');
      const security = operation.security;
      const mentionsMobile = Array.isArray(security) && security.some(value =>
        value && typeof value === 'object' && Object.hasOwn(value, 'Mobile'));
      if (!mentionsMobile) continue;
      const shared = schoolBearers.has(method+' '+path+' '+operation.operationId);
      const expected = shared ? [{Mobile:[]},{PlayerX:[]}] : [{Mobile:[]}];
      if (JSON.stringify(security) !== JSON.stringify(expected)) {
        throw new Error('Ambiguous Mobile operation security.');
      }
      if (!path.startsWith('/api/mobile/') || path.endsWith('/') || path.includes('//')) {
        throw new Error('Unexpected Mobile operation path.');
      }
      const declaredParameters = [...(item.parameters ?? []), ...(operation.parameters ?? [])];
      const segments = path.split('/').slice(1).map(segment => {
        const parameter = /^\{([a-zA-Z_][a-zA-Z0-9_]*)\}$/.exec(segment);
        if (parameter) {
          if (!declaredParameters.some(value => value?.in === 'path' && value.name === parameter[1] && value.required === true)) {
            throw new Error('A path parameter must be explicitly required.');
          }
          if (path.startsWith('/api/mobile/fan-reels/')) return reelUuid;
          const social = fanSocialParameter(path, parameter[1]);
          if (social) return social;
          if (path.startsWith('/api/mobile/fan-community/network/members/') && parameter[1] === 'memberId') return '[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}';
          if (path.startsWith('/api/mobile/fan-community/posts/')) {
            if (parameter[1] === 'postId') return '[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}';
            if (parameter[1] === 'slot') return '[1-4]';
          }
          return '[^/]+';
        }
        // Only two reviewed private invoice downloads use a literal .pdf
        // suffix. Never allow arbitrary dotted paths in the Mobile router.
        if (method === 'get' && path === '/api/mobile/finance/invoices/multi.pdf' &&
            segment === 'multi.pdf') return 'multi[.]pdf';
        if (method === 'get' && path === '/api/mobile/finance/invoices/{invoiceId}.pdf' &&
            segment === '{invoiceId}.pdf') {
          if (!declaredParameters.some(value => value?.in === 'path' &&
              value.name === 'invoiceId' && value.required === true))
            throw new Error('A path parameter must be explicitly required.');
          return '[0-9a-fA-F-]{36}[.]pdf';
        }
        if (!/^[a-zA-Z0-9_-]+$/.test(segment)) throw new Error('Unsafe Mobile operation path.');
        return segment;
      });
      operations.push({ method: method.toUpperCase(), path, expression: '/' + segments.join('/') });
    }
  }
  if (operations.length === 0) throw new Error('No explicit Mobile operations were found.');
  return operations.sort((left, right) => left.method.localeCompare(right.method) || left.path.localeCompare(right.path));
}

// Explicitly reviewed internal Mobile GET. Never expose a generic path prefix.
export const reviewedHiddenMobileEntries = [
  ['post','/api/mobile/calendar/match/{event_id}/rotation-clock'],
  ['post','/api/mobile/calendar/match/{event_id}/rotation-alerts'],
  ['post','/api/mobile/calendar/match/{event_id}/rotation-watch'],
  ['post','/api/watch/rotation-clock'],
  ['post','/api/mobile/calendar/training/{event_id}/training-clock'],
  ['post','/api/mobile/calendar/training/{event_id}/training-watch'],
  ['post','/api/watch/training-clock'],
  ['get','/api/mobile/hub/player-classrooms'],
  ['post','/api/mobile/auth/training-session/logout'],
  ['get','/api/mobile/hub/training-enrollment'],
  ['post','/api/mobile/hub/training-enrollment/start'],
  ['post','/api/mobile/hub/training-delivery'],
  ['post','/api/mobile/hub/football-iq/passing'],
  ['post','/api/mobile/hub/football-iq/passing/submit'],
  ['get','/api/mobile/hub/football-iq/passing/history'],['get','/api/mobile/hub/football-iq/passing/recommendation'],['get','/api/mobile/hub/football-iq/passing/material'],['get','/api/mobile/hub/football-iq/passing/material/availability'],['get','/api/mobile/hub/football-iq/passing/material/acknowledgment'],['post','/api/mobile/hub/football-iq/passing/material/acknowledgment'],['post','/api/mobile/hub/football-iq/passing/material/push-preference'],['post','/api/mobile/hub/football-iq/passing/material/push-quiet-hours'],['post','/api/mobile/hub/football-iq/passing/material/fan-push-device'],['post','/api/mobile/hub/football-iq/passing/material/fan-push-quiet-hours'],['get','/api/mobile/hub/football-iq/passing/material/fan-push-config'],['post','/api/mobile/hub/football-iq/passing/cohort-demand'],['get','/api/mobile/hub/training-achievements'],
  ['post','/api/mobile/hub/training-achievements/share'],
  ['post','/api/mobile/hub/training-achievements/guardian/consent'],
  ['post','/api/mobile/hub/training-achievements/guardian/share'],
  ['post','/api/mobile/hub/training-achievements/guardian/earned'],
  ['post','/api/mobile/hub/training-guardian-learning/summary'],
  ['post','/api/mobile/family/sporting-publication/consent'],
  ['get','/api/mobile/hub/training-achievements/celebrations'],
  ['post','/api/mobile/hub/training-achievements/celebrations/acknowledge']
];

export function bearerRouteGroups(document) {
  const groups = new Map();
  for (const operation of protectedOperations(document)) {
    const group = groups.get(operation.method) ?? [];
    group.push(operation.expression);
    groups.set(operation.method, group);
  }
  for(const [method,path] of reviewedHiddenMobileEntries){
    if(document?.paths?.[path]?.[method])
      throw new Error('Promote newly documented private Mobile route to contract review.');
    const expressions=groups.get(method.toUpperCase())??[];
    expressions.push('/'+entryPattern(path));
    groups.set(method.toUpperCase(),expressions);
  }
  return [...groups].map(([method, expressions]) => ({ method, expression: `^(?:${expressions.join('|')})$` }));
}

// Explicit gated public intake, deliberately not part of the stable public contract yet.
export const reviewedHiddenPublicEntries = [['post','/api/public/contact']];
// First-party password/OTP-gated admin login entry points.
export const reviewedHiddenAdminAuthEntries = [
  ['post','/api/admin/auth/sms/login'], ['post','/api/admin/auth/sms/verify']
];

export function entryRouteGroups(document) {
  const groups = new Map();
  const reviewed = [
    ...entryOperations,
    ...reviewedAdminEntries.map(([method,path])=>[method,path,[{WebAdmin:[]}]])
  ];
  const authorized = new Set();
  for (const [method,path,security] of reviewed) {
    const operation = document?.paths?.[path]?.[method];
    if (!operation || JSON.stringify(operation.security ?? []) !== JSON.stringify(security)) {
      throw new Error('Reviewed application entry security changed.');
    }
    const expression = entryPattern(path, {
      parameters:[...(document.paths[path]?.parameters ?? []),...(operation.parameters ?? [])]
    });
    authorized.add(method+'|'+path);
    const paths = groups.get(method.toUpperCase()) ?? [];
    paths.push('/'+expression); groups.set(method.toUpperCase(), paths);
  }
  // Any newly published admin contract operation is blocked until explicitly
  // reviewed. Public login/bootstrap operations remain in entryOperations.
  for(const [path,item] of Object.entries(document?.paths??{})){
    if(!path.startsWith('/api/admin/'))continue;
    for(const [method,operation] of Object.entries(item)){
      if(!methods.has(method))continue;
      if(!authorized.has(method+'|'+path))
        throw new Error('Unreviewed admin API requires explicit preview route approval.');
      if(path.includes('//') || operation?.security===undefined &&
        !entryOperations.some(([m,p,security])=>m===method&&p===path&&security.length===0))
        throw new Error('Admin preview route security is not explicit.');
    }
  }
  for(const [method,path] of [...reviewedHiddenAdminEntries,...reviewedHiddenPublicEntries,...reviewedHiddenAdminAuthEntries]){
    if(document?.paths?.[path]?.[method])
      throw new Error('Promote newly documented private route to approved contract list.');
    const expression=entryPattern(path);
    const paths=groups.get(method.toUpperCase())??[];
    paths.push('/'+expression); groups.set(method.toUpperCase(),paths);
  }
  return [...groups].map(([method, paths]) => ({
    method, expression:`^(?:${paths.join('|')})$`
  }));
}

export const registrationPostExpression = '^/api/public/academy/registration(?:/[0-9a-f]{32}/documents)?$';
export function reviewedRegistrationIngress(document) {
  const operation=document?.paths?.['/api/public/academy/registration']?.post;
  if(!operation||JSON.stringify(operation.security??[])!=='[]'||
     operation.operationId!=='SubmitPublicAcademyRegistration'||
     operation.requestBody?.required!==true||
     !operation.requestBody?.content?.['application/json']||
     document?.paths?.['/api/public/academy/registration/{registrationId}/documents'])
    throw new Error('Public registration ingress requires explicit contract review.');
}

// Hidden WebAdmin cookie routes remain outside both the OpenAPI contract
// and the normal preview entry inventory. No path or method is configurable.
const adultEditorialExpression = '^/api/admin/hub/training-adult-(?:editorial|publication)$';
const academyAdultLearnerReleasePath = '/api/admin/hub/training-adult-learner-release';
const academyPairedCutoffPath = '/api/admin/hub/training-academy-paired-cutoff';

// This separate reviewed preview lane never imports or enables other Mobile
// endpoints. Its routes stay hidden from OpenAPI and normal Bearer routing.
const academyAgeMobile = [
  ['GET', [
    '/api/mobile/hub/training-delivery/age-pathway',
    '/api/mobile/hub/training-adult-pathway',
    '/api/mobile/hub/training-delivery/lesson-state',
    '/api/mobile/hub/training-delivery/lesson-continue/state'
  ]],
  ['POST', [
    '/api/mobile/hub/training-delivery/lesson-start',
    '/api/mobile/hub/training-delivery/lesson-continue',
    '/api/mobile/hub/training-delivery/lesson-continue/finish'
  ]]
];

const academyExactReminderMobile = [
  ['GET', ['/api/mobile/hub/training-delivery/reminder-preference']],
  ['POST', [
    '/api/mobile/hub/training-delivery/lesson-reminders',
    '/api/mobile/hub/training-delivery/reminder-preference/disable'
  ]]
];

export function generateEdge(document, hostname, contractDigest,
    { adultEditorial = false, academyAgePathwayMobile = false, academyExactReminder = false,
      academyAdultLearnerRelease = false, academyPairedCutoff = false } = {}) {
  if (typeof adultEditorial !== 'boolean') throw new Error('Adult editorial preview opt-in must be explicit.');
  if (typeof academyAgePathwayMobile !== 'boolean') throw new Error('Academy age pathway preview opt-in must be explicit.');
  if (typeof academyExactReminder !== 'boolean') throw new Error('Academy reminder preview opt-in must be explicit.');
  if (typeof academyAdultLearnerRelease !== 'boolean' || typeof academyPairedCutoff !== 'boolean') {
    throw new Error('Academy release operator preview opt-ins must be explicit.');
  }
  if (hostname !== supportedHost) throw new Error('The preview hostname must be explicitly reviewed.');
  if (!/^[a-f0-9]{64}$/.test(contractDigest)) throw new Error('A contract SHA-256 is required.');
  const groups = bearerRouteGroups(document);
  const entries = entryRouteGroups(document);
  // A later broad contract template must not turn a dark preview route on
  // by entering the normal Bearer/entry groups, even with a different verb.
  for (const [, paths] of [...academyAgeMobile, ...academyExactReminderMobile]) {
    for (const path of paths) {
      if (Object.hasOwn(document.paths, path) ||
          [...groups, ...entries].some(group => new RegExp(group.expression, 'i').test(path))) {
        throw new Error('Academy age pathway preview overlap requires new route review.');
      }
    }
  }
  reviewedPublicReads(document);
  reviewedPublicMedia(document);
  reviewedWebsiteMedia(document);
  reviewedRegistrationIngress(document);
  const matchers = groups.map(({ method, expression }) => `  @private_${method.toLowerCase()} {
    method ${method}
    path_regexp private_${method.toLowerCase()} ${expression}
  }`).join('\n');
  const entryMatchers = entries.map(({ method, expression }) => `  @entry_${method.toLowerCase()} {
    method ${method}
    path_regexp entry_${method.toLowerCase()} ${expression}
  }`).join('\n');
  const entryHandles = entries.map(({ method }) => `    handle @entry_${method.toLowerCase()} {
      # The API enforces its own cookie/JWT, throttling and request guards.
      reverse_proxy api:8080
    }`).join('\n');
  const handles = groups.map(({ method }) => `    handle @private_${method.toLowerCase()} {
      # A match only selects the API; its JWT and current-scope checks still apply.
      reverse_proxy api:8080
    }`).join('\n');
  const adultMatcher = adultEditorial ? `  @adult_editorial_post {
    method POST
    path_regexp adult_editorial_post ${adultEditorialExpression}
    # Path regexp alone normalizes encoded characters and duplicate slashes.
    vars {http.request.orig_uri} /api/admin/hub/training-adult-editorial /api/admin/hub/training-adult-publication
  }
` : '';
  const adultHandle = adultEditorial ? `    handle @adult_editorial_post {
      # Same-origin WebAdmin cookies only; API enforces role, scope and CSRF.
      reverse_proxy api:8080 {
        header_up -Authorization
      }
    }
` : '';
  const operatorLanes = [
    ...(academyAdultLearnerRelease ? [['academy_adult_learner_release_post', academyAdultLearnerReleasePath]] : []),
    ...(academyPairedCutoff ? [['academy_paired_cutoff_post', academyPairedCutoffPath]] : [])
  ];
  for (const path of [academyAdultLearnerReleasePath, academyPairedCutoffPath]) {
    if (Object.hasOwn(document.paths, path) ||
        [...groups, ...entries].some(group => new RegExp(group.expression, 'i').test(path))) {
      throw new Error('Academy release operator preview overlap requires new route review.');
    }
  }
  const operatorMatchers = operatorLanes.map(([key, path]) => `  @${key} {
    method POST
    path_regexp ${key} ^${path}$
    # Require exactly the original path, without encoded aliases or query.
    vars {http.request.orig_uri} ${path}
  }
`).join('');
  const operatorHandles = operatorLanes.map(([key]) => `    handle @${key} {
      # Same-origin WebAdmin cookies only; API enforces role, scope and CSRF.
      reverse_proxy api:8080 {
        header_up -Authorization
      }
    }
`).join('');
  const mobileLanes = [
    ...(academyAgePathwayMobile ? academyAgeMobile.map(route => ['academy_age_mobile', ...route]) : []),
    ...(academyExactReminder ? academyExactReminderMobile.map(route => ['academy_exact_reminder_mobile', ...route]) : [])
  ];
  const privateMobile = mobileLanes.length > 0;
  const ageMatchers = mobileLanes.map(([prefix, method, paths]) => {
    const key = `${prefix}_${method.toLowerCase()}`;
    return `  @${key} {
    method ${method}
    path_regexp ${key} ^(?:${paths.join('|')})$
    vars {http.request.orig_uri} ${paths.join(' ')}
  }
`;
  }).join('');
  const ageHandles = mobileLanes.map(([prefix, method]) =>
    `    handle @${prefix}_${method.toLowerCase()} {
      # Preserve Mobile Bearer authorization, never the WebAdmin cookie.
      vars preview_cache_control "private, no-store"
      reverse_proxy api:8080 {
        header_up -Cookie
      }
    }
`).join('');
  const defaultCache = privateMobile ? '  vars preview_cache_control no-store\n' : '';
  // The shared preview hostname uses port 8443. HSTS is host-wide (not
  // port-scoped), so leave it off here until the whole host is TLS-reviewed.
  const responseHeaders = (indent, cache = 'no-store') => [
    'header {',
    '  X-Frame-Options DENY',
    '  X-Content-Type-Options nosniff',
    '  Referrer-Policy no-referrer',
    // Append; never replace the application's own restrictive policy.
    "  +Content-Security-Policy \"frame-ancestors 'none'; base-uri 'self'\"",
    "  +Content-Security-Policy-Report-Only \"default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob: https:; font-src 'self' data:; connect-src 'self' https: wss:; media-src 'self' blob: https:; frame-src 'self' https:; worker-src 'self' blob:; manifest-src 'self'; object-src 'none'; base-uri 'self'\"",
    '  X-Robots-Tag "noindex, nofollow, noarchive"',
    `  Cache-Control "${cache}"`,
    '  -Server',
    '}'
  ].map(line => indent + line).join('\n');
  return `# Generated from reviewed application contracts; application authentication stays authoritative.
# OpenAPI SHA-256: ${contractDigest}
# https://caddyserver.com/docs/caddyfile/matchers
# https://caddyserver.com/docs/caddyfile/directives/request_header
{
  auto_https off
  admin 127.0.0.1:2019
  servers {
    max_header_size 32KB
  }
}

https://${hostname}:8443 {
  tls /certificates/current/fullchain.pem /certificates/current/privkey.pem
  encode zstd gzip
${defaultCache}${responseHeaders('  ', privateMobile ? '{http.vars.preview_cache_control}' : 'no-store')}

  # Authentication errors run outside the normal deferred-header chain.
  # Keep its challenge header and original status; expose no error details.
  handle_errors {
${responseHeaders('    ')}
    respond "" {err.status_code}
  }

${matchers}
${entryMatchers}
${adultMatcher}${operatorMatchers}${ageMatchers}  @cached_basic header_regexp cached_basic Authorization (?i)^Basic[[:blank:]]+
  @public_web {
    method GET HEAD
    path_regexp public_web ${publicWebExpression}
  }
  @public_api {
    method GET
    path_regexp public_api ${publicApiExpression}
  }
  @registration_post {
    method POST
    path_regexp registration_post ${registrationPostExpression}
  }
  @public_media {
    method GET HEAD
    path_regexp public_media ${publicMediaExpression}
  }
  @website_media {
    method GET HEAD
    path_regexp website_media ${websiteMediaExpression}
  }
  @legacy_upload {
    method GET HEAD
    path /uploads/* /api/uploads/*
  }
  @api path /api/*

  route {
    # Remove old browser-cached preview credentials. Preserve application Bearer
    # headers and cookies on the approved API operations below.
    request_header @cached_basic -Authorization
    handle @public_web {
      reverse_proxy web:3000 {
        header_up -Authorization
        header_up -Cookie
      }
    }
    handle @registration_post {
      # Direct trusted proxy; the API enforces activation and upload capabilities.
      reverse_proxy api:8080 {
        header_up -Authorization
        header_up -Cookie
        header_up -Forwarded
      }
    }
    handle @public_api {
      reverse_proxy api:8080 {
        header_up -Authorization
        header_up -Cookie
      }
    }
${entryHandles}
${adultHandle}${operatorHandles}${ageHandles}    handle @public_media {
      # Public image folder allowlist; API validates filenames, extensions and disk paths.
      reverse_proxy api:8080 {
        header_up -Authorization
        header_up -Cookie
      }
    }
    handle @website_media {
      # Public bytes or an authorized WebAdmin draft preview; never use Bearer.
      reverse_proxy api:8080 {
        header_up -Authorization
      }
    }
    handle @legacy_upload {
      # Private restored uploads are not published. Missing image references
      # return a plain404 so browsers can use the public crest fallback.
      respond "" 404
    }
${handles}
    handle @api {
      # Unlisted APIs and diagnostic endpoints are not public preview routes.
      respond "" 404
    }
    handle {
      # Every website destination reaches the application, including its own
      # admin/member login and ordinary404 pages. No browser password dialog.
      reverse_proxy web:3000 {
        header_up -Authorization
      }
    }
  }
}
`;
}

async function main(args) {
  const options = new Map();
  let check = false;
  let adultEditorial = false;
  let academyAgePathwayMobile = false;
  let academyExactReminder = false;
  let academyAdultLearnerRelease = false;
  let academyPairedCutoff = false;
  for (let index = 0; index < args.length; index++) {
    const key = args[index];
    if (key === '--check' && !check) { check = true; continue; }
    if (key === '--allow-adult-editorial' && !adultEditorial) { adultEditorial = true; continue; }
    if (key === '--allow-academy-age-pathway-mobile' && !academyAgePathwayMobile) {
      academyAgePathwayMobile = true; continue;
    }
    if (key === '--allow-academy-exact-reminders' && !academyExactReminder) {
      academyExactReminder = true; continue;
    }
    if (key === '--allow-academy-adult-learner-release' && !academyAdultLearnerRelease) {
      academyAdultLearnerRelease = true; continue;
    }
    if (key === '--allow-academy-paired-cutoff' && !academyPairedCutoff) {
      academyPairedCutoff = true; continue;
    }
    if (!['--contract', '--host', '--output'].includes(key) || options.has(key) || !args[index + 1]) {
      throw new Error('Usage: generate-edge.mjs --contract <openapi.json> --host <reviewed-hostname> --output <Caddyfile> [--check] [--allow-adult-editorial] [--allow-academy-age-pathway-mobile] [--allow-academy-exact-reminders] [--allow-academy-adult-learner-release] [--allow-academy-paired-cutoff]');
    }
    options.set(key, args[++index]);
  }
  if (options.size !== 3) throw new Error('The contract, hostname and new output path are required.');
  const source = await readFile(options.get('--contract'));
  if (source.length > 4 * 1024 * 1024) throw new Error('The API contract exceeds its size bound.');
  const document = JSON.parse(new TextDecoder('utf-8', { fatal: true }).decode(source));
  const digest = createHash('sha256').update(source).digest('hex');
  const output = generateEdge(document, options.get('--host'), digest,
    { adultEditorial, academyAgePathwayMobile, academyExactReminder, academyAdultLearnerRelease, academyPairedCutoff });
  if (check) {
    if (await readFile(options.get('--output'), 'utf8') !== output) throw new Error('The generated edge is stale.');
  } else await writeFile(options.get('--output'), output, { flag: 'wx', mode: 0o600 });
  console.log(`${check ? 'Verified' : 'Generated'} preview edge for ${protectedOperations(document).length} explicitly protected operations.`);
}

if (process.argv[1] && pathToFileURL(process.argv[1]).href === import.meta.url) {
  main(process.argv.slice(2)).catch(() => {
    // File-system and input errors may contain deployment paths; emit no input.
    console.error('Preview edge generation refused. Check explicit arguments, contract and a new output path.');
    process.exitCode = 1;
  });
}
