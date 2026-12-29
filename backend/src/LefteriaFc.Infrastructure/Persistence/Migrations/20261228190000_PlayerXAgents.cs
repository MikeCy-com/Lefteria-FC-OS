using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Manual PlayerX draft requests only. The existing worker and editorial authorities remain separate.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228190000_PlayerXAgents")]
public sealed class PlayerXAgents : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE hub.playerx_agents (
          organization_id varchar(32) NOT NULL REFERENCES club.organizations(id) ON DELETE RESTRICT,
          agent varchar(24) NOT NULL,
          revision bigint NOT NULL CHECK (revision BETWEEN 1 AND 9007199254740991),
          enabled boolean NOT NULL,
          age_min smallint NOT NULL CHECK (age_min BETWEEN 6 AND 18),
          age_max smallint NOT NULL CHECK (age_max BETWEEN age_min AND 18),
          language varchar(2) NOT NULL CHECK (language IN ('el','en')),
          PRIMARY KEY (organization_id,agent),
          CHECK (organization_id IN ('lefteria_fc','lefteria_fc_academy')),
          CHECK (agent IN ('confidence','teamwork','resilience','learning','wellbeing')
            OR (organization_id='lefteria_fc_academy' AND agent IN ('passing_decisions','passing_execution')))
        );
        CREATE TABLE hub.playerx_agent_events (
          organization_id varchar(32) NOT NULL,
          agent varchar(24) NOT NULL,
          revision bigint NOT NULL CHECK (revision>0),
          actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
          occurred_at timestamptz NOT NULL DEFAULT clock_timestamp(),
          enabled boolean NOT NULL,
          age_min smallint NOT NULL CHECK (age_min BETWEEN 6 AND 18),
          age_max smallint NOT NULL CHECK (age_max BETWEEN age_min AND 18),
          language varchar(2) NOT NULL CHECK (language IN ('el','en')),
          brief_id uuid UNIQUE REFERENCES hub.ai_education_briefs(id) ON DELETE RESTRICT,
          PRIMARY KEY (organization_id,agent,revision),
          FOREIGN KEY (organization_id,agent) REFERENCES hub.playerx_agents(organization_id,agent) ON DELETE RESTRICT,
          CHECK (brief_id IS NULL OR enabled)
        );
        CREATE INDEX ix_playerx_agent_runs ON hub.playerx_agent_events(organization_id,agent,revision DESC)
          WHERE brief_id IS NOT NULL;
        REVOKE ALL ON TABLE hub.playerx_agents,hub.playerx_agent_events FROM PUBLIC;
        ALTER TABLE hub.playerx_agents ENABLE ROW LEVEL SECURITY;
        ALTER TABLE hub.playerx_agent_events ENABLE ROW LEVEL SECURITY;

        CREATE FUNCTION hub.read_playerx_agents(_digest text,_owner text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        DECLARE result jsonb;
        BEGIN
          PERFORM hub.assert_playerx_editor(_digest,_owner);
          SELECT jsonb_build_object('organization_id',_owner,'agents',
            jsonb_agg(jsonb_build_object(
              'agent',topic.name,'revision',coalesce(a.revision,0),'enabled',coalesce(a.enabled,false),
              'age_min',coalesce(a.age_min,10),'age_max',coalesce(a.age_max,12),'language',coalesce(a.language,'el'),
              'runs',coalesce((
                SELECT jsonb_agg(snapshot.run ORDER BY snapshot.revision DESC) FROM (
                  SELECT e.revision,jsonb_build_object(
                    'run_id',b.id,'status',b.status,'requested_at',b.created_at,'completed_at',b.completed_at,
                    'age_min',b.age_min,'age_max',b.age_max,'language',b.language,'attempts',b.attempts,
                    'draft_id',c.id) AS run
                  FROM hub.playerx_agent_events e
                  JOIN hub.ai_education_briefs b ON b.id=e.brief_id AND b.organization_id=e.organization_id
                    AND b.audience='player' AND b.topic=e.agent
                  LEFT JOIN hub.content c ON c.id=b.content_id AND c.organization_id=e.organization_id
                    AND c.audience_player AND NOT c.audience_parent AND b.status='completed'
                  WHERE e.organization_id=_owner AND e.agent=topic.name AND e.brief_id IS NOT NULL
                  ORDER BY e.revision DESC LIMIT 5
                ) snapshot
              ),'[]'::jsonb)) ORDER BY topic.ord))
          INTO result
          FROM unnest(ARRAY['confidence','teamwork','resilience','learning','wellbeing',
                'passing_decisions','passing_execution']) WITH ORDINALITY AS topic(name,ord)
          LEFT JOIN hub.playerx_agents a ON a.organization_id=_owner AND a.agent=topic.name
          WHERE _owner='lefteria_fc_academy' OR topic.name NOT IN ('passing_decisions','passing_execution');
          RETURN result;
        END $read$;
        REVOKE ALL ON FUNCTION hub.read_playerx_agents(text,text) FROM PUBLIC;

        CREATE FUNCTION hub.configure_playerx_agent(
          _digest text,_owner text,_agent text,_expected bigint,_enabled boolean,
          _min smallint,_max smallint,_language text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $configure$
        DECLARE actor uuid; row_after hub.playerx_agents%ROWTYPE;
        BEGIN
          actor:=hub.assert_playerx_editor(_digest,_owner);
          IF _expected IS NULL OR _expected<0 OR _enabled IS NULL OR _min IS NULL OR _max IS NULL
             OR _min NOT BETWEEN 6 AND 18 OR _max NOT BETWEEN _min AND 18
             OR _language IS NULL OR _language NOT IN ('el','en') OR _agent IS NULL
             OR NOT (_agent IN ('confidence','teamwork','resilience','learning','wellbeing')
               OR (_owner='lefteria_fc_academy' AND _agent IN ('passing_decisions','passing_execution')))
            THEN RAISE EXCEPTION 'invalid_agent' USING ERRCODE='22023'; END IF;
          IF _expected=0 THEN
            INSERT INTO hub.playerx_agents(organization_id,agent,revision,enabled,age_min,age_max,language)
              VALUES (_owner,_agent,1,_enabled,_min,_max,_language)
              ON CONFLICT DO NOTHING RETURNING * INTO row_after;
          ELSE
            UPDATE hub.playerx_agents SET revision=revision+1,enabled=_enabled,age_min=_min,age_max=_max,language=_language
              WHERE organization_id=_owner AND agent=_agent AND revision=_expected RETURNING * INTO row_after;
          END IF;
          IF NOT FOUND THEN RAISE EXCEPTION 'stale_agent' USING ERRCODE='40001'; END IF;
          INSERT INTO hub.playerx_agent_events(organization_id,agent,revision,actor_id,enabled,age_min,age_max,language)
            VALUES (_owner,_agent,row_after.revision,actor,_enabled,_min,_max,_language);
          RETURN hub.read_playerx_agents(_digest,_owner);
        END $configure$;
        REVOKE ALL ON FUNCTION hub.configure_playerx_agent(text,text,text,bigint,boolean,smallint,smallint,text) FROM PUBLIC;

        CREATE FUNCTION hub.run_playerx_agent(
          _digest text,_owner text,_agent text,_expected bigint,_brief uuid) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $run$
        DECLARE actor uuid; cfg hub.playerx_agents%ROWTYPE;
        BEGIN
          actor:=hub.assert_playerx_editor(_digest,_owner);
          IF _expected IS NULL OR _expected<1 OR _brief IS NULL OR _agent IS NULL
            THEN RAISE EXCEPTION 'invalid_agent_request' USING ERRCODE='22023'; END IF;
          SELECT * INTO cfg FROM hub.playerx_agents WHERE organization_id=_owner AND agent=_agent FOR UPDATE;
          IF NOT FOUND OR cfg.revision<>_expected
            THEN RAISE EXCEPTION 'stale_agent' USING ERRCODE='40001'; END IF;
          IF NOT cfg.enabled THEN RAISE EXCEPTION 'paused_agent' USING ERRCODE='55000'; END IF;
          IF EXISTS (SELECT 1 FROM hub.playerx_agent_events e
                JOIN hub.ai_education_briefs b ON b.id=e.brief_id AND b.organization_id=e.organization_id
                WHERE e.organization_id=_owner AND e.agent=_agent AND b.status IN ('pending','processing'))
            THEN RAISE EXCEPTION 'pending_agent_request' USING ERRCODE='23505'; END IF;
          -- No supplied prompts, learner data, parent audience, worker credentials or publishing authority.
          PERFORM hub.request_admin_ai_education(_digest,_owner,_brief,'player',cfg.age_min,cfg.age_max,
            cfg.agent::text,cfg.language::text);
          UPDATE hub.playerx_agents SET revision=revision+1 WHERE organization_id=_owner AND agent=_agent;
          INSERT INTO hub.playerx_agent_events(organization_id,agent,revision,actor_id,enabled,age_min,age_max,language,brief_id)
            VALUES (_owner,_agent,cfg.revision+1,actor,true,cfg.age_min,cfg.age_max,cfg.language,_brief);
          RETURN hub.read_playerx_agents(_digest,_owner);
        END $run$;
        REVOKE ALL ON FUNCTION hub.run_playerx_agent(text,text,text,bigint,uuid) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE hub.playerx_agents,hub.playerx_agent_events IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM hub.playerx_agents) OR EXISTS(SELECT 1 FROM hub.playerx_agent_events)
            THEN RAISE EXCEPTION 'playerx_agent_history_requires_forward_recovery'; END IF;
        END $protect$;
        DROP FUNCTION hub.run_playerx_agent(text,text,text,bigint,uuid);
        DROP FUNCTION hub.configure_playerx_agent(text,text,text,bigint,boolean,smallint,smallint,text);
        DROP FUNCTION hub.read_playerx_agents(text,text);
        DROP TABLE hub.playerx_agent_events,hub.playerx_agents;
        """);
}
