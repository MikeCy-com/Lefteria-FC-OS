using LefteriaFc.Application.TrainingHub;
using LefteriaFc.Domain.Identity;

namespace LefteriaFc.PolicyChecks;

internal static class FootballIqSubmissionChecks
{
    private const string Definition = """
      {"rule_version":1,"width":2400,"height":1600,"tick_limit":40,"move_speed":50,
       "pressure_speed":10,"ball_speed":400,"contact_radius":40,"initial_carrier":1,
       "actors":[{"id":1,"attacker":true,"start":{"x":300,"y":800}},
       {"id":2,"attacker":true,"start":{"x":1500,"y":800}},
       {"id":3,"attacker":true,"start":{"x":300,"y":1400}},
       {"id":4,"attacker":false,"start":{"x":900,"y":800}}]}
      """;
    private const string Commands = """
      [{"tick":1,"action":"pass","x":0,"y":0,"target":2},
       {"tick":2,"action":"wait","x":0,"y":0,"target":0}]
      """;
    public static void Run() => CheckAsync().GetAwaiter().GetResult();

    private static async Task CheckAsync()
    {
        var issued = DateTimeOffset.Parse("2026-12-03T08:00:00Z");
        var now = issued.AddSeconds(1);
        var target = new PassingSubmissionTarget(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var actor = new MobileSession(Guid.NewGuid(), Guid.NewGuid(), "35799500451",
            MobileRole.Player, issued.AddHours(1)) { TrainingGeneration = 3 };
        var authority = new PassingRunAuthority(target.RunId, Guid.NewGuid(), new string('a',64),
            Definition, issued, issued.AddMinutes(15));
        var store = new Store(authority, now);
        var service = new PassingResultSubmission(store, new FixedClock(now));
        var result = await service.SubmitAsync(actor, target, Commands, default);
        Require(store.Reads == 1 && store.Writes == 1 && store.Actor == actor && store.Target == target);
        Require(result.Receipt.Intercepted == 1 && result.Receipt.Ticks == 2 &&
            result.Verified.CommandDigest.Length == 64);
        await Reject<ArgumentException>(() => service.SubmitAsync(actor, target, "[]", default));
        await Reject<UnauthorizedAccessException>(() => service.SubmitAsync(actor with {TrainingGeneration=0}, target, Commands, default));
        await Reject<UnauthorizedAccessException>(() => service.SubmitAsync(actor with {ExpiresAt=now}, target, Commands, default));
        await Reject<UnauthorizedAccessException>(() => service.SubmitAsync(actor, target with {RunId=Guid.NewGuid()}, Commands, default));
        Require(store.Writes == 1);
        store.DenyWrite = true;
        await Reject<UnauthorizedAccessException>(() => service.SubmitAsync(actor, target, Commands, default));
        store.DenyWrite = false;
        store.Mismatch = true;
        await Reject<InvalidOperationException>(() => service.SubmitAsync(actor, target, Commands, default));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Reject<OperationCanceledException>(() => service.SubmitAsync(actor, target, Commands, cancelled.Token));
        Require(store.Writes == 3);
    }

    private static void Require(bool ok)
    { if(!ok) throw new InvalidOperationException("Football IQ submission boundary failed."); }
    private static async Task Reject<T>(Func<Task> action) where T:Exception
    {
        try { await action(); } catch(T) { return; }
        throw new InvalidOperationException("Invalid submission was accepted.");
    }
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    { public override DateTimeOffset GetUtcNow() => now; }
    private sealed class Store(PassingRunAuthority authority, DateTimeOffset now) : IPassingResultStore
    {
        public int Reads {get;private set;}
        public int Writes {get;private set;}
        public MobileSession? Actor {get;private set;}
        public PassingSubmissionTarget? Target {get;private set;}
        public bool DenyWrite {get;set;}
        public bool Mismatch {get;set;}
        public Task<PassingRunAuthority> ReadAuthorityAsync(MobileSession actor, PassingSubmissionTarget target, CancellationToken ct)
        { Reads++; return Task.FromResult(authority); }
        public Task<PassingSubmissionReceipt> RecordAsync(MobileSession actor, PassingSubmissionTarget target,
            VerifiedPassingReplay v, CancellationToken ct)
        {
            Writes++; Actor=actor; Target=target;
            if(DenyWrite) throw new UnauthorizedAccessException();
            return Task.FromResult(new PassingSubmissionReceipt(v.RunId,v.RuleVersion,v.Ticks,v.Opportunities,
                v.Received,v.Intercepted,v.DecisionPoints+(Mismatch?1:0),v.ExecutionPoints,now));
        }
    }
}
