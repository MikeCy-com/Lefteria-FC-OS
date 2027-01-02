using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Named role assignments and bounded, explicit documentation meetings.
/// Avatar identity never changes authority. Receipts cannot install or execute code.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20270102130000_ZevTeam")]
public sealed class ZevTeam : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
        CREATE TABLE zev.team_control(
          singleton boolean PRIMARY KEY CHECK(singleton),
          revision bigint NOT NULL CHECK(revision BETWEEN 0 AND 9007199254740991),
          departments jsonb NOT NULL CHECK(jsonb_typeof(departments)='array' AND jsonb_array_length(departments)<=8),
          members jsonb NOT NULL CHECK(jsonb_typeof(members)='array' AND jsonb_array_length(members)<=24),
          CHECK(octet_length(departments::text)+octet_length(members::text)<=32768));
        INSERT INTO zev.team_control VALUES(true,0,'[]','[]');
        CREATE TABLE zev.team_config_events(
          revision bigint PRIMARY KEY CHECK(revision>0),actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id),
          changed_at timestamptz NOT NULL CHECK(isfinite(changed_at)));
        CREATE TABLE zev.team_meetings(
          id uuid PRIMARY KEY CHECK(id<>'00000000-0000-0000-0000-000000000000'),
          actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id),department_id uuid NOT NULL,
          team_revision bigint NOT NULL CHECK(team_revision BETWEEN 1 AND 9007199254740991),
          topic text NOT NULL CHECK(topic IN ('python_async','aspnet_background','postgres_queries','svelte_state',
            'sveltekit_loading','typescript_types','unity_performance','greek_grammar')),
          language text NOT NULL CHECK(language IN ('el-GR','en-US')),
          status text NOT NULL CHECK(status IN ('reserved','draft','needs_revision','failed','unconfirmed')),
          requested_at timestamptz NOT NULL CHECK(isfinite(requested_at)),finished_at timestamptz,
          details jsonb CHECK(details IS NULL OR (jsonb_typeof(details)='object' AND octet_length(details::text)<=32768)),
          CHECK((status='reserved' AND finished_at IS NULL AND details IS NOT NULL) OR
            (status<>'reserved' AND finished_at IS NOT NULL AND isfinite(finished_at) AND finished_at>=requested_at)));
        CREATE INDEX ix_zev_team_actor ON zev.team_meetings(actor_id,requested_at DESC,id);
        CREATE INDEX ix_zev_team_budget ON zev.team_meetings(requested_at);
        ALTER TABLE zev.team_control ENABLE ROW LEVEL SECURITY;
        ALTER TABLE zev.team_config_events ENABLE ROW LEVEL SECURITY;
        ALTER TABLE zev.team_meetings ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON zev.team_control,zev.team_config_events,zev.team_meetings FROM PUBLIC;

        -- Match the public UTF-16 limits, including supplementary Unicode characters.
        CREATE FUNCTION zev.team_utf16_length(_value text) RETURNS integer
          LANGUAGE sql IMMUTABLE STRICT SET search_path=pg_catalog,pg_temp AS $f$
          SELECT coalesce(sum(CASE WHEN ascii(c)>65535 THEN 2 ELSE 1 END),0)::integer
            FROM regexp_split_to_table(_value,'') letters(c);
        $f$;
        CREATE FUNCTION zev.team_text_valid(_value text,_limit integer,_multiline boolean) RETURNS boolean
          LANGUAGE sql IMMUTABLE SET search_path=pg_catalog,pg_temp AS $f$
          SELECT coalesce(length(_value) BETWEEN 1 AND _limit AND _value=btrim(_value,
              U&' \0009\000a\000b\000c\000d\0085\00a0\1680\2000\2001\2002\2003\2004\2005\2006\2007\2008\2009\200a\2028\2029\202f\205f\3000') AND
            NOT EXISTS(SELECT 1 FROM regexp_split_to_table(_value,'') letters(c)
              WHERE (ascii(c) BETWEEN 0 AND 31 AND NOT(_multiline AND c=E'\n')) OR ascii(c) BETWEEN 127 AND 159) AND
            zev.team_utf16_length(_value)<=_limit,false);
        $f$;
        CREATE FUNCTION zev.team_configuration() RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
          SELECT jsonb_build_object('revision',revision,'departments',departments,'members',members)
            FROM zev.team_control WHERE singleton;
        $f$;
        CREATE FUNCTION zev.team_meeting_row(_id uuid) RETURNS jsonb
          LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp SET TimeZone='UTC' AS $f$
          WITH tick AS MATERIALIZED (SELECT clock_timestamp() AS now)
          SELECT jsonb_build_object('id',id,'department_id',department_id,'team_revision',team_revision,
            'department_name',details->'department_name','topic',topic,'language',language,
            'status',CASE WHEN status='reserved' AND requested_at+interval '2 minutes'<=tick.now
              THEN 'unconfirmed' ELSE status END,'requested_at',requested_at,
            'finished_at',CASE WHEN status='reserved' AND requested_at+interval '2 minutes'<=tick.now
              THEN requested_at+interval '2 minutes' ELSE finished_at END,
            'participants',details->'participants','result',details->'result')
            FROM zev.team_meetings CROSS JOIN tick WHERE id=_id AND details IS NOT NULL;
        $f$;
        CREATE FUNCTION zev.admin_read_team(_digest text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        DECLARE actor uuid;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          RETURN jsonb_build_object('team',zev.team_configuration(),'meetings',coalesce((
            SELECT jsonb_agg(zev.team_meeting_row(id) ORDER BY requested_at DESC,id)
            FROM (SELECT id,requested_at FROM zev.team_meetings WHERE actor_id=actor AND details IS NOT NULL
              ORDER BY requested_at DESC,id LIMIT 32) recent),'[]'::jsonb));
        END $f$;
        CREATE FUNCTION zev.admin_configure_team(_digest text,_expected bigint,_departments jsonb,_members jsonb) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        DECLARE actor uuid; cfg zev.team_control%ROWTYPE; item jsonb; ids text[]:=ARRAY[]::text[];
          people text[]:=ARRAY[]::text[]; roles text[]:=ARRAY[]::text[]; pair text;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _expected IS NULL OR _expected<0 OR _expected>=9007199254740991 OR
            jsonb_typeof(_departments) IS DISTINCT FROM 'array' OR jsonb_array_length(_departments)>8 OR
            jsonb_typeof(_members) IS DISTINCT FROM 'array' OR jsonb_array_length(_members)>24 OR
            octet_length(_departments::text)+octet_length(_members::text)>32768 THEN
            RAISE EXCEPTION 'zev_invalid_team' USING ERRCODE='22023'; END IF;
          FOR item IN SELECT value FROM jsonb_array_elements(_departments) LOOP
            IF jsonb_typeof(item) IS DISTINCT FROM 'object' OR NOT(item ?& ARRAY['id','name']) OR
              (SELECT count(*) FROM jsonb_object_keys(item))<>2 OR jsonb_typeof(item->'id') IS DISTINCT FROM 'string' OR
              item->>'id' !~ '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$' OR
              item->>'id'='00000000-0000-0000-0000-000000000000' OR item->>'id'=ANY(ids) OR
              jsonb_typeof(item->'name') IS DISTINCT FROM 'string' OR NOT zev.team_text_valid(item->>'name',60,false) THEN
              RAISE EXCEPTION 'zev_invalid_department' USING ERRCODE='22023'; END IF;
            ids:=array_append(ids,item->>'id');
          END LOOP;
          FOR item IN SELECT value FROM jsonb_array_elements(_members) LOOP
            IF jsonb_typeof(item) IS DISTINCT FROM 'object' OR
              NOT(item ?& ARRAY['id','department_id','name','role','appearance','enabled']) OR
              (SELECT count(*) FROM jsonb_object_keys(item))<>6 OR jsonb_typeof(item->'id') IS DISTINCT FROM 'string' OR
              item->>'id' !~ '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$' OR
              item->>'id'='00000000-0000-0000-0000-000000000000' OR item->>'id'=ANY(people) OR
              jsonb_typeof(item->'department_id') IS DISTINCT FROM 'string' OR NOT(item->>'department_id'=ANY(ids)) OR
              jsonb_typeof(item->'name') IS DISTINCT FROM 'string' OR NOT zev.team_text_valid(item->>'name',60,false) OR
              jsonb_typeof(item->'role') IS DISTINCT FROM 'string' OR
              item->>'role' NOT IN ('manager','researcher','developer','reviewer') OR
              jsonb_typeof(item->'appearance') IS DISTINCT FROM 'string' OR item->>'appearance' NOT IN ('female','male') OR
              jsonb_typeof(item->'enabled') IS DISTINCT FROM 'boolean' THEN
              RAISE EXCEPTION 'zev_invalid_member' USING ERRCODE='22023'; END IF;
            people:=array_append(people,item->>'id');
            IF (item->>'enabled')::boolean THEN
              pair:=(item->>'department_id')||':'||(item->>'role');
              IF pair=ANY(roles) THEN RAISE EXCEPTION 'zev_ambiguous_role' USING ERRCODE='22023'; END IF;
              roles:=array_append(roles,pair);
            END IF;
          END LOOP;
          SELECT * INTO STRICT cfg FROM zev.team_control WHERE singleton FOR UPDATE;
          IF cfg.revision<>_expected THEN RAISE EXCEPTION 'zev_team_stale' USING ERRCODE='40001'; END IF;
          IF cfg.departments=_departments AND cfg.members=_members THEN RETURN zev.team_configuration(); END IF;
          IF (SELECT count(*) FROM zev.team_config_events)>=10000 THEN
            RAISE EXCEPTION 'zev_team_history_capacity' USING ERRCODE='55000'; END IF;
          UPDATE zev.team_control SET revision=revision+1,departments=_departments,members=_members WHERE singleton;
          INSERT INTO zev.team_config_events VALUES(cfg.revision+1,actor,clock_timestamp());
          RETURN zev.team_configuration();
        END $f$;
        CREATE FUNCTION zev.admin_reserve_meeting(_digest text,_id uuid,_expected bigint,_department uuid,_topic text,_language text)
          RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        DECLARE actor uuid; cfg zev.team_control%ROWTYPE; prior zev.team_meetings%ROWTYPE;
          tick timestamptz; department jsonb; participants jsonb;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _id IS NULL OR _id='00000000-0000-0000-0000-000000000000' OR _department IS NULL OR
            _department='00000000-0000-0000-0000-000000000000' OR _expected IS NULL OR _expected<0 OR _expected>=9007199254740991 OR
            _topic IS NULL OR _topic NOT IN ('python_async','aspnet_background','postgres_queries','svelte_state',
              'sveltekit_loading','typescript_types','unity_performance','greek_grammar') OR
            _language IS NULL OR _language NOT IN ('el-GR','en-US') THEN
            RAISE EXCEPTION 'zev_invalid_meeting' USING ERRCODE='22023'; END IF;
          SELECT * INTO STRICT cfg FROM zev.team_control WHERE singleton FOR UPDATE;
          SELECT * INTO prior FROM zev.team_meetings WHERE id=_id;
          IF FOUND THEN
            IF prior.actor_id<>actor OR prior.department_id<>_department OR prior.team_revision<>_expected OR
              prior.topic<>_topic OR prior.language<>_language THEN
              RAISE EXCEPTION 'zev_meeting_id_conflict' USING ERRCODE='23505'; END IF;
            IF prior.details IS NULL THEN RAISE EXCEPTION 'zev_meeting_archived' USING ERRCODE='55000'; END IF;
            RETURN jsonb_build_object('claimed',false,'meeting',zev.team_meeting_row(_id));
          END IF;
          IF cfg.revision<>_expected THEN RAISE EXCEPTION 'zev_team_stale' USING ERRCODE='40001'; END IF;
          SELECT value INTO department FROM jsonb_array_elements(cfg.departments) WHERE value->>'id'=_department::text;
          IF department IS NULL THEN RAISE EXCEPTION 'zev_department_missing' USING ERRCODE='22023'; END IF;
          SELECT jsonb_agg(value ORDER BY array_position(ARRAY['manager','researcher','developer','reviewer'],value->>'role'))
            INTO participants FROM jsonb_array_elements(cfg.members)
            WHERE value->>'department_id'=_department::text AND value->>'enabled'='true';
          IF participants IS NULL OR jsonb_array_length(participants)<>4 THEN
            RAISE EXCEPTION 'zev_four_roles_required' USING ERRCODE='22023'; END IF;
          tick:=clock_timestamp();
          UPDATE zev.team_meetings SET status='unconfirmed',finished_at=requested_at+interval '2 minutes'
            WHERE status='reserved' AND requested_at+interval '2 minutes'<=tick;
          IF EXISTS(SELECT 1 FROM zev.team_meetings WHERE status='reserved') OR
            (SELECT count(*) FROM zev.team_meetings)>=10000 OR
            (SELECT count(*) FROM zev.team_meetings WHERE requested_at>=date_trunc('day',tick,'UTC'))>=8 THEN
            RAISE EXCEPTION 'zev_meeting_capacity' USING ERRCODE='55000'; END IF;
          INSERT INTO zev.team_meetings VALUES(_id,actor,_department,cfg.revision,_topic,_language,'reserved',tick,NULL,
            jsonb_build_object('department_name',department->'name','participants',participants,'result',NULL));
          -- Keep lifetime request identities so a discarded old result cannot be re-dispatched.
          UPDATE zev.team_meetings SET details=NULL WHERE actor_id=actor AND details IS NOT NULL AND status<>'reserved' AND id IN
            (SELECT id FROM zev.team_meetings WHERE actor_id=actor AND details IS NOT NULL ORDER BY requested_at DESC,id OFFSET 32);
          RETURN jsonb_build_object('claimed',true,'meeting',zev.team_meeting_row(_id));
        END $f$;
        CREATE FUNCTION zev.team_result_valid(_r jsonb) RETURNS boolean
          LANGUAGE plpgsql IMMUTABLE SET search_path=pg_catalog,pg_temp AS $f$
        DECLARE item jsonb; roles text[]:=ARRAY['manager','researcher','developer','reviewer']; i integer:=0;
          terminal boolean:=false; stop_state text;
        BEGIN
          IF jsonb_typeof(_r) IS DISTINCT FROM 'object' OR
            NOT(_r ?& ARRAY['outcome','draft','evidence','stages','sources','next_step']) OR
            (SELECT count(*) FROM jsonb_object_keys(_r))<>6 OR octet_length(_r::text)>24576 OR
            jsonb_typeof(_r->'outcome') IS DISTINCT FROM 'string' OR _r->>'outcome' NOT IN ('draft','needs_revision','failed') OR
            jsonb_typeof(_r->'next_step') IS DISTINCT FROM 'string' OR
            jsonb_typeof(_r->'stages') IS DISTINCT FROM 'array' OR jsonb_array_length(_r->'stages')<>4 OR
            jsonb_typeof(_r->'sources') IS DISTINCT FROM 'array' OR jsonb_array_length(_r->'sources')>3 THEN RETURN false; END IF;
          IF _r->'draft'<>'null'::jsonb AND (jsonb_typeof(_r->'draft') IS DISTINCT FROM 'string' OR
            NOT zev.team_text_valid(_r->>'draft',900,true)) THEN RETURN false; END IF;
          IF _r->'evidence'<>'null'::jsonb AND (jsonb_typeof(_r->'evidence') IS DISTINCT FROM 'string' OR
            NOT zev.team_text_valid(_r->>'evidence',100,false)) THEN RETURN false; END IF;
          stop_state:=CASE _r->>'outcome' WHEN 'needs_revision' THEN 'needs_revision' WHEN 'failed' THEN 'failed' ELSE NULL END;
          FOR item IN SELECT value FROM jsonb_array_elements(_r->'stages') LOOP
            i:=i+1;
            IF jsonb_typeof(item) IS DISTINCT FROM 'object' OR NOT(item ?& ARRAY['role','state','summary']) OR
              (SELECT count(*) FROM jsonb_object_keys(item))<>3 OR
              jsonb_typeof(item->'role') IS DISTINCT FROM 'string' OR item->>'role'<>roles[i] OR
              jsonb_typeof(item->'state') IS DISTINCT FROM 'string' OR
              item->>'state' NOT IN ('completed','needs_revision','failed','skipped') OR
              jsonb_typeof(item->'summary') IS DISTINCT FROM 'string' OR NOT zev.team_text_valid(item->>'summary',160,false) THEN RETURN false; END IF;
            IF terminal THEN
              IF item->>'state'<>'skipped' THEN RETURN false; END IF;
            ELSIF item->>'state'=stop_state THEN terminal:=true;
            ELSIF item->>'state'<>'completed' THEN RETURN false;
            END IF;
          END LOOP;
          FOR item IN SELECT value FROM jsonb_array_elements(_r->'sources') LOOP
            IF jsonb_typeof(item) IS DISTINCT FROM 'object' OR NOT(item ?& ARRAY['url','title','version','retrieved_at']) OR
              (SELECT count(*) FROM jsonb_object_keys(item))<>4 OR
              jsonb_typeof(item->'url') IS DISTINCT FROM 'string' OR NOT zev.team_text_valid(item->>'url',500,false) OR
              item->>'url' !~ '^https://' OR item->>'url' ~ '[[:space:][:cntrl:]]' OR
              jsonb_typeof(item->'title') IS DISTINCT FROM 'string' OR NOT zev.team_text_valid(item->>'title',120,false) OR
              jsonb_typeof(item->'version') IS DISTINCT FROM 'string' OR NOT zev.team_text_valid(item->>'version',120,false) OR
              jsonb_typeof(item->'retrieved_at') IS DISTINCT FROM 'string' OR
              item->>'retrieved_at' !~ '(Z|\+00:00)$' OR NOT isfinite((item->>'retrieved_at')::timestamptz) THEN RETURN false; END IF;
          END LOOP;
          IF (SELECT count(DISTINCT value->>'url') FROM jsonb_array_elements(_r->'sources'))<>jsonb_array_length(_r->'sources') THEN RETURN false; END IF;
          RETURN CASE _r->>'outcome'
            WHEN 'draft' THEN _r->'draft'<>'null'::jsonb AND zev.team_utf16_length(_r->>'evidence') BETWEEN 20 AND 100 AND
              jsonb_array_length(_r->'sources')>0 AND _r->>'next_step'='review_proposal' AND
              NOT EXISTS(SELECT 1 FROM jsonb_array_elements(_r->'stages') WHERE value->>'state'<>'completed')
            WHEN 'needs_revision' THEN _r->>'next_step'='collect_evidence' AND
              EXISTS(SELECT 1 FROM jsonb_array_elements(_r->'stages') WHERE value->>'state'='needs_revision')
            WHEN 'failed' THEN _r->'evidence'='null'::jsonb AND
              _r->>'next_step'='retry_new_meeting' AND
              EXISTS(SELECT 1 FROM jsonb_array_elements(_r->'stages') WHERE value->>'state'='failed') ELSE false END;
        EXCEPTION WHEN OTHERS THEN RETURN false;
        END $f$;
        CREATE FUNCTION zev.admin_finish_meeting(_digest text,_id uuid,_result jsonb) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        DECLARE actor uuid; prior zev.team_meetings%ROWTYPE; tick timestamptz; item jsonb;
          prefix text; version text; source_url text; source_query text;
        BEGIN
          actor:=zev.assert_monitor_admin(_digest);
          IF _result IS NOT NULL AND zev.team_result_valid(_result) IS DISTINCT FROM true THEN
            RAISE EXCEPTION 'zev_invalid_meeting_result' USING ERRCODE='22023'; END IF;
          PERFORM 1 FROM zev.team_control WHERE singleton FOR UPDATE;
          SELECT * INTO prior FROM zev.team_meetings WHERE id=_id AND actor_id=actor FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'zev_access_denied' USING ERRCODE='42501'; END IF;
          IF prior.details IS NULL THEN RAISE EXCEPTION 'zev_meeting_archived' USING ERRCODE='55000'; END IF;
          IF _result IS NOT NULL THEN
            prefix:=CASE prior.topic WHEN 'python_async' THEN 'https://docs.python.org/3.12/'
              WHEN 'aspnet_background' THEN 'https://learn.microsoft.com/en-us/aspnet/core/'
              WHEN 'postgres_queries' THEN 'https://www.postgresql.org/docs/18/'
              WHEN 'svelte_state' THEN 'https://svelte.dev/docs/svelte/'
              WHEN 'sveltekit_loading' THEN 'https://svelte.dev/docs/kit/'
              WHEN 'typescript_types' THEN 'https://www.typescriptlang.org/docs/'
              WHEN 'unity_performance' THEN 'https://docs.unity.com/en-us/engine/6000.3/'
              WHEN 'greek_grammar' THEN 'https://ebooks.edu.gr/ebooks/v/html/8547/2009/Grammatiki_E-STDimotikou_html-apli/' END;
            version:=CASE prior.topic WHEN 'python_async' THEN '3.12' WHEN 'aspnet_background' THEN '10.0'
              WHEN 'postgres_queries' THEN '18' WHEN 'svelte_state' THEN 'rolling; repository 5.57.2'
              WHEN 'sveltekit_loading' THEN 'rolling; repository 3.7.0' WHEN 'typescript_types' THEN 'rolling; project major 6'
              WHEN 'unity_performance' THEN '6000.3' WHEN 'greek_grammar' THEN 'Modern Greek reference' END;
            FOR item IN SELECT value FROM jsonb_array_elements(_result->'sources') LOOP
              source_url:=item->>'url';source_query:=split_part(source_url,'?',2);
              IF NOT starts_with(source_url,prefix) OR item->>'version'<>version OR source_url ~ '[#%@]' OR
                position(chr(92) IN source_url)>0 OR
                position('/../' IN source_url)>0 OR position('/./' IN source_url)>0 OR
                length(source_url)-length(replace(source_url,'?',''))>1 OR
                (CASE WHEN prior.topic='aspnet_background' THEN source_query<>'view=aspnetcore-10.0'
                  ELSE position('?' IN source_url)>0 END) OR
                (item->>'retrieved_at')::timestamptz>clock_timestamp() OR
                (item->>'retrieved_at')::timestamptz<clock_timestamp()-interval '6 hours' THEN
                RAISE EXCEPTION 'zev_invalid_meeting_source' USING ERRCODE='22023'; END IF;
            END LOOP;
          END IF;
          IF prior.status='reserved' THEN
            tick:=greatest(clock_timestamp(),prior.requested_at);
            IF prior.requested_at+interval '2 minutes'<=tick THEN _result:=NULL; END IF;
            UPDATE zev.team_meetings SET status=coalesce(_result->>'outcome','unconfirmed'),finished_at=tick,
              details=jsonb_set(details,'{result}',coalesce(_result,'null'::jsonb)) WHERE id=_id;
          END IF;
          RETURN zev.team_meeting_row(_id);
        END $f$;
        REVOKE ALL ON FUNCTION zev.team_utf16_length(text),zev.team_text_valid(text,integer,boolean),zev.team_configuration(),zev.team_meeting_row(uuid),zev.admin_read_team(text),
          zev.admin_configure_team(text,bigint,jsonb,jsonb),zev.admin_reserve_meeting(text,uuid,bigint,uuid,text,text),
          zev.team_result_valid(jsonb),zev.admin_finish_meeting(text,uuid,jsonb) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
        LOCK TABLE zev.team_control,zev.team_config_events,zev.team_meetings IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM zev.team_config_events) OR EXISTS(SELECT 1 FROM zev.team_meetings) THEN
            RAISE EXCEPTION 'zev_team_history_requires_forward_recovery'; END IF;
        END $protect$;
        DROP FUNCTION zev.admin_finish_meeting(text,uuid,jsonb);
        DROP FUNCTION zev.team_result_valid(jsonb);
        DROP FUNCTION zev.admin_reserve_meeting(text,uuid,bigint,uuid,text,text);
        DROP FUNCTION zev.admin_configure_team(text,bigint,jsonb,jsonb);
        DROP FUNCTION zev.admin_read_team(text);
        DROP FUNCTION zev.team_meeting_row(uuid);
        DROP FUNCTION zev.team_configuration();
        DROP FUNCTION zev.team_text_valid(text,integer,boolean);
        DROP FUNCTION zev.team_utf16_length(text);
        DROP TABLE zev.team_meetings,zev.team_config_events,zev.team_control;
        """);
}
