namespace LefteriaFc.Infrastructure.ClubCalendar;

internal static class CalendarAccessSql
{
    public const string SelectionCtes="""
        , ready AS (SELECT time_zone FROM club.calendar_import_state WHERE id='initial' AND is_complete),
        chosen_player AS (
          SELECT p.id,p.organization_id,p.team_id FROM linked_players p
          WHERE @player IS NULL OR p.id=@player
          ORDER BY p.is_primary DESC,p.id COLLATE "C" LIMIT 1
        )
        """;

    // Aliases c (calendar item) and p (current active roster player) are fixed
    // internal SQL identifiers. Guests can cross groups, never organizations.
    public const string PlayerEligible="""
        c.organization_id=p.organization_id AND (
          EXISTS(SELECT 1 FROM club.calendar_item_guests guest
            WHERE guest.kind=c.kind AND guest.event_id=c.id AND guest.player_id=p.id)
          OR EXISTS(SELECT 1 FROM club.calendar_item_scopes assigned
            JOIN club.player_academy_groups membership ON membership.academy_group_id=assigned.record_id
              AND membership.organization_id=assigned.organization_id AND membership.player_id=p.id
            WHERE assigned.kind=c.kind AND assigned.event_id=c.id AND assigned.scope_kind='group')
          -- OS-native publications may include players whose only current
          -- Academy group assignment is their canonical primary group.
          -- This path is strictly native-source and never changes imported
          -- calendar eligibility or legacy RSVP permissions.
          OR (c.source_collection='os_training' AND c.kind='training'
            AND club.os_native_training_primary_member(c.organization_id,c.id,p.id))
          OR (c.source_collection='os_match' AND c.kind='match'
            AND club.os_native_match_primary_member(c.organization_id,c.id,p.id))
          OR (NOT EXISTS(SELECT 1 FROM club.calendar_item_scopes assigned WHERE assigned.kind=c.kind AND assigned.event_id=c.id AND assigned.scope_kind='group')
            AND EXISTS(SELECT 1 FROM club.calendar_item_scopes assigned WHERE assigned.kind=c.kind AND assigned.event_id=c.id
              AND assigned.scope_kind='team' AND assigned.record_id=p.team_id))
          OR (NOT EXISTS(SELECT 1 FROM club.calendar_item_scopes assigned WHERE assigned.kind=c.kind AND assigned.event_id=c.id)
            AND NOT EXISTS(SELECT 1 FROM club.calendar_item_guests guest WHERE guest.kind=c.kind AND guest.event_id=c.id))
        )
        """;
    public const string HostAssigned="""
        EXISTS(SELECT 1 FROM club.calendar_item_scopes assigned JOIN scope_groups permitted
          ON permitted.id=assigned.record_id AND permitted.organization_id=assigned.organization_id
          WHERE assigned.kind=c.kind AND assigned.event_id=c.id AND assigned.scope_kind='group')
        OR EXISTS(SELECT 1 FROM club.calendar_item_scopes assigned JOIN scope_teams permitted
          ON permitted.id=assigned.record_id AND permitted.organization_id=assigned.organization_id
          WHERE assigned.kind=c.kind AND assigned.event_id=c.id AND assigned.scope_kind='team')
        """;
    public const string VisibleItem="""
        (
          (@role IN ('parent','player') AND c.member_projection_json IS NOT NULL AND EXISTS(
            SELECT 1 FROM chosen_player p WHERE
        """+"\n"+PlayerEligible+"\n"+"""
          ))
          OR (@role='management' AND EXISTS(SELECT 1 FROM selected_management selected WHERE selected.organization_id=c.organization_id AND (
              selected.scope_mode='super_admin' OR (
                EXISTS(SELECT 1 FROM club.calendar_item_scopes s WHERE s.event_id=c.id AND s.kind=c.kind AND s.organization_id=c.organization_id)
                AND NOT EXISTS(SELECT 1 FROM club.calendar_item_scopes s WHERE s.event_id=c.id AND s.kind=c.kind
                  AND s.organization_id=c.organization_id AND (s.scope_kind<>'group' OR NOT EXISTS (
                    SELECT 1 FROM management_territory t WHERE t.organization_id=s.organization_id AND t.group_id=s.record_id))))))
            AND (c.source_collection<>'os_match' OR club.native_match_management_allowed(@identity,@phone,@expires,c.id)))
          OR (@role='coach' AND (
        """+"\n"+HostAssigned+"\n"+"""
            OR EXISTS(SELECT 1 FROM club.calendar_item_guests guest JOIN scope_players own
              ON own.id=guest.player_id AND own.organization_id=guest.organization_id
              WHERE guest.kind=c.kind AND guest.event_id=c.id AND guest.organization_id=c.organization_id)
          ))
        )
        """;
    public const string Metadata="""
        EXISTS(SELECT 1 FROM bound WHERE role_available),EXISTS(SELECT 1 FROM ready),
        (@role<>'management' OR EXISTS(SELECT 1 FROM selected_management)),
        CASE WHEN @role='management' THEN (SELECT min(organization_id) FROM selected_management HAVING count(*)=1)
          WHEN @role IN ('parent','player') THEN (SELECT organization_id FROM chosen_player) ELSE NULL END
        """;
}
