using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PlayerX.Simulation;

namespace PlayerX.Practice
{
    // One foreground operation. A private, cookie-free handler keeps this code
    // separate from the public stadium board feed and native browser sessions.
    internal sealed class WeeklyLoad
    {
        private const string Endpoint="https://playerx.lefteriafc.cy/api/playerx/reading/unity";
        private readonly byte[] digits=new byte[16];
        internal int Count { get; private set; }
        internal bool Ready => Count==digits.Length;

        internal void Enter(char c)
        {
            if (c>='a' && c<='f') c=(char)(c-'a'+'A');
            if (Ready || c==' ' || c=='-') return;
            if (c>='A' && c<='F' || c>='0' && c<='9') digits[Count++]=(byte)c;
        }

        // Called only for an explicit paste, never on launch, focus or typing.
        // Validate the entire input before replacing a partial code.
        internal bool Paste(string value)
        {
            if (value==null || value.Length>64) return false;
            int n=0;
            foreach (char c in value)
            {
                if (c==' ' || c=='-') continue;
                if (!(c>='a' && c<='f' || c>='A' && c<='F' || c>='0' && c<='9')) return false;
                ++n;
            }
            if (n!=digits.Length) return false;
            Clear();
            foreach (char c in value) Enter(c);
            return true;
        }

        internal void Back() { if (Count>0) digits[--Count]=0; }
        internal void Clear() { Array.Clear(digits,0,digits.Length); Count=0; }

        internal static HttpClientHandler Handler() =>
            new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false, UseDefaultCredentials=false };

        internal async Task<WeeklyScene> Submit(CancellationToken cancel,HttpMessageHandler transport=null)
        {
            if (!Ready) return null;
            byte[] data=Encoding.ASCII.GetBytes("{\"code\":\"................\"}");
            Array.Copy(digits,0,data,9,digits.Length);
            Clear();
            var bytes=new byte[WeeklyScene.Limit+1];
            try
            {
                using var client=new HttpClient(transport ?? Handler());
                using var request=new HttpRequestMessage(HttpMethod.Post,Endpoint);
                request.Headers.Accept.ParseAdd("application/json");
                request.Headers.CacheControl=new System.Net.Http.Headers.CacheControlHeaderValue { NoStore=true };
                request.Content=new ByteArrayContent(data);
                request.Content.Headers.ContentType=new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
                using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,cancel)
                    .ConfigureAwait(false);
                var headers=response.Content.Headers;
                if (response.StatusCode!=HttpStatusCode.OK ||
                    !string.Equals(headers.ContentType?.MediaType,"application/json",StringComparison.OrdinalIgnoreCase) ||
                    headers.ContentLength>WeeklyScene.Limit) return null;
                using Stream source=await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                int filled=0;
                while (filled<bytes.Length)
                {
                    int n=await source.ReadAsync(bytes,filled,bytes.Length-filled,cancel).ConfigureAwait(false);
                    if (n==0) break;
                    filled+=n;
                }
                if (cancel.IsCancellationRequested || headers.ContentLength.HasValue && headers.ContentLength!=filled)
                    return null;
                return WeeklyScene.Decode(bytes,filled);
            }
            // Never expose a transport exception, server body, or request data.
            catch (Exception) { return null; }
            finally
            {
                Array.Clear(data,0,data.Length);
                Array.Clear(bytes,0,bytes.Length);
            }
        }
    }
}
