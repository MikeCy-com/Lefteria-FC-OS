using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Project explicitly published native fixtures into the same scoped
/// member calendar used for attendance and match workspaces. Imported source
/// documents and private scores are never rewritten.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261130080000_NativeMatchMemberCalendar")]
public sealed class NativeMatchMemberCalendar : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      ALTER TABLE migration.calendar_source_documents DROP CONSTRAINT ck_calendar_source_collection;
      ALTER TABLE migration.calendar_source_documents ADD CONSTRAINT ck_calendar_source_collection
        CHECK (collection IN ('fixtures','events','training_sessions','availability','event_attendance','attendance','os_training','os_match') AND ordinal>=0);
      ALTER TABLE club.calendar_items DROP CONSTRAINT ck_calendar_item_origin;
      ALTER TABLE club.calendar_items ADD CONSTRAINT ck_calendar_item_origin
        CHECK ((kind='match' AND source_collection IN ('fixtures','os_match'))
          OR (kind='event' AND source_collection='events')
          OR (kind='training' AND source_collection IN ('training_sessions','os_training')));
      CREATE SEQUENCE club.os_match_source_ordinal AS integer START WITH 1;
      REVOKE ALL ON SEQUENCE club.os_match_source_ordinal FROM PUBLIC;

      CREATE FUNCTION club.sync_native_match_calendar(_draft uuid)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $sync$
      DECLARE d club.football_match_drafts%ROWTYPE;p club.football_match_publications%ROWTYPE;
        c club.calendar_items%ROWTYPE;v_digest text;v_id text;v_host text;v_kind text;
        v_source integer;v_projection jsonb;v_status text;
      BEGIN
        SELECT * INTO p FROM club.football_match_publications WHERE draft_id=_draft FOR UPDATE;
        IF NOT FOUND OR p.status NOT IN ('Scheduled','Completed','Cancelled') THEN RETURN false; END IF;
        SELECT digest INTO v_digest FROM club.calendar_import_state WHERE id='initial' AND is_complete FOR SHARE;
        IF NOT FOUND THEN RETURN false; END IF;
        SELECT * INTO STRICT d FROM club.football_match_drafts WHERE id=_draft;
        v_id:='os-match-'||d.id::text;
        v_host:=CASE WHEN d.organization_id='lefteria_fc' THEN d.club_team_id ELSE d.academy_group_id END;
        v_kind:=CASE WHEN d.organization_id='lefteria_fc' THEN 'team' ELSE 'group' END;
        IF v_host IS NULL OR p.fixture->>'id' IS DISTINCT FROM v_id
          OR p.fixture->>'organization_id' IS DISTINCT FROM d.organization_id
          OR p.fixture->>'home_team' IS NULL OR p.fixture->>'away_team' IS NULL
          THEN RAISE EXCEPTION 'native_match_calendar_invalid_identity' USING ERRCODE='23505'; END IF;
        -- The imported event remains authoritative when an earlier native
        -- publication overlaps it. Never guess that two matches are identical.
        IF EXISTS(SELECT 1 FROM club.calendar_items i JOIN club.calendar_item_scopes s
          ON s.kind=i.kind AND s.event_id=i.id AND s.organization_id=i.organization_id
          WHERE i.kind='match' AND i.source_collection='fixtures' AND i.organization_id=d.organization_id
            AND i.staff_day=d.match_date AND left(i.staff_projection_json->>'local_time',5)=to_char(d.kickoff_local,'HH24:MI')
            AND s.scope_kind=v_kind AND s.record_id=v_host)
          THEN RETURN false; END IF;
        v_status:=lower(p.status);
        SELECT * INTO c FROM club.calendar_items WHERE kind='match' AND id=v_id FOR UPDATE;
        IF FOUND THEN
          IF c.organization_id<>d.organization_id OR c.source_collection<>'os_match'
            OR (SELECT count(*) FROM club.calendar_item_scopes s WHERE s.kind='match' AND s.event_id=v_id)<>1
            OR NOT EXISTS(SELECT 1 FROM club.calendar_item_scopes s WHERE s.kind='match' AND s.event_id=v_id
              AND s.organization_id=d.organization_id AND s.scope_kind=v_kind AND s.record_id=v_host)
            THEN RAISE EXCEPTION 'native_match_calendar_identity_conflict' USING ERRCODE='23505'; END IF;
          UPDATE club.calendar_items SET status=v_status,is_cancelled=(v_status='cancelled')
            WHERE kind='match' AND id=v_id;
          RETURN true;
        END IF;
        v_source:=nextval('club.os_match_source_ordinal');
        -- Member projection deliberately excludes private drafts, report
        -- details, scores under review and youth roster data.
        v_projection:=jsonb_build_object('day',d.match_date,'end_day',d.match_date,
          'source_date',d.match_date::text,'source_end_date',d.match_date::text,
          'local_time',to_char(d.kickoff_local,'HH24:MI'),'starts_at',NULL,'ends_at',NULL,
          'title',(p.fixture->>'home_team')||' – '||(p.fixture->>'away_team'),
          'location',p.fixture->>'venue','location_url',d.google_maps_url,
          'arrival_time',to_char(d.arrival_local,'HH24:MI'),'duration_minutes',NULL,
          'description',nullif(d.competition,''),'summary',NULL,'journey',NULL,'preparation',NULL);
        INSERT INTO migration.calendar_source_documents(collection,ordinal,import_digest,disposition,target_kind,target_id,source_json)
          VALUES('os_match',v_source,v_digest,'item','match',v_id,
            json_build_object('origin','os_native','draft_id',d.id,'publication_version',p.version)::text);
        INSERT INTO club.calendar_items(kind,id,organization_id,source_collection,source_ordinal,event_type,status,
          is_cancelled,is_archived,cancel_reason,content_status,staff_day,staff_end_day,member_day,member_end_day,
          staff_projection_json,member_projection_json)
          VALUES('match',v_id,d.organization_id,'os_match',v_source,'match',v_status,
            v_status='cancelled',false,NULL,'published',d.match_date,d.match_date,d.match_date,d.match_date,v_projection,v_projection);
        INSERT INTO club.calendar_item_scopes(kind,event_id,scope_kind,record_id,organization_id,team_id,academy_group_id)
          VALUES('match',v_id,v_kind,v_host,d.organization_id,d.club_team_id,d.academy_group_id);
        RETURN true;
      END $sync$;
      REVOKE ALL ON FUNCTION club.sync_native_match_calendar(uuid) FROM PUBLIC;

      CREATE FUNCTION club.sync_native_match_calendar_on_publication()
      RETURNS trigger LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $trigger$
      BEGIN
        IF NEW.status IN ('Scheduled','Completed','Cancelled')
          AND EXISTS(SELECT 1 FROM club.calendar_import_state WHERE id='initial' AND is_complete)
          AND NOT club.sync_native_match_calendar(NEW.draft_id)
          THEN RAISE EXCEPTION 'native_match_calendar_imported_slot_conflict' USING ERRCODE='23505'; END IF;
        RETURN NEW;
      END $trigger$;
      REVOKE ALL ON FUNCTION club.sync_native_match_calendar_on_publication() FROM PUBLIC;
      CREATE TRIGGER native_match_calendar_publication AFTER INSERT OR UPDATE
        ON club.football_match_publications FOR EACH ROW EXECUTE FUNCTION club.sync_native_match_calendar_on_publication();

      -- Used only by the owner import transaction and migration. A pre-existing
      -- overlapping imported fixture is deliberately left alone for reconciliation.
      CREATE FUNCTION club.backfill_native_match_calendar()
      RETURNS integer LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $backfill$
      DECLARE v_draft uuid;v_count integer:=0;
      BEGIN
        FOR v_draft IN SELECT draft_id FROM club.football_match_publications
          WHERE status IN ('Scheduled','Completed','Cancelled') ORDER BY draft_id
        LOOP
          IF club.sync_native_match_calendar(v_draft) THEN v_count:=v_count+1; END IF;
        END LOOP;
        RETURN v_count;
      END $backfill$;
      REVOKE ALL ON FUNCTION club.backfill_native_match_calendar() FROM PUBLIC;
      SELECT club.backfill_native_match_calendar();

      CREATE FUNCTION club.os_native_match_primary_member(_owner text,_event text,_player text)
      RETURNS boolean LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $member$
        SELECT EXISTS(SELECT 1 FROM club.calendar_items c
          JOIN club.calendar_item_scopes s ON s.kind=c.kind AND s.event_id=c.id AND s.organization_id=c.organization_id
          JOIN club.players p ON p.organization_id=c.organization_id AND p.id=_player
          WHERE _owner='lefteria_fc_academy' AND c.organization_id=_owner AND c.id=_event
            AND c.kind='match' AND c.source_collection='os_match' AND NOT c.is_archived
            AND c.member_projection_json IS NOT NULL AND s.scope_kind='group'
            AND p.team_type='Academy' AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
            AND p.primary_academy_group_id=s.record_id)
      $member$;
      REVOKE ALL ON FUNCTION club.os_native_match_primary_member(text,text,text) FROM PUBLIC;

      -- Legacy calendar visibility is unchanged. For new native events, a
      -- management organization selection alone is not a location/team grant.
      CREATE FUNCTION club.native_match_management_allowed(_actor uuid,_phone text,_expires timestamptz,_event text)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $manager$
      DECLARE v_admin uuid;v_role text;d club.football_match_drafts%ROWTYPE;
      BEGIN
        IF _expires IS NULL OR _expires<=clock_timestamp() THEN RETURN false; END IF;
        SELECT f.* INTO d FROM club.football_match_drafts f
          JOIN club.football_match_publications p ON p.draft_id=f.id
          JOIN club.calendar_items c ON c.kind='match' AND c.id=p.fixture->>'id' AND c.organization_id=f.organization_id
          WHERE c.id=_event AND c.source_collection='os_match' AND NOT c.is_archived;
        IF NOT FOUND THEN RETURN false; END IF;
        SELECT a.id,a.role INTO v_admin,v_role FROM identity.mobile_identities i
          JOIN identity.admin_accounts a ON a.id=i.management_admin_id
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=d.organization_id
          WHERE i.id=_actor AND i.normalized_phone=_phone AND i.role='management' AND i.is_active
            AND a.is_active AND NOT a.invite_pending AND a.active_organization_id=d.organization_id
            AND ((a.normalized_phone IS NULL AND i.legacy_id IS NULL) OR a.normalized_phone=i.normalized_phone)
            FOR SHARE OF a,g;
        IF NOT FOUND THEN RETURN false; END IF;
        IF d.organization_id='lefteria_fc_academy' AND NOT EXISTS(
          SELECT 1 FROM club.academy_group_location_assignments m
          JOIN club.football_cities c ON c.id=m.city_id AND c.is_active
          JOIN club.football_locations l ON l.id=m.location_id AND l.city_id=m.city_id AND l.is_active
          WHERE m.organization_id=d.organization_id AND m.group_id=d.academy_group_id
            AND m.scope_id=d.scope_id AND m.location_id=d.academy_location_id)
          THEN RETURN false; END IF;
        RETURN coalesce(club.admin_football_allowed(v_admin,v_role,d.organization_id,d.scope_id,d.academy_location_id,false),false);
      END $manager$;
      REVOKE ALL ON FUNCTION club.native_match_management_allowed(uuid,text,timestamptz,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new System.NotSupportedException("Preserve published native calendar identities and member history using forward recovery.");
}
