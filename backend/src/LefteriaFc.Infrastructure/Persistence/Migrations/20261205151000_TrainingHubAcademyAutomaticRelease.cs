using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261205151000_TrainingHubAcademyAutomaticRelease")]
public sealed class TrainingHubAcademyAutomaticRelease : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      ALTER TABLE hub.training_delivery_release ADD COLUMN auto_academy_release_enabled boolean NOT NULL DEFAULT false;
      CREATE TABLE hub.training_academy_auto_release (
        learner_id uuid PRIMARY KEY REFERENCES hub.training_enrollments(learner_id) ON DELETE RESTRICT,
        identity_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE RESTRICT,
        enabled boolean NOT NULL,
        changed_at timestamptz NOT NULL CHECK(isfinite(changed_at)),
        next_check_at timestamptz NOT NULL CHECK(isfinite(next_check_at))
      );
      CREATE INDEX training_academy_auto_release_due ON hub.training_academy_auto_release(next_check_at,learner_id) WHERE enabled;
      ALTER TABLE hub.training_academy_auto_release ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_academy_auto_release FROM PUBLIC;

      CREATE FUNCTION hub.training_academy_auto_release_gate()
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $gate$
      BEGIN
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
            AND g.organization_id='lefteria_fc_academy'
          WHERE r.singleton AND r.enabled AND r.auto_academy_release_enabled AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        RETURN FOUND;
      END $gate$;

      -- The same Academy player must retain the canonical identity that opted
      -- in. Do not initialize a first week or take over an unreviewed legacy track.
      -- Worker subject proof only; this does not impersonate a session or
      -- grant anyone access to a player profile. Preserve the same current
      -- canonical contact, scope, age and position rules as the mobile read.
      CREATE FUNCTION hub.training_auto_academy_authority(
        _player text,_policy integer,_band text,_position text
      ) RETURNS uuid LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $authority$
      DECLARE v_owner CONSTANT text:='lefteria_fc_academy';
        v_today date:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        v_identity uuid;v_primary text;v_group text;v_count integer:=0;
        v_policy integer;v_reference date;v_override date;v_registered date;v_birth date;
        v_roster_position text;v_specialization text;v_current_position text;v_current_band text;
      BEGIN
        SELECT i.id,p.primary_academy_group_id,p.position INTO STRICT v_identity,v_primary,v_roster_position
          FROM club.players p
          JOIN identity.mobile_record_links l ON l.collection='players' AND l.record_id=p.id
            AND l.role='player' AND l.kind='player_own'
          JOIN identity.mobile_identities i ON i.id=l.identity_id AND i.normalized_phone=l.normalized_phone
            AND i.role='player' AND i.is_active AND i.normalized_phone~'^[1-9][0-9]{7,14}$'
          JOIN identity.canonical_contact_bindings b ON b.collection=l.collection AND b.kind=l.kind
            AND b.source_id=l.record_id AND b.normalized_phone=i.normalized_phone
          WHERE p.id=_player AND p.organization_id=v_owner AND p.team_type='Academy'
            AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
          FOR SHARE OF i,l,b,p NOWAIT;

        -- The locked Academy player is the roster writer's serialization
        -- anchor. Reject the entire learner if any current group loses scope.
        PERFORM 1 FROM club.player_academy_groups m
          WHERE m.organization_id=v_owner AND m.player_id=_player FOR SHARE NOWAIT;
        FOR v_group IN
          SELECT membership.group_id FROM (
            SELECT v_primary AS group_id WHERE v_primary IS NOT NULL
            UNION
            SELECT a.academy_group_id::text FROM club.player_academy_groups a
              WHERE a.organization_id=v_owner AND a.player_id=_player
          ) membership ORDER BY membership.group_id
        LOOP
          PERFORM 1 FROM club.academy_group_location_assignments a
            JOIN club.academy_groups g ON g.id=a.group_id AND g.organization_id=a.organization_id
            JOIN club.football_cities c ON c.id=a.city_id AND c.is_active
            JOIN club.football_locations l ON l.id=a.location_id AND l.city_id=a.city_id AND l.is_active
            JOIN club.football_operational_scopes s ON s.id=a.scope_id
              AND s.organization_id=a.organization_id AND s.academy_city_id=a.city_id
            WHERE a.organization_id=v_owner AND a.group_id=v_group
            FOR SHARE OF a,g,c,l,s NOWAIT;
          IF NOT FOUND THEN RETURN NULL; END IF;
          v_count:=v_count+1;
        END LOOP;
        IF v_count=0 THEN RETURN NULL; END IF;

        SELECT p.version,p.age_reference_date INTO STRICT v_policy,v_reference FROM hub.training_age_policies p
          JOIN identity.admin_accounts reviewer ON reviewer.id=p.reviewed_by
          JOIN identity.admin_organization_grants grant_row
            ON grant_row.admin_account_id=reviewer.id AND grant_row.organization_id=v_owner
          WHERE p.enabled AND v_today BETWEEN p.season_start AND p.season_end
            AND p.reviewed_at<=clock_timestamp()
            AND reviewer.is_active AND reviewer.role='super_admin' AND NOT reviewer.invite_pending
          FOR SHARE OF p,reviewer,grant_row NOWAIT;
        IF v_policy IS DISTINCT FROM _policy THEN RETURN NULL; END IF;
        PERFORM 1 FROM hub.training_age_policy_bands b WHERE b.policy_version=_policy FOR SHARE NOWAIT;
        IF (SELECT count(*) FROM hub.training_age_policy_bands b WHERE b.policy_version=_policy)<>13
          THEN RETURN NULL; END IF;

        SELECT a.birth_date_override INTO v_override FROM club.academy_player_private_profiles a
          WHERE a.player_id=_player AND a.organization_id=v_owner FOR SHARE NOWAIT;
        IF v_override IS NULL THEN
          SELECT i.applicant_birth_date INTO STRICT v_registered FROM academy_intake.registration_placements p
            JOIN academy_intake.registrations i ON i.id=p.registration_id AND i.organization_id=p.organization_id
              AND i.onboarded_player_id=p.player_id AND i.status='approved'
            WHERE p.player_id=_player AND p.organization_id=v_owner FOR SHARE OF p,i NOWAIT;
        END IF;
        v_birth:=coalesce(v_override,v_registered);
        IF v_birth IS NULL OR NOT isfinite(v_birth) OR v_birth>v_today OR v_birth>v_reference
          OR extract(year FROM age(v_today,v_birth)) NOT BETWEEN 6 AND 18
          THEN RETURN NULL; END IF;
        SELECT b.age_band INTO STRICT v_current_band FROM hub.training_age_policy_bands b
          WHERE b.policy_version=_policy AND b.age_years=extract(year FROM age(v_reference,v_birth))::integer;
        IF v_current_band IS DISTINCT FROM _band THEN RETURN NULL; END IF;
        SELECT s.specialization INTO v_specialization FROM hub.player_learning_specializations s
          WHERE s.organization_id=v_owner AND s.player_id=_player AND s.roster_position=v_roster_position
          FOR SHARE NOWAIT;
        v_current_position:=coalesce(v_specialization,CASE v_roster_position
          WHEN 'Goalkeeper' THEN 'goalkeeper' WHEN 'Defender' THEN 'defender'
          WHEN 'Midfielder' THEN 'midfielder' ELSE 'all' END);
        IF v_current_position IS DISTINCT FROM _position THEN RETURN NULL; END IF;
        RETURN v_identity;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN RETURN NULL;
      END $authority$;

      CREATE FUNCTION hub.training_academy_auto_legacy_clear(_learner uuid,_identity uuid)
      RETURNS boolean LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $legacy$
        SELECT NOT EXISTS(SELECT 1 FROM hub.learning_schedules s
            WHERE s.identity_id=_identity AND s.organization_id='lefteria_fc_academy'
              AND s.viewer_role='player' AND s.audience='player' AND s.enabled)
          AND (EXISTS(SELECT 1 FROM hub.training_academy_legacy_cutovers c
            WHERE c.learner_id=_learner AND c.source_identity_id=_identity)
            OR (NOT EXISTS(SELECT 1 FROM hub.training_legacy_links l WHERE l.learner_id=_learner)
              AND NOT EXISTS(SELECT 1 FROM hub.learning_schedules s WHERE s.identity_id=_identity
                AND s.organization_id='lefteria_fc_academy' AND s.viewer_role='player' AND s.audience='player')
              AND NOT EXISTS(SELECT 1 FROM hub.player_quiz_tracks t WHERE t.identity_id=_identity
                AND t.organization_id='lefteria_fc_academy')
              AND NOT EXISTS(SELECT 1 FROM hub.player_quiz_attempts a WHERE a.identity_id=_identity
                AND a.organization_id='lefteria_fc_academy')
              AND NOT EXISTS(SELECT 1 FROM hub.education_completions c WHERE c.identity_id=_identity
                AND c.organization_id='lefteria_fc_academy' AND c.viewer_role='player' AND c.audience='player')));
      $legacy$;

      CREATE FUNCTION hub.process_due_training_academy_auto_release(_limit integer)
      RETURNS integer LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $worker$
      DECLARE q record;v_count integer:=0;v_now timestamptz;v_id uuid;v_clock jsonb;v_lesson timestamptz;v_grade timestamptz;
        v_previous hub.training_learner_units%ROWTYPE;v_unit hub.training_unit_versions%ROWTYPE;v_next hub.training_unit_versions%ROWTYPE;
      BEGIN
        IF _limit IS NULL OR _limit NOT BETWEEN 1 AND 50
          THEN RAISE EXCEPTION 'training_auto_release_batch_invalid' USING ERRCODE='22023'; END IF;
        IF NOT hub.training_academy_auto_release_gate() THEN RETURN 0; END IF;
        FOR q IN
          SELECT p.learner_id,p.identity_id,l.academy_player_id
          FROM hub.training_academy_auto_release p JOIN hub.training_learners l ON l.id=p.learner_id
          WHERE p.enabled AND p.next_check_at<=clock_timestamp()
            AND l.organization_id='lefteria_fc_academy' AND l.kind='academy_player'
          ORDER BY p.next_check_at,p.learner_id LIMIT _limit FOR UPDATE OF p SKIP LOCKED
        LOOP
          BEGIN
            -- Skip conflicting readers and writes rather than reorder waits.
            -- Manual advancement and worker issuance serialize on the same learner lock.
            IF NOT pg_try_advisory_xact_lock(hashtextextended('training-learner-unit:'||q.learner_id::text,0))
              THEN CONTINUE; END IF;
            IF NOT pg_try_advisory_xact_lock(hashtextextended('training-academy-legacy-source:'||q.identity_id::text,0))
              THEN CONTINUE; END IF;
            UPDATE hub.training_academy_auto_release SET next_check_at=clock_timestamp()+interval '15 minutes'
              WHERE learner_id=q.learner_id;
            SELECT * INTO v_previous FROM hub.training_learner_units WHERE learner_id=q.learner_id
              ORDER BY unit_number DESC,attempt DESC LIMIT 1;
            IF NOT FOUND OR v_previous.unit_number>=520 THEN CONTINUE; END IF;
            PERFORM 1 FROM hub.training_enrollments e WHERE e.learner_id=q.learner_id FOR SHARE NOWAIT;
            IF NOT FOUND THEN CONTINUE; END IF;
            SELECT * INTO STRICT v_unit FROM hub.training_unit_versions WHERE id=v_previous.unit_version_id;
            v_now:=clock_timestamp();
            IF v_now<v_previous.released_at+interval '168 hours' THEN
              UPDATE hub.training_academy_auto_release SET next_check_at=v_previous.released_at+interval '168 hours'
                WHERE learner_id=q.learner_id;
              CONTINUE;
            END IF;
            SELECT c.completed_at,g.submitted_at INTO v_lesson,v_grade
              FROM hub.training_unit_lesson_completions c JOIN hub.training_unit_assessments g USING (assignment_id,unit_version_id)
              WHERE c.assignment_id=v_previous.id AND c.unit_version_id=v_unit.id;
            IF NOT FOUND THEN CONTINUE; END IF;
            v_clock:=hub.training_unit_clock(v_previous.released_at,v_lesson,v_grade,v_now);
            IF (v_clock->>'next_ready')::boolean IS DISTINCT FROM true
              THEN CONTINUE; END IF;
            IF hub.training_auto_academy_authority(q.academy_player_id,v_unit.policy_version,v_unit.age_band,
                v_unit.position) IS DISTINCT FROM q.identity_id
              OR NOT hub.training_academy_auto_legacy_clear(q.learner_id,q.identity_id)
              THEN CONTINUE; END IF;
            IF NOT pg_try_advisory_xact_lock(hashtextextended('training-unit:'||v_unit.policy_version||':'||v_unit.age_band||
                ':'||v_unit.locale||':'||v_unit.position||':'||v_unit.unit_number,0))
              THEN CONTINUE; END IF;
            PERFORM 1 FROM hub.content WHERE id=v_unit.lesson_content_id FOR SHARE NOWAIT;
            IF hub.current_training_unit_version(v_unit.policy_version,v_unit.age_band,v_unit.locale,v_unit.position,
                 v_unit.unit_number) IS DISTINCT FROM v_unit.id THEN CONTINUE; END IF;
            IF NOT pg_try_advisory_xact_lock(hashtextextended('training-unit:'||v_unit.policy_version||':'||v_unit.age_band||
                ':'||v_unit.locale||':'||v_unit.position||':'||(v_unit.unit_number+1),0))
              THEN CONTINUE; END IF;
            v_id:=hub.current_training_unit_version(v_unit.policy_version,v_unit.age_band,v_unit.locale,v_unit.position,v_unit.unit_number+1);
            IF v_id IS NULL THEN CONTINUE; END IF;
            SELECT * INTO STRICT v_next FROM hub.training_unit_versions WHERE id=v_id;
            PERFORM 1 FROM hub.content WHERE id=v_next.lesson_content_id FOR SHARE NOWAIT;
            IF hub.current_training_unit_version(v_unit.policy_version,v_unit.age_band,v_unit.locale,v_unit.position,
                v_unit.unit_number+1) IS DISTINCT FROM v_id THEN CONTINUE; END IF;

            -- Check authority including current clock-based expiry at commit.
            IF hub.training_auto_academy_authority(q.academy_player_id,v_unit.policy_version,v_unit.age_band,
                v_unit.position) IS DISTINCT FROM q.identity_id THEN CONTINUE; END IF;
            v_now:=clock_timestamp();
            INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)
              VALUES(q.learner_id,v_id,v_unit.unit_number+1,v_now);
            UPDATE hub.training_academy_auto_release SET next_check_at=v_now+interval '168 hours'
              WHERE learner_id=q.learner_id;
            v_count:=v_count+1;
          EXCEPTION WHEN lock_not_available THEN
            CONTINUE;
          END;
        END LOOP;
        RETURN v_count;
      END $worker$;

      CREATE FUNCTION hub.mobile_training_academy_auto_preference(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,_enabled boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $consent$
      DECLARE v_enrollment jsonb;v_learner uuid;v_available boolean;v_enabled boolean;v_now timestamptz;
      BEGIN
        IF _role IS DISTINCT FROM 'player' THEN RAISE EXCEPTION 'training_auto_release_denied' USING ERRCODE='42501'; END IF;
        -- Reuse the primary release gate and session/eligibility boundary.
        PERFORM hub.mobile_training_delivery(_sid,_generation,_identity,_phone,_role,_expires,'read',NULL,NULL,NULL,NULL);
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled'
          THEN RAISE EXCEPTION 'training_auto_release_denied' USING ERRCODE='42501'; END IF;
        v_learner:=(v_enrollment->>'learner_id')::uuid;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-learner-unit:'||v_learner::text,0));
        PERFORM pg_advisory_xact_lock(hashtextextended('training-academy-legacy-source:'||_identity::text,0));
        v_now:=clock_timestamp();
        IF _expires<=v_now THEN RAISE EXCEPTION 'training_auto_release_denied' USING ERRCODE='42501'; END IF;
        v_available:=hub.training_academy_auto_release_gate()
          AND hub.training_academy_auto_legacy_clear(v_learner,_identity)
          AND (v_enrollment->>'classification_changed')::boolean IS FALSE;
        IF _enabled IS TRUE AND NOT v_available
          THEN RAISE EXCEPTION 'training_auto_release_unavailable' USING ERRCODE='55000'; END IF;
        IF _enabled IS NOT NULL THEN
          INSERT INTO hub.training_academy_auto_release AS pref(learner_id,identity_id,enabled,changed_at,next_check_at)
            VALUES(v_learner,_identity,_enabled,v_now,v_now) ON CONFLICT(learner_id) DO UPDATE
            SET identity_id=EXCLUDED.identity_id,enabled=EXCLUDED.enabled,changed_at=EXCLUDED.changed_at,next_check_at=EXCLUDED.next_check_at
            WHERE pref.identity_id IS DISTINCT FROM EXCLUDED.identity_id OR pref.enabled IS DISTINCT FROM EXCLUDED.enabled;
        END IF;
        SELECT p.enabled INTO v_enabled FROM hub.training_academy_auto_release p WHERE p.learner_id=v_learner AND p.identity_id=_identity;
        RETURN jsonb_build_object('status','auto_release_preferences','available',v_available,'enabled',coalesce(v_enabled,false));
      END $consent$;

      REVOKE ALL ON FUNCTION hub.training_academy_auto_release_gate(),hub.training_auto_academy_authority(text,integer,text,text),hub.training_academy_auto_legacy_clear(uuid,uuid),
        hub.process_due_training_academy_auto_release(integer),
        hub.mobile_training_academy_auto_preference(uuid,bigint,uuid,text,text,timestamptz,boolean) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_academy_auto_release)
          THEN RAISE EXCEPTION 'training_academy_auto_release_preferences_require_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.process_due_training_academy_auto_release(integer),
        hub.mobile_training_academy_auto_preference(uuid,bigint,uuid,text,text,timestamptz,boolean),
        hub.training_auto_academy_authority(text,integer,text,text),hub.training_academy_auto_legacy_clear(uuid,uuid),hub.training_academy_auto_release_gate();
      DROP TABLE hub.training_academy_auto_release;
      ALTER TABLE hub.training_delivery_release DROP COLUMN auto_academy_release_enabled;
      """);
}
