using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261203123000_TrainingHubPassingScenarioVersions")]
public sealed class TrainingHubPassingScenarioVersions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      -- Version 1 mirrors the pure integer passing engine's input envelope.
      -- No executable scripts, arbitrary AI policies, assets or personal data.
      CREATE FUNCTION hub.valid_training_passing_definition(_d jsonb)
      RETURNS boolean LANGUAGE plpgsql IMMUTABLE SET search_path=pg_catalog,pg_temp AS $validate$
      DECLARE k text; a jsonb; p jsonb; v_width integer;v_height integer;v_radius integer;
        v_ids integer[]:=ARRAY[]::integer[];v_attackers integer[]:=ARRAY[]::integer[];
        v_x integer[]:=ARRAY[]::integer[];v_y integer[]:=ARRAY[]::integer[];
        v_id integer;v_px integer;v_py integer;v_index integer;
      BEGIN
        IF jsonb_typeof(_d) IS DISTINCT FROM 'object' OR octet_length(_d::text)>8192 THEN RETURN false; END IF;
        IF (SELECT count(*) FROM jsonb_object_keys(_d))<>10 THEN RETURN false; END IF;
        FOREACH k IN ARRAY ARRAY['rule_version','width','height','tick_limit','move_speed','pressure_speed',
          'ball_speed','contact_radius','initial_carrier'] LOOP
          IF jsonb_typeof(_d->k) IS DISTINCT FROM 'number' OR (_d->>k) !~ '^[0-9]{1,5}$' THEN RETURN false; END IF;
        END LOOP;
        IF (_d->>'rule_version')::integer<>1 OR (_d->>'width')::integer NOT BETWEEN 1200 AND 6000
          OR (_d->>'height')::integer NOT BETWEEN 800 AND 4000 OR (_d->>'tick_limit')::integer NOT BETWEEN 10 AND 1200
          OR (_d->>'move_speed')::integer NOT BETWEEN 20 AND 100 OR (_d->>'pressure_speed')::integer NOT BETWEEN 10 AND 80
          OR (_d->>'ball_speed')::integer NOT BETWEEN 150 AND 500 OR (_d->>'contact_radius')::integer NOT BETWEEN 30 AND 100
          OR (_d->>'initial_carrier')::integer NOT BETWEEN 1 AND 100
          OR jsonb_typeof(_d->'actors') IS DISTINCT FROM 'array' THEN RETURN false; END IF;
        IF jsonb_array_length(_d->'actors') NOT BETWEEN 4 AND 8 THEN RETURN false; END IF;
        v_width:=(_d->>'width')::integer;v_height:=(_d->>'height')::integer;v_radius:=(_d->>'contact_radius')::integer;
        FOR a IN SELECT value FROM jsonb_array_elements(_d->'actors') LOOP
          IF jsonb_typeof(a) IS DISTINCT FROM 'object' THEN RETURN false; END IF;
          IF (SELECT count(*) FROM jsonb_object_keys(a))<>3 OR jsonb_typeof(a->'id') IS DISTINCT FROM 'number'
            OR (a->>'id') !~ '^[0-9]{1,3}$' OR jsonb_typeof(a->'attacker') IS DISTINCT FROM 'boolean'
            OR jsonb_typeof(a->'start') IS DISTINCT FROM 'object' THEN RETURN false; END IF;
          p:=a->'start';
          IF (SELECT count(*) FROM jsonb_object_keys(p))<>2 OR jsonb_typeof(p->'x') IS DISTINCT FROM 'number'
            OR jsonb_typeof(p->'y') IS DISTINCT FROM 'number'
            OR (p->>'x') !~ '^[0-9]{1,5}$' OR (p->>'y') !~ '^[0-9]{1,5}$' THEN RETURN false; END IF;
          v_id:=(a->>'id')::integer;v_px:=(p->>'x')::integer;v_py:=(p->>'y')::integer;
          IF v_id NOT BETWEEN 1 AND 100 OR v_id=ANY(v_ids)
            OR v_px NOT BETWEEN v_radius AND v_width-v_radius OR v_py NOT BETWEEN v_radius AND v_height-v_radius
            THEN RETURN false; END IF;
          FOR v_index IN 1..cardinality(v_ids) LOOP
            IF (v_px-v_x[v_index])*(v_px-v_x[v_index])+(v_py-v_y[v_index])*(v_py-v_y[v_index])<4*v_radius*v_radius
              THEN RETURN false; END IF;
          END LOOP;
          v_ids:=array_append(v_ids,v_id);v_x:=array_append(v_x,v_px);v_y:=array_append(v_y,v_py);
          IF (a->>'attacker')::boolean THEN v_attackers:=array_append(v_attackers,v_id); END IF;
        END LOOP;
        RETURN cardinality(v_attackers)>=3 AND cardinality(v_attackers)<cardinality(v_ids)
          AND (_d->>'initial_carrier')::integer=ANY(v_attackers);
      END $validate$;
      REVOKE ALL ON FUNCTION hub.valid_training_passing_definition(jsonb) FROM PUBLIC;

      CREATE TABLE hub.training_passing_scenario_versions (
        id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
        scenario_id uuid NOT NULL CHECK(scenario_id<>'00000000-0000-0000-0000-000000000000'),
        version integer NOT NULL CHECK(version>0),
        policy_version integer NOT NULL REFERENCES hub.training_age_policies(version) ON DELETE RESTRICT,
        age_band text NOT NULL CHECK(age_band IN ('U6','U8','U10','U12','U14','U16','U18')),
        locale text NOT NULL CHECK(locale IN ('el','en')),
        position text NOT NULL CHECK(position IN ('all','goalkeeper','defender','fullback','midfielder','winger','striker')),
        title text NOT NULL CHECK(length(btrim(title)) BETWEEN 3 AND 120 AND title=btrim(title) AND title !~ '[[:cntrl:]]'),
        objective text NOT NULL CHECK(length(btrim(objective)) BETWEEN 8 AND 500 AND objective=btrim(objective) AND objective !~ '[[:cntrl:]]'),
        definition jsonb NOT NULL CHECK(hub.valid_training_passing_definition(definition)),
        fingerprint text NOT NULL CHECK(fingerprint ~ '^[0-9a-f]{64}$'),
        prepared_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        prepared_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        UNIQUE(scenario_id,version)
      );
      CREATE TABLE hub.training_passing_scenario_decisions (
        scenario_version_id uuid NOT NULL REFERENCES hub.training_passing_scenario_versions(id) ON DELETE RESTRICT,
        action text NOT NULL CHECK(action IN ('approved','withdrawn')),
        reviewed_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        reviewed_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        coaching_case uuid UNIQUE,
        technical_case uuid UNIQUE,
        reason text NOT NULL CHECK(length(btrim(reason)) BETWEEN 8 AND 250 AND reason=btrim(reason) AND reason !~ '[[:cntrl:]]'),
        PRIMARY KEY(scenario_version_id,action),
        CHECK((action='approved' AND coaching_case IS NOT NULL AND technical_case IS NOT NULL AND coaching_case<>technical_case)
          OR (action='withdrawn' AND coaching_case IS NULL AND technical_case IS NULL)),
        CHECK(coaching_case IS NULL OR coaching_case<>'00000000-0000-0000-0000-000000000000'),
        CHECK(technical_case IS NULL OR technical_case<>'00000000-0000-0000-0000-000000000000')
      );
      ALTER TABLE hub.training_passing_scenario_versions ENABLE ROW LEVEL SECURITY;
      ALTER TABLE hub.training_passing_scenario_decisions ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_passing_scenario_versions,hub.training_passing_scenario_decisions FROM PUBLIC;
      CREATE TRIGGER training_passing_scenario_version_immutable BEFORE UPDATE OR DELETE
        ON hub.training_passing_scenario_versions FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_passing_scenario_decision_immutable BEFORE UPDATE OR DELETE
        ON hub.training_passing_scenario_decisions FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      -- A policy version must remain current, complete, and reviewed.
      CREATE FUNCTION hub.training_passing_policy_available(_policy integer,_band text)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $policy$
      BEGIN
        PERFORM 1 FROM hub.training_age_policies p
          JOIN identity.admin_accounts a ON a.id=p.reviewed_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
            AND g.organization_id='lefteria_fc_academy'
          WHERE p.version=_policy AND p.enabled AND p.reviewed_at<=clock_timestamp()
            AND (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date BETWEEN p.season_start AND p.season_end
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
            AND (SELECT count(*) FROM hub.training_age_policy_bands b WHERE b.policy_version=p.version)=13
            AND EXISTS(SELECT 1 FROM hub.training_age_policy_bands b WHERE b.policy_version=p.version AND b.age_band=_band)
          FOR SHARE OF p,a,g;
        RETURN FOUND;
      END $policy$;
      REVOKE ALL ON FUNCTION hub.training_passing_policy_available(integer,text) FROM PUBLIC;

      -- Approval binds exactly the inspected immutable definition + scope.
      -- This boundary is migration-owner only until the editor is reviewed.
      CREATE FUNCTION hub.admin_review_training_passing_scenario(
        _digest text,_operation text,_scenario uuid,_expected integer,_policy integer,_band text,_locale text,
        _position text,_title text,_objective text,_definition jsonb,_fingerprint text,
        _coaching uuid,_technical uuid,_reason text,_attested boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $review$
      DECLARE v_actor uuid;v_role text;v_prev hub.training_passing_scenario_versions%ROWTYPE;
        v_id uuid;v_version integer;v_hash text;v_approved boolean;v_withdrawn boolean;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        IF v_role<>'super_admin' THEN RAISE EXCEPTION 'training_scenario_denied' USING ERRCODE='42501'; END IF;
        IF hub.admin_training_review(_digest,'availability',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL)->>'status'
           IS DISTINCT FROM 'available' THEN RAISE EXCEPTION 'training_scenario_review_disabled' USING ERRCODE='55000'; END IF;
        IF _operation IS NULL OR _operation NOT IN ('read','prepare','approve','withdraw')
          OR _scenario IS NULL OR _scenario='00000000-0000-0000-0000-000000000000'
          THEN RAISE EXCEPTION 'training_scenario_invalid' USING ERRCODE='22023'; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-passing-scenario:'||_scenario::text,0));
        SELECT * INTO v_prev FROM hub.training_passing_scenario_versions
          WHERE scenario_id=_scenario ORDER BY version DESC LIMIT 1;
        v_version:=coalesce(v_prev.version,0);
        IF _operation='read' THEN
          IF _expected IS NOT NULL OR _policy IS NOT NULL OR _band IS NOT NULL OR _locale IS NOT NULL OR _position IS NOT NULL
            OR _title IS NOT NULL OR _objective IS NOT NULL OR _definition IS NOT NULL OR _fingerprint IS NOT NULL
            OR _coaching IS NOT NULL OR _technical IS NOT NULL OR _reason IS NOT NULL OR _attested IS NOT NULL
            THEN RAISE EXCEPTION 'training_scenario_invalid' USING ERRCODE='22023'; END IF;
          IF v_version=0 THEN RETURN jsonb_build_object('status','not_found'); END IF;
          v_approved:=EXISTS(SELECT 1 FROM hub.training_passing_scenario_decisions WHERE scenario_version_id=v_prev.id AND action='approved');
          v_withdrawn:=EXISTS(SELECT 1 FROM hub.training_passing_scenario_decisions WHERE scenario_version_id=v_prev.id AND action='withdrawn');
          RETURN jsonb_build_object('status',CASE WHEN v_withdrawn THEN 'withdrawn' WHEN v_approved THEN 'approved' ELSE 'prepared' END,
            'scenario_id',_scenario,'version_id',v_prev.id,'version',v_version,'policy_version',v_prev.policy_version,
            'age_band',v_prev.age_band,'locale',v_prev.locale,'position',v_prev.position,'title',v_prev.title,
            'objective',v_prev.objective,'definition',v_prev.definition,'fingerprint',v_prev.fingerprint);
        END IF;
        IF _expected IS NULL OR _expected<>v_version OR v_version=2147483647
          THEN RAISE EXCEPTION 'training_scenario_stale' USING ERRCODE='40001'; END IF;
        IF _operation='prepare' THEN
          IF _policy IS NULL OR _policy<1 OR _band IS NULL OR _band NOT IN ('U6','U8','U10','U12','U14','U16','U18')
            OR _locale IS NULL OR _locale NOT IN ('el','en') OR _position IS NULL
            OR _position NOT IN ('all','goalkeeper','defender','fullback','midfielder','winger','striker')
            OR _title IS NULL OR length(_title) NOT BETWEEN 3 AND 120 OR _title<>btrim(_title) OR _title~'[[:cntrl:]]'
            OR _objective IS NULL OR length(_objective) NOT BETWEEN 8 AND 500 OR _objective<>btrim(_objective) OR _objective~'[[:cntrl:]]'
            OR NOT hub.valid_training_passing_definition(_definition)
            OR _fingerprint IS NOT NULL OR _coaching IS NOT NULL OR _technical IS NOT NULL OR _reason IS NOT NULL OR _attested IS NOT NULL
            THEN RAISE EXCEPTION 'training_scenario_invalid' USING ERRCODE='22023'; END IF;
          IF NOT hub.training_passing_policy_available(_policy,_band)
            THEN RAISE EXCEPTION 'training_scenario_denied' USING ERRCODE='42501'; END IF;
          IF v_version>0 AND (v_prev.policy_version<>_policy OR v_prev.age_band<>_band OR v_prev.locale<>_locale OR v_prev.position<>_position)
            THEN RAISE EXCEPTION 'training_scenario_scope_immutable' USING ERRCODE='42501'; END IF;
          v_hash:=encode(sha256(convert_to(jsonb_build_array(_scenario,_policy,_band,_locale,_position,_title,_objective,_definition)::text,'UTF8')),'hex');
          INSERT INTO hub.training_passing_scenario_versions(scenario_id,version,policy_version,age_band,locale,position,
            title,objective,definition,fingerprint,prepared_by)
            VALUES(_scenario,v_version+1,_policy,_band,_locale,_position,_title,_objective,_definition,v_hash,v_actor)
            RETURNING id INTO v_id;
          RETURN jsonb_build_object('status','prepared','version_id',v_id,'version',v_version+1,'fingerprint',v_hash);
        END IF;
        IF v_version=0 OR _policy IS NOT NULL OR _band IS NOT NULL OR _locale IS NOT NULL OR _position IS NOT NULL
          OR _title IS NOT NULL OR _objective IS NOT NULL OR _definition IS NOT NULL OR _attested IS DISTINCT FROM true
          OR _reason IS NULL OR length(_reason) NOT BETWEEN 8 AND 250 OR _reason<>btrim(_reason) OR _reason~'[[:cntrl:]]'
          THEN RAISE EXCEPTION 'training_scenario_invalid' USING ERRCODE='22023'; END IF;
        IF _fingerprint IS DISTINCT FROM v_prev.fingerprint
          THEN RAISE EXCEPTION 'training_scenario_stale' USING ERRCODE='40001'; END IF;
        v_approved:=EXISTS(SELECT 1 FROM hub.training_passing_scenario_decisions WHERE scenario_version_id=v_prev.id AND action='approved');
        v_withdrawn:=EXISTS(SELECT 1 FROM hub.training_passing_scenario_decisions WHERE scenario_version_id=v_prev.id AND action='withdrawn');
        IF _operation='approve' THEN
          IF v_approved OR v_withdrawn OR _coaching IS NULL OR _technical IS NULL OR _coaching=_technical
            OR _coaching='00000000-0000-0000-0000-000000000000' OR _technical='00000000-0000-0000-0000-000000000000'
            THEN RAISE EXCEPTION 'training_scenario_invalid' USING ERRCODE='22023'; END IF;
          IF NOT hub.training_passing_policy_available(v_prev.policy_version,v_prev.age_band)
            THEN RAISE EXCEPTION 'training_scenario_denied' USING ERRCODE='42501'; END IF;
          -- Prevent reuse across either type of review case, including two
          -- concurrent approvals of different scenarios.
          PERFORM pg_advisory_xact_lock(hashtextextended('training-passing-review-cases',0));
          IF EXISTS(SELECT 1 FROM hub.training_passing_scenario_decisions
            WHERE coaching_case IN (_coaching,_technical) OR technical_case IN (_coaching,_technical))
            THEN RAISE EXCEPTION 'training_scenario_review_case_reused' USING ERRCODE='22023'; END IF;
        ELSE
          IF NOT v_approved OR v_withdrawn OR _coaching IS NOT NULL OR _technical IS NOT NULL
            THEN RAISE EXCEPTION 'training_scenario_invalid' USING ERRCODE='22023'; END IF;
        END IF;
        INSERT INTO hub.training_passing_scenario_decisions(scenario_version_id,action,reviewed_by,coaching_case,technical_case,reason)
          VALUES(v_prev.id,CASE WHEN _operation='approve' THEN 'approved' ELSE 'withdrawn' END,v_actor,_coaching,_technical,_reason);
        RETURN jsonb_build_object('status',CASE WHEN _operation='approve' THEN 'approved' ELSE 'withdrawn' END,
          'version_id',v_prev.id,'version',v_version);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_scenario_denied' USING ERRCODE='42501';
      END $review$;
      REVOKE ALL ON FUNCTION hub.admin_review_training_passing_scenario(text,text,uuid,integer,integer,text,text,text,text,text,jsonb,text,uuid,uuid,text,boolean) FROM PUBLIC;

      -- No fallback to old versions, other bands, languages or positions.
      -- Internal caller must separately authenticate learner and game release.
      CREATE FUNCTION hub.current_training_passing_scenario(_scenario uuid,_policy integer,_band text,_locale text,_position text)
      RETURNS uuid LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $current$
      DECLARE v_row hub.training_passing_scenario_versions%ROWTYPE;
      BEGIN
        IF _scenario IS NULL OR _policy IS NULL OR _band IS NULL OR _locale IS NULL OR _position IS NULL
          THEN RETURN NULL; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-passing-scenario:'||_scenario::text,0));
        SELECT * INTO v_row FROM hub.training_passing_scenario_versions WHERE scenario_id=_scenario ORDER BY version DESC LIMIT 1;
        IF NOT FOUND OR v_row.policy_version<>_policy OR v_row.age_band<>_band OR v_row.locale<>_locale OR v_row.position<>_position
          OR NOT hub.training_passing_policy_available(_policy,_band) THEN RETURN NULL; END IF;
        PERFORM 1 FROM hub.training_passing_scenario_decisions d
          JOIN identity.admin_accounts a ON a.id=d.reviewed_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
          WHERE d.scenario_version_id=v_row.id AND d.action='approved' AND d.reviewed_at<=clock_timestamp()
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
            AND NOT EXISTS(SELECT 1 FROM hub.training_passing_scenario_decisions w
              WHERE w.scenario_version_id=v_row.id AND w.action='withdrawn')
          FOR SHARE OF d,a,g;
        IF NOT FOUND THEN RETURN NULL; END IF;
        RETURN v_row.id;
      END $current$;
      REVOKE ALL ON FUNCTION hub.current_training_passing_scenario(uuid,integer,text,text,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_passing_scenario_versions)
          THEN RAISE EXCEPTION 'training_scenario_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.current_training_passing_scenario(uuid,integer,text,text,text);
      DROP FUNCTION hub.admin_review_training_passing_scenario(text,text,uuid,integer,integer,text,text,text,text,text,jsonb,text,uuid,uuid,text,boolean);
      DROP FUNCTION hub.training_passing_policy_available(integer,text);
      DROP TABLE hub.training_passing_scenario_decisions;
      DROP TABLE hub.training_passing_scenario_versions;
      DROP FUNCTION hub.valid_training_passing_definition(jsonb);
      """);
}
