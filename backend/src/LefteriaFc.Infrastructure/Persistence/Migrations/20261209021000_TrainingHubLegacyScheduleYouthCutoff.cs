using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209021000_TrainingHubLegacyScheduleYouthCutoff")]
public sealed class TrainingHubLegacyScheduleYouthCutoff : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Private(StartSql,"start_mobile_lesson_schedule"));
        migrationBuilder.Sql(Private(ReadSql,"read_mobile_lesson_deliveries"));
        migrationBuilder.Sql(OldFacade("start_mobile_lesson_schedule"));
        migrationBuilder.Sql(OldFacade("read_mobile_lesson_deliveries"));
        migrationBuilder.Sql(TrackedFacade("start_mobile_lesson_schedule","start_mobile_academy_lesson_schedule"));
        migrationBuilder.Sql(TrackedFacade("read_mobile_lesson_deliveries","read_mobile_academy_lesson_deliveries"));
        migrationBuilder.Sql("""
          REVOKE ALL ON FUNCTION hub.start_mobile_lesson_schedule_private(uuid,text,text,timestamptz,text),
            hub.read_mobile_lesson_deliveries_private(uuid,text,text,timestamptz,text),
            hub.start_mobile_academy_lesson_schedule(uuid,bigint,uuid,text,timestamptz),
            hub.read_mobile_academy_lesson_deliveries(uuid,bigint,uuid,text,timestamptz) FROM PUBLIC;
          """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
          LOCK TABLE hub.training_delivery_release IN ACCESS EXCLUSIVE MODE;
          DO $protect$ BEGIN
            IF EXISTS (SELECT 1 FROM hub.training_delivery_release WHERE academy_youth_cutoff_enabled)
              THEN RAISE EXCEPTION 'training_academy_legacy_schedule_disable_before_rollback';
            END IF;
          END $protect$;
          """);
        migrationBuilder.Sql(StartSql);
        migrationBuilder.Sql(ReadSql);
        migrationBuilder.Sql("""
          DROP FUNCTION hub.start_mobile_academy_lesson_schedule(uuid,bigint,uuid,text,timestamptz);
          DROP FUNCTION hub.read_mobile_academy_lesson_deliveries(uuid,bigint,uuid,text,timestamptz);
          DROP FUNCTION hub.start_mobile_lesson_schedule_private(uuid,text,text,timestamptz,text);
          DROP FUNCTION hub.read_mobile_lesson_deliveries_private(uuid,text,text,timestamptz,text);
          """);
    }

    private static string Private(string sql,string name)
    {
        var entry="CREATE OR REPLACE FUNCTION hub."+name+"(";
        if(!sql.StartsWith(entry,StringComparison.Ordinal) ||
            !sql.Contains("LANGUAGE plpgsql VOLATILE SECURITY DEFINER",StringComparison.Ordinal))
            throw new InvalidOperationException("The pinned legacy schedule routine no longer matches.");
        return sql.Replace(entry,"CREATE FUNCTION hub."+name+"_private(",StringComparison.Ordinal)
            .Replace("LANGUAGE plpgsql VOLATILE SECURITY DEFINER",
                "LANGUAGE plpgsql VOLATILE SECURITY INVOKER",StringComparison.Ordinal);
    }

    // Only the two pinned constant names above can populate these DDL slots.
    // The existing functions retain their exact ACLs and signature/return type.
    private static string OldFacade(string name)=>$$"""
      CREATE OR REPLACE FUNCTION hub.{{name}}(
        _identity uuid,_phone text,_role text,_expires timestamptz,_owner text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $legacy$
      DECLARE v_academy boolean;v_projection jsonb;
      BEGIN
        IF _owner IS NULL OR _role IS NULL THEN
          RAISE EXCEPTION 'learning_schedule_scope_denied' USING ERRCODE='42501'; END IF;
        v_academy:=_owner='lefteria_fc_academy' AND _role='player';
        IF v_academy THEN
          -- Identity before reviewed gate, as for the tracked route.
          PERFORM 1 FROM identity.mobile_identities i WHERE i.id=_identity AND i.normalized_phone=_phone
            AND i.role=_role AND i.is_active FOR SHARE;
          IF NOT FOUND THEN RAISE EXCEPTION 'learning_schedule_scope_denied' USING ERRCODE='42501'; END IF;
          IF hub.training_academy_youth_cutoff_enabled() THEN
            RAISE EXCEPTION 'learning_schedule_tracked_session_required' USING ERRCODE='42501'; END IF;
        END IF;
        v_projection:=hub.{{name}}_private(_identity,_phone,_role,_expires,_owner);
        IF v_academy THEN
          IF hub.training_academy_youth_cutoff_enabled() THEN
            RAISE EXCEPTION 'learning_schedule_tracked_session_required' USING ERRCODE='42501'; END IF;
        END IF;
        RETURN v_projection;
      END $legacy$;
      """;

    private static string TrackedFacade(string original,string name)=>$$"""
      CREATE FUNCTION hub.{{name}}(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $tracked$
      DECLARE v_projection jsonb;
      BEGIN
        PERFORM 1 FROM identity.mobile_identities i WHERE i.id=_identity AND i.normalized_phone=_phone
          AND i.role='player' AND i.is_active FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'learning_schedule_scope_denied' USING ERRCODE='42501'; END IF;
        IF hub.training_academy_youth_cutoff_enabled() THEN
          PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,'player',_expires);
        END IF;
        v_projection:=hub.{{original}}_private(_identity,_phone,'player',_expires,'lefteria_fc_academy');
        IF hub.training_academy_youth_cutoff_enabled() THEN
          -- A request crossing the boundary cannot disclose a notice or
          -- commit a new schedule from the old youth realm.
          PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,'player',_expires);
        END IF;
        RETURN v_projection;
      END $tracked$;
      """;

    private const string StartSql = """
      CREATE OR REPLACE FUNCTION hub.start_mobile_lesson_schedule(
        _identity uuid,_phone text,_role text,_expires timestamptz,_owner text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $schedule_start$
      DECLARE v_lesson jsonb; v_started timestamptz; v_due timestamptz;
      BEGIN
        -- Performs current identity, roster/guardian and organization
        -- authorization before creating a schedule. No role from client.
        v_lesson:=hub.current_mobile_education_lesson(
          _identity,_phone,_role,_expires,_owner);
        IF _role NOT IN ('parent','player') THEN
          RAISE EXCEPTION 'invalid_learning_role' USING ERRCODE='42501';
        END IF;
        IF _owner='lefteria_fc_academy' AND _role='player' THEN
          PERFORM pg_advisory_xact_lock(hashtextextended('training-academy-legacy-source:'||_identity::text,0));
          IF EXISTS(SELECT 1 FROM hub.training_academy_legacy_cutovers WHERE source_identity_id=_identity)
            THEN RAISE EXCEPTION 'academy_learning_has_transferred' USING ERRCODE='42501'; END IF;
        END IF;
        INSERT INTO hub.learning_schedules(
          identity_id,organization_id,viewer_role,audience)
          VALUES(_identity,_owner,_role,_role)
          ON CONFLICT DO NOTHING;
        SELECT started_at,next_due_at INTO v_started,v_due
          FROM hub.learning_schedules WHERE identity_id=_identity
            AND organization_id=_owner AND viewer_role=_role
            AND audience=_role AND enabled;
        IF NOT FOUND THEN
          RAISE EXCEPTION 'schedule_disabled' USING ERRCODE='42501';
        END IF;
        RETURN jsonb_build_object('organization_id',_owner,
          'audience',_role,'started_at',v_started,'next_due_at',v_due,
          'cadence_days',7);
      END $schedule_start$;
      """;

    private const string ReadSql = """
      CREATE OR REPLACE FUNCTION hub.read_mobile_lesson_deliveries(
        _identity uuid,_phone text,_role text,_expires timestamptz,_owner text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $schedule_read$
      DECLARE v_page jsonb; v_item jsonb; v_items jsonb;
      BEGIN
        v_page:=hub.current_mobile_education_lesson(
          _identity,_phone,_role,_expires,_owner);
        v_item:=v_page->'next';
        -- Never expose material that is no longer the recipient's
        -- current approved step after withdrawal, role change or completion.
        SELECT coalesce(jsonb_agg(jsonb_build_object(
          'id',d.id,'queued_at',d.queued_at,'type','lesson_ready',
          'audience',d.audience,'content_id',d.content_id)
          ORDER BY d.queued_at DESC),'[]'::jsonb)
        INTO v_items FROM (
          SELECT d.* FROM hub.learning_delivery_inbox d
          WHERE d.identity_id=_identity AND d.organization_id=_owner
            AND d.viewer_role=_role AND d.audience=_role
            AND v_item IS NOT NULL AND v_item<>'null'::jsonb
            AND d.content_id=(v_item->>'id')::uuid
            AND d.revision_id=(v_item->>'revision_id')::uuid
          ORDER BY queued_at DESC LIMIT 10
        ) d;
        RETURN jsonb_build_object('organization_id',_owner,
          'audience',_role,'items',v_items);
      END $schedule_read$;
      """;
}
