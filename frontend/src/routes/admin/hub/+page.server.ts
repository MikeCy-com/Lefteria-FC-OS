import {ACADEMY_WEBADMIN_AGE_OPERATOR_ENABLED} from '$app/env/private';

export function load({setHeaders}:{setHeaders:(headers:Record<string,string>)=>void}){
  setHeaders({'Cache-Control':'private, no-store'});
  return {academyWebAdminAgeOperatorEnabled:ACADEMY_WEBADMIN_AGE_OPERATOR_ENABLED===true};
}
