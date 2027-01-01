import {createApiClient} from '../api/client.ts';
import {AccessChanged} from './assistant-knowledge.ts';
import type {VoiceLanguage} from './zev-voice.ts';

export class VoiceBusy extends Error {
  readonly retryAfter?:number;
  constructor(value:string|null){
    super('Private voice busy');
    if(value&&/^(?:[1-9]|[1-5]\d|60)$/.test(value))this.retryAfter=Number(value);
  }
}

export async function privateTurn(op:'transcribe'|'speak'|'answer',
    body:{language:VoiceLanguage;text?:string;audio?:string},signal:AbortSignal){
  if(document.hidden)throw Error('Background');
  const api=createApiClient({baseUrl:location.origin});
  const result=await api.POST(`/api/admin/zev/private-voice/${op}`,{
    body,signal,credentials:'same-origin',cache:'no-store',redirect:'error',headers:{'X-Lefteria-Admin':'1'}
  });
  signal.throwIfAborted();
  if(result.response.status===401||result.response.status===403)throw new AccessChanged();
  // An audio turn may be private or out of date by the end of the wait.
  // Give the caller a hint, never queue or replay a recording.
  if(result.response.status===429)throw new VoiceBusy(result.response.headers.get('Retry-After'));
  if(document.hidden||!result.data)throw Error('Private service unavailable');
  return result.data;
}
