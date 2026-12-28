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
