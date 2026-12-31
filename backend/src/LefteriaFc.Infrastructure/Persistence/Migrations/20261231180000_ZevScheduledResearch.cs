using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Explicit, revocable delegation of one bounded public research
/// search per interval. No stored staff session or business-write authority.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261231180000_ZevScheduledResearch")]
public sealed class ZevScheduledResearch : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE zev.research_schedule(
          singleton boolean PRIMARY KEY CHECK(singleton),
          revision bigint NOT NULL CHECK(revision BETWEEN 0 AND 9007199254740991),
          enabled boolean NOT NULL,
          actor_id uuid REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
          topic text NOT NULL CHECK(topic IN ('youth_training','decision_making','injury_prevention','motivation','goalkeeping')),
          interval_hours integer NOT NULL CHECK(interval_hours IN (24,48,72,168)),
          next_due_at timestamptz CHECK(isfinite(next_due_at)),
          active_id uuid REFERENCES zev.research_searches(id) ON DELETE RESTRICT,
          lease uuid,
          lease_until timestamptz CHECK(isfinite(lease_until)),
          last_search_id uuid REFERENCES zev.research_searches(id) ON DELETE RESTRICT,
          CHECK(enabled=(next_due_at IS NOT NULL)),
          CHECK(NOT enabled OR actor_id IS NOT NULL),
          CHECK((active_id IS NULL AND lease IS NULL AND lease_until IS NULL) OR
            (enabled AND active_id IS NOT NULL AND lease IS NOT NULL AND lease_until IS NOT NULL AND active_id=last_search_id))
        );
        INSERT INTO zev.research_schedule(singleton,revision,enabled,topic,interval_hours)
          VALUES(true,0,false,'youth_training',24);
        CREATE TABLE zev.research_schedule_events(
          revision bigint PRIMARY KEY CHECK(revision>0),
          actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
          changed_at timestamptz NOT NULL CHECK(isfinite(changed_at)),
          enabled boolean NOT NULL,
          topic text NOT NULL,
          interval_hours integer NOT NULL
        );
        ALTER TABLE zev.research_schedule ENABLE ROW LEVEL SECURITY;
        ALTER TABLE zev.research_schedule_events ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON zev.research_schedule,zev.research_schedule_events FROM PUBLIC;

        -- Account and grants are locked in the same order as the session
        -- boundary, but a scheduled public query has no stored staff cookie.
        CREATE FUNCTION zev.research_delegate_allowed(_actor uuid) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $guard$
        BEGIN
          PERFORM 1 FROM identity.admin_accounts a WHERE a.id=_actor AND a.is_active
            AND a.role='super_admin' AND NOT a.invite_pending AND NOT a.otp2fa_enabled
            AND a.password_hash IS NOT NULL FOR SHARE;
          IF NOT FOUND THEN RETURN false; END IF;
          PERFORM 1 FROM identity.admin_organization_grants g WHERE g.admin_account_id=_actor
            AND g.organization_id='lefteria_fc' FOR SHARE;
          IF NOT FOUND THEN RETURN false; END IF;
          PERFORM 1 FROM identity.admin_organization_grants g WHERE g.admin_account_id=_actor
            AND g.organization_id='lefteria_fc_academy' FOR SHARE;
          RETURN FOUND;
        END $guard$;

        CREATE FUNCTION zev.research_schedule_row() RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $row$
          SELECT jsonb_build_object('revision',s.revision,'enabled',s.enabled,'topic',s.topic,
            'interval_hours',s.interval_hours,'next_due_at',s.next_due_at,
            'running',s.active_id IS NOT NULL,'last_search',zev.research_row(s.last_search_id))
          FROM zev.research_schedule s WHERE singleton;
        $row$;

        CREATE FUNCTION zev.admin_read_research_schedule(_digest text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        BEGIN
          PERFORM zev.assert_monitor_admin(_digest);
          RETURN zev.research_schedule_row();
        END $read$;

        CREATE FUNCTION zev.admin_configure_research_schedule(_digest text,_expected bigint,
          _enabled boolean,_topic text,_hours integer) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $configure$
        DECLARE actor uuid; s zev.research_schedule%ROWTYPE; tick timestamptz;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _expected IS NULL OR _expected NOT BETWEEN 0 AND 9007199254740990 OR _enabled IS NULL
            OR _topic IS NULL OR _topic NOT IN ('youth_training','decision_making','injury_prevention','motivation','goalkeeping')
            OR _hours IS NULL OR _hours NOT IN (24,48,72,168)
            THEN RAISE EXCEPTION 'zev_invalid_research_schedule' USING ERRCODE='22023'; END IF;
          PERFORM 1 FROM zev.research_control WHERE singleton FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_research_control_missing'; END IF;
          SELECT * INTO STRICT s FROM zev.research_schedule WHERE singleton FOR UPDATE;
          IF s.revision<>_expected THEN RAISE EXCEPTION 'zev_stale_research_schedule' USING ERRCODE='40001'; END IF;
          IF s.enabled=_enabled AND s.topic=_topic AND s.interval_hours=_hours
            AND (NOT _enabled OR s.actor_id=actor) THEN RETURN zev.research_schedule_row(); END IF;
          IF (SELECT count(*) FROM zev.research_schedule_events)>=5000
            THEN RAISE EXCEPTION 'zev_schedule_history_capacity' USING ERRCODE='55000'; END IF;
          tick:=clock_timestamp();
          IF s.active_id IS NOT NULL THEN
            UPDATE zev.research_searches SET state='failed',finished_at=greatest(tick,requested_at)
              WHERE id=s.active_id AND state='reserved';
          END IF;
          UPDATE zev.research_schedule SET revision=revision+1,enabled=_enabled,
            actor_id=CASE WHEN _enabled THEN actor ELSE NULL END,topic=_topic,interval_hours=_hours,
            -- An edit cannot accelerate an already scheduled dispatch.
            next_due_at=CASE WHEN _enabled THEN greatest(tick+make_interval(hours=>_hours),s.next_due_at) ELSE NULL END,
            active_id=NULL,lease=NULL,lease_until=NULL
            WHERE singleton;
          INSERT INTO zev.research_schedule_events VALUES(s.revision+1,actor,tick,_enabled,_topic,_hours);
          RETURN zev.research_schedule_row();
        END $configure$;

        CREATE FUNCTION zev.research_schedule_claim() RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $claim$
        DECLARE initial zev.research_schedule%ROWTYPE; s zev.research_schedule%ROWTYPE;
          allowed boolean; tick timestamptz; budget_start timestamptz; job uuid; token uuid;
        BEGIN
          SELECT * INTO STRICT initial FROM zev.research_schedule WHERE singleton;
          IF NOT initial.enabled THEN RETURN NULL; END IF;
          allowed:=zev.research_delegate_allowed(initial.actor_id);
          PERFORM 1 FROM zev.research_control WHERE singleton FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_research_control_missing'; END IF;
          SELECT * INTO STRICT s FROM zev.research_schedule WHERE singleton FOR UPDATE;
          IF NOT s.enabled OR s.revision<>initial.revision OR s.actor_id IS DISTINCT FROM initial.actor_id
            THEN RETURN NULL; END IF;
          tick:=clock_timestamp();
          IF NOT allowed THEN
            -- Stop this delegation until a newly authenticated administrator
            -- explicitly configures it again. In-flight results become invalid.
            IF s.active_id IS NOT NULL THEN
              UPDATE zev.research_searches SET state='failed',finished_at=greatest(tick,requested_at)
                WHERE id=s.active_id AND state='reserved';
            END IF;
            UPDATE zev.research_schedule SET enabled=false,next_due_at=NULL,actor_id=NULL,
              active_id=NULL,lease=NULL,lease_until=NULL WHERE singleton;
            RETURN NULL;
          END IF;
          IF s.active_id IS NOT NULL THEN
            IF s.lease_until>tick THEN RETURN NULL; END IF;
            UPDATE zev.research_searches SET state='failed',finished_at=greatest(tick,requested_at)
              WHERE id=s.active_id AND state='reserved';
            UPDATE zev.research_schedule SET active_id=NULL,lease=NULL,lease_until=NULL WHERE singleton;
            -- Do not reclaim an abandoned dispatch or catch up on missed runs.
            RETURN NULL;
          END IF;
          IF s.next_due_at>tick THEN RETURN NULL; END IF;
          budget_start:=date_trunc('day',tick,'UTC');
          IF (SELECT count(*) FROM zev.research_searches)>=2000 OR
             (SELECT count(*) FROM zev.research_searches WHERE requested_at>=budget_start)>=12 OR
             (SELECT count(*) FROM zev.research_searches WHERE requested_at>=budget_start AND actor_id=s.actor_id)>=4
          THEN RETURN NULL; END IF;
          job:=gen_random_uuid();token:=gen_random_uuid();
          INSERT INTO zev.research_searches(id,actor_id,topic,state,requested_at)
            VALUES(job,s.actor_id,s.topic,'reserved',tick);
          UPDATE zev.research_schedule SET active_id=job,lease=token,lease_until=tick+interval '2 minutes',
            last_search_id=job,next_due_at=tick+make_interval(hours=>s.interval_hours) WHERE singleton;
          RETURN jsonb_build_object('id',job,'topic',s.topic,'lease',token);
        END $claim$;

        CREATE FUNCTION zev.validate_research_metadata(_hits integer,_articles jsonb) RETURNS void
          LANGUAGE plpgsql IMMUTABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $validate$
        DECLARE item jsonb; seen text[]:=ARRAY[]::text[];
        BEGIN
          IF (_hits IS NULL AND _articles IS NOT NULL) OR (_hits IS NOT NULL AND
            (_hits<0 OR jsonb_typeof(_articles) IS DISTINCT FROM 'array' OR jsonb_array_length(_articles)>5
             OR jsonb_array_length(_articles)>_hits OR octet_length(_articles::text)>10000))
            THEN RAISE EXCEPTION 'zev_invalid_research_result' USING ERRCODE='22023'; END IF;
          IF _articles IS NOT NULL THEN
            FOR item IN SELECT value FROM jsonb_array_elements(_articles) LOOP
              IF jsonb_typeof(item) IS DISTINCT FROM 'object' OR NOT (item ?& ARRAY['pmid','title','journal','year'])
                OR (SELECT count(*) FROM jsonb_object_keys(item))<>4 OR
                jsonb_typeof(item->'pmid') IS DISTINCT FROM 'string' OR item->>'pmid' !~ '^[1-9][0-9]{0,9}(_id uuid,_lease uuid,_hits integer,_articles jsonb) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
        DECLARE initial zev.research_schedule%ROWTYPE; s zev.research_schedule%ROWTYPE;
          allowed boolean; tick timestamptz;
        BEGIN
          SELECT * INTO STRICT initial FROM zev.research_schedule WHERE singleton;
          IF _id IS NULL OR _lease IS NULL OR NOT initial.enabled OR initial.active_id IS DISTINCT FROM _id
            OR initial.lease IS DISTINCT FROM _lease THEN RETURN false; END IF;
          allowed:=zev.research_delegate_allowed(initial.actor_id);
          PERFORM 1 FROM zev.research_control WHERE singleton FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_research_control_missing'; END IF;
          SELECT * INTO STRICT s FROM zev.research_schedule WHERE singleton FOR UPDATE;
          IF NOT s.enabled OR s.revision<>initial.revision OR s.actor_id IS DISTINCT FROM initial.actor_id
            OR s.active_id IS DISTINCT FROM _id OR s.lease IS DISTINCT FROM _lease THEN RETURN false; END IF;
          tick:=clock_timestamp();
          IF NOT allowed OR s.lease_until<=tick THEN
            UPDATE zev.research_searches SET state='failed',finished_at=greatest(tick,requested_at)
              WHERE id=_id AND state='reserved';
            UPDATE zev.research_schedule SET active_id=NULL,lease=NULL,lease_until=NULL,
              enabled=allowed,next_due_at=CASE WHEN allowed THEN next_due_at ELSE NULL END,
              actor_id=CASE WHEN allowed THEN actor_id ELSE NULL END WHERE singleton;
            RETURN false;
          END IF;
          PERFORM zev.validate_research_metadata(_hits,_articles);
          UPDATE zev.research_searches SET state=CASE WHEN _hits IS NULL THEN 'failed' ELSE 'completed' END,
            finished_at=greatest(tick,requested_at),hit_count=_hits,articles=coalesce(_articles,'[]'::jsonb)
            WHERE id=_id AND actor_id=s.actor_id AND state='reserved';
          IF NOT FOUND THEN RETURN false; END IF;
          UPDATE zev.research_schedule SET active_id=NULL,lease=NULL,lease_until=NULL WHERE singleton;
          RETURN true;
        END $finish$;

        REVOKE ALL ON FUNCTION zev.research_delegate_allowed(uuid),zev.research_schedule_row(),
          zev.admin_read_research_schedule(text),zev.admin_configure_research_schedule(text,bigint,boolean,text,integer),
          zev.research_schedule_claim(),zev.research_schedule_finish(uuid,uuid,integer,jsonb) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.research_schedule,zev.research_schedule_events IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.research_schedule WHERE revision<>0 OR last_search_id IS NOT NULL)
            OR EXISTS(SELECT 1 FROM zev.research_schedule_events)
            THEN RAISE EXCEPTION 'zev_research_schedule_requires_forward_recovery'; END IF;
        END $protect$;
        DROP FUNCTION zev.research_schedule_finish(uuid,uuid,integer,jsonb);
        DROP FUNCTION zev.research_schedule_claim();
        DROP FUNCTION zev.admin_configure_research_schedule(text,bigint,boolean,text,integer);
        DROP FUNCTION zev.admin_read_research_schedule(text);
        DROP FUNCTION zev.research_schedule_row();
        DROP FUNCTION zev.research_delegate_allowed(uuid);
        CREATE OR REPLACE FUNCTION zev.admin_finish_research(_digest text,_id uuid,_hits integer,_articles jsonb) RETURNS jsonb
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
                jsonb_typeof(item->'pmid') IS DISTINCT FROM 'string' OR item->>'pmid' !~ '^[1-9][0-9]{0,9}
        """);
}

                OR item->>'pmid'=ANY(seen) OR jsonb_typeof(item->'title') IS DISTINCT FROM 'string'
                OR length(item->>'title') NOT BETWEEN 1 AND 300 OR item->>'title'<>btrim(item->>'title')
                OR item->>'title' ~ '[[:cntrl:]]'
                OR (item->'journal'<>'null'::jsonb AND (jsonb_typeof(item->'journal') IS DISTINCT FROM 'string'
                  OR length(item->>'journal') NOT BETWEEN 1 AND 150 OR item->>'journal'<>btrim(item->>'journal')
                  OR item->>'journal' ~ '[[:cntrl:]]'))
                OR (item->'year'<>'null'::jsonb AND (jsonb_typeof(item->'year') IS DISTINCT FROM 'number'
                  OR item->>'year' !~ '^(19[0-9]{2}|20[0-9]{2}|2100)(_id uuid,_lease uuid,_hits integer,_articles jsonb) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
        DECLARE initial zev.research_schedule%ROWTYPE; s zev.research_schedule%ROWTYPE;
          allowed boolean; tick timestamptz;
        BEGIN
          SELECT * INTO STRICT initial FROM zev.research_schedule WHERE singleton;
          IF _id IS NULL OR _lease IS NULL OR NOT initial.enabled OR initial.active_id IS DISTINCT FROM _id
            OR initial.lease IS DISTINCT FROM _lease THEN RETURN false; END IF;
          allowed:=zev.research_delegate_allowed(initial.actor_id);
          PERFORM 1 FROM zev.research_control WHERE singleton FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_research_control_missing'; END IF;
          SELECT * INTO STRICT s FROM zev.research_schedule WHERE singleton FOR UPDATE;
          IF NOT s.enabled OR s.revision<>initial.revision OR s.actor_id IS DISTINCT FROM initial.actor_id
            OR s.active_id IS DISTINCT FROM _id OR s.lease IS DISTINCT FROM _lease THEN RETURN false; END IF;
          tick:=clock_timestamp();
          IF NOT allowed OR s.lease_until<=tick THEN
            UPDATE zev.research_searches SET state='failed',finished_at=greatest(tick,requested_at)
              WHERE id=_id AND state='reserved';
            UPDATE zev.research_schedule SET active_id=NULL,lease=NULL,lease_until=NULL,
              enabled=allowed,next_due_at=CASE WHEN allowed THEN next_due_at ELSE NULL END,
              actor_id=CASE WHEN allowed THEN actor_id ELSE NULL END WHERE singleton;
            RETURN false;
          END IF;
          PERFORM zev.validate_research_metadata(_hits,_articles);
          UPDATE zev.research_searches SET state=CASE WHEN _hits IS NULL THEN 'failed' ELSE 'completed' END,
            finished_at=greatest(tick,requested_at),hit_count=_hits,articles=coalesce(_articles,'[]'::jsonb)
            WHERE id=_id AND actor_id=s.actor_id AND state='reserved';
          IF NOT FOUND THEN RETURN false; END IF;
          UPDATE zev.research_schedule SET active_id=NULL,lease=NULL,lease_until=NULL WHERE singleton;
          RETURN true;
        END $finish$;

        REVOKE ALL ON FUNCTION zev.research_delegate_allowed(uuid),zev.research_schedule_row(),
          zev.admin_read_research_schedule(text),zev.admin_configure_research_schedule(text,bigint,boolean,text,integer),
          zev.research_schedule_claim(),zev.research_schedule_finish(uuid,uuid,integer,jsonb) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.research_schedule,zev.research_schedule_events IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.research_schedule WHERE revision<>0 OR last_search_id IS NOT NULL)
            OR EXISTS(SELECT 1 FROM zev.research_schedule_events)
            THEN RAISE EXCEPTION 'zev_research_schedule_requires_forward_recovery'; END IF;
        END $protect$;
        DROP FUNCTION zev.research_schedule_finish(uuid,uuid,integer,jsonb);
        DROP FUNCTION zev.research_schedule_claim();
        DROP FUNCTION zev.admin_configure_research_schedule(text,bigint,boolean,text,integer);
        DROP FUNCTION zev.admin_read_research_schedule(text);
        DROP FUNCTION zev.research_schedule_row();
        DROP FUNCTION zev.research_delegate_allowed(uuid);
        DROP TABLE zev.research_schedule_events,zev.research_schedule;
        """);
}
))
              THEN RAISE EXCEPTION 'zev_invalid_research_article' USING ERRCODE='22023'; END IF;
              seen:=array_append(seen,item->>'pmid');
            END LOOP;
          END IF;
        END $validate$;
        REVOKE ALL ON FUNCTION zev.validate_research_metadata(integer,jsonb) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION zev.admin_finish_research(_digest text,_id uuid,_hits integer,_articles jsonb) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
        DECLARE actor uuid; prior zev.research_searches%ROWTYPE; 
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _id IS NULL THEN RAISE EXCEPTION 'zev_invalid_research_result' USING ERRCODE='22023'; END IF;
          PERFORM zev.validate_research_metadata(_hits,_articles);
          PERFORM 1 FROM zev.research_control WHERE singleton FOR UPDATE;
          -- Manual session authority does not include completing a worker lease.
          IF EXISTS(SELECT 1 FROM zev.research_schedule WHERE active_id=_id)
            THEN RAISE EXCEPTION 'zev_research_worker_lease_required' USING ERRCODE='42501'; END IF;
          SELECT * INTO prior FROM zev.research_searches WHERE id=_id AND actor_id=actor FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          IF prior.state='reserved' THEN
            UPDATE zev.research_searches SET state=CASE WHEN _hits IS NULL THEN 'failed' ELSE 'completed' END,
              finished_at=greatest(clock_timestamp(),requested_at),hit_count=_hits,articles=coalesce(_articles,'[]'::jsonb)
              WHERE id=_id;
          END IF;
          RETURN zev.research_row(_id);
        END $finish$;

        CREATE FUNCTION zev.research_schedule_finish(_id uuid,_lease uuid,_hits integer,_articles jsonb) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
        DECLARE initial zev.research_schedule%ROWTYPE; s zev.research_schedule%ROWTYPE;
          allowed boolean; tick timestamptz;
        BEGIN
          SELECT * INTO STRICT initial FROM zev.research_schedule WHERE singleton;
          IF _id IS NULL OR _lease IS NULL OR NOT initial.enabled OR initial.active_id IS DISTINCT FROM _id
            OR initial.lease IS DISTINCT FROM _lease THEN RETURN false; END IF;
          allowed:=zev.research_delegate_allowed(initial.actor_id);
          PERFORM 1 FROM zev.research_control WHERE singleton FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_research_control_missing'; END IF;
          SELECT * INTO STRICT s FROM zev.research_schedule WHERE singleton FOR UPDATE;
          IF NOT s.enabled OR s.revision<>initial.revision OR s.actor_id IS DISTINCT FROM initial.actor_id
            OR s.active_id IS DISTINCT FROM _id OR s.lease IS DISTINCT FROM _lease THEN RETURN false; END IF;
          tick:=clock_timestamp();
          IF NOT allowed OR s.lease_until<=tick THEN
            UPDATE zev.research_searches SET state='failed',finished_at=greatest(tick,requested_at)
              WHERE id=_id AND state='reserved';
            UPDATE zev.research_schedule SET active_id=NULL,lease=NULL,lease_until=NULL,
              enabled=allowed,next_due_at=CASE WHEN allowed THEN next_due_at ELSE NULL END,
              actor_id=CASE WHEN allowed THEN actor_id ELSE NULL END WHERE singleton;
            RETURN false;
          END IF;
          PERFORM zev.validate_research_metadata(_hits,_articles);
          UPDATE zev.research_searches SET state=CASE WHEN _hits IS NULL THEN 'failed' ELSE 'completed' END,
            finished_at=greatest(tick,requested_at),hit_count=_hits,articles=coalesce(_articles,'[]'::jsonb)
            WHERE id=_id AND actor_id=s.actor_id AND state='reserved';
          IF NOT FOUND THEN RETURN false; END IF;
          UPDATE zev.research_schedule SET active_id=NULL,lease=NULL,lease_until=NULL WHERE singleton;
          RETURN true;
        END $finish$;

        REVOKE ALL ON FUNCTION zev.research_delegate_allowed(uuid),zev.research_schedule_row(),
          zev.admin_read_research_schedule(text),zev.admin_configure_research_schedule(text,bigint,boolean,text,integer),
          zev.research_schedule_claim(),zev.research_schedule_finish(uuid,uuid,integer,jsonb) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.research_schedule,zev.research_schedule_events IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.research_schedule WHERE revision<>0 OR last_search_id IS NOT NULL)
            OR EXISTS(SELECT 1 FROM zev.research_schedule_events)
            THEN RAISE EXCEPTION 'zev_research_schedule_requires_forward_recovery'; END IF;
        END $protect$;
        DROP FUNCTION zev.research_schedule_finish(uuid,uuid,integer,jsonb);
        DROP FUNCTION zev.research_schedule_claim();
        DROP FUNCTION zev.admin_configure_research_schedule(text,bigint,boolean,text,integer);
        DROP FUNCTION zev.admin_read_research_schedule(text);
        DROP FUNCTION zev.research_schedule_row();
        DROP FUNCTION zev.research_delegate_allowed(uuid);
        DROP TABLE zev.research_schedule_events,zev.research_schedule;
        """);
}

                OR item->>'pmid'=ANY(seen) OR jsonb_typeof(item->'title') IS DISTINCT FROM 'string'
                OR length(item->>'title') NOT BETWEEN 1 AND 300 OR item->>'title'<>btrim(item->>'title')
                OR item->>'title' ~ '[[:cntrl:]]'
                OR (item->'journal'<>'null'::jsonb AND (jsonb_typeof(item->'journal') IS DISTINCT FROM 'string'
                  OR length(item->>'journal') NOT BETWEEN 1 AND 150 OR item->>'journal'<>btrim(item->>'journal')
                  OR item->>'journal' ~ '[[:cntrl:]]'))
                OR (item->'year'<>'null'::jsonb AND (jsonb_typeof(item->'year') IS DISTINCT FROM 'number'
                  OR item->>'year' !~ '^(19[0-9]{2}|20[0-9]{2}|2100)
        """);
}

                OR item->>'pmid'=ANY(seen) OR jsonb_typeof(item->'title') IS DISTINCT FROM 'string'
                OR length(item->>'title') NOT BETWEEN 1 AND 300 OR item->>'title'<>btrim(item->>'title')
                OR item->>'title' ~ '[[:cntrl:]]'
                OR (item->'journal'<>'null'::jsonb AND (jsonb_typeof(item->'journal') IS DISTINCT FROM 'string'
                  OR length(item->>'journal') NOT BETWEEN 1 AND 150 OR item->>'journal'<>btrim(item->>'journal')
                  OR item->>'journal' ~ '[[:cntrl:]]'))
                OR (item->'year'<>'null'::jsonb AND (jsonb_typeof(item->'year') IS DISTINCT FROM 'number'
                  OR item->>'year' !~ '^(19[0-9]{2}|20[0-9]{2}|2100)(_id uuid,_lease uuid,_hits integer,_articles jsonb) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
        DECLARE initial zev.research_schedule%ROWTYPE; s zev.research_schedule%ROWTYPE;
          allowed boolean; tick timestamptz;
        BEGIN
          SELECT * INTO STRICT initial FROM zev.research_schedule WHERE singleton;
          IF _id IS NULL OR _lease IS NULL OR NOT initial.enabled OR initial.active_id IS DISTINCT FROM _id
            OR initial.lease IS DISTINCT FROM _lease THEN RETURN false; END IF;
          allowed:=zev.research_delegate_allowed(initial.actor_id);
          PERFORM 1 FROM zev.research_control WHERE singleton FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_research_control_missing'; END IF;
          SELECT * INTO STRICT s FROM zev.research_schedule WHERE singleton FOR UPDATE;
          IF NOT s.enabled OR s.revision<>initial.revision OR s.actor_id IS DISTINCT FROM initial.actor_id
            OR s.active_id IS DISTINCT FROM _id OR s.lease IS DISTINCT FROM _lease THEN RETURN false; END IF;
          tick:=clock_timestamp();
          IF NOT allowed OR s.lease_until<=tick THEN
            UPDATE zev.research_searches SET state='failed',finished_at=greatest(tick,requested_at)
              WHERE id=_id AND state='reserved';
            UPDATE zev.research_schedule SET active_id=NULL,lease=NULL,lease_until=NULL,
              enabled=allowed,next_due_at=CASE WHEN allowed THEN next_due_at ELSE NULL END,
              actor_id=CASE WHEN allowed THEN actor_id ELSE NULL END WHERE singleton;
            RETURN false;
          END IF;
          PERFORM zev.validate_research_metadata(_hits,_articles);
          UPDATE zev.research_searches SET state=CASE WHEN _hits IS NULL THEN 'failed' ELSE 'completed' END,
            finished_at=greatest(tick,requested_at),hit_count=_hits,articles=coalesce(_articles,'[]'::jsonb)
            WHERE id=_id AND actor_id=s.actor_id AND state='reserved';
          IF NOT FOUND THEN RETURN false; END IF;
          UPDATE zev.research_schedule SET active_id=NULL,lease=NULL,lease_until=NULL WHERE singleton;
          RETURN true;
        END $finish$;

        REVOKE ALL ON FUNCTION zev.research_delegate_allowed(uuid),zev.research_schedule_row(),
          zev.admin_read_research_schedule(text),zev.admin_configure_research_schedule(text,bigint,boolean,text,integer),
          zev.research_schedule_claim(),zev.research_schedule_finish(uuid,uuid,integer,jsonb) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.research_schedule,zev.research_schedule_events IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.research_schedule WHERE revision<>0 OR last_search_id IS NOT NULL)
            OR EXISTS(SELECT 1 FROM zev.research_schedule_events)
            THEN RAISE EXCEPTION 'zev_research_schedule_requires_forward_recovery'; END IF;
        END $protect$;
        DROP FUNCTION zev.research_schedule_finish(uuid,uuid,integer,jsonb);
        DROP FUNCTION zev.research_schedule_claim();
        DROP FUNCTION zev.admin_configure_research_schedule(text,bigint,boolean,text,integer);
        DROP FUNCTION zev.admin_read_research_schedule(text);
        DROP FUNCTION zev.research_schedule_row();
        DROP FUNCTION zev.research_delegate_allowed(uuid);
        DROP TABLE zev.research_schedule_events,zev.research_schedule;
        """);
}
))
              THEN RAISE EXCEPTION 'zev_invalid_research_article' USING ERRCODE='22023'; END IF;
              seen:=array_append(seen,item->>'pmid');
            END LOOP;
          END IF;
        END $validate$;
        REVOKE ALL ON FUNCTION zev.validate_research_metadata(integer,jsonb) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION zev.admin_finish_research(_digest text,_id uuid,_hits integer,_articles jsonb) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
        DECLARE actor uuid; prior zev.research_searches%ROWTYPE; 
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _id IS NULL THEN RAISE EXCEPTION 'zev_invalid_research_result' USING ERRCODE='22023'; END IF;
          PERFORM zev.validate_research_metadata(_hits,_articles);
          -- Manual session authority does not include completing a worker lease.
          IF EXISTS(SELECT 1 FROM zev.research_schedule WHERE active_id=_id)
            THEN RAISE EXCEPTION 'zev_research_worker_lease_required' USING ERRCODE='42501'; END IF;
          SELECT * INTO prior FROM zev.research_searches WHERE id=_id AND actor_id=actor FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          IF prior.state='reserved' THEN
            UPDATE zev.research_searches SET state=CASE WHEN _hits IS NULL THEN 'failed' ELSE 'completed' END,
              finished_at=greatest(clock_timestamp(),requested_at),hit_count=_hits,articles=coalesce(_articles,'[]'::jsonb)
              WHERE id=_id;
          END IF;
          RETURN zev.research_row(_id);
        END $finish$;

        CREATE FUNCTION zev.research_schedule_finish(_id uuid,_lease uuid,_hits integer,_articles jsonb) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
        DECLARE initial zev.research_schedule%ROWTYPE; s zev.research_schedule%ROWTYPE;
          allowed boolean; tick timestamptz;
        BEGIN
          SELECT * INTO STRICT initial FROM zev.research_schedule WHERE singleton;
          IF _id IS NULL OR _lease IS NULL OR NOT initial.enabled OR initial.active_id IS DISTINCT FROM _id
            OR initial.lease IS DISTINCT FROM _lease THEN RETURN false; END IF;
          allowed:=zev.research_delegate_allowed(initial.actor_id);
          PERFORM 1 FROM zev.research_control WHERE singleton FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_research_control_missing'; END IF;
          SELECT * INTO STRICT s FROM zev.research_schedule WHERE singleton FOR UPDATE;
          IF NOT s.enabled OR s.revision<>initial.revision OR s.actor_id IS DISTINCT FROM initial.actor_id
            OR s.active_id IS DISTINCT FROM _id OR s.lease IS DISTINCT FROM _lease THEN RETURN false; END IF;
          tick:=clock_timestamp();
          IF NOT allowed OR s.lease_until<=tick THEN
            UPDATE zev.research_searches SET state='failed',finished_at=greatest(tick,requested_at)
              WHERE id=_id AND state='reserved';
            UPDATE zev.research_schedule SET active_id=NULL,lease=NULL,lease_until=NULL,
              enabled=allowed,next_due_at=CASE WHEN allowed THEN next_due_at ELSE NULL END,
              actor_id=CASE WHEN allowed THEN actor_id ELSE NULL END WHERE singleton;
            RETURN false;
          END IF;
          PERFORM zev.validate_research_metadata(_hits,_articles);
          UPDATE zev.research_searches SET state=CASE WHEN _hits IS NULL THEN 'failed' ELSE 'completed' END,
            finished_at=greatest(tick,requested_at),hit_count=_hits,articles=coalesce(_articles,'[]'::jsonb)
            WHERE id=_id AND actor_id=s.actor_id AND state='reserved';
          IF NOT FOUND THEN RETURN false; END IF;
          UPDATE zev.research_schedule SET active_id=NULL,lease=NULL,lease_until=NULL WHERE singleton;
          RETURN true;
        END $finish$;

        REVOKE ALL ON FUNCTION zev.research_delegate_allowed(uuid),zev.research_schedule_row(),
          zev.admin_read_research_schedule(text),zev.admin_configure_research_schedule(text,bigint,boolean,text,integer),
          zev.research_schedule_claim(),zev.research_schedule_finish(uuid,uuid,integer,jsonb) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.research_schedule,zev.research_schedule_events IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.research_schedule WHERE revision<>0 OR last_search_id IS NOT NULL)
            OR EXISTS(SELECT 1 FROM zev.research_schedule_events)
            THEN RAISE EXCEPTION 'zev_research_schedule_requires_forward_recovery'; END IF;
        END $protect$;
        DROP FUNCTION zev.research_schedule_finish(uuid,uuid,integer,jsonb);
        DROP FUNCTION zev.research_schedule_claim();
        DROP FUNCTION zev.admin_configure_research_schedule(text,bigint,boolean,text,integer);
        DROP FUNCTION zev.admin_read_research_schedule(text);
        DROP FUNCTION zev.research_schedule_row();
        DROP FUNCTION zev.research_delegate_allowed(uuid);
        DROP TABLE zev.research_schedule_events,zev.research_schedule;
        """);
}
))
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

        DROP FUNCTION zev.validate_research_metadata(integer,jsonb);
        DROP TABLE zev.research_schedule_events,zev.research_schedule;
        """);
}

                OR item->>'pmid'=ANY(seen) OR jsonb_typeof(item->'title') IS DISTINCT FROM 'string'
                OR length(item->>'title') NOT BETWEEN 1 AND 300 OR item->>'title'<>btrim(item->>'title')
                OR item->>'title' ~ '[[:cntrl:]]'
                OR (item->'journal'<>'null'::jsonb AND (jsonb_typeof(item->'journal') IS DISTINCT FROM 'string'
                  OR length(item->>'journal') NOT BETWEEN 1 AND 150 OR item->>'journal'<>btrim(item->>'journal')
                  OR item->>'journal' ~ '[[:cntrl:]]'))
                OR (item->'year'<>'null'::jsonb AND (jsonb_typeof(item->'year') IS DISTINCT FROM 'number'
                  OR item->>'year' !~ '^(19[0-9]{2}|20[0-9]{2}|2100)(_id uuid,_lease uuid,_hits integer,_articles jsonb) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
        DECLARE initial zev.research_schedule%ROWTYPE; s zev.research_schedule%ROWTYPE;
          allowed boolean; tick timestamptz;
        BEGIN
          SELECT * INTO STRICT initial FROM zev.research_schedule WHERE singleton;
          IF _id IS NULL OR _lease IS NULL OR NOT initial.enabled OR initial.active_id IS DISTINCT FROM _id
            OR initial.lease IS DISTINCT FROM _lease THEN RETURN false; END IF;
          allowed:=zev.research_delegate_allowed(initial.actor_id);
          PERFORM 1 FROM zev.research_control WHERE singleton FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_research_control_missing'; END IF;
          SELECT * INTO STRICT s FROM zev.research_schedule WHERE singleton FOR UPDATE;
          IF NOT s.enabled OR s.revision<>initial.revision OR s.actor_id IS DISTINCT FROM initial.actor_id
            OR s.active_id IS DISTINCT FROM _id OR s.lease IS DISTINCT FROM _lease THEN RETURN false; END IF;
          tick:=clock_timestamp();
          IF NOT allowed OR s.lease_until<=tick THEN
            UPDATE zev.research_searches SET state='failed',finished_at=greatest(tick,requested_at)
              WHERE id=_id AND state='reserved';
            UPDATE zev.research_schedule SET active_id=NULL,lease=NULL,lease_until=NULL,
              enabled=allowed,next_due_at=CASE WHEN allowed THEN next_due_at ELSE NULL END,
              actor_id=CASE WHEN allowed THEN actor_id ELSE NULL END WHERE singleton;
            RETURN false;
          END IF;
          PERFORM zev.validate_research_metadata(_hits,_articles);
          UPDATE zev.research_searches SET state=CASE WHEN _hits IS NULL THEN 'failed' ELSE 'completed' END,
            finished_at=greatest(tick,requested_at),hit_count=_hits,articles=coalesce(_articles,'[]'::jsonb)
            WHERE id=_id AND actor_id=s.actor_id AND state='reserved';
          IF NOT FOUND THEN RETURN false; END IF;
          UPDATE zev.research_schedule SET active_id=NULL,lease=NULL,lease_until=NULL WHERE singleton;
          RETURN true;
        END $finish$;

        REVOKE ALL ON FUNCTION zev.research_delegate_allowed(uuid),zev.research_schedule_row(),
          zev.admin_read_research_schedule(text),zev.admin_configure_research_schedule(text,bigint,boolean,text,integer),
          zev.research_schedule_claim(),zev.research_schedule_finish(uuid,uuid,integer,jsonb) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.research_schedule,zev.research_schedule_events IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.research_schedule WHERE revision<>0 OR last_search_id IS NOT NULL)
            OR EXISTS(SELECT 1 FROM zev.research_schedule_events)
            THEN RAISE EXCEPTION 'zev_research_schedule_requires_forward_recovery'; END IF;
        END $protect$;
        DROP FUNCTION zev.research_schedule_finish(uuid,uuid,integer,jsonb);
        DROP FUNCTION zev.research_schedule_claim();
        DROP FUNCTION zev.admin_configure_research_schedule(text,bigint,boolean,text,integer);
        DROP FUNCTION zev.admin_read_research_schedule(text);
        DROP FUNCTION zev.research_schedule_row();
        DROP FUNCTION zev.research_delegate_allowed(uuid);
        DROP TABLE zev.research_schedule_events,zev.research_schedule;
        """);
}
))
              THEN RAISE EXCEPTION 'zev_invalid_research_article' USING ERRCODE='22023'; END IF;
              seen:=array_append(seen,item->>'pmid');
            END LOOP;
          END IF;
        END $validate$;
        REVOKE ALL ON FUNCTION zev.validate_research_metadata(integer,jsonb) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION zev.admin_finish_research(_digest text,_id uuid,_hits integer,_articles jsonb) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
        DECLARE actor uuid; prior zev.research_searches%ROWTYPE; 
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _id IS NULL THEN RAISE EXCEPTION 'zev_invalid_research_result' USING ERRCODE='22023'; END IF;
          PERFORM zev.validate_research_metadata(_hits,_articles);
          -- Manual session authority does not include completing a worker lease.
          IF EXISTS(SELECT 1 FROM zev.research_schedule WHERE active_id=_id)
            THEN RAISE EXCEPTION 'zev_research_worker_lease_required' USING ERRCODE='42501'; END IF;
          SELECT * INTO prior FROM zev.research_searches WHERE id=_id AND actor_id=actor FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          IF prior.state='reserved' THEN
            UPDATE zev.research_searches SET state=CASE WHEN _hits IS NULL THEN 'failed' ELSE 'completed' END,
              finished_at=greatest(clock_timestamp(),requested_at),hit_count=_hits,articles=coalesce(_articles,'[]'::jsonb)
              WHERE id=_id;
          END IF;
          RETURN zev.research_row(_id);
        END $finish$;

        CREATE FUNCTION zev.research_schedule_finish(_id uuid,_lease uuid,_hits integer,_articles jsonb) RETURNS boolean
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
        DECLARE initial zev.research_schedule%ROWTYPE; s zev.research_schedule%ROWTYPE;
          allowed boolean; tick timestamptz;
        BEGIN
          SELECT * INTO STRICT initial FROM zev.research_schedule WHERE singleton;
          IF _id IS NULL OR _lease IS NULL OR NOT initial.enabled OR initial.active_id IS DISTINCT FROM _id
            OR initial.lease IS DISTINCT FROM _lease THEN RETURN false; END IF;
          allowed:=zev.research_delegate_allowed(initial.actor_id);
          PERFORM 1 FROM zev.research_control WHERE singleton FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_research_control_missing'; END IF;
          SELECT * INTO STRICT s FROM zev.research_schedule WHERE singleton FOR UPDATE;
          IF NOT s.enabled OR s.revision<>initial.revision OR s.actor_id IS DISTINCT FROM initial.actor_id
            OR s.active_id IS DISTINCT FROM _id OR s.lease IS DISTINCT FROM _lease THEN RETURN false; END IF;
          tick:=clock_timestamp();
          IF NOT allowed OR s.lease_until<=tick THEN
            UPDATE zev.research_searches SET state='failed',finished_at=greatest(tick,requested_at)
              WHERE id=_id AND state='reserved';
            UPDATE zev.research_schedule SET active_id=NULL,lease=NULL,lease_until=NULL,
              enabled=allowed,next_due_at=CASE WHEN allowed THEN next_due_at ELSE NULL END,
              actor_id=CASE WHEN allowed THEN actor_id ELSE NULL END WHERE singleton;
            RETURN false;
          END IF;
          PERFORM zev.validate_research_metadata(_hits,_articles);
          UPDATE zev.research_searches SET state=CASE WHEN _hits IS NULL THEN 'failed' ELSE 'completed' END,
            finished_at=greatest(tick,requested_at),hit_count=_hits,articles=coalesce(_articles,'[]'::jsonb)
            WHERE id=_id AND actor_id=s.actor_id AND state='reserved';
          IF NOT FOUND THEN RETURN false; END IF;
          UPDATE zev.research_schedule SET active_id=NULL,lease=NULL,lease_until=NULL WHERE singleton;
          RETURN true;
        END $finish$;

        REVOKE ALL ON FUNCTION zev.research_delegate_allowed(uuid),zev.research_schedule_row(),
          zev.admin_read_research_schedule(text),zev.admin_configure_research_schedule(text,bigint,boolean,text,integer),
          zev.research_schedule_claim(),zev.research_schedule_finish(uuid,uuid,integer,jsonb) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE zev.research_schedule,zev.research_schedule_events IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.research_schedule WHERE revision<>0 OR last_search_id IS NOT NULL)
            OR EXISTS(SELECT 1 FROM zev.research_schedule_events)
            THEN RAISE EXCEPTION 'zev_research_schedule_requires_forward_recovery'; END IF;
        END $protect$;
        DROP FUNCTION zev.research_schedule_finish(uuid,uuid,integer,jsonb);
        DROP FUNCTION zev.research_schedule_claim();
        DROP FUNCTION zev.admin_configure_research_schedule(text,bigint,boolean,text,integer);
        DROP FUNCTION zev.admin_read_research_schedule(text);
        DROP FUNCTION zev.research_schedule_row();
        DROP FUNCTION zev.research_delegate_allowed(uuid);
        DROP TABLE zev.research_schedule_events,zev.research_schedule;
        """);
}
