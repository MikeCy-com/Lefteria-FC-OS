using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209025000_TrainingHubAcademyLegacyScheduleCutoff")]
public sealed class TrainingHubAcademyLegacyScheduleCutoff : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
          CREATE FUNCTION hub.training_academy_legacy_schedule_is_youth(_birth date,_today date)
          RETURNS boolean LANGUAGE sql IMMUTABLE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $age$
            SELECT CASE WHEN _birth IS NULL OR NOT isfinite(_birth) OR _birth>_today
                OR _birth<(_today-interval '19 years')::date THEN false
              ELSE coalesce(extract(year FROM age(_today::timestamp,_birth::timestamp)) BETWEEN 6 AND 17,false) END
          $age$;

          -- An unlocked indexed candidate hint only. The worker reauthorizes
          -- both identity and date under real locks before any side effect.
          CREATE FUNCTION hub.training_academy_legacy_schedule_birth_hint(_identity uuid)
          RETURNS date LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $hint$
            SELECT CASE WHEN count(*)=1 THEN min(coalesce(x.birth_date_override,r.applicant_birth_date)) END
            FROM identity.mobile_identities i
            JOIN identity.mobile_record_links l ON l.identity_id=i.id AND l.role='player'
              AND l.normalized_phone=i.normalized_phone AND l.collection='players' AND l.kind='player_own'
            JOIN identity.canonical_contact_bindings b ON b.collection=l.collection AND b.kind=l.kind
              AND b.source_id=l.record_id AND b.normalized_phone=i.normalized_phone
            JOIN club.players p ON p.id=l.record_id AND p.organization_id='lefteria_fc_academy'
              AND p.team_type='Academy' AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
            LEFT JOIN club.academy_player_private_profiles x ON x.player_id=p.id AND x.organization_id=p.organization_id
            LEFT JOIN academy_intake.registration_placements z ON z.player_id=p.id AND z.organization_id=p.organization_id
            LEFT JOIN academy_intake.registrations r ON r.id=z.registration_id
              AND r.organization_id=z.organization_id AND r.onboarded_player_id=z.player_id AND r.status='approved'
            WHERE i.id=_identity AND i.role='player' AND i.is_active AND i.normalized_phone~'^[1-9][0-9]{7,14}$'
          $hint$;

          CREATE FUNCTION hub.try_training_academy_legacy_schedule_birth(_identity uuid)
          RETURNS date LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $birth$
          DECLARE v_owner CONSTANT text:='lefteria_fc_academy';
            v_player text;v_primary text;v_group text;v_count integer:=0;v_birth date;
          BEGIN
            SELECT p.id,p.primary_academy_group_id INTO STRICT v_player,v_primary
              FROM identity.mobile_identities i
              JOIN identity.mobile_record_links l ON l.identity_id=i.id AND l.role='player'
                AND l.normalized_phone=i.normalized_phone AND l.collection='players' AND l.kind='player_own'
              JOIN identity.canonical_contact_bindings b ON b.collection=l.collection AND b.kind=l.kind
                AND b.source_id=l.record_id AND b.normalized_phone=i.normalized_phone
              JOIN club.players p ON p.id=l.record_id AND p.organization_id=v_owner
                AND p.team_type='Academy' AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
              WHERE i.id=_identity AND i.role='player' AND i.is_active AND i.normalized_phone~'^[1-9][0-9]{7,14}$'
              FOR SHARE OF i,l,b,p NOWAIT;
            PERFORM 1 FROM club.player_academy_groups m
              WHERE m.organization_id=v_owner AND m.player_id=v_player FOR SHARE NOWAIT;
            FOR v_group IN
              SELECT membership.group_id FROM (
                SELECT v_primary AS group_id WHERE v_primary IS NOT NULL
                UNION
                SELECT m.academy_group_id::text FROM club.player_academy_groups m
                  WHERE m.organization_id=v_owner AND m.player_id=v_player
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
            IF v_count=0 OR NOT pg_try_advisory_xact_lock_shared(hub.training_academy_dob_key(v_player))
              THEN RETURN NULL; END IF;

            SELECT p.birth_date_override INTO v_birth
              FROM club.academy_player_private_profiles p
              WHERE p.player_id=v_player AND p.organization_id=v_owner FOR SHARE NOWAIT;
            IF v_birth IS NULL THEN
              SELECT r.applicant_birth_date INTO STRICT v_birth
                FROM academy_intake.registration_placements z
                JOIN academy_intake.registrations r ON r.id=z.registration_id
                  AND r.organization_id=z.organization_id AND r.onboarded_player_id=z.player_id AND r.status='approved'
                WHERE z.player_id=v_player AND z.organization_id=v_owner FOR SHARE OF z,r NOWAIT;
            END IF;
            RETURN v_birth;
          EXCEPTION WHEN no_data_found OR too_many_rows THEN RETURN NULL;
          END $birth$;
          REVOKE ALL ON FUNCTION hub.training_academy_legacy_schedule_is_youth(date,date),
            hub.training_academy_legacy_schedule_birth_hint(uuid),
            hub.try_training_academy_legacy_schedule_birth(uuid) FROM PUBLIC;
        """);
        migrationBuilder.Sql(WorkerWithCutoff);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
          LOCK TABLE hub.training_delivery_release IN ACCESS EXCLUSIVE MODE;
          DO $protect$ BEGIN
            IF EXISTS (SELECT 1 FROM hub.training_delivery_release WHERE academy_youth_cutoff_enabled)
              THEN RAISE EXCEPTION 'training_academy_legacy_schedule_cutoff_disable_before_rollback';
            END IF;
          END $protect$;
          """);
        migrationBuilder.Sql(OriginalWorker);
        migrationBuilder.Sql("""
          DROP FUNCTION hub.try_training_academy_legacy_schedule_birth(uuid);
          DROP FUNCTION hub.training_academy_legacy_schedule_birth_hint(uuid);
          DROP FUNCTION hub.training_academy_legacy_schedule_is_youth(date,date);
          """);
    }

    private const string WorkerWithCutoff = """
          CREATE OR REPLACE FUNCTION hub.process_due_mobile_lesson_schedules(_limit integer)
          RETURNS integer LANGUAGE plpgsql VOLATILE SECURITY DEFINER
          SET search_path=pg_catalog,pg_temp AS $schedule_work$
          DECLARE item record; v_phone text; v_page jsonb; v_next jsonb;
            processed integer:=0; v_now timestamptz:=clock_timestamp();
            v_cutoff boolean; v_review_ok boolean:=true; v_protected boolean; v_issued boolean;
            v_scan_today date; v_birth date;
          BEGIN
            -- Reject explicit NULL as well: LIMIT NULL is unbounded, and
            -- only valid batches retain the previous gate-off behavior.
            IF _limit IS NULL OR _limit NOT BETWEEN 1 AND 50 THEN
              RAISE EXCEPTION 'invalid_schedule_batch' USING ERRCODE='22023';
            END IF;
            BEGIN
              v_cutoff:=hub.training_academy_youth_cutoff_enabled();
            EXCEPTION WHEN object_not_in_prerequisite_state THEN
              -- An entered but unusable cutoff must not re-open youth
              -- delivery, or abort unrelated schedules in the same worker.
              v_cutoff:=true; v_review_ok:=false;
            END;
            IF v_cutoff AND current_setting('transaction_isolation')<>'read committed' THEN
              v_review_ok:=false;
            END IF;
            v_scan_today:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
            FOR item IN
              SELECT s.* FROM hub.learning_schedules s
              WHERE s.enabled AND s.next_due_at<=v_now AND s.cycle<5200
                -- The link is created only by the learner's explicit Start
                -- after exact source review. It reserves the prior dates while
                -- grandfathered grading and any fresh review finish.
                AND NOT (s.organization_id='lefteria_fc_academy'
                  AND s.viewer_role='player' AND s.audience='player'
                  AND EXISTS(SELECT 1 FROM hub.training_delivery_release gate
                    JOIN identity.admin_accounts reviewer ON reviewer.id=gate.approved_by
                    JOIN identity.admin_organization_grants grant_row ON grant_row.admin_account_id=reviewer.id
                      AND grant_row.organization_id='lefteria_fc_academy'
                    WHERE gate.singleton AND gate.enabled AND gate.approved_at<=v_now
                      AND reviewer.is_active AND reviewer.role='super_admin' AND NOT reviewer.invite_pending)
                  AND EXISTS(
                    SELECT 1 FROM hub.training_legacy_links l
                    JOIN hub.training_legacy_reviews r ON r.source_identity_id=l.source_identity_id
                      AND r.source_fingerprint=l.source_fingerprint
                    WHERE l.source_identity_id=s.identity_id AND r.organization_id=s.organization_id
                      AND r.source_role='player'))
                AND CASE WHEN v_cutoff AND s.organization_id='lefteria_fc_academy'
                  AND s.viewer_role='player' AND s.audience='player'
                  THEN CASE WHEN v_review_ok THEN hub.training_academy_legacy_schedule_is_youth(
                    hub.training_academy_legacy_schedule_birth_hint(s.identity_id),v_scan_today)
                    ELSE false END
                  ELSE true END
              ORDER BY s.next_due_at,s.identity_id
              LIMIT _limit FOR UPDATE SKIP LOCKED
            LOOP
              v_protected:=v_cutoff AND item.organization_id='lefteria_fc_academy'
                AND item.viewer_role='player' AND item.audience='player';
              BEGIN
                IF v_protected THEN
                  IF NOT pg_try_advisory_xact_lock(hashtextextended('training-academy-legacy-source:'||item.identity_id::text,0))
                    THEN CONTINUE; END IF;
                  IF EXISTS(SELECT 1 FROM hub.training_delivery_release gate
                    JOIN identity.admin_accounts reviewer ON reviewer.id=gate.approved_by
                    JOIN identity.admin_organization_grants grant_row ON grant_row.admin_account_id=reviewer.id
                      AND grant_row.organization_id='lefteria_fc_academy'
                    WHERE gate.singleton AND gate.enabled AND gate.approved_at<=v_now
                      AND reviewer.is_active AND reviewer.role='super_admin' AND NOT reviewer.invite_pending)
                  AND EXISTS(
                    SELECT 1 FROM hub.training_legacy_links l
                    JOIN hub.training_legacy_reviews r ON r.source_identity_id=l.source_identity_id
                      AND r.source_fingerprint=l.source_fingerprint
                    WHERE l.source_identity_id=item.identity_id AND r.organization_id=item.organization_id
                      AND r.source_role='player')
                  THEN CONTINUE; END IF;
                  v_birth:=hub.try_training_academy_legacy_schedule_birth(item.identity_id);
                  IF NOT hub.training_academy_legacy_schedule_is_youth(
                    v_birth,(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date)
                    THEN CONTINUE; END IF;
                END IF;
                v_issued:=false;
                <<delivery>>
                BEGIN
                  SELECT i.normalized_phone INTO v_phone
                    FROM identity.mobile_identities i
                    WHERE i.id=item.identity_id AND i.role=item.viewer_role
                      AND i.is_active;
                  IF v_phone IS NULL THEN
                    UPDATE hub.learning_schedules SET enabled=false
                      WHERE identity_id=item.identity_id
                        AND organization_id=item.organization_id
                        AND viewer_role=item.viewer_role
                        AND audience=item.audience;
                    EXIT delivery;
                  END IF;
                  BEGIN
                    v_page:=hub.current_mobile_education_lesson(
                      item.identity_id,v_phone,item.viewer_role,
                      v_now+interval '1 minute',item.organization_id);
                    v_next:=v_page->'next';
                  EXCEPTION WHEN insufficient_privilege THEN
                    -- Roster, guardian delegation, or role was revoked.
                    UPDATE hub.learning_schedules SET enabled=false
                      WHERE identity_id=item.identity_id
                        AND organization_id=item.organization_id
                        AND viewer_role=item.viewer_role
                        AND audience=item.audience;
                    EXIT delivery;
                  END;
                  IF v_next IS NOT NULL AND v_next<>'null'::jsonb THEN
                    INSERT INTO hub.learning_delivery_inbox(
                      id,identity_id,organization_id,viewer_role,audience,
                      cycle,content_id,revision_id)
                    VALUES(gen_random_uuid(),item.identity_id,item.organization_id,
                      item.viewer_role,item.audience,item.cycle+1,
                      (v_next->>'id')::uuid,(v_next->>'revision_id')::uuid)
                    ON CONFLICT DO NOTHING;
                    UPDATE hub.learning_schedules
                      SET cycle=cycle+1,
                        next_due_at=greatest(next_due_at+interval '7 days',
                          v_now+interval '7 days')
                      WHERE identity_id=item.identity_id
                        AND organization_id=item.organization_id
                        AND viewer_role=item.viewer_role
                        AND audience=item.audience;
                    v_issued:=true;
                  ELSE
                    -- No newly approved eligible lesson; check again tomorrow,
                    -- not once per process restart and never skip lessons.
                    UPDATE hub.learning_schedules
                      SET next_due_at=v_now+interval '1 day'
                      WHERE identity_id=item.identity_id
                        AND organization_id=item.organization_id
                        AND viewer_role=item.viewer_role
                        AND audience=item.audience;
                  END IF;
                END delivery;
                IF v_protected AND NOT hub.training_academy_legacy_schedule_is_youth(
                  v_birth,(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date)
                  THEN RAISE SQLSTATE 'P1801'; END IF;
                IF v_issued THEN processed:=processed+1; END IF;
              EXCEPTION WHEN lock_not_available OR SQLSTATE 'P1801' THEN
                IF NOT v_protected THEN RAISE; END IF;
              END;
            END LOOP;
            RETURN processed;
          END $schedule_work$;
    """;

    private const string OriginalWorker = """
          CREATE OR REPLACE FUNCTION hub.process_due_mobile_lesson_schedules(_limit integer)
          RETURNS integer LANGUAGE plpgsql VOLATILE SECURITY DEFINER
          SET search_path=pg_catalog,pg_temp AS $schedule_work$
          DECLARE item record; v_phone text; v_page jsonb; v_next jsonb;
            processed integer:=0; v_now timestamptz:=clock_timestamp();
          BEGIN
            IF _limit NOT BETWEEN 1 AND 50 THEN
              RAISE EXCEPTION 'invalid_schedule_batch' USING ERRCODE='22023';
            END IF;
            FOR item IN
              SELECT s.* FROM hub.learning_schedules s
              WHERE s.enabled AND s.next_due_at<=v_now AND s.cycle<5200
                -- The link is created only by the learner's explicit Start
                -- after exact source review. It reserves the prior dates while
                -- grandfathered grading and any fresh review finish.
                AND NOT (s.organization_id='lefteria_fc_academy'
                  AND s.viewer_role='player' AND s.audience='player'
                  AND EXISTS(SELECT 1 FROM hub.training_delivery_release gate
                    JOIN identity.admin_accounts reviewer ON reviewer.id=gate.approved_by
                    JOIN identity.admin_organization_grants grant_row ON grant_row.admin_account_id=reviewer.id
                      AND grant_row.organization_id='lefteria_fc_academy'
                    WHERE gate.singleton AND gate.enabled AND gate.approved_at<=v_now
                      AND reviewer.is_active AND reviewer.role='super_admin' AND NOT reviewer.invite_pending)
                  AND EXISTS(
                    SELECT 1 FROM hub.training_legacy_links l
                    JOIN hub.training_legacy_reviews r ON r.source_identity_id=l.source_identity_id
                      AND r.source_fingerprint=l.source_fingerprint
                    WHERE l.source_identity_id=s.identity_id AND r.organization_id=s.organization_id
                      AND r.source_role='player'))
              ORDER BY s.next_due_at,s.identity_id
              LIMIT _limit FOR UPDATE SKIP LOCKED
            LOOP
              SELECT i.normalized_phone INTO v_phone
                FROM identity.mobile_identities i
                WHERE i.id=item.identity_id AND i.role=item.viewer_role
                  AND i.is_active;
              IF v_phone IS NULL THEN
                UPDATE hub.learning_schedules SET enabled=false
                  WHERE identity_id=item.identity_id
                    AND organization_id=item.organization_id
                    AND viewer_role=item.viewer_role
                    AND audience=item.audience;
                CONTINUE;
              END IF;
              BEGIN
                v_page:=hub.current_mobile_education_lesson(
                  item.identity_id,v_phone,item.viewer_role,
                  v_now+interval '1 minute',item.organization_id);
                v_next:=v_page->'next';
              EXCEPTION WHEN insufficient_privilege THEN
                -- Roster, guardian delegation, or role was revoked.
                UPDATE hub.learning_schedules SET enabled=false
                  WHERE identity_id=item.identity_id
                    AND organization_id=item.organization_id
                    AND viewer_role=item.viewer_role
                    AND audience=item.audience;
                CONTINUE;
              END;
              IF v_next IS NOT NULL AND v_next<>'null'::jsonb THEN
                INSERT INTO hub.learning_delivery_inbox(
                  id,identity_id,organization_id,viewer_role,audience,
                  cycle,content_id,revision_id)
                VALUES(gen_random_uuid(),item.identity_id,item.organization_id,
                  item.viewer_role,item.audience,item.cycle+1,
                  (v_next->>'id')::uuid,(v_next->>'revision_id')::uuid)
                ON CONFLICT DO NOTHING;
                UPDATE hub.learning_schedules
                  SET cycle=cycle+1,
                    next_due_at=greatest(next_due_at+interval '7 days',
                      v_now+interval '7 days')
                  WHERE identity_id=item.identity_id
                    AND organization_id=item.organization_id
                    AND viewer_role=item.viewer_role
                    AND audience=item.audience;
                processed:=processed+1;
              ELSE
                -- No newly approved eligible lesson; check again tomorrow,
                -- not once per process restart and never skip lessons.
                UPDATE hub.learning_schedules
                  SET next_due_at=v_now+interval '1 day'
                  WHERE identity_id=item.identity_id
                    AND organization_id=item.organization_id
                    AND viewer_role=item.viewer_role
                    AND audience=item.audience;
              END IF;
            END LOOP;
            RETURN processed;
          END $schedule_work$;
    """;
}
