using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209014000_TrainingHubLegacyEducationYouthCutoff")]
public sealed class TrainingHubLegacyEducationYouthCutoff : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Patch(CompleteSql,
            "CREATE OR REPLACE FUNCTION hub.complete_mobile_next_education(",
            "CREATE FUNCTION hub.complete_mobile_next_education_private(",
            "LANGUAGE plpgsql VOLATILE SECURITY DEFINER",
            "LANGUAGE plpgsql VOLATILE SECURITY INVOKER"));
        migrationBuilder.Sql(Patch(ReadSql,
            "BEGIN", "DECLARE v_page jsonb;\nBEGIN",
            "  RETURN hub.current_mobile_education_lesson(",
            OldAcademyReadLock + "\n" + OldAcademyDeny + "\n  v_page:=hub.current_mobile_education_lesson(",
            "END $education_read$;", OldAcademyDeny + "\n  RETURN v_page;\nEND $education_read$;"));
        migrationBuilder.Sql(Patch(CompleteSql,
            "  v_page:=hub.current_mobile_education_lesson(",
            OldAcademyDeny + "\n  v_page:=hub.current_mobile_education_lesson(",
            "  RETURN jsonb_build_object('organization_id',_owner,",
            OldAcademyDeny + "\n  RETURN jsonb_build_object('organization_id',_owner,"));
        migrationBuilder.Sql(TrackedSql);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Never restore signature-only access while the policy is enabled.
        migrationBuilder.Sql("""
          LOCK TABLE hub.training_delivery_release IN ACCESS EXCLUSIVE MODE;
          DO $protect$ BEGIN
            IF EXISTS (SELECT 1 FROM hub.training_delivery_release WHERE academy_youth_cutoff_enabled)
              THEN RAISE EXCEPTION 'training_academy_legacy_education_disable_before_rollback';
            END IF;
          END $protect$;
          """);
        migrationBuilder.Sql(ReadSql);
        migrationBuilder.Sql(CompleteSql);
        migrationBuilder.Sql("""
          DROP FUNCTION hub.read_mobile_academy_next_education(uuid,bigint,uuid,text,timestamptz);
          DROP FUNCTION hub.complete_mobile_academy_next_education(uuid,bigint,uuid,text,timestamptz,uuid,uuid);
          DROP FUNCTION hub.complete_mobile_next_education_private(uuid,text,text,timestamptz,text,uuid,uuid);
          """);
    }

    private static string Patch(string sql, params string[] edits)
    {
        for (var i = 0; i < edits.Length; i += 2)
        {
            var first = sql.IndexOf(edits[i], StringComparison.Ordinal);
            if (first < 0 || sql.IndexOf(edits[i], first + edits[i].Length, StringComparison.Ordinal) >= 0)
                throw new InvalidOperationException("The pinned legacy education routine no longer matches.");
            sql = sql.Replace(edits[i], edits[i + 1], StringComparison.Ordinal);
        }
        return sql;
    }

    private const string OldAcademyReadLock = """
        IF _owner='lefteria_fc_academy' AND _role='player' THEN
          -- Keep the same identity -> release order as tracked delivery.
          PERFORM 1 FROM identity.mobile_identities i
            WHERE i.id=_identity AND i.normalized_phone=_phone AND i.role=_role AND i.is_active FOR SHARE;
          IF NOT FOUND THEN RAISE EXCEPTION 'education_identity_denied' USING ERRCODE='42501'; END IF;
        END IF;
        """;

    private const string OldAcademyDeny = """
        IF _owner='lefteria_fc_academy' AND _role='player' THEN
          IF hub.training_academy_youth_cutoff_enabled() THEN
            RAISE EXCEPTION 'education_tracked_session_required' USING ERRCODE='42501';
          END IF;
        END IF;
        """;

    private const string TrackedSql = """
      REVOKE ALL ON FUNCTION hub.complete_mobile_next_education_private(uuid,text,text,timestamptz,text,uuid,uuid)
        FROM PUBLIC;

      CREATE FUNCTION hub.read_mobile_academy_next_education(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $read$
      DECLARE v_gate boolean;v_page jsonb;
      BEGIN
        PERFORM 1 FROM identity.mobile_identities i
          WHERE i.id=_identity AND i.normalized_phone=_phone AND i.role='player' AND i.is_active FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'education_identity_denied' USING ERRCODE='42501'; END IF;
        v_gate:=hub.training_academy_youth_cutoff_enabled();
        IF v_gate THEN
          PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,'player',_expires);
        END IF;
        v_page:=hub.current_mobile_education_lesson(_identity,_phone,'player',_expires,'lefteria_fc_academy');
        IF hub.training_academy_youth_cutoff_enabled() THEN
          -- A late change or a waiter crossing Cyprus midnight must not
          -- disclose a lesson. The exact profile and authority remain locked.
          PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,'player',_expires);
        END IF;
        RETURN v_page;
      END $read$;

      CREATE FUNCTION hub.complete_mobile_academy_next_education(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_expires timestamptz,_content uuid,_revision uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $complete$
      DECLARE v_gate boolean;v_receipt jsonb;
      BEGIN
        IF _content IS NULL OR _revision IS NULL THEN
          RAISE EXCEPTION 'education_invalid_completion' USING ERRCODE='22023';
        END IF;
        -- The old completion owns an exclusive identity-row lock. Take it
        -- before the shared session/age checks to avoid concurrent upgrades.
        PERFORM 1 FROM identity.mobile_identities i
          WHERE i.id=_identity AND i.normalized_phone=_phone AND i.role='player' AND i.is_active FOR UPDATE;
        IF NOT FOUND THEN RAISE EXCEPTION 'education_identity_denied' USING ERRCODE='42501'; END IF;
        v_gate:=hub.training_academy_youth_cutoff_enabled();
        IF v_gate THEN
          PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,'player',_expires);
        END IF;
        v_receipt:=hub.complete_mobile_next_education_private(
          _identity,_phone,'player',_expires,'lefteria_fc_academy',_content,_revision);
        IF hub.training_academy_youth_cutoff_enabled() THEN
          PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,'player',_expires);
        END IF;
        RETURN v_receipt;
      END $complete$;

      REVOKE ALL ON FUNCTION hub.read_mobile_academy_next_education(uuid,bigint,uuid,text,timestamptz),
        hub.complete_mobile_academy_next_education(uuid,bigint,uuid,text,timestamptz,uuid,uuid) FROM PUBLIC;
      """;

    private const string ReadSql = """
      CREATE OR REPLACE FUNCTION hub.read_mobile_next_education(
        _identity uuid,_phone text,_role text,_expires timestamptz,_owner text
      ) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp
      AS $education_read$
      BEGIN
        RETURN hub.current_mobile_education_lesson(
          _identity,_phone,_role,_expires,_owner);
      END $education_read$;
      """;

    private const string CompleteSql = """
      CREATE OR REPLACE FUNCTION hub.complete_mobile_next_education(
        _identity uuid,_phone text,_role text,_expires timestamptz,
        _owner text,_content uuid,_revision uuid
      ) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp
      AS $education_complete$
      DECLARE v_page jsonb; v_lesson jsonb;
      BEGIN
        IF _content IS NULL OR _revision IS NULL THEN
          RAISE EXCEPTION 'education_invalid_completion' USING ERRCODE='22023';
        END IF;
        -- Lock the exact identity row for the entire transaction,
        -- including the subsequent eligibility check and insert.
        PERFORM 1 FROM identity.mobile_identities i
          WHERE i.id=_identity AND i.normalized_phone=_phone
            AND i.role=_role AND i.is_active
          FOR UPDATE;
        IF NOT FOUND THEN
          RAISE EXCEPTION 'education_identity_denied' USING ERRCODE='42501';
        END IF;
        v_page:=hub.current_mobile_education_lesson(
          _identity,_phone,_role,_expires,_owner);
        v_lesson:=v_page->'next';
        IF v_lesson IS NULL OR v_lesson='null'::jsonb
          OR (v_lesson->>'id')::uuid<>_content
          OR (v_lesson->>'revision_id')::uuid<>_revision
        THEN
          RAISE EXCEPTION 'education_completion_conflict' USING ERRCODE='40001';
        END IF;
        INSERT INTO hub.education_completions(
          identity_id,organization_id,viewer_role,audience,content_id,revision_id)
        VALUES (_identity,_owner,_role,_role,_content,_revision);
        RETURN jsonb_build_object('organization_id',_owner,
          'audience',_role,'completed_id',_content,
          'completed_revision_id',_revision);
      END $education_complete$;
      """;
}
