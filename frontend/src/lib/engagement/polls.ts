export interface PollOption {
  id: string;
  label: string;
  image_url: string | null;
  votes: number;
  percent: number;
}
export interface ClubPoll {
  id: string;
  organization_id: string;
  question: string;
  description: string | null;
  image_url: string | null;
  audience: string;
  allowed_roles: string[];
  expires_at: string | null;
  is_active: boolean;
  multi_choice: boolean;
  created_at: string;
  total_votes: number;
  user_vote: string[] | null;
  options: PollOption[];
}

const roles = new Set(['fan', 'player', 'parent', 'coach', 'management']);

export function isClubPoll(value: unknown, organization: string): value is ClubPoll {
  if (!value || typeof value !== 'object') return false;
  const poll = value as ClubPoll;
  return typeof poll.id === 'string' && poll.id.length > 0 &&
    poll.organization_id === organization &&
    typeof poll.question === 'string' && poll.question.length > 0 && poll.question.length <= 280 &&
    (poll.description === null || typeof poll.description === 'string') &&
    (poll.image_url === null || typeof poll.image_url === 'string') &&
    (poll.audience === 'all' || poll.audience === 'first_team' || poll.audience === 'academy') &&
    Array.isArray(poll.allowed_roles) && poll.allowed_roles.every(role => roles.has(role)) &&
    typeof poll.is_active === 'boolean' && typeof poll.multi_choice === 'boolean' &&
    typeof poll.total_votes === 'number' && poll.total_votes >= 0 &&
    (poll.user_vote === null || (Array.isArray(poll.user_vote) && poll.user_vote.every(id => typeof id === 'string'))) &&
    Array.isArray(poll.options) && poll.options.length >= 2 && poll.options.length <= 8 &&
    poll.options.every(option => option && typeof option.id === 'string' && typeof option.label === 'string' &&
      typeof option.votes === 'number' && typeof option.percent === 'number' && option.percent >= 0 && option.percent <= 100);
}

export function isPollList(value: unknown, organization: string): value is ClubPoll[] {
  return Array.isArray(value) && value.every(row => isClubPoll(row, organization));
}
