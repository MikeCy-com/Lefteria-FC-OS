using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Owner-curated knowledge and bounded, non-executing plans. The
/// provider may choose an approach, never an action, scope or permission.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261231140000_ZevBrainFoundation")]
public sealed class ZevBrainFoundation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE zev.brain_control(singleton boolean PRIMARY KEY CHECK(singleton));
        INSERT INTO zev.brain_control VALUES(true);
        CREATE TABLE zev.brain_knowledge(
          id uuid PRIMARY KEY CHECK(id<>'00000000-0000-0000-0000-000000000000'),
          revision bigint NOT NULL CHECK(revision BETWEEN 1 AND 1000),
          scope text NOT NULL CHECK(scope IN ('general','platform','club','playerx','footvers','engineering','football')),
          kind text NOT NULL CHECK(kind IN ('note','research')),
          title text NOT NULL CHECK(length(btrim(title)) BETWEEN 1 AND 100 AND title=btrim(title) AND title !~ '[[:cntrl:]]'),
          body text NOT NULL CHECK(length(btrim(body)) BETWEEN 1 AND 1200 AND body=btrim(body)),
          source_url text CHECK(source_url IS NULL OR (length(source_url) BETWEEN 9 AND 500
            AND source_url LIKE 'https://%' AND source_url !~ '[[:space:][:cntrl:]@?#]')),
          state text NOT NULL CHECK(state IN ('draft','reviewed','archived')),
          expires_on date CHECK(expires_on BETWEEN DATE '2000-01-01' AND DATE '2100-12-31'),
          created_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
          updated_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
          created_at timestamptz NOT NULL CHECK(isfinite(created_at)),
          updated_at timestamptz NOT NULL CHECK(isfinite(updated_at) AND updated_at>=created_at),
          CHECK(kind<>'research' OR source_url IS NOT NULL)
        );
        CREATE INDEX ix_zev_knowledge_scope ON zev.brain_knowledge(scope,state,updated_at DESC,id);
        CREATE TABLE zev.brain_knowledge_events(
          knowledge_id uuid NOT NULL REFERENCES zev.brain_knowledge(id) ON DELETE RESTRICT,
          revision bigint NOT NULL CHECK(revision BETWEEN 1 AND 1000),
          actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
          occurred_at timestamptz NOT NULL CHECK(isfinite(occurred_at)),
          state text NOT NULL CHECK(state IN ('draft','reviewed','archived')),
          PRIMARY KEY(knowledge_id,revision)
        );
        CREATE TABLE zev.brain_plans(
          id uuid PRIMARY KEY CHECK(id<>'00000000-0000-0000-0000-000000000000'),
          actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
          goal text NOT NULL CHECK(goal IN ('platform_health','club_match','club_finance','playerx_content',
            'footvers_review','engineering_review','football_research')),
          priority text NOT NULL CHECK(priority IN ('fast','balanced','quality')),
          requested_mode text NOT NULL CHECK(requested_mode IN ('local','assisted')),
          approach text NOT NULL CHECK(approach IN ('focused','thorough')),
          model_tier text NOT NULL CHECK(model_tier IN ('none','economy','advanced')),
          model_state text NOT NULL CHECK(model_state IN ('local','reserved','completed','fallback')),
          created_at timestamptz NOT NULL CHECK(isfinite(created_at)),
          model_finished_at timestamptz,
          policy_version integer NOT NULL CHECK(policy_version=1),
          CHECK((model_state='local' AND model_tier='none' AND model_finished_at IS NULL) OR
            (requested_mode='assisted' AND model_tier IN ('economy','advanced') AND
              ((model_state='reserved' AND model_finished_at IS NULL) OR
               (model_state IN ('completed','fallback') AND model_finished_at IS NOT NULL
                 AND isfinite(model_finished_at) AND model_finished_at>=created_at))))
        );
        CREATE INDEX ix_zev_plans_recent ON zev.brain_plans(created_at DESC,id);
        CREATE INDEX ix_zev_plans_model_budget ON zev.brain_plans(created_at,actor_id) WHERE model_tier<>'none';
        CREATE TABLE zev.brain_plan_knowledge(
          plan_id uuid NOT NULL REFERENCES zev.brain_plans(id) ON DELETE RESTRICT,
          knowledge_id uuid NOT NULL REFERENCES zev.brain_knowledge(id) ON DELETE RESTRICT,
          knowledge_revision bigint NOT NULL CHECK(knowledge_revision BETWEEN 1 AND 1000),
          PRIMARY KEY(plan_id,knowledge_id)
        );
        ALTER TABLE zev.brain_control ENABLE ROW LEVEL SECURITY;
        ALTER TABLE zev.brain_knowledge ENABLE ROW LEVEL SECURITY;
        ALTER TABLE zev.brain_knowledge_events ENABLE ROW LEVEL SECURITY;
        ALTER TABLE zev.brain_plans ENABLE ROW LEVEL SECURITY;
        ALTER TABLE zev.brain_plan_knowledge ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON zev.brain_control,zev.brain_knowledge,zev.brain_knowledge_events,
          zev.brain_plans,zev.brain_plan_knowledge FROM PUBLIC;

        CREATE FUNCTION zev.brain_knowledge_row(_id uuid) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $row$
          SELECT to_jsonb(k) FROM (SELECT id,revision,scope,kind,title,body,source_url,state,
            expires_on,created_at,updated_at FROM zev.brain_knowledge WHERE id=_id) k;
        $row$;

        CREATE FUNCTION zev.brain_plan_row(_id uuid) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $row$
          SELECT jsonb_build_object('id',p.id,'goal',p.goal,'priority',p.priority,'requested_mode',p.requested_mode,
            'approach',p.approach,'model_tier',p.model_tier,'model_state',p.model_state,
            'created_at',p.created_at,'policy_version',p.policy_version,
            'knowledge_refs',coalesce((SELECT jsonb_agg(jsonb_build_object(
               'id',r.knowledge_id,'revision',r.knowledge_revision,
               'current',k.revision=r.knowledge_revision AND k.state='reviewed'
                 AND (k.expires_on IS NULL OR k.expires_on >= (clock_timestamp() AT TIME ZONE 'UTC')::date),
               'title',CASE WHEN k.revision=r.knowledge_revision AND k.state='reviewed'
                 AND (k.expires_on IS NULL OR k.expires_on >= (clock_timestamp() AT TIME ZONE 'UTC')::date)
                 THEN k.title ELSE NULL END) ORDER BY r.knowledge_id)
              FROM zev.brain_plan_knowledge r JOIN zev.brain_knowledge k ON k.id=r.knowledge_id
              WHERE r.plan_id=p.id),'[]'::jsonb))
          FROM zev.brain_plans p WHERE p.id=_id;
        $row$;

        CREATE FUNCTION zev.admin_read_brain(_digest text,_scope text,_search text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        DECLARE result jsonb;
        BEGIN
          PERFORM zev.assert_monitor_admin(_digest);
          IF (_scope IS NOT NULL AND _scope NOT IN ('general','platform','club','playerx','footvers','engineering','football'))
            OR (_search IS NOT NULL AND (length(_search)>80 OR _search ~ '[[:cntrl:]]')) THEN
            RAISE EXCEPTION 'zev_invalid_knowledge_filter' USING ERRCODE='22023';
          END IF;
          WITH matching AS (
            SELECT id,updated_at FROM zev.brain_knowledge k WHERE (_scope IS NULL OR k.scope=_scope)
              AND (_search IS NULL OR strpos(lower(k.title),lower(_search))>0 OR strpos(lower(k.body),lower(_search))>0)
          )
          SELECT jsonb_build_object(
            'knowledge_total',(SELECT count(*) FROM matching),
            'plan_total',(SELECT count(*) FROM zev.brain_plans),
            'knowledge',coalesce((SELECT jsonb_agg(zev.brain_knowledge_row(id) ORDER BY updated_at DESC,id)
              FROM (SELECT id,updated_at FROM matching ORDER BY updated_at DESC,id LIMIT 50) rows),'[]'::jsonb),
            'plans',coalesce((SELECT jsonb_agg(zev.brain_plan_row(id) ORDER BY created_at DESC,id)
              FROM (SELECT id,created_at FROM zev.brain_plans ORDER BY created_at DESC,id LIMIT 20) rows),'[]'::jsonb))
            INTO result;
          RETURN result;
        END $read$;

        CREATE FUNCTION zev.admin_put_brain_knowledge(_digest text,_id uuid,_expected bigint,_scope text,
          _kind text,_title text,_body text,_source text,_state text,_expiry date) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $put$
        DECLARE actor uuid; row_after zev.brain_knowledge%ROWTYPE; tick timestamptz;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _id IS NULL OR _id='00000000-0000-0000-0000-000000000000' OR _expected IS NULL
            OR _expected NOT BETWEEN 0 AND 999 OR _scope IS NULL OR _kind IS NULL OR _state IS NULL
            OR _title IS NULL OR _body IS NULL OR _scope NOT IN ('general','platform','club','playerx','footvers','engineering','football')
            OR _kind NOT IN ('note','research') OR _state NOT IN ('draft','reviewed','archived')
            OR length(btrim(_title)) NOT BETWEEN 1 AND 100 OR _title<>btrim(_title) OR _title ~ '[[:cntrl:]]'
            OR length(btrim(_body)) NOT BETWEEN 1 AND 1200 OR _body<>btrim(_body)
            OR (_kind='research' AND _source IS NULL)
            OR (_source IS NOT NULL AND (length(_source) NOT BETWEEN 9 AND 500 OR _source NOT LIKE 'https://%'
              OR _source ~ '[[:space:][:cntrl:]@?#]'))
            OR (_expiry IS NOT NULL AND _expiry NOT BETWEEN DATE '2000-01-01' AND DATE '2100-12-31')
          THEN RAISE EXCEPTION 'zev_invalid_knowledge' USING ERRCODE='22023'; END IF;
          PERFORM 1 FROM zev.brain_control WHERE singleton FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_brain_control_missing'; END IF;
          IF (SELECT count(*) FROM zev.brain_knowledge_events)>=20000 THEN
            RAISE EXCEPTION 'zev_knowledge_history_capacity' USING ERRCODE='55000'; END IF;
          tick:=clock_timestamp();
          IF _expected=0 THEN
            IF (SELECT count(*) FROM zev.brain_knowledge)>=500 THEN
              RAISE EXCEPTION 'zev_knowledge_capacity' USING ERRCODE='55000'; END IF;
            INSERT INTO zev.brain_knowledge(id,revision,scope,kind,title,body,source_url,state,expires_on,
              created_by,updated_by,created_at,updated_at)
              VALUES(_id,1,_scope,_kind,_title,_body,_source,_state,_expiry,actor,actor,tick,tick)
              ON CONFLICT DO NOTHING RETURNING * INTO row_after;
          ELSE
            UPDATE zev.brain_knowledge SET revision=revision+1,scope=_scope,kind=_kind,title=_title,
              body=_body,source_url=_source,state=_state,expires_on=_expiry,updated_by=actor,updated_at=greatest(tick,created_at)
              WHERE id=_id AND revision=_expected RETURNING * INTO row_after;
          END IF;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_stale_knowledge' USING ERRCODE='40001'; END IF;
          INSERT INTO zev.brain_knowledge_events VALUES(_id,row_after.revision,actor,row_after.updated_at,_state);
          RETURN zev.brain_knowledge_row(_id);
        END $put$;

        CREATE FUNCTION zev.admin_create_brain_plan(_digest text,_id uuid,_goal text,_priority text,_mode text,_tier text)
          RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $create$
        DECLARE actor uuid; existing zev.brain_plans%ROWTYPE; scope_name text; selected_tier text;
          local_approach text; tick timestamptz; budget_start timestamptz;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          scope_name:=CASE _goal WHEN 'platform_health' THEN 'platform' WHEN 'club_match' THEN 'club'
            WHEN 'club_finance' THEN 'club' WHEN 'playerx_content' THEN 'playerx'
            WHEN 'footvers_review' THEN 'footvers' WHEN 'engineering_review' THEN 'engineering'
            WHEN 'football_research' THEN 'football' ELSE NULL END;
          IF _id IS NULL OR _id='00000000-0000-0000-0000-000000000000' OR scope_name IS NULL
            OR _priority IS NULL OR _priority NOT IN ('fast','balanced','quality')
            OR _mode IS NULL OR _mode NOT IN ('local','assisted') OR _tier IS NULL OR _tier NOT IN ('none','economy','advanced')
            OR (_tier<>'none' AND (_mode<>'assisted' OR scope_name IN ('platform','club')))
            OR (_tier='advanced' AND (_priority<>'quality' OR scope_name NOT IN ('engineering','football')))
          THEN RAISE EXCEPTION 'zev_invalid_plan' USING ERRCODE='22023'; END IF;
          PERFORM 1 FROM zev.brain_control WHERE singleton FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_brain_control_missing'; END IF;
          SELECT * INTO existing FROM zev.brain_plans WHERE id=_id;
          IF FOUND THEN
            IF existing.actor_id<>actor OR existing.goal<>_goal OR existing.priority<>_priority OR existing.requested_mode<>_mode
              THEN RAISE EXCEPTION 'zev_plan_id_conflict' USING ERRCODE='23505'; END IF;
            RETURN jsonb_build_object('claimed',false,'plan',zev.brain_plan_row(_id));
          END IF;
          IF (SELECT count(*) FROM zev.brain_plans)>=5000 THEN
            RAISE EXCEPTION 'zev_plan_capacity' USING ERRCODE='55000'; END IF;
          tick:=clock_timestamp();
          budget_start:=date_trunc('day',tick,'UTC');
          selected_tier:=_tier;
          -- Count reservations before dispatch, including failed or abandoned calls.
          -- A request ID can claim at most once; no retries or recursive delegation.
          IF selected_tier<>'none' AND
            ((SELECT count(*) FROM zev.brain_plans WHERE model_tier<>'none' AND created_at>=budget_start)>=20 OR
             (SELECT count(*) FROM zev.brain_plans WHERE model_tier<>'none' AND created_at>=budget_start AND actor_id=actor)>=8)
            THEN selected_tier:='none'; END IF;
          local_approach:=CASE WHEN _priority='quality' OR (_priority='balanced' AND scope_name IN ('engineering','football'))
            THEN 'thorough' ELSE 'focused' END;
          INSERT INTO zev.brain_plans(id,actor_id,goal,priority,requested_mode,approach,model_tier,model_state,created_at,policy_version)
            VALUES(_id,actor,_goal,_priority,_mode,local_approach,selected_tier,
              CASE WHEN selected_tier='none' THEN 'local' ELSE 'reserved' END,tick,1);
          -- Link only reviewed, current, relevant knowledge. Store revision
          -- references, not copied text; changed/expired references become stale.
          INSERT INTO zev.brain_plan_knowledge(plan_id,knowledge_id,knowledge_revision)
            SELECT _id,k.id,k.revision FROM zev.brain_knowledge k
            WHERE k.scope IN (scope_name,'general') AND k.state='reviewed'
              AND (k.expires_on IS NULL OR k.expires_on >= (tick AT TIME ZONE 'UTC')::date)
            ORDER BY (k.scope=scope_name) DESC,k.updated_at DESC,k.id LIMIT 3;
          RETURN jsonb_build_object('claimed',selected_tier<>'none','plan',zev.brain_plan_row(_id));
        END $create$;

        CREATE FUNCTION zev.admin_finish_brain_plan(_digest text,_id uuid,_approach text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
        DECLARE actor uuid; plan zev.brain_plans%ROWTYPE;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _id IS NULL OR (_approach IS NOT NULL AND _approach NOT IN ('focused','thorough'))
            THEN RAISE EXCEPTION 'zev_invalid_model_output' USING ERRCODE='22023'; END IF;
          SELECT * INTO plan FROM zev.brain_plans WHERE id=_id AND actor_id=actor FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          IF plan.model_state='reserved' THEN
            UPDATE zev.brain_plans SET approach=coalesce(_approach,approach),
              model_state=CASE WHEN _approach IS NULL THEN 'fallback' ELSE 'completed' END,
              model_finished_at=greatest(clock_timestamp(),created_at) WHERE id=_id;
          END IF;
          RETURN zev.brain_plan_row(_id);
        END $finish$;

        REVOKE ALL ON FUNCTION zev.brain_knowledge_row(uuid),zev.brain_plan_row(uuid),
          zev.admin_read_brain(text,text,text),
          zev.admin_put_brain_knowledge(text,uuid,bigint,text,text,text,text,text,text,date),
          zev.admin_create_brain_plan(text,uuid,text,text,text,text),
          zev.admin_finish_brain_plan(text,uuid,text) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.brain_control,zev.brain_knowledge,zev.brain_knowledge_events,
          zev.brain_plans,zev.brain_plan_knowledge IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.brain_knowledge) OR EXISTS(SELECT 1 FROM zev.brain_plans)
            OR EXISTS(SELECT 1 FROM zev.brain_knowledge_events)
          THEN RAISE EXCEPTION 'zev_brain_history_requires_forward_recovery'; END IF;
        END $protect$;
        DROP FUNCTION zev.admin_finish_brain_plan(text,uuid,text);
        DROP FUNCTION zev.admin_create_brain_plan(text,uuid,text,text,text,text);
        DROP FUNCTION zev.admin_put_brain_knowledge(text,uuid,bigint,text,text,text,text,text,text,date);
        DROP FUNCTION zev.admin_read_brain(text,text,text);
        DROP FUNCTION zev.brain_plan_row(uuid);
        DROP FUNCTION zev.brain_knowledge_row(uuid);
        DROP TABLE zev.brain_plan_knowledge,zev.brain_plans,zev.brain_knowledge_events,
          zev.brain_knowledge,zev.brain_control;
        """);
}
