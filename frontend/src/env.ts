import { defineEnvVars } from '@sveltejs/kit/env';

export const variables = defineEnvVars({
  PLAYERX_ENABLED: {
    public:false,static:false,schema:(value:string|undefined)=>value==='true',
    description:'Use the separate PlayerX school and club handoff.'
  },
  PLAYERX_WEB_ORIGIN: {
    public:false,static:false,schema:(value:string|undefined)=>value||'https://playerx.lefteriafc.cy',
    description:'Registered PlayerX web origin.'
  },
  PLAYERX_CLUB_ORIGIN: {
    public:false,static:false,schema:(value:string|undefined)=>value||'https://lefteriafc.cy',
    description:'Registered club sign-in origin.'
  },
  FOOTVERS_STANDALONE: {
    public: false, static: false,
    schema: (value: string | undefined) => value === 'true',
    description: 'Isolated native feed, app launch fallback and worker retirement process. Keep off on the OS instance.'
  },
  FOOTVERS_APP_ORIGIN: {
    public: false, static: false,
    schema: (value: string | undefined) => value || '',
    description: 'Pinned HTTPS origin of FootVers. Empty disables the handoff.'
  },
  FOOTVERS_APP_STORE_ID: {
    public: false, static: false,
    schema: (value: string | undefined) => value || '',
    description: 'Numeric Apple ID of the published FootVers listing. Empty keeps the App Store link off.'
  },
  FOOTVERS_APP_STORE_PUBLISHED: {
    public: false, static: false,
    schema: (value: string | undefined) => value === 'true',
    description: 'Enable the confirmed FootVers App Store product only after publication.'
  },
  FOOTVERS_PLAY_PUBLISHED: {
    public: false, static: false,
    schema: (value: string | undefined) => value === 'true',
    description: 'Enable the confirmed cy.lefteria.footvers Google Play listing.'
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
