using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private static async Task MeasureAcademyInProcessReadsAsync(TestServer server,AuthenticationHeaderValue authorization,
        int fixtureClientNumber,Guid assignment,Guid revision,int week,Func<CancellationToken,Task<string>> snapshot)
    {
        const int warmupCount=2,waveCount=3,waveWidth=4;
        using var budget=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token=budget.Token;
        using var client=server.CreateClient();
        client.DefaultRequestHeaders.Authorization=authorization;
        client.DefaultRequestHeaders.Add("X-Identity-Test-Client",FormattableString.Invariant($"{fixtureClientNumber}"));
        var before=await snapshot(token);

        async Task<double> Read()
        {
            // The TestServer handler stays in process. There is deliberately
            // no caller-supplied route, origin or lesson-notice opt-in header.
            using var request=new HttpRequestMessage(HttpMethod.Post,"/api/mobile/hub/training-delivery")
                {Content=JsonContent.Create(new{operation="read"})};
            var start=Stopwatch.GetTimestamp();
            using var response=await client.SendAsync(request,HttpCompletionOption.ResponseContentRead,token);
            var elapsed=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            Check.Equal(HttpStatusCode.OK,response.StatusCode,"Academy timing read returned an unexpected HTTP status.");
            Check.True(response.Headers.CacheControl is {Private:true,NoStore:true},
                "Academy timing read was not private and non-cacheable.");
            await using var stream=await response.Content.ReadAsStreamAsync(token);
            using var document=await JsonDocument.ParseAsync(stream,cancellationToken:token);
            var result=document.RootElement;
            Check.True(result.GetProperty("status").GetString()=="released"&&
                result.GetProperty("assignment_id").GetGuid()==assignment&&
                result.GetProperty("unit_version_id").GetGuid()==revision&&
                result.GetProperty("unit_number").GetInt32()==week&&
                result.GetProperty("assessment").ValueKind==JsonValueKind.Object,
                "Academy timing read did not return the exact assessed fixture assignment.");
            Check.True(!result.TryGetProperty("lesson_ready_notice",out _)&&
                !result.TryGetProperty("quiz_ready_notice",out _)&&
                !result.TryGetProperty("quiz_reminders_enabled",out _)&&
                !result.TryGetProperty("quiz_reminder",out _),
                "Academy timing read unexpectedly returned notice fields.");
            return elapsed;
        }

        var sequential=new double[warmupCount];
        for(var i=0;i<sequential.Length;i++)sequential[i]=await Read();
        var concurrent=new List<double>(waveCount*waveWidth);
        for(var wave=0;wave<waveCount;wave++)
        {
            // Each wave drains fully before the next starts. One exact
            // synthetic session is shared; no additional identities or calls.
            concurrent.AddRange(await Task.WhenAll(Enumerable.Range(0,waveWidth).Select(_=>Read())));
        }

        var after=await snapshot(token);
        Check.True(before==after,"Academy timing reads changed fixture evidence.");
        static double Median(IEnumerable<double> observations)
        {
            var ordered=observations.Order().ToArray();
            return (ordered[(ordered.Length-1)/2]+ordered[ordered.Length/2])/2;
        }
        Console.WriteLine(FormattableString.Invariant(
            $"academy_inprocess_read_timing sequential_count={sequential.Length} sequential_median_ms={Median(sequential):F3} sequential_max_ms={sequential.Max():F3} concurrent_count={concurrent.Count} concurrent_median_ms={Median(concurrent):F3} concurrent_max_ms={concurrent.Max():F3}"));
    }
}
