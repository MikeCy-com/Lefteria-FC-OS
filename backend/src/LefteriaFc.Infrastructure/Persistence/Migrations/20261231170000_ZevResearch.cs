using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Bounded public bibliographic search receipts. External metadata
/// stays inert; only an explicit operator import creates a draft knowledge note.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261231170000_ZevResearch")]
public sealed class ZevResearch : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE zev.research_control(singleton boolean PRIMARY KEY CHECK(singleton));
        INSERT INTO zev.research_control VALUES(true);
        CREATE TABLE zev.research_searches(
          id uuid PRIMARY KEY CHECK(id<>'00000000-0000-0000-0000-000000000000'),
          actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
          topic text NOT NULL CHECK(topic IN ('youth_training','decision_making','injury_prevention','motivation','goalkeeping')),
          state text NOT NULL CHECK(state IN ('reserved','completed','failed')),
          requested_at timestamptz NOT NULL CHECK(isfinite(requested_at)),
          finished_at timestamptz,
          hit_count integer CHECK(hit_count>=0),
          articles jsonb NOT NULL DEFAULT '[]'::jsonb CHECK(jsonb_typeof(articles)='array' AND jsonb_array_length(articles)<=5),
          CHECK ((state='reserved' AND finished_at IS NULL AND hit_count IS NULL AND articles='[]'::jsonb)
            OR (state='failed' AND finished_at IS NOT NULL AND isfinite(finished_at)
              AND finished_at>=requested_at AND hit_count IS NULL AND articles='[]'::jsonb)
            OR (state='completed' AND finished_at IS NOT NULL AND isfinite(finished_at)
              AND finished_at>=requested_at AND hit_count IS NOT NULL AND hit_count>=jsonb_array_length(articles)))
        );
        CREATE INDEX ix_zev_research_budget ON zev.research_searches(requested_at,actor_id);
        CREATE INDEX ix_zev_research_actor_recent ON zev.research_searches(actor_id,requested_at DESC,id);
        CREATE TABLE zev.research_imports(
          pmid text PRIMARY KEY CHECK(pmid ~ '^[1-9][0-9]{0,9}$'),
          search_id uuid NOT NULL REFERENCES zev.research_searches(id) ON DELETE RESTRICT,
          knowledge_id uuid NOT NULL UNIQUE REFERENCES zev.brain_knowledge(id) ON DELETE RESTRICT,
          actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
          imported_at timestamptz NOT NULL CHECK(isfinite(imported_at))
        );
        ALTER TABLE zev.research_control ENABLE ROW LEVEL SECURITY;
        ALTER TABLE zev.research_searches ENABLE ROW LEVEL SECURITY;
        ALTER TABLE zev.research_imports ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON zev.research_control,zev.research_searches,zev.research_imports FROM PUBLIC;

        CREATE FUNCTION zev.research_row(_id uuid) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $row$
          SELECT to_jsonb(s) FROM (SELECT id,topic,state,requested_at,finished_at,hit_count,articles
            FROM zev.research_searches WHERE id=_id) s;
        $row$;

        CREATE FUNCTION zev.admin_read_research(_digest text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        DECLARE actor uuid; result jsonb;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          SELECT jsonb_build_object('total',(SELECT count(*) FROM zev.research_searches WHERE actor_id=actor),
            'searches',coalesce((SELECT jsonb_agg(zev.research_row(id) ORDER BY requested_at DESC,id)
              FROM (SELECT id,requested_at FROM zev.research_searches WHERE actor_id=actor
                    ORDER BY requested_at DESC,id LIMIT 20) rows),'[]'::jsonb)) INTO result;
          RETURN result;
        END $read$;

        CREATE FUNCTION zev.admin_reserve_research(_digest text,_id uuid,_topic text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $reserve$
        DECLARE actor uuid; existing zev.research_searches%ROWTYPE; tick timestamptz; budget_start timestamptz;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _id IS NULL OR _id='00000000-0000-0000-0000-000000000000' OR _topic IS NULL
            OR _topic NOT IN ('youth_training','decision_making','injury_prevention','motivation','goalkeeping')
            THEN RAISE EXCEPTION 'zev_invalid_research' USING ERRCODE='22023'; END IF;
          PERFORM 1 FROM zev.research_control WHERE singleton FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_research_control_missing'; END IF;
          SELECT * INTO existing FROM zev.research_searches WHERE id=_id;
          IF FOUND THEN
            IF existing.actor_id<>actor OR existing.topic<>_topic
              THEN RAISE EXCEPTION 'zev_research_id_conflict' USING ERRCODE='23505'; END IF;
            RETURN jsonb_build_object('claimed',false,'search',zev.research_row(_id));
          END IF;
          tick:=clock_timestamp();budget_start:=date_trunc('day',tick,'UTC');
          IF (SELECT count(*) FROM zev.research_searches)>=2000 OR
             (SELECT count(*) FROM zev.research_searches WHERE requested_at>=budget_start)>=12 OR
             (SELECT count(*) FROM zev.research_searches WHERE requested_at>=budget_start AND actor_id=actor)>=4
            THEN RAISE EXCEPTION 'zev_research_capacity' USING ERRCODE='55000'; END IF;
          INSERT INTO zev.research_searches(id,actor_id,topic,state,requested_at)
            VALUES(_id,actor,_topic,'reserved',tick);
          RETURN jsonb_build_object('claimed',true,'search',zev.research_row(_id));
        END $reserve$;

        CREATE FUNCTION zev.admin_finish_research(_digest text,_id uuid,_hits integer,_articles jsonb) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
        DECLARE actor uuid; prior zev.research_searches%ROWTYPE; item jsonb; seen text[]:=ARRAY[]::text[];
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _id IS NULL OR (_hits IS NULL AND _articles IS NOT NULL) OR (_hits IS NOT NULL AND
            (_hits<0 OR jsonb_typeof(_articles) IS DISTINCT FROM 'array' OR jsonb_array_length(_articles)>5
             OR jsonb_array_length(_articles)>_hits OR octet_length(_articles::text)>10000))
            THEN RAISE EXCEPTION 'zev_invalid_research_result' USING ERRCODE='22023'; END IF;
          IF _articles IS NOT NULL THEN
            FOR item IN SELECT value FROM jsonb_array_elements(_articles) LOOP
              IF jsonb_typeof(item) IS DISTINCT FROM 'object' OR NOT (item ?& ARRAY['pmid','title','journal','year'])
                OR (SELECT count(*) FROM jsonb_object_keys(item))<>4 OR
                jsonb_typeof(item->'pmid') IS DISTINCT FROM 'string' OR item->>'pmid' !~ '^[1-9][0-9]{0,9}$'
                OR item->>'pmid'=ANY(seen) OR jsonb_typeof(item->'title') IS DISTINCT FROM 'string'
                OR length(item->>'title') NOT BETWEEN 1 AND 300 OR item->>'title'<>btrim(item->>'title')
                OR item->>'title' ~ '[[:cntrl:]]'
                OR (item->'journal'<>'null'::jsonb AND (jsonb_typeof(item->'journal') IS DISTINCT FROM 'string'
                  OR length(item->>'journal') NOT BETWEEN 1 AND 150 OR item->>'journal'<>btrim(item->>'journal')
                  OR item->>'journal' ~ '[[:cntrl:]]'))
                OR (item->'year'<>'null'::jsonb AND (jsonb_typeof(item->'year') IS DISTINCT FROM 'number'
                  OR item->>'year' !~ '^(19[0-9]{2}|20[0-9]{2}|2100)$'))
              THEN RAISE EXCEPTION 'zev_invalid_research_article' USING ERRCODE='22023'; END IF;
              seen:=array_append(seen,item->>'pmid');
            END LOOP;
          END IF;
          SELECT * INTO prior FROM zev.research_searches WHERE id=_id AND actor_id=actor FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          IF prior.state='reserved' THEN
            UPDATE zev.research_searches SET state=CASE WHEN _hits IS NULL THEN 'failed' ELSE 'completed' END,
              finished_at=greatest(clock_timestamp(),requested_at),hit_count=_hits,articles=coalesce(_articles,'[]'::jsonb)
              WHERE id=_id;
          END IF;
          RETURN zev.research_row(_id);
        END $finish$;

        CREATE FUNCTION zev.admin_import_research(_digest text,_id uuid,_pmid text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $import$
        DECLARE actor uuid; candidate jsonb; knowledge uuid; note_title text; note_body text; prior uuid;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _id IS NULL OR _pmid IS NULL OR _pmid !~ '^[1-9][0-9]{0,9}$'
            THEN RAISE EXCEPTION 'zev_invalid_research_import' USING ERRCODE='22023'; END IF;
          PERFORM 1 FROM zev.research_control WHERE singleton FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_research_control_missing'; END IF;
          SELECT a INTO candidate FROM zev.research_searches s CROSS JOIN LATERAL jsonb_array_elements(s.articles) a
            WHERE s.id=_id AND s.actor_id=actor AND s.state='completed' AND a->>'pmid'=_pmid;
          IF candidate IS NULL THEN RAISE EXCEPTION 'zev_research_candidate_denied' USING ERRCODE='42501'; END IF;
          SELECT knowledge_id INTO prior FROM zev.research_imports WHERE pmid=_pmid;
          IF FOUND THEN RETURN jsonb_build_object('knowledge_id',prior,'pmid',_pmid,'created',false); END IF;
          knowledge:=gen_random_uuid();
          note_title:=btrim(left(candidate->>'title',100));
          note_body:='Bibliographic candidate from Europe PMC / PubMed (PMID '||_pmid||').'
            ||E'\n'||(candidate->>'title')
            ||E'\nJournal: '||coalesce(candidate->>'journal','Not provided')
            ||'; publication year: '||coalesce(candidate->>'year','Not provided')
            ||E'\nRead the source and verify its relevance, findings, limitations and current status before using it. No study findings have been extracted.';
          PERFORM zev.admin_put_brain_knowledge(_digest,knowledge,0,'football','research',
            note_title,note_body,'https://europepmc.org/article/MED/'||_pmid,'draft',NULL);
          INSERT INTO zev.research_imports(pmid,search_id,knowledge_id,actor_id,imported_at)
            VALUES(_pmid,_id,knowledge,actor,clock_timestamp());
          RETURN jsonb_build_object('knowledge_id',knowledge,'pmid',_pmid,'created',true);
        END $import$;

        REVOKE ALL ON FUNCTION zev.research_row(uuid),zev.admin_read_research(text),
          zev.admin_reserve_research(text,uuid,text),zev.admin_finish_research(text,uuid,integer,jsonb),
          zev.admin_import_research(text,uuid,text) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.research_control,zev.research_searches,zev.research_imports IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.research_searches) OR EXISTS(SELECT 1 FROM zev.research_imports)
            THEN RAISE EXCEPTION 'zev_research_history_requires_forward_recovery'; END IF;
        END $protect$;
        DROP FUNCTION zev.admin_import_research(text,uuid,text);
        DROP FUNCTION zev.admin_finish_research(text,uuid,integer,jsonb);
        DROP FUNCTION zev.admin_reserve_research(text,uuid,text);
        DROP FUNCTION zev.admin_read_research(text);
        DROP FUNCTION zev.research_row(uuid);
        DROP TABLE zev.research_imports,zev.research_searches,zev.research_control;
        """);
}
