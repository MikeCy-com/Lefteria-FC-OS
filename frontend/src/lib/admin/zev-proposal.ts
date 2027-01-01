// The only executable-looking output is a review file. Model text, microphone
// transcripts, paths and source excerpts never enter the patch.
const target='backend/src/LefteriaFc.Api/Zev/ZevPrivateVoiceEndpoints.cs';
export function reviewPatch(revision:string,proposals:readonly {code:string;file:string;line:number|string}[]){
  if(!/^[a-f0-9]{40}$/.test(revision))return;
  const item=proposals.find(p=>p.code==='voice_busy_retry_after'&&p.file===target);
  if(!item||typeof item.line!=='number'||!Number.isSafeInteger(item.line)||item.line<2||item.line>3000)return;
  const start=item.line-1;
  return {name:'zev-retry-'+revision.slice(0,8)+'.patch',text:[
    'diff --git a/'+target+' b/'+target,'--- a/'+target,'+++ b/'+target,
    '@@ -'+start+',3 +'+start+',11 @@',
    '                 if(http.Request.Query.Count!=0)throw new WebAdminException(400,"zev_invalid","Unexpected ZEV query.");',
    '-                return TypedResults.Ok(await voice.RunAsync(session.User,operation,body,ct));',
    '+                try',
    '+                {',
    '+                    return TypedResults.Ok(await voice.RunAsync(session.User,operation,body,ct));',
    '+                }',
    '+                catch (WebAdminException ex) when (ex.Status == 429)',
    '+                {',
    '+                    http.Response.Headers.RetryAfter = "60";',
    '+                    throw;',
    '+                }',
    '             }).WithName("ZevPrivateVoice"+char.ToUpperInvariant(operation[0])+operation[1..])',''
  ].join('\n')};
}
