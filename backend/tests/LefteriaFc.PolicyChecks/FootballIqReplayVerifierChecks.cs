using LefteriaFc.Application.TrainingHub;
using LefteriaFc.Domain.TrainingHub;

namespace LefteriaFc.PolicyChecks;

internal static class FootballIqReplayVerifierChecks
{
    private const string Definition="""
      {"rule_version":1,"width":2400,"height":1600,"tick_limit":40,"move_speed":50,
       "pressure_speed":10,"ball_speed":400,"contact_radius":40,"initial_carrier":1,
       "actors":[{"id":1,"attacker":true,"start":{"x":300,"y":800}},
       {"id":2,"attacker":true,"start":{"x":1500,"y":800}},
       {"id":3,"attacker":true,"start":{"x":300,"y":1400}},
       {"id":4,"attacker":false,"start":{"x":900,"y":800}}]}
      """;
    private const string Intercept="""
      [{"tick":1,"action":"pass","x":0,"y":0,"target":2},
       {"tick":2,"action":"wait","x":0,"y":0,"target":0}]
      """;
    public static void Run()
    {
        var issued=DateTimeOffset.Parse("2026-12-03T08:00:00Z");
        var authority=new PassingRunAuthority(Guid.NewGuid(),Guid.NewGuid(),new string('a',64),
            Definition,issued,issued.AddMinutes(15));
        var now=issued.AddSeconds(1);
        var verified=PassingReplayVerifier.Verify(authority,Intercept,now);
        Require(verified.Ticks==2&&verified.Opportunities==1&&verified.Intercepted==1&&verified.Received==0&&
            verified.DecisionPoints==0&&verified.ExecutionPoints==0&&verified.Replay.Finished,
            "server derives interception and score");
        Require(verified.Replay.Evidence.Single().OtherClearTargets.SequenceEqual([3]),"verified alternative");
        var reordered="""
          [{"target":2,"action":"pass","x":0,"tick":1,"y":0},{"y":0,"x":0,"target":0,"tick":2,"action":"wait"}]
          """;
        Require(PassingReplayVerifier.Verify(authority,reordered,now).CommandDigest==verified.CommandDigest,
            "canonical retry digest");
        Require(PassingReplayVerifier.Verify(authority with {RunId=Guid.NewGuid()},Intercept,now).CommandDigest!=verified.CommandDigest,
            "digest binds run");
        Require(PassingReplayVerifier.Verify(authority with {ScenarioFingerprint=new string('b',64)},Intercept,now).CommandDigest!=verified.CommandDigest,
            "digest binds source fingerprint");
        var waiting="["+string.Join(",",Enumerable.Range(1,40).Select(i=>
            "{\"tick\":"+i+",\"action\":\"wait\",\"x\":0,\"y\":0,\"target\":0}"))+"]";
        var idle=PassingReplayVerifier.Verify(authority,waiting,issued.AddSeconds(5));
        Require(idle.Opportunities==0&&idle.DecisionPoints==0&&idle.ExecutionPoints==0,"no invented opportunities");
        Reject(()=>PassingReplayVerifier.Verify(authority,Intercept,issued.AddMilliseconds(199)));
        Reject(()=>PassingReplayVerifier.Verify(authority,Intercept,authority.ExpiresAt));
        Reject(()=>PassingReplayVerifier.Verify(authority with {ExpiresAt=issued.AddMinutes(16)},Intercept,now));
        Reject(()=>PassingReplayVerifier.Verify(authority with {RunId=Guid.Empty},Intercept,now));
        Reject(()=>PassingReplayVerifier.Verify(authority with {ScenarioFingerprint="wrong"},Intercept,now));
        Reject(()=>PassingReplayVerifier.Verify(authority,"[]",now));
        Reject(()=>PassingReplayVerifier.Verify(authority,"{}",now));
        Reject(()=>PassingReplayVerifier.Verify(authority,"null",now));
        Reject(()=>PassingReplayVerifier.Verify(authority,"["+Intercept.Trim()[1..].Split("},")[0]+"}]",now));
        Reject(()=>PassingReplayVerifier.Verify(authority,Intercept.Replace("\"tick\":2","\"tick\":3"),now));
        Reject(()=>PassingReplayVerifier.Verify(authority,Intercept.Replace("\"tick\":1","\"tick\":1,\"tick\":1"),now));
        Reject(()=>PassingReplayVerifier.Verify(authority,Intercept.Replace("\"tick\":1","\"tick\":1,\"score\":100"),now));
        Reject(()=>PassingReplayVerifier.Verify(authority,Intercept.Replace("\"tick\":1","\"tick\":1.0"),now));
        Reject(()=>PassingReplayVerifier.Verify(authority,Intercept.Replace("\"action\":\"pass\"","\"action\":1"),now));
        Reject(()=>PassingReplayVerifier.Verify(authority,Intercept.Replace("\"target\":2","\"target\":4"),now));
        Reject(()=>PassingReplayVerifier.Verify(authority,new string(' ',PassingReplayVerifier.MaxCommandBytes+1),now));
        Reject(()=>PassingReplayVerifier.DecodeDefinition(Definition.Replace("\"initial_carrier\":1","\"initial_carrier\":4")));
        Reject(()=>PassingReplayVerifier.DecodeDefinition(Definition.Replace("\"x\":900","\"x\":300")));
        Reject(()=>PassingReplayVerifier.DecodeDefinition(Definition.Replace("\"width\":2400","\"width\":2400,\"script\":\"x\"")));
        Reject(()=>PassingReplayVerifier.DecodeDefinition(Definition.Replace("\"width\":2400","\"width\":2400,\"width\":2400")));
    }
    private static void Require(bool condition,string message)
    {
        if(!condition)throw new InvalidOperationException(message);
    }
    private static void Reject(Action action)
    {
        try{action();}catch(ArgumentException){return;}
        throw new InvalidOperationException("Invalid replay was accepted.");
    }
}
