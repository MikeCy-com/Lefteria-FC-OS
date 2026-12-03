using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261203140000_TrainingHubFanAutomaticRelease")]
public sealed class TrainingHubFanAutomaticRelease : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      ALTER TABLE hub.training_delivery_release ADD COLUMN auto_fan_release_enabled boolean NOT NULL DEFAULT false;
      CREATE TABLE hub.training_fan_auto_release (
        learner_id uuid PRIMARY KEY REFERENCES hub.training_enrollments(learner_id) ON DELETE RESTRICT,
        enabled boolean NOT NULL,
        changed_at timestamptz NOT NULL CHECK(isfinite(changed_at)),
        next_check_at timestamptz NOT NULL CHECK(isfinite(next_check_at))
      );
      CREATE INDEX training_fan_auto_release_due ON hub.training_fan_auto_release(next_check_at,learner_id) WHERE enabled;
      ALTER TABLE hub.training_fan_auto_release ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_fan_auto_release FROM PUBLIC;

      CREATE FUNCTION hub.training_fan_auto_release_gate()
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $gate$
      BEGIN
        PERFORM 1 FROM hub.training_delivery_release r
          JOIN identity.admin_accounts a ON a.id=r.approved_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
            AND g.organization_id='lefteria_fc_academy'
          WHERE r.singleton AND r.enabled AND r.auto_fan_release_enabled AND r.approved_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        RETURN FOUND;
      END $gate$;

      -- This worker-only subject proof never mints a mobile session, consumes
      -- a phone number, reconciles payments, or sends anything externally.
      -- Use the same reviewed evidence as mobile; lock it against withdrawal.
      CREATE FUNCTION hub.training_auto_fan_authority(_fan uuid,_policy integer,_band text)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $authority$
      DECLARE v_now timestamptz:=clock_timestamp();
      BEGIN
        PERFORM 1 FROM identity.mobile_identities i JOIN hub.fan_subscriptions s ON s.subscriber_identity_id=i.id
          JOIN hub.fan_checkout_links link ON link.subscription_id=s.id
          JOIN finance.payment_requests p ON p.id=link.payment_request_id
          WHERE i.id=_fan AND i.role='fan' AND i.is_active
            AND s.organization_id='lefteria_fc_academy' AND s.status='active' AND s.cancelled_at IS NULL
            AND s.verified_at IS NOT NULL AND s.verified_at<=v_now AND s.expires_at>v_now
            AND s.provider='payabl' AND s.audience_player AND link.track IN ('player','both')
            AND p.actor_id=_fan AND p.organization_id=s.organization_id AND p.status='paid'
            AND p.captured_transaction_id IS NOT NULL AND p.captured_transaction_id=s.provider_reference
            AND p.currency='EUR' AND p.purpose='fan_hub_'||link.track AND p.amount_cents BETWEEN 100 AND 1000000
            AND NOT EXISTS(SELECT 1 FROM finance.payment_notifications n
              WHERE n.request_id=p.id AND n.event_type IN ('refund','reversal') AND n.error_code=0)
          FOR SHARE OF i,s,link,p NOWAIT;
        IF NOT FOUND THEN RETURN false; END IF;
        PERFORM 1 FROM hub.training_age_policies p
          JOIN hub.training_fan_age_reviews r ON r.policy_version=p.version AND r.fan_identity_id=_fan
          JOIN identity.admin_accounts pa ON pa.id=p.reviewed_by
          JOIN identity.admin_organization_grants pg ON pg.admin_account_id=pa.id AND pg.organization_id='lefteria_fc_academy'
          JOIN identity.admin_accounts ra ON ra.id=r.reviewed_by
          JOIN identity.admin_organization_grants rg ON rg.admin_account_id=ra.id AND rg.organization_id='lefteria_fc_academy'
          WHERE p.version=_policy AND p.enabled AND p.fan_enrollment_enabled
            AND (v_now AT TIME ZONE 'Asia/Nicosia')::date BETWEEN p.season_start AND p.season_end
            AND p.reviewed_at<=v_now AND r.revoked_at IS NULL AND r.reviewed_at<=v_now AND r.valid_until>v_now
            AND r.age_band=_band
            AND pa.is_active AND pa.role='super_admin' AND NOT pa.invite_pending
            AND ra.is_active AND ra.role='super_admin' AND NOT ra.invite_pending
            AND EXISTS(SELECT 1 FROM hub.training_fan_review_events e
              WHERE e.fan_identity_id=_fan AND e.policy_version=_policy AND e.event_type='verified'
                AND e.actor_id=r.reviewed_by AND e.evidence_reference=r.evidence_reference)
            AND NOT EXISTS(SELECT 1 FROM hub.training_fan_review_events e
              WHERE e.fan_identity_id=_fan AND e.policy_version=_policy AND e.event_type='revoked')
          FOR SHARE OF p,r,pa,pg,ra,rg NOWAIT;
        IF NOT FOUND THEN RETURN false; END IF;
        PERFORM 1 FROM hub.training_age_policy_bands b WHERE b.policy_version=_policy FOR SHARE NOWAIT;
        RETURN (SELECT count(*) FROM hub.training_age_policy_bands b WHERE b.policy_version=_policy)=13
          AND EXISTS(SELECT 1 FROM hub.training_age_policy_bands b WHERE b.policy_version=_policy AND b.age_band=_band);
      END $authority$;

      CREATE FUNCTION hub.process_due_training_fan_auto_release(_limit integer)
      RETURNS integer LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $worker$
      DECLARE q record;v_count integer:=0;v_now timestamptz;v_id uuid;v_clock jsonb;v_lesson timestamptz;v_grade timestamptz;
        v_previous hub.training_learner_units%ROWTYPE;v_unit hub.training_unit_versions%ROWTYPE;v_next hub.training_unit_versions%ROWTYPE;
      BEGIN
        IF _limit IS NULL OR _limit NOT BETWEEN 1 AND 50
          THEN RAISE EXCEPTION 'training_auto_release_batch_invalid' USING ERRCODE='22023'; END IF;
        IF NOT hub.training_fan_auto_release_gate() THEN RETURN 0; END IF;
        FOR q IN
          SELECT p.learner_id,l.fan_identity_id
          FROM hub.training_fan_auto_release p JOIN hub.training_learners l ON l.id=p.learner_id
          WHERE p.enabled AND p.next_check_at<=clock_timestamp()
            AND l.organization_id='lefteria_fc_academy' AND l.kind='fan_player'
          ORDER BY p.next_check_at,p.learner_id LIMIT _limit FOR UPDATE OF p SKIP LOCKED
        LOOP
          BEGIN
            -- Skip conflicting readers and writes rather than reorder waits.
            -- Manual advancement and worker issuance serialize on the same learner lock.
            IF NOT pg_try_advisory_xact_lock(hashtextextended('training-learner-unit:'||q.learner_id::text,0))
              THEN CONTINUE; END IF;
            IF NOT pg_try_advisory_xact_lock(hashtextextended('training-fan-legacy-source:'||q.fan_identity_id::text,0))
              THEN CONTINUE; END IF;
            UPDATE hub.training_fan_auto_release SET next_check_at=clock_timestamp()+interval '15 minutes'
              WHERE learner_id=q.learner_id;
            SELECT * INTO v_previous FROM hub.training_learner_units WHERE learner_id=q.learner_id
              ORDER BY unit_number DESC,attempt DESC LIMIT 1;
            IF NOT FOUND OR v_previous.unit_number>=520 THEN CONTINUE; END IF;
            PERFORM 1 FROM hub.training_enrollments e WHERE e.learner_id=q.learner_id FOR SHARE NOWAIT;
            IF NOT FOUND THEN CONTINUE; END IF;
            SELECT * INTO STRICT v_unit FROM hub.training_unit_versions WHERE id=v_previous.unit_version_id;
            v_now:=clock_timestamp();
            IF v_now<v_previous.released_at+interval '168 hours' THEN
              UPDATE hub.training_fan_auto_release SET next_check_at=v_previous.released_at+interval '168 hours'
                WHERE learner_id=q.learner_id;
              CONTINUE;
            END IF;
            SELECT c.completed_at,g.submitted_at INTO v_lesson,v_grade
              FROM hub.training_unit_lesson_completions c JOIN hub.training_unit_assessments g USING (assignment_id,unit_version_id)
              WHERE c.assignment_id=v_previous.id AND c.unit_version_id=v_unit.id;
            IF NOT FOUND THEN CONTINUE; END IF;
            v_clock:=hub.training_unit_clock(v_previous.released_at,v_lesson,v_grade,v_now);
            IF (v_clock->>'next_ready')::boolean IS DISTINCT FROM true OR v_unit.position<>'all'
              THEN CONTINUE; END IF;
            -- This first worker slice does not reinterpret or migrate legacy,
            -- withdrawn, or reclassified work. Manual reviewed recovery remains.
            IF EXISTS(SELECT 1 FROM hub.fan_lesson_schedules s WHERE s.identity_id=q.fan_identity_id
                AND s.organization_id='lefteria_fc_academy' AND s.audience='player')
              OR EXISTS(SELECT 1 FROM hub.fan_learning_completions c WHERE c.identity_id=q.fan_identity_id
                AND c.organization_id='lefteria_fc_academy' AND c.audience='player')
              OR EXISTS(SELECT 1 FROM hub.training_legacy_links l WHERE l.learner_id=q.learner_id)
              THEN CONTINUE; END IF;
            IF NOT hub.training_auto_fan_authority(q.fan_identity_id,v_unit.policy_version,v_unit.age_band) THEN CONTINUE; END IF;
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
            IF NOT hub.training_auto_fan_authority(q.fan_identity_id,v_unit.policy_version,v_unit.age_band) THEN CONTINUE; END IF;
            v_now:=clock_timestamp();
            INSERT INTO hub.training_learner_units(learner_id,unit_version_id,unit_number,released_at)
              VALUES(q.learner_id,v_id,v_unit.unit_number+1,v_now);
            UPDATE hub.training_fan_auto_release SET next_check_at=v_now+interval '168 hours'
              WHERE learner_id=q.learner_id;
            v_count:=v_count+1;
          EXCEPTION WHEN lock_not_available THEN
            CONTINUE;
          END;
        END LOOP;
        RETURN v_count;
      END $worker$;

      CREATE FUNCTION hub.mobile_training_fan_auto_preference(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz,_enabled boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $consent$
      DECLARE v_enrollment jsonb;v_learner uuid;v_available boolean;v_enabled boolean;v_now timestamptz;
      BEGIN
        IF _role IS DISTINCT FROM 'fan' THEN RAISE EXCEPTION 'training_auto_release_denied' USING ERRCODE='42501'; END IF;
        -- Reuse the primary release gate and session/eligibility boundary.
        PERFORM hub.mobile_training_delivery(_sid,_generation,_identity,_phone,_role,_expires,'read',NULL,NULL,NULL,NULL);
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled'
          THEN RAISE EXCEPTION 'training_auto_release_denied' USING ERRCODE='42501'; END IF;
        v_learner:=(v_enrollment->>'learner_id')::uuid;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-learner-unit:'||v_learner::text,0));
        v_now:=clock_timestamp();
        IF _expires<=v_now THEN RAISE EXCEPTION 'training_auto_release_denied' USING ERRCODE='42501'; END IF;
        v_available:=hub.training_fan_auto_release_gate()
          AND NOT EXISTS(SELECT 1 FROM hub.fan_lesson_schedules s WHERE s.identity_id=_identity
            AND s.organization_id='lefteria_fc_academy' AND s.audience='player')
          AND NOT EXISTS(SELECT 1 FROM hub.fan_learning_completions c WHERE c.identity_id=_identity
            AND c.organization_id='lefteria_fc_academy' AND c.audience='player')
          AND NOT EXISTS(SELECT 1 FROM hub.training_legacy_links l WHERE l.learner_id=v_learner);
        IF _enabled IS TRUE AND NOT v_available
          THEN RAISE EXCEPTION 'training_auto_release_unavailable' USING ERRCODE='55000'; END IF;
        IF _enabled IS NOT NULL THEN
          INSERT INTO hub.training_fan_auto_release AS pref(learner_id,enabled,changed_at,next_check_at)
            VALUES(v_learner,_enabled,v_now,v_now) ON CONFLICT(learner_id) DO UPDATE
            SET enabled=EXCLUDED.enabled,changed_at=EXCLUDED.changed_at,next_check_at=EXCLUDED.next_check_at
            WHERE pref.enabled IS DISTINCT FROM EXCLUDED.enabled;
        END IF;
        SELECT p.enabled INTO v_enabled FROM hub.training_fan_auto_release p WHERE p.learner_id=v_learner;
        RETURN jsonb_build_object('status','auto_release_preferences','available',v_available,'enabled',coalesce(v_enabled,false));
      END $consent$;

      REVOKE ALL ON FUNCTION hub.training_fan_auto_release_gate(),hub.training_auto_fan_authority(uuid,integer,text),
        hub.process_due_training_fan_auto_release(integer),
        hub.mobile_training_fan_auto_preference(uuid,bigint,uuid,text,text,timestamptz,boolean) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_fan_auto_release)
          THEN RAISE EXCEPTION 'training_fan_auto_release_preferences_require_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.process_due_training_fan_auto_release(integer),
        hub.mobile_training_fan_auto_preference(uuid,bigint,uuid,text,text,timestamptz,boolean),
        hub.training_auto_fan_authority(uuid,integer,text),hub.training_fan_auto_release_gate();
      DROP TABLE hub.training_fan_auto_release;
      ALTER TABLE hub.training_delivery_release DROP COLUMN auto_fan_release_enabled;
      """);
}
