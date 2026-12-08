using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261208235000_TrainingHubAcademyDobCorrectionGate")]
public sealed class TrainingHubAcademyDobCorrectionGate : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(GateSql);
        migrationBuilder.Sql(GuardYouth(StartSql,
            "    AND l.kind='academy_player' AND l.organization_id=v_owner FOR SHARE OF a,l;",
            "training_lesson_start_denied"));
        migrationBuilder.Sql(GuardYouth(ContinueSql,
            "    AND l.kind='academy_player' AND l.organization_id=v_owner FOR SHARE OF a,l,s;",
            "training_lesson_continuation_denied"));
        migrationBuilder.Sql(ReplaceExactly(
            ReplaceExactly(AdultSql,
                "  SELECT p.birth_date_override INTO v_override\n    FROM club.academy_player_private_profiles p",
                "  PERFORM hub.lock_training_academy_dob_read(v_player);\n\n" +
                "  SELECT p.birth_date_override INTO v_override\n    FROM club.academy_player_private_profiles p"),
            "    -- Recheck correction precedence after locking placement. This\n" +
            "    -- does not serialize a first profile insert into an absent row;\n" +
            "    -- a future outward read requires separate concurrency proof.",
            "    -- Recheck correction precedence after locking the approved placement."));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Keep the original routine bodies and their existing ACLs; there
        // is no data, start checkpoint or finish receipt to remove.
        migrationBuilder.Sql(StartSql);
        migrationBuilder.Sql(ContinueSql);
        migrationBuilder.Sql(AdultSql);
        migrationBuilder.Sql("""
          DROP TRIGGER training_academy_dob_insert_gate ON club.academy_player_private_profiles;
          DROP FUNCTION hub.lock_training_academy_dob_insert();
          DROP FUNCTION hub.lock_training_academy_dob_read(text);
          DROP FUNCTION hub.training_academy_dob_key(text);
          """);
    }

    private static string GuardYouth(string sql, string verification, string denial)
    {
        sql = ReplaceExactly(sql, "v_current jsonb;", "v_gate_player text;v_current jsonb;");
        sql = ReplaceExactly(sql, "  v_current:=hub.training_learner_unit(",
            """
              -- Lock this exact holder before the canonical classifier can
              -- lock any existing profile or approved placement row.
              SELECT c.academy_player_id INTO STRICT v_gate_player
                FROM hub.resolve_training_session_candidate(_sid,_generation,_identity,
                  _phone,_role,_expires,v_owner) c WHERE c.kind='academy_player';
              PERFORM hub.lock_training_academy_dob_read(v_gate_player);
              v_current:=hub.training_learner_unit(
            """);
        return ReplaceExactly(sql, verification,
            verification + "\n  IF v_player IS DISTINCT FROM v_gate_player THEN\n" +
            $"    RAISE EXCEPTION '{denial}' USING ERRCODE='42501'; END IF;");
    }

    // These are compile-time, pinned bodies, not rewrites of catalogue text.
    // Normalize anchors so checkout line endings do not affect migration SQL.
    private static string ReplaceExactly(string sql, string original, string replacement)
    {
        sql = sql.ReplaceLineEndings("\n");
        var first = sql.IndexOf(original, StringComparison.Ordinal);
        if (first < 0 || sql.IndexOf(original, first + original.Length, StringComparison.Ordinal) >= 0)
            throw new InvalidOperationException("The pinned Academy DOB migration function body has an invalid anchor.");
        return sql.Replace(original, replacement, StringComparison.Ordinal);
    }

    private const string GateSql = """
      -- The stable player row is already held FOR SHARE by both realms.
      -- Serialize the otherwise un-lockable *first* profile row with private
      -- age decisions, independently of profile rows that already exist.
      CREATE FUNCTION hub.training_academy_dob_key(_player text)
      RETURNS bigint LANGUAGE sql IMMUTABLE STRICT SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $key$
        SELECT hashtextextended('training-academy-dob:lefteria_fc_academy:' || _player,0)
      $key$;
      CREATE FUNCTION hub.lock_training_academy_dob_read(_player text)
      RETURNS void LANGUAGE plpgsql VOLATILE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $read$
      BEGIN
        -- A READ COMMITTED volatile routine can re-read the freshly committed
        -- profile after waiting. A pre-existing transaction snapshot cannot.
        IF _player IS NULL OR _player='' OR current_setting('transaction_isolation')<>'read committed' THEN
          RAISE EXCEPTION 'training_academy_dob_gate_denied' USING ERRCODE='42501';
        END IF;
        PERFORM pg_advisory_xact_lock_shared(hub.training_academy_dob_key(_player));
      END $read$;
      CREATE FUNCTION hub.lock_training_academy_dob_insert()
      RETURNS trigger LANGUAGE plpgsql VOLATILE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $insert$
      BEGIN
        IF NEW.organization_id IS DISTINCT FROM 'lefteria_fc_academy' OR NEW.player_id IS NULL THEN
          RAISE EXCEPTION 'training_academy_dob_gate_denied' USING ERRCODE='42501';
        END IF;
        PERFORM pg_advisory_xact_lock(hub.training_academy_dob_key(NEW.player_id));
        RETURN NEW;
      END $insert$;
      REVOKE ALL ON FUNCTION hub.training_academy_dob_key(text),
        hub.lock_training_academy_dob_read(text),hub.lock_training_academy_dob_insert() FROM PUBLIC;

      -- Includes portrait INSERT ... ON CONFLICT before the conflict tuple
      -- is locked. Do not acquire this key in an UPDATE trigger: existing
      -- changes are serialized by the readers' existing FOR SHARE tuple lock.
      CREATE TRIGGER training_academy_dob_insert_gate
        BEFORE INSERT ON club.academy_player_private_profiles
        FOR EACH ROW EXECUTE FUNCTION hub.lock_training_academy_dob_insert();
      """;

    private const string StartSql = """
      CREATE OR REPLACE FUNCTION hub.start_training_academy_lesson(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _assignment uuid,_expected_version uuid
      ) RETURNS timestamptz LANGUAGE plpgsql VOLATILE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $start$
      DECLARE v_owner CONSTANT text:='lefteria_fc_academy';
        v_current jsonb;v_player text;v_birth date;v_today date;v_now timestamptz;v_started timestamptz;
      BEGIN
        IF _role IS DISTINCT FROM 'player' OR _assignment IS NULL OR _expected_version IS NULL
          THEN RAISE EXCEPTION 'training_lesson_start_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);

        -- The normal database delivery gate, without calling the notice
        -- wrappers that surface or consume a learner's pending notice.
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=v_owner
          WHERE r.singleton AND r.enabled AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_delivery_disabled' USING ERRCODE='55000'; END IF;

        -- The private read acquires the learner transaction lock, rechecks
        -- live enrollment, and verifies the latest attempt and reviewed source.
        -- Its locks remain held through the checkpoint insert.
        v_current:=hub.training_learner_unit(_sid,_generation,_identity,_phone,_role,_expires,
          'read',NULL,NULL,NULL);
        IF v_current->>'status' IS DISTINCT FROM 'released'
          OR (v_current->>'assignment_id')::uuid IS DISTINCT FROM _assignment
          OR (v_current->>'unit_version_id')::uuid IS DISTINCT FROM _expected_version
          OR (v_current->'lesson_completed_at') IS DISTINCT FROM 'null'::jsonb
          THEN RAISE EXCEPTION 'training_lesson_start_denied' USING ERRCODE='42501'; END IF;

        SELECT l.academy_player_id INTO STRICT v_player
          FROM hub.training_learner_units a JOIN hub.training_learners l ON l.id=a.learner_id
          WHERE a.id=_assignment AND a.unit_version_id=_expected_version
            AND l.kind='academy_player' AND l.organization_id=v_owner FOR SHARE OF a,l;

        -- Same private correction/approved placement precedence as the
        -- Academy classifier. No caller-supplied age, profile or clock.
        SELECT p.birth_date_override INTO v_birth
          FROM club.academy_player_private_profiles p
          WHERE p.player_id=v_player AND p.organization_id=v_owner FOR SHARE;
        IF v_birth IS NULL THEN
          SELECT r.applicant_birth_date INTO STRICT v_birth
            FROM academy_intake.registration_placements p
            JOIN academy_intake.registrations r ON r.id=p.registration_id AND r.organization_id=p.organization_id
              AND r.onboarded_player_id=p.player_id AND r.status='approved'
            WHERE p.player_id=v_player AND p.organization_id=v_owner FOR SHARE OF p,r;
        END IF;

        -- Sample once, after all authority locks. A waiter crossing Cyprus
        -- midnight cannot stamp a start for the previous day.
        v_now:=clock_timestamp();
        v_today:=(v_now AT TIME ZONE 'Asia/Nicosia')::date;
        IF _expires<=v_now OR (v_current->>'released_at')::timestamptz>v_now
          OR v_birth IS NULL OR NOT isfinite(v_birth) OR v_birth>v_today
          OR extract(year FROM age(v_today,v_birth)) NOT BETWEEN 6 AND 17
          THEN RAISE EXCEPTION 'training_lesson_start_denied' USING ERRCODE='42501'; END IF;

        -- Retries keep the original timestamp. At/after the cutoff this
        -- command always denies; continuing a started lesson is separate.
        INSERT INTO hub.training_academy_lesson_starts(assignment_id,unit_version_id,started_at)
          VALUES(_assignment,_expected_version,v_now) ON CONFLICT(assignment_id) DO NOTHING;
        SELECT s.started_at INTO STRICT v_started FROM hub.training_academy_lesson_starts s
          WHERE s.assignment_id=_assignment AND s.unit_version_id=_expected_version;
        RETURN v_started;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_lesson_start_denied' USING ERRCODE='42501';
      END $start$;
      """;

    private const string ContinueSql = """
      CREATE OR REPLACE FUNCTION hub.mobile_training_academy_lesson_continue_read(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,
        _assignment uuid,_expected_version uuid
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $continue$
      DECLARE
        v_owner CONSTANT text:='lefteria_fc_academy';
        v_current jsonb;v_lesson jsonb;v_player text;v_birth date;
        v_released timestamptz;v_started timestamptz;v_now timestamptz;v_today date;v_start_day date;
      BEGIN
        IF _role IS DISTINCT FROM 'player' OR _assignment IS NULL OR _expected_version IS NULL
          THEN RAISE EXCEPTION 'training_lesson_continuation_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_identity,_phone,_role,_expires);

        -- Match the start boundary's authorization and lock order. This
        -- function never calls the notice or completion facades.
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=v_owner
          WHERE r.singleton AND r.enabled AND r.academy_lesson_start_enabled
            AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RAISE EXCEPTION 'training_lesson_continuation_disabled' USING ERRCODE='55000'; END IF;

        -- The canonical private read serializes the learner and rechecks
        -- current enrollment, editorial authority, and exact current unit.
        v_current:=hub.training_learner_unit(_sid,_generation,_identity,_phone,_role,_expires,
          'read',NULL,NULL,NULL);
        IF v_current->>'status' IS DISTINCT FROM 'released'
          OR (v_current->>'assignment_id')::uuid IS DISTINCT FROM _assignment
          OR (v_current->>'unit_version_id')::uuid IS DISTINCT FROM _expected_version
          OR (v_current->'lesson_completed_at') IS DISTINCT FROM 'null'::jsonb
          THEN RAISE EXCEPTION 'training_lesson_continuation_denied' USING ERRCODE='42501'; END IF;

        SELECT l.academy_player_id,a.released_at,s.started_at INTO STRICT v_player,v_released,v_started
          FROM hub.training_learner_units a
          JOIN hub.training_learners l ON l.id=a.learner_id
          JOIN hub.training_academy_lesson_starts s ON s.assignment_id=a.id AND s.unit_version_id=a.unit_version_id
          WHERE a.id=_assignment AND a.unit_version_id=_expected_version
            AND l.kind='academy_player' AND l.organization_id=v_owner FOR SHARE OF a,l,s;

        -- Same verified holder, correction precedence and locks as start.
        SELECT p.birth_date_override INTO v_birth
          FROM club.academy_player_private_profiles p
          WHERE p.player_id=v_player AND p.organization_id=v_owner FOR SHARE;
        IF v_birth IS NULL THEN
          SELECT r.applicant_birth_date INTO STRICT v_birth
            FROM academy_intake.registration_placements p
            JOIN academy_intake.registrations r ON r.id=p.registration_id AND r.organization_id=p.organization_id
              AND r.onboarded_player_id=p.player_id AND r.status='approved'
            WHERE p.player_id=v_player AND p.organization_id=v_owner FOR SHARE OF p,r;
        END IF;

        -- One trusted post-lock clock. A later DOB correction cannot turn
        -- a checkpoint made on/after the corrected birthday into youth evidence.
        v_now:=clock_timestamp();
        v_today:=(v_now AT TIME ZONE 'Asia/Nicosia')::date;
        v_start_day:=(v_started AT TIME ZONE 'Asia/Nicosia')::date;
        IF _expires<=v_now OR NOT isfinite(v_released) OR NOT isfinite(v_started)
          OR v_started<v_released OR v_started>v_now
          OR v_birth IS NULL OR NOT isfinite(v_birth) OR v_birth>v_start_day
          OR extract(year FROM age(v_start_day,v_birth)) NOT BETWEEN 6 AND 17
          OR extract(year FROM age(v_today,v_birth))<18
          THEN RAISE EXCEPTION 'training_lesson_continuation_denied' USING ERRCODE='42501'; END IF;

        v_lesson:=v_current->'lesson';
        IF jsonb_typeof(v_lesson->'title') IS DISTINCT FROM 'string'
          OR jsonb_typeof(v_lesson->'body') IS DISTINCT FROM 'string'
          OR jsonb_typeof(v_lesson->'revision_id') IS DISTINCT FROM 'string'
          OR (v_lesson->>'revision_id')::uuid='00000000-0000-0000-0000-000000000000'
          THEN RAISE EXCEPTION 'training_lesson_continuation_invalid' USING ERRCODE='55000'; END IF;
        RETURN jsonb_build_object('assignment_id',_assignment,'unit_version_id',_expected_version,
          'lesson',jsonb_build_object('title',v_lesson->>'title','body',v_lesson->>'body',
            'revision_id',v_lesson->>'revision_id'));
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_lesson_continuation_denied' USING ERRCODE='42501';
      END $continue$;
      """;

    private const string AdultSql = """
      CREATE OR REPLACE FUNCTION hub.assert_training_academy_adult(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS void LANGUAGE plpgsql VOLATILE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $adult$
      DECLARE
        v_owner CONSTANT text:='lefteria_fc_academy';
        v_player text;v_override date;v_registered date;v_birth date;
        v_now timestamptz;v_today date;
      BEGIN
        IF _role IS DISTINCT FROM 'player' OR _expires IS NULL OR NOT isfinite(_expires) THEN
          RAISE EXCEPTION 'training_academy_adult_denied' USING ERRCODE='42501';
        END IF;
        SELECT DISTINCT s.player_id INTO STRICT v_player
          FROM hub.resolve_training_academy_scopes(_sid,_generation,_identity,
            _phone,_role,_expires,v_owner) s;

        SELECT p.birth_date_override INTO v_override
          FROM club.academy_player_private_profiles p
          WHERE p.player_id=v_player AND p.organization_id=v_owner FOR SHARE;
        IF v_override IS NULL THEN
          BEGIN
            SELECT r.applicant_birth_date INTO STRICT v_registered
              FROM academy_intake.registration_placements p
              JOIN academy_intake.registrations r ON r.id=p.registration_id
                AND r.organization_id=p.organization_id
                AND r.onboarded_player_id=p.player_id AND r.status='approved'
              WHERE p.player_id=v_player AND p.organization_id=v_owner FOR SHARE OF p,r;
          EXCEPTION WHEN no_data_found THEN
            v_registered:=NULL;
          END;

          -- Recheck correction precedence after locking placement. This
          -- does not serialize a first profile insert into an absent row;
          -- a future outward read requires separate concurrency proof.
          SELECT p.birth_date_override INTO v_override
            FROM club.academy_player_private_profiles p
            WHERE p.player_id=v_player AND p.organization_id=v_owner FOR SHARE;
        END IF;
        v_birth:=coalesce(v_override,v_registered);
        v_now:=clock_timestamp();
        v_today:=(v_now AT TIME ZONE 'Asia/Nicosia')::date;
        IF _expires<=v_now OR v_birth IS NULL OR NOT isfinite(v_birth)
          OR v_birth>v_today OR extract(year FROM age(v_today,v_birth))<18
        THEN RAISE EXCEPTION 'training_academy_adult_denied' USING ERRCODE='42501'; END IF;
      EXCEPTION WHEN insufficient_privilege OR no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_academy_adult_denied' USING ERRCODE='42501';
      END $adult$;
      """;

}
