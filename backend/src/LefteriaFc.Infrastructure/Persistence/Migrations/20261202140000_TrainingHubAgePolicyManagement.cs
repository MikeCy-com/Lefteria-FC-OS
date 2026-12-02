using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261202140000_TrainingHubAgePolicyManagement")]
public sealed class TrainingHubAgePolicyManagement : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Prepared versions are immutable through the API. Approval references
      -- identify independently reviewed policy documents; no documents stored.
      CREATE TABLE hub.training_age_policy_events (
        policy_version integer NOT NULL REFERENCES hub.training_age_policies(version) ON DELETE RESTRICT,
        action text NOT NULL CHECK(action IN ('prepared','activated','disabled')),
        actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        occurred_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        approval_case uuid UNIQUE,
        fan_approval_case uuid UNIQUE,
        PRIMARY KEY(policy_version,action),
        CHECK((action='activated' AND approval_case IS NOT NULL)
          OR (action<>'activated' AND approval_case IS NULL AND fan_approval_case IS NULL)),
        CHECK(approval_case IS NULL OR approval_case<>'00000000-0000-0000-0000-000000000000'),
        CHECK(fan_approval_case IS NULL OR (fan_approval_case<>'00000000-0000-0000-0000-000000000000'
          AND fan_approval_case<>approval_case))
      );
      ALTER TABLE hub.training_age_policy_events ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_age_policy_events FROM PUBLIC;
      CREATE TRIGGER training_age_policy_event_immutable BEFORE UPDATE OR DELETE
        ON hub.training_age_policy_events FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      CREATE FUNCTION hub.admin_manage_training_age_policy(
        _digest text,_operation text,_version integer,_expected_active integer,
        _start date,_end date,_reference date,_bands jsonb,_fan boolean,
        _approval uuid,_fan_approval uuid,_attested boolean
      ) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $policy$
      DECLARE v_actor uuid;v_role text;v_active integer;v_version integer;
        v_preparer uuid;v_target hub.training_age_policies%ROWTYPE;
        v_today date:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        v_owner constant text:='lefteria_fc_academy';v_list jsonb;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role FROM club.authorize_admin_football(_digest,v_owner);
        IF v_role<>'super_admin' THEN RAISE EXCEPTION 'training_policy_denied' USING ERRCODE='42501'; END IF;
        IF hub.admin_training_review(_digest,'availability',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL)->>'status'
           IS DISTINCT FROM 'available'
        THEN RAISE EXCEPTION 'training_policy_disabled' USING ERRCODE='55000'; END IF;
        IF _operation IS NULL OR _operation NOT IN ('list','prepare','activate','disable')
          THEN RAISE EXCEPTION 'training_policy_invalid' USING ERRCODE='22023'; END IF;
        -- Serialize version allocation, approval and replacement. All callers
        -- must submit the exact active version they inspected (0 for none).
        PERFORM pg_advisory_xact_lock(hashtextextended('training-age-policy-management',0));
        SELECT version INTO v_active FROM hub.training_age_policies WHERE enabled FOR UPDATE;
        v_active:=coalesce(v_active,0);
        IF _operation='list' THEN
          IF _version IS NOT NULL OR _expected_active IS NOT NULL OR _start IS NOT NULL
            OR _end IS NOT NULL OR _reference IS NOT NULL OR _bands IS NOT NULL OR _fan IS NOT NULL
            OR _approval IS NOT NULL OR _fan_approval IS NOT NULL OR _attested IS NOT NULL
          THEN RAISE EXCEPTION 'training_policy_invalid' USING ERRCODE='22023'; END IF;
          SELECT coalesce(jsonb_agg(jsonb_build_object(
            'version',p.version,'season_start',p.season_start,'season_end',p.season_end,
            'age_reference_date',p.age_reference_date,'enabled',p.enabled,'fan_requested',p.fan_enrollment_enabled,
            'state',CASE WHEN p.enabled THEN 'active'
              WHEN EXISTS(SELECT 1 FROM hub.training_age_policy_events e WHERE e.policy_version=p.version AND e.action='disabled') THEN 'retired'
              WHEN EXISTS(SELECT 1 FROM hub.training_age_policy_events e WHERE e.policy_version=p.version AND e.action='prepared')
                AND NOT EXISTS(SELECT 1 FROM hub.training_age_policy_events e WHERE e.policy_version=p.version AND e.action='activated') THEN 'prepared'
              ELSE 'historical' END,
            'can_approve',EXISTS(SELECT 1 FROM hub.training_age_policy_events e
              WHERE e.policy_version=p.version AND e.action='prepared' AND e.actor_id<>v_actor),
            'bands',(SELECT coalesce(jsonb_agg(b.age_band ORDER BY b.age_years),'[]'::jsonb)
              FROM hub.training_age_policy_bands b WHERE b.policy_version=p.version)
          ) ORDER BY p.version DESC),'[]'::jsonb) INTO v_list
          FROM hub.training_age_policies p WHERE p.enabled OR p.version IN (
            SELECT version FROM hub.training_age_policies ORDER BY version DESC LIMIT 25);
          RETURN jsonb_build_object('status','policies','active_version',v_active,'policies',v_list);
        END IF;
        IF _expected_active IS NULL OR _expected_active<>v_active
          THEN RAISE EXCEPTION 'training_policy_stale' USING ERRCODE='40001'; END IF;
        IF _operation='prepare' THEN
          IF _version IS NOT NULL OR _approval IS NOT NULL OR _fan_approval IS NOT NULL OR _attested IS NOT NULL
            OR _start IS NULL OR _end IS NULL OR _reference IS NULL OR _fan IS NULL
            OR NOT isfinite(_start) OR NOT isfinite(_end) OR NOT isfinite(_reference)
            OR _start<DATE '2000-01-01' OR _end>DATE '2100-12-31'
            OR _end<=_start OR _end-_start>366 OR _end<v_today OR _reference NOT BETWEEN _start AND _end
            OR _bands IS NULL OR jsonb_typeof(_bands)<>'array'
          THEN RAISE EXCEPTION 'training_policy_invalid' USING ERRCODE='22023'; END IF;
          IF jsonb_array_length(_bands)<>13 OR EXISTS(SELECT 1 FROM jsonb_array_elements(_bands) b
            WHERE jsonb_typeof(b)<>'string' OR b#>>'{}' NOT IN ('U6','U8','U10','U12','U14','U16','U18'))
          THEN RAISE EXCEPTION 'training_policy_invalid_bands' USING ERRCODE='22023'; END IF;
          SELECT coalesce(max(version),0)+1 INTO v_version FROM hub.training_age_policies;
          INSERT INTO hub.training_age_policies(version,season_start,season_end,age_reference_date,reviewed_by,enabled,fan_enrollment_enabled)
            VALUES(v_version,_start,_end,_reference,v_actor,false,_fan);
          INSERT INTO hub.training_age_policy_bands(policy_version,age_years,age_band)
            SELECT v_version,5+ordinality::integer,value#>>'{}' FROM jsonb_array_elements(_bands) WITH ORDINALITY AS b(value,ordinality);
          INSERT INTO hub.training_age_policy_events(policy_version,action,actor_id) VALUES(v_version,'prepared',v_actor);
          RETURN jsonb_build_object('status','prepared','version',v_version,'active_version',v_active);
        END IF;
        IF _version IS NULL OR _version<1 OR _start IS NOT NULL OR _end IS NOT NULL
          OR _reference IS NOT NULL OR _bands IS NOT NULL OR _fan IS NOT NULL OR _attested IS DISTINCT FROM true
          THEN RAISE EXCEPTION 'training_policy_invalid' USING ERRCODE='22023'; END IF;
        IF _operation='disable' THEN
          IF _version<>v_active OR _approval IS NOT NULL OR _fan_approval IS NOT NULL
            THEN RAISE EXCEPTION 'training_policy_stale' USING ERRCODE='40001'; END IF;
          UPDATE hub.training_age_policies SET enabled=false WHERE version=_version;
          INSERT INTO hub.training_age_policy_events(policy_version,action,actor_id) VALUES(_version,'disabled',v_actor);
          RETURN jsonb_build_object('status','disabled','version',_version,'active_version',0);
        END IF;
        SELECT * INTO STRICT v_target FROM hub.training_age_policies WHERE version=_version FOR UPDATE;
        SELECT actor_id INTO STRICT v_preparer FROM hub.training_age_policy_events
          WHERE policy_version=_version AND action='prepared';
        IF v_target.enabled OR v_preparer=v_actor OR v_today NOT BETWEEN v_target.season_start AND v_target.season_end
          OR EXISTS(SELECT 1 FROM hub.training_age_policy_events e WHERE e.policy_version=_version AND e.action IN ('activated','disabled'))
          OR (SELECT count(*) FROM hub.training_age_policy_bands WHERE policy_version=_version)<>13
        THEN RAISE EXCEPTION 'training_policy_approval_denied' USING ERRCODE='42501'; END IF;
        IF _approval IS NULL OR _approval='00000000-0000-0000-0000-000000000000'
          OR (v_target.fan_enrollment_enabled AND (_fan_approval IS NULL OR _fan_approval=_approval
            OR _fan_approval='00000000-0000-0000-0000-000000000000'))
          OR (NOT v_target.fan_enrollment_enabled AND _fan_approval IS NOT NULL)
          OR EXISTS(SELECT 1 FROM hub.training_age_policy_events e
            WHERE e.approval_case IN (_approval,_fan_approval) OR e.fan_approval_case IN (_approval,_fan_approval))
        THEN RAISE EXCEPTION 'training_policy_approval_case_invalid' USING ERRCODE='22023'; END IF;
        IF v_active<>0 THEN
          UPDATE hub.training_age_policies SET enabled=false WHERE version=v_active;
          INSERT INTO hub.training_age_policy_events(policy_version,action,actor_id) VALUES(v_active,'disabled',v_actor);
        END IF;
        UPDATE hub.training_age_policies SET enabled=true,reviewed_by=v_actor,reviewed_at=clock_timestamp()
          WHERE version=_version;
        INSERT INTO hub.training_age_policy_events(policy_version,action,actor_id,approval_case,fan_approval_case)
          VALUES(_version,'activated',v_actor,_approval,_fan_approval);
        RETURN jsonb_build_object('status','activated','version',_version,'active_version',_version);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_policy_denied' USING ERRCODE='42501';
      END $policy$;
      REVOKE ALL ON FUNCTION hub.admin_manage_training_age_policy(text,text,integer,integer,date,date,date,jsonb,boolean,uuid,uuid,boolean) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_age_policy_events)
          THEN RAISE EXCEPTION 'training_age_policy_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.admin_manage_training_age_policy(text,text,integer,integer,date,date,date,jsonb,boolean,uuid,uuid,boolean);
      DROP TABLE hub.training_age_policy_events;
      """);
}
