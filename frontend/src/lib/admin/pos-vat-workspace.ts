import type { AdminOrganizationId } from './admin-organization';

// An explicit link must name one of this account's grants. A URL with two
// values is ambiguous, including when both values happen to be the same.
export function vatOwner(organizations: readonly {id:string}[], requested: readonly string[]): AdminOrganizationId | null {
  const id = requested.length === 0 && organizations.length === 1 ? organizations[0].id :
    requested.length === 1 ? requested[0] : null;
  if (id !== 'lefteria_fc' && id !== 'lefteria_fc_academy') return null;
  return organizations.some(org => org.id === id) ? id : null;
}

type ProposalRequest = {
  request_id:string; product_id:string; variant_id:string; treatment_code:string;
  effective_from:string; authority_reference:string; justification:string;
};

export function matchesVatProposal(value: unknown, owner: AdminOrganizationId, request: ProposalRequest) {
  if (!value || typeof value !== 'object' || Array.isArray(value)) return false;
  const row = value as Record<string,unknown>;
  return row.status === 'pending' && row.checkout_enabled === false &&
    row.id === request.request_id && row.organization_id === owner &&
    row.product_id === request.product_id && row.variant_id === request.variant_id &&
    row.treatment_code === request.treatment_code && row.effective_from === request.effective_from &&
    row.authority_reference === request.authority_reference && row.justification === request.justification;
}

export function matchesVatDecision(value: unknown, target: string, approve: boolean) {
  if (!value || typeof value !== 'object' || Array.isArray(value)) return false;
  const row = value as Record<string,unknown>;
  return row.proposal_id === target && row.approved === approve &&
    row.checkout_enabled === false && row.fiscal_policies_approved === false &&
    (approve ? Number.isSafeInteger(row.treatment_revision) && Number(row.treatment_revision) > 0 :
      row.treatment_revision === null);
}
