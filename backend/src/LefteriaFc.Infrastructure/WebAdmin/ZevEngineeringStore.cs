using System.Text.Json;
using System.Text.Json.Serialization;
using LefteriaFc.Application.WebAdmin;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Infrastructure.WebAdmin;

public static class ZevEngineeringStore
{
    private static readonly JsonSerializerOptions Wire=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true
    };

    public static Task<ZevEngineeringHistory> ReadAsync(WebAdminConnections db,string digest,CancellationToken ct)=>
        ExecuteAsync<ZevEngineeringHistory>(db,digest,"SELECT zev.admin_read_engineering(@digest)::text",null,ZevEngineeringPolicy.Valid,ct);

    public static Task<ZevEngineeringIntake> ReserveAsync(WebAdminConnections db,string digest,Guid id,CancellationToken ct)=>
        ExecuteAsync<ZevEngineeringIntake>(db,digest,"SELECT zev.admin_reserve_engineering(@digest,@id)::text",
            cmd=>cmd.Parameters.AddWithValue("id",id),r=>r.Inspection.Id==id&&ZevEngineeringPolicy.Valid(r.Inspection)&&
                (!r.Claimed||r.Inspection.State=="reserved"),ct);

    public static Task<ZevEngineeringInspection> FinishAsync(WebAdminConnections db,string digest,Guid id,ZevEngineeringResult? result,CancellationToken ct)=>
        ExecuteAsync<ZevEngineeringInspection>(db,digest,"SELECT zev.admin_finish_engineering(@digest,@id,@main,@pulls)::text",cmd=>{
            cmd.Parameters.AddWithValue("id",id);
            cmd.Parameters.AddWithValue("main",NpgsqlDbType.Text,(object?)result?.MainSha??DBNull.Value);
            cmd.Parameters.AddWithValue("pulls",NpgsqlDbType.Jsonb,result is null?(object)DBNull.Value:JsonSerializer.Serialize(result.Pulls,Wire));
        },r=>r.Id==id&&ZevEngineeringPolicy.Valid(r)&&r.State!="reserved",ct);

    public static Task<ZevEngineeringCycle[]> ReadCyclesAsync(WebAdminConnections db,string digest,CancellationToken ct)=>
        ExecuteAsync<ZevEngineeringCycle[]>(db,digest,"SELECT zev.admin_read_cycles(@digest)::text",null,ZevEngineeringCyclePolicy.Valid,ct);

    public static Task<ZevEngineeringCycle> EnqueueCycleAsync(WebAdminConnections db,string digest,ZevCycleEnqueue input,CancellationToken ct)=>
        ExecuteAsync<ZevEngineeringCycle>(db,digest,"SELECT zev.admin_enqueue_cycle(@digest,@id,@inspection,@pull,@check,@idx,@priority)::text",cmd=>{
            cmd.Parameters.AddWithValue("id",input.RequestId);cmd.Parameters.AddWithValue("inspection",input.InspectionId);
            cmd.Parameters.AddWithValue("pull",input.PullNumber);cmd.Parameters.AddWithValue("check",input.CheckId);
            cmd.Parameters.AddWithValue("idx",input.LocationIndex);cmd.Parameters.AddWithValue("priority",input.Priority);
        },r=>ZevEngineeringCyclePolicy.Valid(r)&&r.Id==input.RequestId&&r.InspectionId==input.InspectionId&&
            r.PullNumber==input.PullNumber&&r.CheckId==input.CheckId&&r.LocationIndex==input.LocationIndex&&r.Priority==input.Priority,ct);

    public static Task<ZevCycleClaim> ClaimCycleAsync(WebAdminConnections db,string digest,ZevCycleDispatchCommand input,CancellationToken ct)=>
        ExecuteAsync<ZevCycleClaim>(db,digest,"SELECT zev.admin_claim_cycle(@digest,@dispatch,@id,@revision)::text",cmd=>{
            cmd.Parameters.AddWithValue("dispatch",input.RequestId);cmd.Parameters.AddWithValue("id",input.Id);
            cmd.Parameters.AddWithValue("revision",input.ExpectedRevision);
        },r=>ZevEngineeringCyclePolicy.Valid(r)&&r.Cycle?.Id==input.Id&&
            (!r.Claimed||r.Cycle?.Revision==input.ExpectedRevision+1),ct);

    public static Task<ZevEngineeringCycle> FinishCycleAsync(WebAdminConnections db,string digest,ZevEngineeringCycle reserved,
        Guid dispatch,string state,string? hash,CancellationToken ct)=>
        ExecuteAsync<ZevEngineeringCycle>(db,digest,"SELECT zev.admin_finish_cycle(@digest,@id,@revision,@dispatch,@state,@hash)::text",cmd=>{
            cmd.Parameters.AddWithValue("id",reserved.Id);cmd.Parameters.AddWithValue("revision",reserved.Revision);
            cmd.Parameters.AddWithValue("dispatch",dispatch);cmd.Parameters.AddWithValue("state",state);
            cmd.Parameters.AddWithValue("hash",NpgsqlDbType.Text,(object?)hash??DBNull.Value);
        },r=>ZevEngineeringCyclePolicy.Valid(r)&&r.Id==reserved.Id&&r.Revision>=reserved.Revision&&
            ZevEngineeringCyclePolicy.Target(r)==ZevEngineeringCyclePolicy.Target(reserved),ct);

    public static Task<ZevEngineeringCycle> FinishCycleWithBuildAsync(WebAdminConnections db,string digest,ZevEngineeringCycle reserved,
        Guid dispatch,ZevBuildEnvelope encrypted,CancellationToken ct)=>
        ExecuteAsync<ZevEngineeringCycle>(db,digest,"SELECT zev.admin_finish_cycle_with_build(@digest,@id,@revision,@dispatch,@hash,@envelope)::text",cmd=>{
            cmd.Parameters.AddWithValue("id",reserved.Id);cmd.Parameters.AddWithValue("revision",reserved.Revision);
            cmd.Parameters.AddWithValue("dispatch",dispatch);cmd.Parameters.AddWithValue("hash",encrypted.BundleSha256);
            cmd.Parameters.AddWithValue("envelope",NpgsqlDbType.Jsonb,JsonSerializer.Serialize(encrypted,Wire));
        },r=>ZevEngineeringCyclePolicy.Valid(r)&&r.Id==reserved.Id&&r.Revision>=reserved.Revision&&
            ZevEngineeringCyclePolicy.Target(r)==ZevEngineeringCyclePolicy.Target(reserved),ct);

    public static Task<ZevBuildDispatchStatus[]> ReadBuildDispatchesAsync(WebAdminConnections db,string digest,CancellationToken ct)=>
        ExecuteAsync<ZevBuildDispatchStatus[]>(db,digest,"SELECT zev.admin_read_build_dispatches(@digest)::text",null,ZevEngineeringBuildDispatchPolicy.Valid,ct);

    public static Task<ZevEngineeringCycle> ControlCycleAsync(WebAdminConnections db,string digest,ZevCycleControl input,CancellationToken ct)=>
        ExecuteAsync<ZevEngineeringCycle>(db,digest,"SELECT zev.admin_control_cycle(@digest,@id,@revision,@action)::text",cmd=>{
            cmd.Parameters.AddWithValue("id",input.Id);cmd.Parameters.AddWithValue("revision",input.ExpectedRevision);
            cmd.Parameters.AddWithValue("action",input.Action);
        },r=>ZevEngineeringCyclePolicy.Valid(r)&&r.Id==input.Id&&r.Revision==input.ExpectedRevision+1,ct);

    public static Task<ZevCycleBuildResult[]> ReadCycleBuildsAsync(WebAdminConnections db,string digest,CancellationToken ct)=>
        ExecuteAsync<ZevCycleBuildResult[]>(db,digest,"SELECT zev.admin_read_cycle_builds(@digest)::text",null,ZevEngineeringBuildPolicy.Valid,ct);

    public static Task<ZevCycleBuildResult> RecordCycleBuildAsync(WebAdminConnections db,string digest,ZevVerifiedBuild verified,CancellationToken ct)=>
        ExecuteAsync<ZevCycleBuildResult>(db,digest,"SELECT zev.admin_record_cycle_build(@digest,@payload,@signature,@signer,@attestation)::text",cmd=>{
            cmd.Parameters.AddWithValue("payload",verified.PayloadText);cmd.Parameters.AddWithValue("signature",verified.Signature);
            cmd.Parameters.AddWithValue("signer",verified.SignerSha256);cmd.Parameters.AddWithValue("attestation",verified.AttestationSha256);
        },r=>ZevEngineeringBuildPolicy.Valid(r)&&r.CycleId==verified.Payload.CycleId&&r.Revision==verified.Payload.Revision&&
            r.BundleSha256==verified.Payload.BundleSha256&&r.State==verified.Payload.State&&r.ExitCode==verified.Payload.ExitCode&&
            r.Profile==verified.Payload.Profile&&r.ImageId==verified.Payload.ImageId&&r.CandidateBlobSha==verified.Payload.CandidateBlobSha&&
            r.PatchSha256==verified.Payload.PatchSha256&&r.ReceiptSha256==verified.Payload.ReceiptSha256&&
            r.SignerSha256==verified.SignerSha256&&r.AttestationSha256==verified.AttestationSha256&&
            r.FinishedAt==verified.Payload.FinishedAt,ct);

    public static Task<ZevCyclePublicationResult[]> ReadCyclePublicationsAsync(WebAdminConnections db,string digest,CancellationToken ct)=>
        ExecuteAsync<ZevCyclePublicationResult[]>(db,digest,"SELECT zev.admin_read_cycle_publications(@digest)::text",null,ZevEngineeringPublicationPolicy.Valid,ct);

    public static Task<ZevCyclePublicationResult> RecordCyclePublicationAsync(WebAdminConnections db,string digest,
        ZevPublicationTarget target,ZevVerifiedPublication remote,CancellationToken ct)=>
        ExecuteAsync<ZevCyclePublicationResult>(db,digest,"SELECT zev.admin_record_cycle_publication(@digest,@id,@rev,@draft,@head,@base,@branch,@attestation)::text",cmd=>{
            cmd.Parameters.AddWithValue("id",target.Cycle.Id);cmd.Parameters.AddWithValue("rev",target.Cycle.Revision);
            cmd.Parameters.AddWithValue("draft",remote.DraftPullNumber);cmd.Parameters.AddWithValue("head",remote.DraftHeadSha);
            cmd.Parameters.AddWithValue("base",remote.BaseBranch);cmd.Parameters.AddWithValue("branch",remote.Branch);
            cmd.Parameters.AddWithValue("attestation",target.Build.AttestationSha256);
        },r=>ZevEngineeringPublicationPolicy.Matches(r,target,remote),ct);

    public static Task<ZevPublicationDispatchStatus[]> ReadPublicationDispatchesAsync(WebAdminConnections db,string digest,CancellationToken ct)=>
        ExecuteAsync<ZevPublicationDispatchStatus[]>(db,digest,"SELECT zev.admin_read_publication_dispatches(@digest)::text",null,ZevEngineeringPublicationDispatchPolicy.Valid,ct);

    public static Task<ZevPublicationDispatchStatus> ApprovePublicationDispatchAsync(WebAdminConnections db,string digest,
        ZevPublicationApprovalCommand input,string key,CancellationToken ct)=>
        ExecuteAsync<ZevPublicationDispatchStatus>(db,digest,"SELECT zev.admin_approve_publication_dispatch(@digest,@id,@rev,@attestation,@key)::text",cmd=>{
            cmd.Parameters.AddWithValue("id",input.CycleId);cmd.Parameters.AddWithValue("rev",input.Revision);
            cmd.Parameters.AddWithValue("attestation",input.AttestationSha256);cmd.Parameters.AddWithValue("key",key);
        },r=>ZevEngineeringPublicationDispatchPolicy.Valid(r)&&r.CycleId==input.CycleId&&r.Revision==input.Revision&&
            r.State=="approved"&&r.KeySha256==key&&r.ApprovedAttestationSha256==input.AttestationSha256,ct);

    public static Task<ZevFollowupClaim> ClaimFollowupAsync(WebAdminConnections db,string digest,ZevFollowupCommand input,CancellationToken ct)=>
        ExecuteAsync<ZevFollowupClaim>(db,digest,"SELECT zev.admin_claim_followup(@digest,@request,@id,@rev,@head,@check)::text",cmd=>{
            cmd.Parameters.AddWithValue("request",input.RequestId);cmd.Parameters.AddWithValue("id",input.CycleId);
            cmd.Parameters.AddWithValue("rev",input.Revision);cmd.Parameters.AddWithValue("head",input.HeadSha);
            cmd.Parameters.AddWithValue("check",input.CheckId);
        },r=>ZevEngineeringFollowupPolicy.Valid(r,input),ct);

    public static Task<ZevFollowupStatus> FinishFollowupAsync(WebAdminConnections db,string digest,ZevFollowupCommand input,
        string state,string? hash,CancellationToken ct)=>
        ExecuteAsync<ZevFollowupStatus>(db,digest,"SELECT zev.admin_finish_followup(@digest,@request,@id,@rev,@state,@hash)::text",cmd=>{
            cmd.Parameters.AddWithValue("request",input.RequestId);cmd.Parameters.AddWithValue("id",input.CycleId);
            cmd.Parameters.AddWithValue("rev",input.Revision);cmd.Parameters.AddWithValue("state",state);
            cmd.Parameters.AddWithValue("hash",NpgsqlDbType.Text,(object?)hash??DBNull.Value);
        },r=>ZevEngineeringFollowupPolicy.Matches(r,input)&&r.State!="reserved",ct);

    public static Task<ZevFollowupStatus> FinishFollowupWithBuildAsync(WebAdminConnections db,string digest,ZevFollowupCommand input,
        ZevBuildEnvelope encrypted,CancellationToken ct)=>
        ExecuteAsync<ZevFollowupStatus>(db,digest,"SELECT zev.admin_finish_followup_with_build(@digest,@request,@id,@rev,@hash,@envelope)::text",cmd=>{
            cmd.Parameters.AddWithValue("request",input.RequestId);cmd.Parameters.AddWithValue("id",input.CycleId);
            cmd.Parameters.AddWithValue("rev",input.Revision);cmd.Parameters.AddWithValue("hash",encrypted.BundleSha256);
            cmd.Parameters.AddWithValue("envelope",NpgsqlDbType.Jsonb,JsonSerializer.Serialize(encrypted,Wire));
        },r=>ZevEngineeringFollowupPolicy.Matches(r,input)&&r.State!="reserved"&&
            (r.State!="proposal"||r.BundleSha256==encrypted.BundleSha256&&r.Retest is not null),ct);

    private static async Task<T> ExecuteAsync<T>(WebAdminConnections db,string digest,string sql,
        Action<NpgsqlCommand>? bind,Func<T,bool> valid,CancellationToken ct) where T:class
    {
        try
        {
            await using var connection=await db.OpenAsync(ct);
            await using var tx=await connection.BeginTransactionAsync(ct);
            await using var command=new NpgsqlCommand(sql,connection,tx);
            command.Parameters.AddWithValue("digest",digest);bind?.Invoke(command);
            var raw=await command.ExecuteScalarAsync(ct) as string;
            var result=raw is null?null:JsonSerializer.Deserialize<T>(raw,Wire);
            if(result is null||!valid(result))throw new InvalidOperationException();
            await tx.CommitAsync(ct);
            return result;
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
        catch(WebAdminException){throw;}
        catch(PostgresException error) when(error.SqlState=="42501")
        {throw new WebAdminException(403,"zev_denied","ZEV access is required.");}
        catch(PostgresException error) when(error.SqlState is "22023" or "23514" or "22007" or "22008")
        {throw new WebAdminException(422,"zev_invalid","Check the ZEV engineering request.");}
        catch(PostgresException error) when(error.SqlState is "40001" or "23505" or "55000")
        {throw new WebAdminException(409,"zev_conflict","ZEV engineering request conflicts with its state or usage limit.");}
        catch(Exception)
        {throw new WebAdminException(503,"zev_unavailable","The ZEV engineering store is unavailable.");}
    }
}
