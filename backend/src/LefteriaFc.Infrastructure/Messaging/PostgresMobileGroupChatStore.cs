using System.Text.Json;
using LefteriaFc.Application.Messaging;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Infrastructure.Messaging;

/// <summary>All protected rows are returned by PostgreSQL definer functions
/// which re-resolve the active identity and canonical roster for every call.
/// The restricted API role never receives direct chat-table privileges.</summary>
public sealed class PostgresMobileGroupChatStore(LefteriaDbContext database)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
    };

    public Task<MobileNotificationActivityPageDto> NotificationActivityAsync(MobileSession actor,
        string kind,int offset,CancellationToken token)
    {
        if(kind is not ("all" or "announcement" or "group_message" or "private_message") ||
            offset is <0 or >100000)throw Invalid();
        return QueryAsync<MobileNotificationActivityPageDto>("""
            SELECT club.read_mobile_notification_activity(@identity,@phone,@role,@expires,@activityKind,@offset)::text
            """,actor,null,null,offset,null,token,activityKind:kind);
    }

    public Task<MobileNotificationUnreadSummaryDto> NotificationUnreadSummaryAsync(MobileSession actor,CancellationToken token)
        => QueryAsync<MobileNotificationUnreadSummaryDto>("""
            SELECT club.read_mobile_notification_unread_summary(@identity,@phone,@role,@expires)::text
            """,actor,null,null,null,null,token);

    public Task<MobileAppNotificationInboxDto> NotificationInboxAsync(
        MobileSession actor,int offset,CancellationToken token)
    {
        if(offset is <0 or >100000)throw Invalid();
        return QueryAsync<MobileAppNotificationInboxDto>("""
            SELECT club.read_mobile_app_notification_inbox(
              @identity,@phone,@role,@expires,@offset)::text
            """,actor,null,null,offset,null,token);
    }

    public Task<MobileAnnouncementArchivePageDto> AnnouncementArchiveAsync(MobileSession actor,int offset,CancellationToken token)
    {
        if(offset is <0 or >100000)throw Invalid();
        return QueryAsync<MobileAnnouncementArchivePageDto>("""
            SELECT club.read_mobile_announcement_archive(@sid,@generation,@identity,@phone,@role,@expires,@offset)::text
            """,actor,null,null,offset,null,token);
    }

    public Task<MobileAppAnnouncementPageDto> AppAnnouncementByIdAsync(MobileSession actor,string organization,
        string group,string notice,CancellationToken token)
    {
        ValidateRoom(organization,group);
        if(notice.Length!=36 || !notice.StartsWith("ann_",StringComparison.Ordinal) ||
            !notice.Skip(4).All(c=>char.IsAsciiDigit(c)||c is >= 'a' and <= 'f'))throw Invalid();
        return QueryAsync<MobileAppAnnouncementPageDto>("""
            SELECT club.read_mobile_announcement_by_id(@sid,@generation,@identity,@phone,@role,@expires,
              @organization,@group,@announcement)::text
            """,actor,organization,group,null,null,token,announcementId:notice);
    }

    public Task<MobileAppAnnouncementPageDto> AppAnnouncementsAsync(
        MobileSession actor,string organization,string group,int offset,CancellationToken token)
    {
        ValidateRoom(organization,group);
        if(offset is <0 or >100000)throw Invalid();
        return QueryAsync<MobileAppAnnouncementPageDto>("""
            SELECT club.read_mobile_app_announcements(
              @identity,@phone,@role,@expires,@organization,@group,@offset)::text
            """,actor,organization,group,offset,null,token);
    }

    public Task<MobileAppAnnouncementReactionSnapshotDto> SetAppAnnouncementReactionAsync(
        MobileSession actor,string organization,string group,string announcementId,
        string? emoji,bool? active,CancellationToken token)
    {
        ValidateRoom(organization,group);
        if(announcementId is not {Length:36} ||
           !announcementId.StartsWith("ann_",StringComparison.Ordinal) ||
           !announcementId.AsSpan(4).ToString().All(char.IsAsciiHexDigit) ||
           emoji is null || !ReactionEmoji.Contains(emoji) || active is null)
            throw Invalid();
        return QueryAsync<MobileAppAnnouncementReactionSnapshotDto>("""
            SELECT club.set_mobile_app_announcement_reaction(
              @identity,@phone,@role,@expires,@organization,@group,
              @announcement,@emoji,@active)::text
            """,actor,organization,group,null,null,token,
              emoji:emoji,active:active,announcementId:announcementId);
    }

    public Task<MobileAppAnnouncementSeenAckDto> AcknowledgeAppAnnouncementAsync(
        MobileSession actor,string organization,string group,string announcementId,
        CancellationToken token)
    {
        ValidateRoom(organization,group);
        if(announcementId is not {Length:36} ||
           !announcementId.StartsWith("ann_",StringComparison.Ordinal) ||
           !announcementId.AsSpan(4).ToString().All(char.IsAsciiHexDigit))
            throw Invalid();
        return QueryAsync<MobileAppAnnouncementSeenAckDto>("""
            SELECT club.ack_mobile_app_announcement_read(
              @identity,@phone,@role,@expires,@organization,@group,@announcement)::text
            """,actor,organization,group,null,null,token,announcementId:announcementId);
    }

    public Task<AppAnnouncementMediaDownloadDto> DownloadAppAnnouncementMediaAsync(
        MobileSession actor,string organization,string group,string announcementId,
        Guid mediaId,CancellationToken token)
    {
        ValidateRoom(organization,group);
        if(announcementId is not {Length:36}||
           !announcementId.StartsWith("ann_",StringComparison.Ordinal)||
           !announcementId.AsSpan(4).ToString().All(char.IsAsciiHexDigit)||
           mediaId==Guid.Empty)throw Invalid();
        return QueryAsync<AppAnnouncementMediaDownloadDto>("""
            SELECT club.read_mobile_app_announcement_media(
              @identity,@phone,@role,@expires,
              @organization,@group,@announcement,@media)::text
            """,actor,organization,group,null,null,token,
            announcementId:announcementId,fileId:mediaId);
    }

    public Task<MobileChatUnreadSummaryDto> UnreadSummaryAsync(MobileSession actor,CancellationToken token)
        => QueryAsync<MobileChatUnreadSummaryDto>("""
            SELECT club.read_mobile_chat_unread_summary(@identity,@phone,@role,@expires)::text
            """,actor,null,null,null,null,token);

    public Task<MobileChatPageDto> MessagesAsync(MobileSession actor,string organization,
        string group,int offset,CancellationToken token,string channel="shared")
    {
        ValidateRoom(organization,group);
        ValidateChannel(channel);
        if(offset is <0 or >100000)throw Invalid();
        return QueryAsync<MobileChatPageDto>("""
            SELECT club.read_mobile_chat_messages(@identity,@phone,@role,@expires,
              @organization,@group,@offset,@channel)::text
            """,actor,organization,group,offset,null,token,channel:channel);
    }

    public Task<MobileChatMessageDto> SendAsync(MobileSession actor,string organization,
        string group,string? content,CancellationToken token,string channel="shared")
    {
        ValidateRoom(organization,group);
        ValidateChannel(channel);
        if(content is null || content.Length is <1 or >10000 ||
           content!=content.Trim() || content.Any(char.IsControl))
            throw Invalid();
        return QueryAsync<MobileChatMessageDto>("""
            SELECT club.send_mobile_chat_message(@identity,@phone,@role,@expires,
              @organization,@group,@content,@channel)::text
            """,actor,organization,group,null,content,token,channel:channel);
    }

    public Task<MobileChatMessageDto> EditAsync(MobileSession actor,string organization,
        string group,Guid messageId,long version,string? content,CancellationToken token,string channel="shared") =>
        MutateAsync(actor,organization,group,messageId,version,"edit",content,token,channel);

    public Task<MobileChatMessageDto> DeleteAsync(MobileSession actor,string organization,
        string group,Guid messageId,long version,CancellationToken token,string channel="shared") =>
        MutateAsync(actor,organization,group,messageId,version,"delete",null,token,channel);

    private Task<MobileChatMessageDto> MutateAsync(MobileSession actor,string organization,
        string group,Guid messageId,long version,string operation,string? content,CancellationToken token,string channel)
    {
        ValidateRoom(organization,group);
        ValidateChannel(channel);
        if(messageId==Guid.Empty || version<1 ||
          (operation=="edit" && (content is null || content.Length is <1 or >10000 ||
             content!=content.Trim() || content.Any(char.IsControl))) ||
          (operation=="delete" && content is not null))
            throw Invalid();
        return QueryAsync<MobileChatMessageDto>("""
            SELECT club.mutate_mobile_chat_message(
              @identity,@phone,@role,@expires,@organization,@group,
              @message,@version,@operation,@content,@channel)::text
            """,actor,organization,group,null,content,token,messageId,version,operation,channel:channel);
    }

    private static readonly HashSet<string> ReactionEmoji=
        new(["👍","❤️","😂","⚽","👏","🎉","🙏","🔥"],StringComparer.Ordinal);

    public Task<MobileChatReactionSnapshotDto> SetReactionAsync(MobileSession actor,
        string organization,string group,Guid messageId,string? emoji,bool? active,
        CancellationToken token,string channel="shared")
    {
        ValidateRoom(organization,group);
        ValidateChannel(channel);
        if(messageId==Guid.Empty || emoji is null || !ReactionEmoji.Contains(emoji) ||
           active is null) throw Invalid();
        return QueryAsync<MobileChatReactionSnapshotDto>("""
            SELECT club.set_mobile_chat_reaction(
              @identity,@phone,@role,@expires,@organization,@group,
              @message,@emoji,@active,@channel)::text
            """,actor,organization,group,null,null,token,messageId,
            null,null,emoji,active,channel:channel);
    }

    public Task<MobileChatSeenAckDto> AcknowledgeReadAsync(MobileSession actor,
        string organization,string group,Guid messageId,long version,CancellationToken token,string channel="shared")
    {
        ValidateRoom(organization,group);
        ValidateChannel(channel);
        if(messageId==Guid.Empty||version<1)throw Invalid();
        return QueryAsync<MobileChatSeenAckDto>("""
            SELECT club.ack_mobile_chat_read(
              @identity,@phone,@role,@expires,@organization,@group,@message,@version,@channel)::text
            """,actor,organization,group,null,null,token,messageId,version,channel:channel);
    }

    public Task<MobileChatReadersDto> ReadersAsync(MobileSession actor,
        string organization,string group,Guid messageId,CancellationToken token,string channel="shared")
    {
        ValidateRoom(organization,group);
        ValidateChannel(channel);
        if(messageId==Guid.Empty)throw Invalid();
        return QueryAsync<MobileChatReadersDto>("""
            SELECT club.read_mobile_chat_readers(
              @identity,@phone,@role,@expires,@organization,@group,@message,@channel)::text
            """,actor,organization,group,null,null,token,messageId,channel:channel);
    }

    private static void ValidateChannel(string channel)
    {
        if(channel is not ("shared" or "players"))throw Invalid();
    }

    private static void ValidateRoom(string organization,string group)
    {
        if(organization is not ("lefteria_fc" or "lefteria_fc_academy") ||
           string.IsNullOrWhiteSpace(group) || group.Length>128 ||
           !group.All(c=>char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            throw Invalid();
    }

    private async Task<T> QueryAsync<T>(string sql,MobileSession actor,string? organization,
        string? group,int? offset,string? content,CancellationToken token,
        Guid? messageId=null,long? version=null,string? operation=null,
        string? emoji=null,bool? active=null,string? announcementId=null,Guid? fileId=null,string? activityKind=null,string? channel=null)
    {
        try
        {
            await database.Database.OpenConnectionAsync(token);
            try
            {
                var connection=(NpgsqlConnection)database.Database.GetDbConnection();
                await using var command=new NpgsqlCommand(sql,connection);
                command.Parameters.AddWithValue("sid",actor.DeviceSessionId);
                command.Parameters.AddWithValue("generation",actor.TrainingGeneration);
                command.Parameters.AddWithValue("identity",actor.IdentityId);
                command.Parameters.AddWithValue("phone",actor.NormalizedPhone);
                command.Parameters.AddWithValue("role",actor.Role.ToString().ToLowerInvariant());
                command.Parameters.AddWithValue("expires",actor.ExpiresAt);
                if(organization is not null)command.Parameters.AddWithValue("organization",organization);
                if(group is not null)command.Parameters.AddWithValue("group",group);
                if(offset is not null)command.Parameters.AddWithValue("offset",offset.Value);
                if(activityKind is not null)command.Parameters.AddWithValue("activityKind",activityKind);
                if(channel is not null)command.Parameters.AddWithValue("channel",channel);
                if(emoji is not null && active is not null)
                {
                    if(announcementId is null)command.Parameters.AddWithValue("message",messageId!.Value);
                    else command.Parameters.AddWithValue("announcement",announcementId);
                    command.Parameters.AddWithValue("emoji",emoji);
                    command.Parameters.AddWithValue("active",active.Value);
                }
                else if(operation is not null)
                {
                    command.Parameters.AddWithValue("message",messageId!.Value);
                    command.Parameters.AddWithValue("version",version!.Value);
                    command.Parameters.AddWithValue("operation",operation);
                    command.Parameters.Add("content",NpgsqlTypes.NpgsqlDbType.Text).Value=
                        (object?)content??DBNull.Value;
                }
                else if(announcementId is not null)
                {
                    command.Parameters.AddWithValue("announcement",announcementId);
                    if(fileId is not null)command.Parameters.AddWithValue("media",fileId.Value);
                }
                else if(messageId is not null)
                {
                    command.Parameters.AddWithValue("message",messageId.Value);
                    if(version is not null)command.Parameters.AddWithValue("version",version.Value);
                }
                else if(content is not null)command.Parameters.AddWithValue("content",content);
                var raw=await command.ExecuteScalarAsync(token) as string;
                var dto=raw is null ? default : JsonSerializer.Deserialize<T>(raw,Json);
                return dto is null?throw Unavailable():dto;
            }
            finally { await database.Database.CloseConnectionAsync(); }
        }
        catch(PostgresException error)
        {
            throw error.SqlState switch
            {
                "42501" => new MobileAuthException(MobileAuthFaultKind.Forbidden,
                    MobileAuthErrorCode.RoleUnavailable,"You no longer have access to this group."),
                "22023" or "23503" => Invalid(),
                "40001" => new MobileAuthException(MobileAuthFaultKind.Conflict,
                    MobileAuthErrorCode.InvalidInput,"Message changed; refresh and retry."),
                "55000" => new MobileAuthException(MobileAuthFaultKind.ServiceUnavailable,
                    MobileAuthErrorCode.RosterUnavailable,"Group messaging is awaiting roster synchronization."),
                _ => Unavailable()
            };
        }
    }

    private static MobileAuthException Invalid() => new(
        MobileAuthFaultKind.Validation,MobileAuthErrorCode.InvalidInput,"Invalid group or message.");
    private static MobileAuthException Unavailable() => new(
        MobileAuthFaultKind.ServiceUnavailable,MobileAuthErrorCode.AccountUnavailable,
        "Group messaging is unavailable.");
}
