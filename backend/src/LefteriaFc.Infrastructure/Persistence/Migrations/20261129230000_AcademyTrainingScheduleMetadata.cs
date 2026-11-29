using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>
/// Persist private session intensity, arrival time and themes in the existing
/// exact-version schedule. Legacy callers preserve metadata on edits.
/// No member publication or provider behavior is changed in this slice.
/// </summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261129230000_AcademyTrainingScheduleMetadata")]
public sealed class AcademyTrainingScheduleMetadata : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION club.valid_training_schedule_themes(_themes text[])
      RETURNS boolean LANGUAGE sql IMMUTABLE SET search_path=pg_catalog,pg_temp AS $themes$
        SELECT _themes IS NOT NULL AND cardinality(_themes)<=12
          AND coalesce(array_ndims(_themes),1)=1 AND coalesce(array_lower(_themes,1),1)=1
          AND NOT EXISTS(SELECT 1 FROM unnest(_themes) AS t(theme)
            WHERE t.theme IS NULL OR length(t.theme) NOT BETWEEN 1 AND 80
              OR t.theme<>btrim(t.theme) OR t.theme ~ '[[:cntrl:]]')
          AND cardinality(_themes)=(SELECT count(DISTINCT t.theme) FROM unnest(_themes) AS t(theme))
      $themes$;
      REVOKE ALL ON FUNCTION club.valid_training_schedule_themes(text[]) FROM PUBLIC;
      ALTER TABLE club.academy_training_plan_drafts
        ADD COLUMN intensity text NOT NULL DEFAULT '' CHECK(intensity IN ('','low','medium','high')),
        ADD COLUMN arrival_time time without time zone CHECK(arrival_time IS NULL OR
          (arrival_time<=start_time AND extract(second FROM arrival_time)=0)),
        ADD COLUMN themes text[] NOT NULL DEFAULT ARRAY[]::text[] CHECK(club.valid_training_schedule_themes(themes));

      CREATE FUNCTION club.write_admin_academy_training_plan_metadata(
        _digest text,_owner text,_id uuid,_group text,_day date,_start time,
        _duration integer,_title text,_location text,_notes text,
        _expected integer,_archive boolean,_intensity text,_arrival text,_themes text[]
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $plan_write$
      DECLARE
        v_actor uuid;v_session uuid;v_role text;v_version integer;v_status text;
        v_current club.academy_training_plan_drafts%ROWTYPE;
        v_action text;v_snapshot jsonb;v_arrival time;
      BEGIN
        IF _id IS NULL OR _group IS NULL OR length(_group) NOT BETWEEN 1 AND 128
          OR _group ~ '[[:cntrl:]]' OR _day IS NULL
          OR _start IS NULL OR _duration IS NULL
          OR _duration NOT BETWEEN 20 AND 240
          OR _title IS NULL OR length(_title) NOT BETWEEN 1 AND 180
          OR _title<>btrim(_title) OR _title ~ '[[:cntrl:]]'
          OR _location IS NULL OR length(_location)>200
          OR _location ~ '[[:cntrl:]]'
          OR _notes IS NULL OR length(_notes)>2000
          OR _notes ~ '[[:cntrl:]]'
          OR _expected IS NULL OR _expected NOT BETWEEN 0 AND 9999
          OR _archive IS NULL OR (_expected=0 AND _archive)
          OR (_intensity IS NOT NULL AND _intensity NOT IN ('','low','medium','high'))
          OR (_arrival IS NOT NULL AND _arrival<>'' AND _arrival !~ '^([01][0-9]|2[0-3]):[0-5][0-9]
          RAISE EXCEPTION 'training_plan_invalid' USING ERRCODE='22023';
        END IF;
        SELECT actor_id,session_id,actor_role INTO v_actor,v_session,v_role FROM
          club.require_training_draft_actor(_digest,_owner,_group);
        IF v_role='coach' AND (_archive OR NOT club.coach_training_week_allows(_day)) THEN RAISE EXCEPTION 'training_coach_draft_write_denied' USING ERRCODE='42501'; END IF;
        IF NOT EXISTS(SELECT 1 FROM club.academy_groups
          WHERE organization_id=_owner AND id=_group) THEN
          RAISE EXCEPTION 'training_plan_group_denied' USING ERRCODE='42501';
        END IF;
        IF _arrival IS NOT NULL AND _arrival<>'' THEN v_arrival:=_arrival::time; END IF;
        IF v_arrival>_start THEN RAISE EXCEPTION 'training_arrival_after_start' USING ERRCODE='22023'; END IF;
        IF _expected=0 THEN
          IF _archive THEN RAISE EXCEPTION 'cannot_archive_uncreated_plan'
            USING ERRCODE='22023'; END IF;
          INSERT INTO club.academy_training_plan_drafts(
            id,organization_id,group_id,training_day,start_time,
            duration_minutes,title,location,notes,created_by,updated_by,intensity,arrival_time,themes)
          VALUES(_id,_owner,_group,_day,_start,_duration,_title,
            _location,_notes,v_actor,v_actor,coalesce(_intensity,''),v_arrival,coalesce(_themes,ARRAY[]::text[]));
          v_version:=1;v_status:='draft';v_action:='created';
        ELSE
          SELECT * INTO v_current FROM club.academy_training_plan_drafts
            WHERE id=_id AND organization_id=_owner AND group_id=_group FOR UPDATE;
          IF NOT FOUND OR v_current.group_id<>_group OR
            v_current.version<>_expected OR v_current.status<>'draft' THEN
            RAISE EXCEPTION 'training_plan_version_conflict' USING ERRCODE='23505';
          END IF;
          IF v_role='coach' AND (NOT club.coach_training_week_allows(v_current.training_day)
            OR EXISTS(SELECT 1 FROM club.academy_training_plan_approvals WHERE plan_id=_id AND plan_version=_expected)
            OR EXISTS(SELECT 1 FROM club.academy_training_plan_publications WHERE plan_id=_id))
          THEN RAISE EXCEPTION 'training_coach_reviewed_plan_locked' USING ERRCODE='23505'; END IF;
          IF _arrival IS NULL THEN v_arrival:=v_current.arrival_time; END IF;
          IF v_arrival>_start THEN RAISE EXCEPTION 'training_arrival_after_start' USING ERRCODE='22023'; END IF;
          v_status:=CASE WHEN _archive THEN 'archived' ELSE 'draft' END;
          v_action:=CASE WHEN _archive THEN 'archived' ELSE 'updated' END;
          UPDATE club.academy_training_plan_drafts SET
            training_day=_day,start_time=_start,duration_minutes=_duration,
            title=_title,location=_location,notes=_notes,status=v_status,
            intensity=coalesce(_intensity,v_current.intensity),arrival_time=v_arrival,themes=coalesce(_themes,v_current.themes),
            version=version+1,updated_by=v_actor,updated_at=clock_timestamp()
          WHERE id=_id AND version=_expected RETURNING version INTO v_version;
        END IF;
        SELECT jsonb_build_object('id',p.id,'organization_id',p.organization_id,
          'group_id',p.group_id,'day',p.training_day,
          'start_time',to_char(p.start_time,'HH24:MI'),
          'duration_minutes',p.duration_minutes,'title',p.title,
          'location',p.location,'notes',p.notes,'status',p.status,
          'intensity',p.intensity,'arrival_time',to_char(p.arrival_time,'HH24:MI'),'themes',p.themes,
          'version',p.version) INTO v_snapshot
        FROM club.academy_training_plan_drafts p WHERE p.id=_id;
        INSERT INTO club.academy_training_plan_events(
          id,plan_id,version,action,actor_id,snapshot)
        VALUES(gen_random_uuid(),_id,v_version,v_action,v_actor,v_snapshot);
        INSERT INTO audit.security_events(
          id,actor_realm,occurred_at,actor_identity_id,
          device_session_id,action,outcome,organization_id,reason_code)
        VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,
          v_session,'admin.training.plan.'||v_action,'succeeded',
          _owner,'private_unpublished_plan');
        RETURN v_snapshot;
      END $plan_write$;)
          OR (_themes IS NOT NULL AND NOT club.valid_training_schedule_themes(_themes)) THEN
          RAISE EXCEPTION 'training_plan_invalid' USING ERRCODE='22023';
        END IF;
        SELECT actor_id,session_id,actor_role INTO v_actor,v_session,v_role FROM
          club.require_training_draft_actor(_digest,_owner,_group);
        IF v_role='coach' AND (_archive OR NOT club.coach_training_week_allows(_day)) THEN RAISE EXCEPTION 'training_coach_draft_write_denied' USING ERRCODE='42501'; END IF;
        IF NOT EXISTS(SELECT 1 FROM club.academy_groups
          WHERE organization_id=_owner AND id=_group) THEN
          RAISE EXCEPTION 'training_plan_group_denied' USING ERRCODE='42501';
        END IF;
        IF _expected=0 THEN
          IF _archive THEN RAISE EXCEPTION 'cannot_archive_uncreated_plan'
            USING ERRCODE='22023'; END IF;
          INSERT INTO club.academy_training_plan_drafts(
            id,organization_id,group_id,training_day,start_time,
            duration_minutes,title,location,notes,created_by,updated_by)
          VALUES(_id,_owner,_group,_day,_start,_duration,_title,
            _location,_notes,v_actor,v_actor);
          v_version:=1;v_status:='draft';v_action:='created';
        ELSE
          SELECT * INTO v_current FROM club.academy_training_plan_drafts
            WHERE id=_id AND organization_id=_owner AND group_id=_group FOR UPDATE;
          IF NOT FOUND OR v_current.group_id<>_group OR
            v_current.version<>_expected OR v_current.status<>'draft' THEN
            RAISE EXCEPTION 'training_plan_version_conflict' USING ERRCODE='23505';
          END IF;
          IF v_role='coach' AND (NOT club.coach_training_week_allows(v_current.training_day)
            OR EXISTS(SELECT 1 FROM club.academy_training_plan_approvals WHERE plan_id=_id AND plan_version=_expected)
            OR EXISTS(SELECT 1 FROM club.academy_training_plan_publications WHERE plan_id=_id))
          THEN RAISE EXCEPTION 'training_coach_reviewed_plan_locked' USING ERRCODE='23505'; END IF;
          v_status:=CASE WHEN _archive THEN 'archived' ELSE 'draft' END;
          v_action:=CASE WHEN _archive THEN 'archived' ELSE 'updated' END;
          UPDATE club.academy_training_plan_drafts SET
            training_day=_day,start_time=_start,duration_minutes=_duration,
            title=_title,location=_location,notes=_notes,status=v_status,
            version=version+1,updated_by=v_actor,updated_at=clock_timestamp()
          WHERE id=_id AND version=_expected RETURNING version INTO v_version;
        END IF;
        SELECT jsonb_build_object('id',p.id,'organization_id',p.organization_id,
          'group_id',p.group_id,'day',p.training_day,
          'start_time',to_char(p.start_time,'HH24:MI'),
          'duration_minutes',p.duration_minutes,'title',p.title,
          'location',p.location,'notes',p.notes,'status',p.status,
          'version',p.version) INTO v_snapshot
        FROM club.academy_training_plan_drafts p WHERE p.id=_id;
        INSERT INTO club.academy_training_plan_events(
          id,plan_id,version,action,actor_id,snapshot)
        VALUES(gen_random_uuid(),_id,v_version,v_action,v_actor,v_snapshot);
        INSERT INTO audit.security_events(
          id,actor_realm,occurred_at,actor_identity_id,
          device_session_id,action,outcome,organization_id,reason_code)
        VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,
          v_session,'admin.training.plan.'||v_action,'succeeded',
          _owner,'private_unpublished_plan');
        RETURN v_snapshot;
      END $plan_write$;
      REVOKE ALL ON FUNCTION club.write_admin_academy_training_plan_metadata(
        text,text,uuid,text,date,time,integer,text,text,text,integer,boolean,text,text,text[]) FROM PUBLIC;

      CREATE OR REPLACE FUNCTION club.write_admin_academy_training_plan(
        _digest text,_owner text,_id uuid,_group text,_day date,_start time,
        _duration integer,_title text,_location text,_notes text,
        _expected integer,_archive boolean
      ) RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $legacy$
        SELECT club.write_admin_academy_training_plan_metadata(
          _digest,_owner,_id,_group,_day,_start,_duration,_title,_location,_notes,
          _expected,_archive,NULL::text,NULL::text,NULL::text[])
      $legacy$;

      CREATE OR REPLACE FUNCTION club.read_admin_academy_training_plans(
        _digest text,_owner text,_group text,_from date,_to date
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $plan_read$
      DECLARE v_rows jsonb;v_total integer;v_actor uuid;
      BEGIN
        IF _group IS NULL OR length(_group) NOT BETWEEN 1 AND 128
          OR _group ~ '[[:cntrl:]]' OR _from IS NULL OR _to IS NULL
          OR _to<_from OR _to>_from+93 THEN
          RAISE EXCEPTION 'training_plan_filters_invalid' USING ERRCODE='22023';
        END IF;
        SELECT actor_id INTO v_actor FROM club.require_training_draft_actor(_digest,_owner,_group);
        IF NOT EXISTS(SELECT 1 FROM club.academy_groups
          WHERE organization_id=_owner AND id=_group) THEN
          RAISE EXCEPTION 'training_plan_group_denied' USING ERRCODE='42501';
        END IF;
        SELECT count(*) INTO v_total FROM club.academy_training_plan_drafts p
          WHERE p.organization_id=_owner AND p.group_id=_group
            AND p.training_day BETWEEN _from AND _to;
        IF v_total>500 THEN
          RAISE EXCEPTION 'training_plan_list_too_large' USING ERRCODE='54000';
        END IF;
        SELECT coalesce(jsonb_agg(jsonb_build_object(
          'id',p.id,'organization_id',p.organization_id,
          'group_id',p.group_id,'day',p.training_day,
          'start_time',to_char(p.start_time,'HH24:MI'),
          'duration_minutes',p.duration_minutes,'title',p.title,
          'location',p.location,'notes',p.notes,
          'intensity',p.intensity,'arrival_time',to_char(p.arrival_time,'HH24:MI'),'themes',p.themes,
          'status',p.status,'version',p.version,'drill_count',jsonb_array_length(p.drill_snapshots),'delivery_drill_count',jsonb_array_length(club.training_delivery_view(p)->'drills'),'delivery_game_minutes',club.training_delivery_game_minutes(club.training_delivery_view(p)->'drills'),'delivery_complete',club.training_delivery_complete(club.training_delivery_view(p)->'drills',p.duration_minutes),'submitted_version',CASE WHEN EXISTS(SELECT 1 FROM club.academy_training_plan_submissions sub WHERE sub.plan_id=p.id AND sub.plan_version=p.version) THEN p.version ELSE NULL END)
          ORDER BY p.training_day,p.start_time,p.id),'[]'::jsonb)
        INTO v_rows FROM club.academy_training_plan_drafts p
          WHERE p.organization_id=_owner AND p.group_id=_group
            AND p.training_day BETWEEN _from AND _to;
        RETURN jsonb_build_object('organization_id',_owner,
          'group_id',_group,'from',_from,'to',_to,
          'total',v_total,'plans',v_rows);
      END $plan_read$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new System.NotSupportedException("Preserve recorded training metadata and revisions using forward recovery.");
}
