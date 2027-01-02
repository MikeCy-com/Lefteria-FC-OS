/** Match the native preview's VoicePolicy without expanding its origin or
 * granting browser permissions. Ordinary web sessions do not use this gate. */
export function hasNativeVoiceBridge(w:Window):boolean{
  return 'LefteriaZev' in w||'LefteriaZevPrivate' in w||'LefteriaZevAuto' in w;
}
export function nativeVoiceRoute(w:Window):boolean{
  return w.isSecureContext&&w.top===w&&w.location?.origin==='https://srv1649602.hstgr.cloud:8443'&&
    /^\/admin(?:\/zev)?\/?$/.test(w.location?.pathname??'');
}
