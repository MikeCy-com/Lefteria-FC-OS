using System.Text.Json;
using LefteriaFc.Application.FootVersWorld;
using LefteriaFc.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;

namespace LefteriaFc.Infrastructure.FootVersWorld;

public sealed partial class PostgresFootVersWorldStore
{
    public Task<TResult> MemberAsync<TResult>(MobileSession session, string clubId, string operation,
        Guid? peer, object? change, CancellationToken ct) => Read<TResult>(async () =>
    {
        var body = change is null ? null : JsonSerializer.Serialize(change, change.GetType(), Json);
        if (operation == "subscription-orders")
            return await db.Database.SqlQuery<string>($"""
                SELECT club.footvers_member_orders({session.DeviceSessionId}, {session.TrainingGeneration},
                    {session.IdentityId}, {session.NormalizedPhone}, {session.ExpiresAt}, {clubId},
                    CAST({body} AS jsonb))::text AS "Value"
                """).SingleAsync(ct);
        if (operation == "subscription-plans")
            return await db.Database.SqlQuery<string>($"""
                SELECT club.footvers_member_plans({session.DeviceSessionId}, {session.TrainingGeneration},
                    {session.IdentityId}, {session.NormalizedPhone}, {session.ExpiresAt}, {clubId},
                    CAST({body} AS jsonb))::text AS "Value"
                """).SingleAsync(ct);
        if (operation is "ad-wallet" or "ad-top-up" or "ad-top-up-cancel")
            return await db.Database.SqlQuery<string>($"""
                SELECT club.footvers_wallet({session.DeviceSessionId}, {session.TrainingGeneration},
                    {session.IdentityId}, {session.NormalizedPhone}, {session.ExpiresAt}, {clubId},
                    {operation}, CAST({body} AS jsonb))::text AS "Value"
                """).SingleAsync(ct);
        if (operation is "ad-report" or "ad-budget-preview" or "ad-change")
            return await db.Database.SqlQuery<string>($"""
                SELECT club.footvers_ad_manage({session.DeviceSessionId}, {session.TrainingGeneration},
                    {session.IdentityId}, {session.NormalizedPhone}, {session.ExpiresAt}, {clubId},
                    {operation}, CAST({body} AS jsonb))::text AS "Value"
                """).SingleAsync(ct);
        if (operation is "reach" or "ad-preferences" or "set-preferences")
            return await db.Database.SqlQuery<string>($"""
                SELECT club.footvers_ad_action({session.DeviceSessionId}, {session.TrainingGeneration},
                    {session.IdentityId}, {session.NormalizedPhone}, {session.ExpiresAt}, {clubId},
                    {operation}, CAST({body} AS jsonb))::text AS "Value"
                """).SingleAsync(ct);
        if (operation is not ("profile" or "pages"))
            return await db.Database.SqlQuery<string>($"""
                SELECT club.footvers_business_action({session.DeviceSessionId}, {session.TrainingGeneration},
                    {session.IdentityId}, {session.NormalizedPhone}, {session.ExpiresAt}, {clubId},
                    {operation}, CAST({body} AS jsonb))::text AS "Value"
                """).SingleAsync(ct);
        var safeDuringUpgrade = operation == "profile" || change is FootVersPageAction { Action: "unlist" or "unfollow" };
        return await db.Database.SqlQuery<string>($"""
            SELECT CASE WHEN {safeDuringUpgrade} OR pg_catalog.to_regprocedure(
              'club.footvers_business_action(uuid,bigint,uuid,text,timestamptz,text,text,jsonb)') IS NOT NULL
              THEN club.footvers_member_page({session.DeviceSessionId}, {session.TrainingGeneration},
                {session.IdentityId}, {session.NormalizedPhone}, {session.ExpiresAt}, {clubId},
                {operation}, CAST({peer} AS uuid), CAST({body} AS jsonb))::text ELSE 'null' END AS "Value"
            """).SingleAsync(ct);
    });

    public Task<TResult> OperatorAsync<TResult>(string digest, string clubId, FootVersStaffOperation operation, object? change,
        CancellationToken ct) => Read<TResult>(async () =>
    {
        await using var connection = await admin.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = operation switch
        {
            FootVersStaffOperation.Verification => "SELECT club.footvers_business_verification(@digest,@club,@change)::text",
            FootVersStaffOperation.Advertising => "SELECT club.footvers_advertising_admin(@digest,@club,@change)::text",
            FootVersStaffOperation.SubscriptionHistory when change is null =>
                "SELECT club.footvers_subscription_history(@digest,@club)::text",
            FootVersStaffOperation.SubscriptionPlans => "SELECT club.footvers_subscription_plans(@digest,@club,@change)::text",
            FootVersStaffOperation.Finance => "SELECT club.footvers_finance(@digest,@club,@change)::text",
            FootVersStaffOperation.Pages => "SELECT club.footvers_page_admin(@digest,@club,@change)::text",
            _ => throw new FootVersWorldException(FootVersFailure.Denied)
        };
        command.Parameters.AddWithValue("digest", digest);
        command.Parameters.AddWithValue("club", clubId);
        command.Parameters.Add("change", NpgsqlDbType.Jsonb).Value = change is null
            ? DBNull.Value : JsonSerializer.Serialize(change, change.GetType(), Json);
        return (string?)await command.ExecuteScalarAsync(ct) ??
            throw new FootVersWorldException(
                FootVersFailure.Unavailable);
    });
}
