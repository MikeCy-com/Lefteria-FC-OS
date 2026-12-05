using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using LefteriaFc.Api.Messaging;
using LefteriaFc.Api.Identity;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace LefteriaFc.Api.Hub;

public sealed class MobilePassingMaterialStore(LefteriaDbContext database,IConfiguration configuration)
{
    public async Task<JsonElement> ExecuteAsync(MobileSession actor,CancellationToken ct,bool availabilityOnly=false)
    {
        MobilePassingGameStore.Authorize(actor,configuration);
        if(configuration["TrainingHub:PassingRecommendationEnabled"]!="true"||configuration["TrainingHub:PassingMaterialEnabled"]!="true")throw MobilePassingGameStore.Unavailable();
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command=new NpgsqlCommand(
                    "SELECT hub.mobile_training_passing_material(@sid,@generation,@identity,@phone,@role,@expires)::text",
                    (NpgsqlConnection)database.Database.GetDbConnection()){CommandTimeout=10};
                command.Parameters.Add("sid",NpgsqlDbType.Uuid).Value=actor.DeviceSessionId;
                command.Parameters.Add("generation",NpgsqlDbType.Bigint).Value=actor.TrainingGeneration;
                command.Parameters.Add("identity",NpgsqlDbType.Uuid).Value=actor.IdentityId;
                command.Parameters.Add("phone",NpgsqlDbType.Text).Value=actor.NormalizedPhone;
                command.Parameters.Add("role",NpgsqlDbType.Text).Value=actor.Role==MobileRole.Player?"player":"fan";
                command.Parameters.Add("expires",NpgsqlDbType.TimestampTz).Value=actor.ExpiresAt.ToUniversalTime();
                var raw=await command.ExecuteScalarAsync(ct) as string;
                if(string.IsNullOrEmpty(raw)||raw.Length>40000)throw MobilePassingGameStore.Unavailable();
                using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=3});
                if(!ValidProjection(doc.RootElement))throw MobilePassingGameStore.Unavailable();
                if(availabilityOnly)
                    return JsonSerializer.SerializeToElement(doc.RootElement.EnumerateObject()
                        .Where(p=>p.Name!="body").ToDictionary(p=>p.Name,p=>p.Value.Clone()));
                return doc.RootElement.Clone();
            }
            finally{await database.Database.CloseConnectionAsync();}
        }
        catch(PostgresException e)when(e.SqlState=="42501"){throw MobilePassingGameStore.Denied();}
        catch(NpgsqlException){throw MobilePassingGameStore.Unavailable();}
        catch(JsonException){throw MobilePassingGameStore.Unavailable();}
        catch(InvalidOperationException){throw MobilePassingGameStore.Unavailable();}
    }

    public sealed record Acknowledgment(Guid AssignmentId,Guid UnitVersionId,Guid RevisionId);

    internal static async Task<Acknowledgment> ReadAcknowledgmentAsync(HttpRequest request,CancellationToken ct)
    {
        const int limit=256;
        if(request.QueryString.HasValue||!request.HasJsonContentType()||request.ContentLength is >limit)
            throw MobilePassingGameStore.Invalid();
        var buffer=new byte[limit+1];var total=0;
        while(total<buffer.Length)
        {
            var n=await request.Body.ReadAsync(buffer.AsMemory(total),ct);
            if(n==0)break;
            total+=n;
        }
        if(total==0||total>limit)throw MobilePassingGameStore.Invalid();
        try
        {
            using var doc=JsonDocument.Parse(buffer.AsMemory(0,total),new JsonDocumentOptions{MaxDepth=2});
            var e=doc.RootElement;
            if(e.ValueKind!=JsonValueKind.Object||e.EnumerateObject().Count()!=3||
               !e.TryGetProperty("assignment_id",out var a)||!MobilePassingGameStore.Id(a,out var assignment)||
               !e.TryGetProperty("unit_version_id",out var u)||!MobilePassingGameStore.Id(u,out var unit)||
               !e.TryGetProperty("revision_id",out var v)||!MobilePassingGameStore.Id(v,out var revision))
                throw MobilePassingGameStore.Invalid();
            return new Acknowledgment(assignment,unit,revision);
        }
        catch(JsonException){throw MobilePassingGameStore.Invalid();}
    }

    public async Task<JsonElement> AcknowledgeAsync(MobileSession actor,Acknowledgment? target,CancellationToken ct)
    {
        MobilePassingGameStore.Authorize(actor,configuration);
        if(configuration["TrainingHub:PassingRecommendationEnabled"]!="true"||configuration["TrainingHub:PassingMaterialEnabled"]!="true")
            throw MobilePassingGameStore.Unavailable();
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command=new NpgsqlCommand(
                    "SELECT hub.mobile_training_passing_material_acknowledgment(@sid,@generation,@identity,@phone,@role,@expires,@operation,@assignment,@unit,@revision)::text",
                    (NpgsqlConnection)database.Database.GetDbConnection()){CommandTimeout=10};
                command.Parameters.Add("sid",NpgsqlDbType.Uuid).Value=actor.DeviceSessionId;
                command.Parameters.Add("generation",NpgsqlDbType.Bigint).Value=actor.TrainingGeneration;
                command.Parameters.Add("identity",NpgsqlDbType.Uuid).Value=actor.IdentityId;
                command.Parameters.Add("phone",NpgsqlDbType.Text).Value=actor.NormalizedPhone;
                command.Parameters.Add("role",NpgsqlDbType.Text).Value=actor.Role==MobileRole.Player?"player":"fan";
                command.Parameters.Add("expires",NpgsqlDbType.TimestampTz).Value=actor.ExpiresAt.ToUniversalTime();
                command.Parameters.Add("operation",NpgsqlDbType.Text).Value=target is null?"read":"acknowledge";
                command.Parameters.Add("assignment",NpgsqlDbType.Uuid).Value=(object?)target?.AssignmentId??DBNull.Value;
                command.Parameters.Add("unit",NpgsqlDbType.Uuid).Value=(object?)target?.UnitVersionId??DBNull.Value;
                command.Parameters.Add("revision",NpgsqlDbType.Uuid).Value=(object?)target?.RevisionId??DBNull.Value;
                var raw=await command.ExecuteScalarAsync(ct) as string;
                if(string.IsNullOrEmpty(raw)||raw.Length>512)throw MobilePassingGameStore.Unavailable();
                using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=2});
                if(!ValidAcknowledgment(doc.RootElement,target))throw MobilePassingGameStore.Unavailable();
                return doc.RootElement.Clone();
            }
            finally{await database.Database.CloseConnectionAsync();}
        }
        catch(PostgresException e)when(e.SqlState=="42501"){throw MobilePassingGameStore.Denied();}
        catch(PostgresException e)when(e.SqlState=="22023"){throw MobilePassingGameStore.Invalid();}
        catch(NpgsqlException){throw MobilePassingGameStore.Unavailable();}
        catch(JsonException){throw MobilePassingGameStore.Unavailable();}
        catch(InvalidOperationException){throw MobilePassingGameStore.Unavailable();}
    }

    internal static bool ValidAcknowledgment(JsonElement e,Acknowledgment? target)
    {
        if(e.ValueKind!=JsonValueKind.Object||!e.TryGetProperty("status",out var status)||status.ValueKind!=JsonValueKind.String)return false;
        if(status.GetString()=="no_material")return target is null&&e.EnumerateObject().Count()==1;
        return status.GetString()=="available"&&e.EnumerateObject().Count()==5&&
            e.TryGetProperty("assignment_id",out var a)&&MobilePassingGameStore.Id(a,out var assignment)&&
            e.TryGetProperty("unit_version_id",out var u)&&MobilePassingGameStore.Id(u,out var unit)&&
            e.TryGetProperty("revision_id",out var v)&&MobilePassingGameStore.Id(v,out var revision)&&
            e.TryGetProperty("acknowledged",out var ack)&&(ack.ValueKind is JsonValueKind.True or JsonValueKind.False)&&
            (target is null||(ack.GetBoolean()&&target.AssignmentId==assignment&&target.UnitVersionId==unit&&target.RevisionId==revision));
    }

    public sealed record PushPreference(string Hash,bool? Enabled);
    internal static async Task<PushPreference> ReadPushPreferenceAsync(HttpRequest request,CancellationToken ct)
    {
        const int limit=160;
        if(request.QueryString.HasValue||!request.HasJsonContentType()||request.ContentLength is >limit)
            throw MobilePassingGameStore.Invalid();
        var buffer=new byte[limit+1];var total=0;
        while(total<buffer.Length)
        {
            var n=await request.Body.ReadAsync(buffer.AsMemory(total),ct);
            if(n==0)break;
            total+=n;
        }
        if(total==0||total>limit)throw MobilePassingGameStore.Invalid();
        try
        {
            using var doc=JsonDocument.Parse(buffer.AsMemory(0,total),new JsonDocumentOptions{MaxDepth=2});
            var e=doc.RootElement;
            if(e.ValueKind!=JsonValueKind.Object||e.EnumerateObject().Count()!=2||
               !e.TryGetProperty("endpoint_hash",out var hash)||hash.ValueKind!=JsonValueKind.String||
               hash.GetString() is not {Length:64} value||!value.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f')||
               !e.TryGetProperty("enabled",out var enabled)||enabled.ValueKind is not (JsonValueKind.Null or JsonValueKind.True or JsonValueKind.False))
                throw MobilePassingGameStore.Invalid();
            return new PushPreference(value,enabled.ValueKind==JsonValueKind.Null?null:enabled.GetBoolean());
        }
        catch(JsonException){throw MobilePassingGameStore.Invalid();}
    }

    public async Task<JsonElement> PushPreferenceAsync(MobileSession actor,PushPreference request,CancellationToken ct)
    {
        // Existing generic subscription registration is member-only. Do not
        // widen it to fans or inherit announcement consent.
        if(actor.Role!=MobileRole.Player||actor.TrainingGeneration<=0)throw MobilePassingGameStore.Denied();
        if(request.Enabled!=false)
        {
            MobilePassingGameStore.Authorize(actor,configuration);
            if(configuration["TrainingHub:MaterialPushPreferenceEnabled"]!="true"||
               configuration["TrainingHub:PassingMaterialEnabled"]!="true"||
               configuration["TrainingHub:PassingRecommendationEnabled"]!="true")throw MobilePassingGameStore.Unavailable();
        }
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command=new NpgsqlCommand(
                    "SELECT hub.mobile_training_material_push_preference(@sid,@generation,@identity,@phone,@role,@expires,@hash,@enabled)::text",
                    (NpgsqlConnection)database.Database.GetDbConnection()){CommandTimeout=10};
                command.Parameters.Add("sid",NpgsqlDbType.Uuid).Value=actor.DeviceSessionId;
                command.Parameters.Add("generation",NpgsqlDbType.Bigint).Value=actor.TrainingGeneration;
                command.Parameters.Add("identity",NpgsqlDbType.Uuid).Value=actor.IdentityId;
                command.Parameters.Add("phone",NpgsqlDbType.Text).Value=actor.NormalizedPhone;
                command.Parameters.Add("role",NpgsqlDbType.Text).Value="player";
                command.Parameters.Add("expires",NpgsqlDbType.TimestampTz).Value=actor.ExpiresAt.ToUniversalTime();
                command.Parameters.Add("hash",NpgsqlDbType.Text).Value=request.Hash;
                command.Parameters.Add("enabled",NpgsqlDbType.Boolean).Value=(object?)request.Enabled??DBNull.Value;
                var raw=await command.ExecuteScalarAsync(ct) as string;
                if(string.IsNullOrEmpty(raw)||raw.Length>128)throw MobilePassingGameStore.Unavailable();
                using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=2});
                var result=doc.RootElement;
                if(result.ValueKind!=JsonValueKind.Object||result.EnumerateObject().Count()!=1||
                   !result.TryGetProperty("enabled",out var enabled)||enabled.ValueKind is not (JsonValueKind.True or JsonValueKind.False)||
                   (request.Enabled.HasValue&&enabled.GetBoolean()!=request.Enabled.Value))
                    throw MobilePassingGameStore.Unavailable();
                return result.Clone();
            }
            finally{await database.Database.CloseConnectionAsync();}
        }
        catch(PostgresException e)when(e.SqlState=="42501"){throw MobilePassingGameStore.Denied();}
        catch(PostgresException e)when(e.SqlState=="22023"){throw MobilePassingGameStore.Invalid();}
        catch(NpgsqlException){throw MobilePassingGameStore.Unavailable();}
        catch(JsonException){throw MobilePassingGameStore.Unavailable();}
        catch(InvalidOperationException){throw MobilePassingGameStore.Unavailable();}
    }

    public sealed record PushQuietHours(string Hash,string Operation,string? TimezoneName,int? StartMinute,int? EndMinute);

    internal static void AuthorizeQuietHoursActor(MobileSession actor)
    {
        if(actor.Role!=MobileRole.Player||actor.TrainingGeneration<=0)throw MobilePassingGameStore.Denied();
    }

    private static bool ValidQuietTimezone(string zone)
    {
        if(zone=="UTC")return true;
        if(zone.Length is <3 or >128||zone[0] is not (>= 'A' and <= 'Z' or >= 'a' and <= 'z')||
           zone.StartsWith("posix/",StringComparison.Ordinal)||zone.StartsWith("right/",StringComparison.Ordinal))return false;
        var segments=zone.Split('/');
        return segments.Length>1&&segments.All(part=>part.Length>0&&
            part.All(c=>c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '+' or '-'));
    }

    private static bool QuietMinute(JsonElement e,out int minute)
    {
        minute=0;
        return e.ValueKind==JsonValueKind.Number&&e.TryGetInt32(out minute)&&minute is >=0 and <=1439;
    }

    internal static async Task<PushQuietHours> ReadPushQuietHoursAsync(HttpRequest request,CancellationToken ct)
    {
        const int limit=384;
        if(request.QueryString.HasValue||!request.HasJsonContentType()||request.ContentLength is >limit)
            throw MobilePassingGameStore.Invalid();
        var buffer=new byte[limit+1];var total=0;
        while(total<buffer.Length)
        {
            var n=await request.Body.ReadAsync(buffer.AsMemory(total),ct);
            if(n==0)break;
            total+=n;
        }
        if(total==0||total>limit)throw MobilePassingGameStore.Invalid();
        try
        {
            using var doc=JsonDocument.Parse(buffer.AsMemory(0,total),new JsonDocumentOptions{MaxDepth=2});
            var e=doc.RootElement;
            if(e.ValueKind!=JsonValueKind.Object||
               !e.TryGetProperty("hash",out var hash)||hash.ValueKind!=JsonValueKind.String||
               hash.GetString() is not {Length:64} value||!value.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f')||
               !e.TryGetProperty("operation",out var operation)||operation.ValueKind!=JsonValueKind.String)
                throw MobilePassingGameStore.Invalid();
            var op=operation.GetString();
            if((op is "read" or "clear")&&e.EnumerateObject().Count()==2)
                return new PushQuietHours(value,op,null,null,null);
            // Requiring every field plus the exact count rules out unknown and duplicate keys,
            // including duplicates whose names are written with JSON escapes.
            if(op!="set"||e.EnumerateObject().Count()!=5||
               !e.TryGetProperty("timezone_name",out var timezone)||timezone.ValueKind!=JsonValueKind.String||
               timezone.GetString() is not {} zone||!ValidQuietTimezone(zone)||
               !e.TryGetProperty("quiet_start_minute",out var start)||!QuietMinute(start,out var startMinute)||
               !e.TryGetProperty("quiet_end_minute",out var end)||!QuietMinute(end,out var endMinute)||startMinute==endMinute)
                throw MobilePassingGameStore.Invalid();
            return new PushQuietHours(value,op,zone,startMinute,endMinute);
        }
        catch(JsonException){throw MobilePassingGameStore.Invalid();}
        catch(InvalidOperationException){throw MobilePassingGameStore.Invalid();}
    }

    private static bool ValidPushQuietHours(JsonElement e,PushQuietHours request)
    {
        if(e.ValueKind!=JsonValueKind.Object||!e.TryGetProperty("configured",out var configured))return false;
        if(configured.ValueKind==JsonValueKind.False)
            return request.Operation!="set"&&e.EnumerateObject().Count()==1;
        return request.Operation!="clear"&&configured.ValueKind==JsonValueKind.True&&e.EnumerateObject().Count()==4&&
            e.TryGetProperty("timezone_name",out var timezone)&&timezone.ValueKind==JsonValueKind.String&&
            timezone.GetString() is {} zone&&ValidQuietTimezone(zone)&&
            e.TryGetProperty("quiet_start_minute",out var start)&&QuietMinute(start,out var startMinute)&&
            e.TryGetProperty("quiet_end_minute",out var end)&&QuietMinute(end,out var endMinute)&&startMinute!=endMinute&&
            (request.Operation!="set"||(zone==request.TimezoneName&&startMinute==request.StartMinute&&endMinute==request.EndMinute));
    }

    public async Task<JsonElement> PushQuietHoursAsync(MobileSession actor,PushQuietHours request,CancellationToken ct)
    {
        AuthorizeQuietHoursActor(actor);
        // Keep removal possible when any rollout flag is off; the database rechecks
        // the tracked session and the exact device binding for every operation.
        if(request.Operation!="clear")
        {
            MobilePassingGameStore.Authorize(actor,configuration);
            if(configuration["TrainingHub:MaterialPushQuietHoursEnabled"]!="true"||
               configuration["TrainingHub:MaterialPushPreferenceEnabled"]!="true"||
               configuration["TrainingHub:PassingMaterialEnabled"]!="true"||
               configuration["TrainingHub:PassingRecommendationEnabled"]!="true")throw MobilePassingGameStore.Unavailable();
        }
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command=new NpgsqlCommand(
                    "SELECT hub.mobile_training_material_push_quiet_preference(@sid,@generation,@identity,@phone,@role,@expires,@hash,@operation,@timezone,@start_minute,@end_minute)::text",
                    (NpgsqlConnection)database.Database.GetDbConnection()){CommandTimeout=10};
                command.Parameters.Add("sid",NpgsqlDbType.Uuid).Value=actor.DeviceSessionId;
                command.Parameters.Add("generation",NpgsqlDbType.Bigint).Value=actor.TrainingGeneration;
                command.Parameters.Add("identity",NpgsqlDbType.Uuid).Value=actor.IdentityId;
                command.Parameters.Add("phone",NpgsqlDbType.Text).Value=actor.NormalizedPhone;
                command.Parameters.Add("role",NpgsqlDbType.Text).Value="player";
                command.Parameters.Add("expires",NpgsqlDbType.TimestampTz).Value=actor.ExpiresAt.ToUniversalTime();
                command.Parameters.Add("hash",NpgsqlDbType.Text).Value=request.Hash;
                command.Parameters.Add("operation",NpgsqlDbType.Text).Value=request.Operation;
                command.Parameters.Add("timezone",NpgsqlDbType.Text).Value=(object?)request.TimezoneName??DBNull.Value;
                command.Parameters.Add("start_minute",NpgsqlDbType.Integer).Value=(object?)request.StartMinute??DBNull.Value;
                command.Parameters.Add("end_minute",NpgsqlDbType.Integer).Value=(object?)request.EndMinute??DBNull.Value;
                var raw=await command.ExecuteScalarAsync(ct) as string;
                if(string.IsNullOrEmpty(raw)||raw.Length>384)throw MobilePassingGameStore.Unavailable();
                using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=2});
                if(!ValidPushQuietHours(doc.RootElement,request))throw MobilePassingGameStore.Unavailable();
                return doc.RootElement.Clone();
            }
            finally{await database.Database.CloseConnectionAsync();}
        }
        catch(PostgresException e)when(e.SqlState=="42501"){throw MobilePassingGameStore.Denied();}
        catch(PostgresException e)when(e.SqlState=="22023"){throw MobilePassingGameStore.Invalid();}
        catch(NpgsqlException){throw MobilePassingGameStore.Unavailable();}
        catch(JsonException){throw MobilePassingGameStore.Unavailable();}
        catch(InvalidOperationException){throw MobilePassingGameStore.Unavailable();}
    }

    internal static void AuthorizeFanQuietHoursActor(MobileSession actor)
    {
        if(actor.Role!=MobileRole.Fan||actor.TrainingGeneration<=0)throw MobilePassingGameStore.Denied();
    }

    public async Task<JsonElement> FanPushQuietHoursAsync(MobileSession actor,PushQuietHours request,CancellationToken ct)
    {
        AuthorizeFanQuietHoursActor(actor);
        // Keep removal possible when any rollout flag is off; the database rechecks
        // the tracked Fan session and dedicated device binding for every operation.
        if(request.Operation!="clear")
        {
            MobilePassingGameStore.Authorize(actor,configuration);
            if(configuration["TrainingHub:FanMaterialPushQuietHoursEnabled"]!="true"||
               configuration["TrainingHub:FanMaterialPushRegistrationEnabled"]!="true"||
               configuration["TrainingHub:PassingMaterialEnabled"]!="true"||
               configuration["TrainingHub:PassingRecommendationEnabled"]!="true")throw MobilePassingGameStore.Unavailable();
        }
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command=new NpgsqlCommand(
                    "SELECT hub.mobile_training_fan_material_push_quiet_preference(@sid,@generation,@identity,@phone,@role,@expires,@hash,@operation,@timezone,@start_minute,@end_minute)::text",
                    (NpgsqlConnection)database.Database.GetDbConnection()){CommandTimeout=10};
                command.Parameters.Add("sid",NpgsqlDbType.Uuid).Value=actor.DeviceSessionId;
                command.Parameters.Add("generation",NpgsqlDbType.Bigint).Value=actor.TrainingGeneration;
                command.Parameters.Add("identity",NpgsqlDbType.Uuid).Value=actor.IdentityId;
                command.Parameters.Add("phone",NpgsqlDbType.Text).Value=actor.NormalizedPhone;
                command.Parameters.Add("role",NpgsqlDbType.Text).Value="fan";
                command.Parameters.Add("expires",NpgsqlDbType.TimestampTz).Value=actor.ExpiresAt.ToUniversalTime();
                command.Parameters.Add("hash",NpgsqlDbType.Text).Value=request.Hash;
                command.Parameters.Add("operation",NpgsqlDbType.Text).Value=request.Operation;
                command.Parameters.Add("timezone",NpgsqlDbType.Text).Value=(object?)request.TimezoneName??DBNull.Value;
                command.Parameters.Add("start_minute",NpgsqlDbType.Integer).Value=(object?)request.StartMinute??DBNull.Value;
                command.Parameters.Add("end_minute",NpgsqlDbType.Integer).Value=(object?)request.EndMinute??DBNull.Value;
                var raw=await command.ExecuteScalarAsync(ct) as string;
                if(string.IsNullOrEmpty(raw)||raw.Length>384)throw MobilePassingGameStore.Unavailable();
                using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=2});
                if(!ValidPushQuietHours(doc.RootElement,request))throw MobilePassingGameStore.Unavailable();
                return doc.RootElement.Clone();
            }
            finally{await database.Database.CloseConnectionAsync();}
        }
        catch(PostgresException e)when(e.SqlState=="42501"){throw MobilePassingGameStore.Denied();}
        catch(PostgresException e)when(e.SqlState=="22023"){throw MobilePassingGameStore.Invalid();}
        catch(NpgsqlException){throw MobilePassingGameStore.Unavailable();}
        catch(JsonException){throw MobilePassingGameStore.Unavailable();}
        catch(InvalidOperationException){throw MobilePassingGameStore.Unavailable();}
    }

    public sealed record FanPushRegistration(string Hash,bool? Enabled,string? Endpoint);
    internal static async Task<FanPushRegistration> ReadFanPushRegistrationAsync(HttpRequest request,CancellationToken ct)
    {
        const int limit=2400;
        if(request.QueryString.HasValue||!request.HasJsonContentType()||request.ContentLength is >limit)
            throw MobilePassingGameStore.Invalid();
        var buffer=new byte[limit+1];var total=0;
        while(total<buffer.Length)
        {
            var n=await request.Body.ReadAsync(buffer.AsMemory(total),ct);
            if(n==0)break;
            total+=n;
        }
        if(total==0||total>limit)throw MobilePassingGameStore.Invalid();
        try
        {
            using var doc=JsonDocument.Parse(buffer.AsMemory(0,total),new JsonDocumentOptions{MaxDepth=2});
            var e=doc.RootElement;
            if(e.ValueKind!=JsonValueKind.Object||e.EnumerateObject().Count()!=3||
               !e.TryGetProperty("endpoint_hash",out var hash)||hash.ValueKind!=JsonValueKind.String||
               hash.GetString() is not {Length:64} value||!value.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f')||
               !e.TryGetProperty("enabled",out var enabled)||enabled.ValueKind is not (JsonValueKind.Null or JsonValueKind.True or JsonValueKind.False)||
               !e.TryGetProperty("endpoint",out var endpoint))throw MobilePassingGameStore.Invalid();
            if(enabled.ValueKind==JsonValueKind.True)
            {
                if(endpoint.ValueKind!=JsonValueKind.String||endpoint.GetString() is not { } url||
                   !WebPushEndpointPolicy.TryEndpoint(url,out _)||
                   !string.Equals(value,Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(url))),StringComparison.Ordinal))
                    throw MobilePassingGameStore.Invalid();
                return new FanPushRegistration(value,true,url);
            }
            if(endpoint.ValueKind!=JsonValueKind.Null)throw MobilePassingGameStore.Invalid();
            return new FanPushRegistration(value,enabled.ValueKind==JsonValueKind.Null?null:false,null);
        }
        catch(JsonException){throw MobilePassingGameStore.Invalid();}
    }

    public async Task<JsonElement> FanPushRegistrationAsync(MobileSession actor,FanPushRegistration request,CancellationToken ct)
    {
        if(actor.Role!=MobileRole.Fan||actor.TrainingGeneration<=0)throw MobilePassingGameStore.Denied();
        // Withdrawal remains possible when the rollout or paid/age entitlement ends.
        if(request.Enabled!=false)
        {
            MobilePassingGameStore.Authorize(actor,configuration);
            if(configuration["TrainingHub:FanMaterialPushRegistrationEnabled"]!="true"||
               configuration["TrainingHub:PassingMaterialEnabled"]!="true"||
               configuration["TrainingHub:PassingRecommendationEnabled"]!="true")throw MobilePassingGameStore.Unavailable();
        }
        try
        {
            await database.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command=new NpgsqlCommand(
                    "SELECT hub.mobile_training_fan_material_push_registration(@sid,@generation,@identity,@phone,@role,@expires,@hash,@enabled,@endpoint)::text",
                    (NpgsqlConnection)database.Database.GetDbConnection()){CommandTimeout=10};
                command.Parameters.Add("sid",NpgsqlDbType.Uuid).Value=actor.DeviceSessionId;
                command.Parameters.Add("generation",NpgsqlDbType.Bigint).Value=actor.TrainingGeneration;
                command.Parameters.Add("identity",NpgsqlDbType.Uuid).Value=actor.IdentityId;
                command.Parameters.Add("phone",NpgsqlDbType.Text).Value=actor.NormalizedPhone;
                command.Parameters.Add("role",NpgsqlDbType.Text).Value="fan";
                command.Parameters.Add("expires",NpgsqlDbType.TimestampTz).Value=actor.ExpiresAt.ToUniversalTime();
                command.Parameters.Add("hash",NpgsqlDbType.Text).Value=request.Hash;
                command.Parameters.Add("enabled",NpgsqlDbType.Boolean).Value=(object?)request.Enabled??DBNull.Value;
                command.Parameters.Add("endpoint",NpgsqlDbType.Text).Value=(object?)request.Endpoint??DBNull.Value;
                var raw=await command.ExecuteScalarAsync(ct) as string;
                if(string.IsNullOrEmpty(raw)||raw.Length>128)throw MobilePassingGameStore.Unavailable();
                using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=2});
                var result=doc.RootElement;
                if(result.ValueKind!=JsonValueKind.Object||result.EnumerateObject().Count()!=1||
                   !result.TryGetProperty("enabled",out var enabled)||enabled.ValueKind is not (JsonValueKind.True or JsonValueKind.False)||
                   (request.Enabled.HasValue&&enabled.GetBoolean()!=request.Enabled.Value))
                    throw MobilePassingGameStore.Unavailable();
                return result.Clone();
            }
            finally{await database.Database.CloseConnectionAsync();}
        }
        catch(PostgresException e)when(e.SqlState=="42501"){throw MobilePassingGameStore.Denied();}
        catch(PostgresException e)when(e.SqlState is "22023" or "54000"){throw MobilePassingGameStore.Invalid();}
        catch(NpgsqlException){throw MobilePassingGameStore.Unavailable();}
        catch(JsonException){throw MobilePassingGameStore.Unavailable();}
        catch(InvalidOperationException){throw MobilePassingGameStore.Unavailable();}
    }

    public async Task<JsonElement> FanPushConfigAsync(MobileSession actor,MobileTrainingEnrollmentStore enrollment,
        WebPushDeliverySettings settings,CancellationToken ct)
    {
        if(actor.Role!=MobileRole.Fan||actor.TrainingGeneration<=0)throw MobilePassingGameStore.Denied();
        MobilePassingGameStore.Authorize(actor,configuration);
        if(configuration["TrainingHub:FanMaterialPushRegistrationEnabled"]!="true"||
           configuration["TrainingHub:PassingMaterialEnabled"]!="true"||
           configuration["TrainingHub:PassingRecommendationEnabled"]!="true"||
           !settings.Enabled||settings.PublicKey is null)throw MobilePassingGameStore.Unavailable();
        var current=await enrollment.ExecuteAsync(actor,false,ct);
        if(current.Status!="enrolled"||current.ClassificationChanged!=false)throw MobilePassingGameStore.Denied();
        return JsonSerializer.SerializeToElement(new{public_key=settings.PublicKey});
    }

    internal static bool ValidProjection(JsonElement e)
    {
        if(e.ValueKind!=JsonValueKind.Object||!e.TryGetProperty("status",out var status)||status.ValueKind!=JsonValueKind.String||
            !e.TryGetProperty("policy_version",out var policy)||policy.ValueKind!=JsonValueKind.Number||
            !policy.TryGetInt32(out var version)||version!=1)return false;
        if(status.GetString()=="no_material")return e.EnumerateObject().Count()==2;
        return status.GetString()=="optional_material"&&e.EnumerateObject().Count()==10&&
            e.TryGetProperty("focus",out var focus)&&focus.ValueKind==JsonValueKind.String&&
            (focus.GetString() is "passing_decisions" or "passing_execution")&&
            e.TryGetProperty("assignment_id",out var assignment)&&MobilePassingGameStore.Id(assignment,out _)&&
            e.TryGetProperty("unit_version_id",out var unit)&&MobilePassingGameStore.Id(unit,out _)&&
            e.TryGetProperty("scenario_version_id",out var scenario)&&MobilePassingGameStore.Id(scenario,out _)&&
            e.TryGetProperty("content_id",out var content)&&MobilePassingGameStore.Id(content,out _)&&
            e.TryGetProperty("revision_id",out var revision)&&MobilePassingGameStore.Id(revision,out _)&&
            e.TryGetProperty("title",out var title)&&Text(title,8,180)&&
            e.TryGetProperty("body",out var body)&&Text(body,80,6000);
    }
    private static bool Text(JsonElement e,int minimum,int maximum)
    {
        if(e.ValueKind!=JsonValueKind.String)return false;
        var text=e.GetString()!;
        return text.Length>=minimum&&text.Length<=maximum&&
            !string.IsNullOrWhiteSpace(text)&&!text.Contains('<')&&!text.Contains('>')&&
            !text.Any(c=>char.IsControl(c)&&c!='\n'&&c!='\r'&&c!='\t');
    }
}

public static class MobilePassingMaterialEndpoints
{
    public static IEndpointRouteBuilder MapMobilePassingMaterial(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/mobile/hub/football-iq/passing/material",
            (HttpContext context,MobilePassingMaterialStore store,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                context.Response.Headers.Pragma="no-cache";
                return MobileIdentityEndpoints.Execute(async ()=>
                {
                    if(context.Request.QueryString.HasValue||context.Request.ContentLength is >0||
                        context.Request.Headers.ContainsKey("Transfer-Encoding"))throw MobilePassingGameStore.Invalid();
                    return await store.ExecuteAsync(MobilePrincipal.Read(context.User),ct);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("MobileFootballIqPassingMaterial")
            .ExcludeFromDescription().WithMobileErrors();
        endpoints.MapGet("/api/mobile/hub/football-iq/passing/material/availability",
            (HttpContext context,MobilePassingMaterialStore store,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                context.Response.Headers.Pragma="no-cache";
                return MobileIdentityEndpoints.Execute(async ()=>
                {
                    if(context.Request.QueryString.HasValue||context.Request.ContentLength is >0||
                        context.Request.Headers.ContainsKey("Transfer-Encoding"))throw MobilePassingGameStore.Invalid();
                    return await store.ExecuteAsync(MobilePrincipal.Read(context.User),ct,availabilityOnly:true);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("MobileFootballIqPassingMaterialAvailability")
            .ExcludeFromDescription().WithMobileErrors();
        endpoints.MapGet("/api/mobile/hub/football-iq/passing/material/acknowledgment",
            (HttpContext context,MobilePassingMaterialStore store,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                context.Response.Headers.Pragma="no-cache";
                return MobileIdentityEndpoints.Execute(async ()=>
                {
                    if(context.Request.QueryString.HasValue||context.Request.ContentLength is >0||
                        context.Request.Headers.ContainsKey("Transfer-Encoding"))throw MobilePassingGameStore.Invalid();
                    return await store.AcknowledgeAsync(MobilePrincipal.Read(context.User),null,ct);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("MobileFootballIqMaterialAcknowledgmentRead")
            .ExcludeFromDescription().WithMobileErrors();
        endpoints.MapPost("/api/mobile/hub/football-iq/passing/material/acknowledgment",
            (HttpContext context,MobilePassingMaterialStore store,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                context.Response.Headers.Pragma="no-cache";
                return MobileIdentityEndpoints.Execute(async ()=>
                {
                    var actor=MobilePrincipal.Read(context.User);
                    var target=await MobilePassingMaterialStore.ReadAcknowledgmentAsync(context.Request,ct);
                    return await store.AcknowledgeAsync(actor,target,ct);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("MobileFootballIqMaterialAcknowledgmentWrite")
            .ExcludeFromDescription().WithMobileErrors();
        endpoints.MapPost("/api/mobile/hub/football-iq/passing/material/push-preference",
            (HttpContext context,MobilePassingMaterialStore store,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                context.Response.Headers.Pragma="no-cache";
                return MobileIdentityEndpoints.Execute(async ()=>
                {
                    var actor=MobilePrincipal.Read(context.User);
                    var request=await MobilePassingMaterialStore.ReadPushPreferenceAsync(context.Request,ct);
                    return await store.PushPreferenceAsync(actor,request,ct);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("MobileTrainingMaterialPushPreference")
            .ExcludeFromDescription().WithMobileErrors();
        endpoints.MapPost("/api/mobile/hub/football-iq/passing/material/push-quiet-hours",
            (HttpContext context,MobilePassingMaterialStore store,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                context.Response.Headers.Pragma="no-cache";
                return MobileIdentityEndpoints.Execute(async ()=>
                {
                    var actor=MobilePrincipal.Read(context.User);
                    MobilePassingMaterialStore.AuthorizeQuietHoursActor(actor);
                    var request=await MobilePassingMaterialStore.ReadPushQuietHoursAsync(context.Request,ct);
                    return await store.PushQuietHoursAsync(actor,request,ct);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("MobileTrainingMaterialPushQuietHours")
            .ExcludeFromDescription().WithMobileErrors();
        endpoints.MapPost("/api/mobile/hub/football-iq/passing/material/fan-push-quiet-hours",
            (HttpContext context,MobilePassingMaterialStore store,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                context.Response.Headers.Pragma="no-cache";
                return MobileIdentityEndpoints.Execute(async ()=>
                {
                    var actor=MobilePrincipal.Read(context.User);
                    MobilePassingMaterialStore.AuthorizeFanQuietHoursActor(actor);
                    var request=await MobilePassingMaterialStore.ReadPushQuietHoursAsync(context.Request,ct);
                    return await store.FanPushQuietHoursAsync(actor,request,ct);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("MobileTrainingFanMaterialPushQuietHours")
            .ExcludeFromDescription().WithMobileErrors();
        endpoints.MapPost("/api/mobile/hub/football-iq/passing/material/fan-push-device",
            (HttpContext context,MobilePassingMaterialStore store,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                context.Response.Headers.Pragma="no-cache";
                return MobileIdentityEndpoints.Execute(async ()=>
                {
                    var actor=MobilePrincipal.Read(context.User);
                    var request=await MobilePassingMaterialStore.ReadFanPushRegistrationAsync(context.Request,ct);
                    return await store.FanPushRegistrationAsync(actor,request,ct);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("MobileTrainingFanMaterialPushDevice")
            .ExcludeFromDescription().WithMobileErrors();
        endpoints.MapGet("/api/mobile/hub/football-iq/passing/material/fan-push-config",
            (HttpContext context,MobilePassingMaterialStore store,MobileTrainingEnrollmentStore enrollment,
                WebPushDeliverySettings settings,CancellationToken ct)=>
            {
                context.Response.Headers.CacheControl="private, no-store";
                context.Response.Headers.Pragma="no-cache";
                return MobileIdentityEndpoints.Execute(async ()=>
                {
                    if(context.Request.QueryString.HasValue||context.Request.ContentLength is >0||
                        context.Request.Headers.ContainsKey("Transfer-Encoding"))throw MobilePassingGameStore.Invalid();
                    return await store.FanPushConfigAsync(MobilePrincipal.Read(context.User),enrollment,settings,ct);
                },context);
            }).RequireAuthorization(IdentityServices.Policy).WithName("MobileTrainingFanMaterialPushConfig")
            .ExcludeFromDescription().WithMobileErrors();
        return endpoints;
    }
}
