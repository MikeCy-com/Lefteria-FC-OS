namespace LefteriaFc.Application.Audiences;

// No guest list, responses, player data, staff notes or original projection.
public sealed record AdminCalendarGroupDto(string Id, string Name);
public sealed record AdminCalendarEventDto(
    string Id, string Kind, DateOnly Day, DateOnly EndDay, string? Time,
    string Title, string? Location, bool IsCancelled, IReadOnlyList<AdminCalendarGroupDto> Groups);
public sealed record AdminCalendarMonthDto(
    string OrganizationId, string Month, IReadOnlyList<AdminCalendarEventDto> Events);

public interface IAdminDashboardCalendar
{
    Task<AdminCalendarMonthDto> ReadAsync(
        string adminCookie, string organizationId, DateOnly month, CancellationToken token);
}
