import { defineEnvVars } from '@sveltejs/kit/env';

export const variables = defineEnvVars({
  FOOTVERS_STANDALONE: {
    public: false, static: false,
    schema: (value: string | undefined) => value === 'true',
    description: 'Isolated native feed and worker retirement process only. Keep off on the OS instance.'
  },
  FOOTVERS_APP_ORIGIN: {
    public: false, static: false,
    schema: (value: string | undefined) => value || '',
    description: 'Pinned HTTPS origin of FootVers. Empty disables the handoff.'
  },
  FOOTVERS_ISSUER_ORIGIN: {
    public: false, static: false,
    schema: (value: string | undefined) => value || '',
    description: 'Pinned HTTPS origin of the player application.'
  },
  INTERNAL_API_ORIGIN: {
    public: false,
    static: false,
    schema: (value: string | undefined) => value || 'http://api:8080',
    description: 'Server-only internal ASP.NET API origin; browser credentials are never forwarded.'
  },
  ACADEMY_PUBLIC_SPORTING_PROFILE_ENABLED: {
    public: false,
    static: false,
    schema: (value: string | undefined) => value === 'true',
    description: 'Default-off optional public Academy sporting profile SSR read.'
  },
  ACADEMY_MOBILE_AGE_PATHWAY_ENABLED: {
    public: false,
    static: false,
    schema: (value: string | undefined) => value === 'true',
    description: 'Default-off app routing for the paired Academy youth/adult release.'
  },
  ACADEMY_WEBADMIN_AGE_OPERATOR_ENABLED: {
    public: false,
    static: false,
    schema: (value: string | undefined) => value === 'true',
    description: 'Default-off private Academy WebAdmin age operator panel.'
  }
});
