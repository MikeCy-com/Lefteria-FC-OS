using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228092000_FootVersOperationalStorage")]
public sealed class FootVersOperationalStorage : Migration
{
    protected override void Up(MigrationBuilder builder) => builder.Sql("""
      -- The table, its composite type, owned sequence and indexes travel together.
      -- Use one atomic operation. Leave no duplicate rows or OS compatibility views.
      DO $move$
      DECLARE
        objects text[]:=ARRAY[
          'footvers_controls','footvers_control_history','footvers_businesses','footvers_campaigns',
          'footvers_meetups','footvers_presence_leases','footvers_alert_devices','footvers_post_reports',
          'footvers_safety_cases','footvers_safety_decisions'];
        old_path text:=current_setting('search_path');
        owner_id oid:=current_user::regrole;
        report_seq oid:='club.footvers_post_reports_report_no_seq'::regclass;
        table_ids oid[]:=ARRAY[]::oid[];
        -- Pin the affected signatures before moving the composite types. Authorization
        -- and the financial ledger remain at their original entry points.
        routines oid[]:=ARRAY[
          'club.footvers_public_settings(text)'::regprocedure,
          'club.footvers_manage_settings(text,text,jsonb)'::regprocedure,
          'club.footvers_venue(text,uuid,timestamptz,uuid)'::regprocedure,
          'club.footvers_end_friendship()'::regprocedure,
          'club.footvers_end_contact()'::regprocedure,
          'club.footvers_pause_presence()'::regprocedure,
          'club.footvers_pages(text,uuid,boolean,boolean)'::regprocedure,
          'club.footvers_request_page(text,uuid,text,jsonb,boolean,boolean)'::regprocedure,
          'club.footvers_decide(text,uuid,uuid,jsonb,boolean,boolean)'::regprocedure,
          'club.footvers_meeting(text,uuid,text,jsonb)'::regprocedure,
          'club.footvers_consent(text,uuid,bigint,uuid,timestamptz,text,jsonb)'::regprocedure,
          'club.footvers_alert_due(club.footvers_alert_devices,timestamptz)'::regprocedure,
          'club.footvers_alert_claim()'::regprocedure,
          'club.footvers_alert_recheck(uuid,uuid)'::regprocedure,
          'club.footvers_alert_finish(uuid,uuid,text)'::regprocedure,
          'club.footvers_alert_preferences(uuid,bigint,uuid,text,timestamptz,text,text,boolean,boolean,uuid)'::regprocedure,
          'club.footvers_report_post(uuid,bigint,uuid,text,text,timestamptz,text,uuid,integer,text)'::regprocedure,
          'club.footvers_report_queue(text,text,integer)'::regprocedure,
          'club.footvers_report_dismiss(text,text,uuid,integer,uuid)'::regprocedure,
          'club.footvers_safety_queue(text,text,integer)'::regprocedure,
          'club.footvers_safety_action(text,text,uuid,integer,text)'::regprocedure,
          'club.footvers_safety_inbox(text,text,text,uuid)'::regprocedure,
          'club.footvers_record_payment(jsonb)'::regprocedure,
          'club.footvers_check_settlement()'::regprocedure,
          'club.footvers_snapshot_content(text,uuid,uuid,bigint,boolean,boolean,boolean,boolean)'::regprocedure,
          'club.footvers_snapshot(text,uuid,uuid,bigint,boolean,boolean,boolean,boolean)'::regprocedure,
          'club.footvers_can_withdraw_meetup(text,uuid,club.footvers_meetups)'::regprocedure,
          'footvers.directory(text,uuid,jsonb)'::regprocedure,
          'footvers.clear_excluded_follows()'::regprocedure,
          'club.footvers_finance(text,text,jsonb)'::regprocedure
        ]::oid[];
        pattern text:=$re$\mclub[.]($re$||array_to_string(objects,'|')||$re$|footvers_post_reports_report_no_seq)\M$re$;
        rel text; relid oid; fn oid; original record; new_body text;
        before_move jsonb; observed jsonb; pass int;
      BEGIN
        PERFORM set_config('search_path','pg_catalog,pg_temp',true);
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname='footvers' AND nspowner=owner_id)
          OR pg_get_serial_sequence('club.footvers_post_reports','report_no')::regclass IS DISTINCT FROM report_seq
          THEN RAISE EXCEPTION 'footvers_storage_owner_or_sequence_changed'; END IF;
        FOREACH rel IN ARRAY objects LOOP
          EXECUTE format('LOCK TABLE club.%I IN ACCESS EXCLUSIVE MODE',rel);
          SELECT oid INTO STRICT relid FROM pg_class WHERE relnamespace='club'::regnamespace
            AND relname=rel AND relkind='r' AND relowner=owner_id AND relrowsecurity AND NOT relforcerowsecurity;
          table_ids:=array_append(table_ids,relid);
        END LOOP;
        IF EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
          WHERE n.nspname IN ('club','footvers','identity','audit','public_content')
            AND p.prosrc ~ pattern AND NOT (p.oid=ANY(routines)))
          THEN RAISE EXCEPTION 'footvers_storage_unknown_dependency'; END IF;

        FOR pass IN 1..2 LOOP
          SELECT jsonb_build_array(
            (SELECT jsonb_agg(jsonb_build_array(oid,relname,relowner,relacl,reltype,relrowsecurity,relforcerowsecurity)
              ORDER BY oid) FROM pg_class WHERE oid=ANY(table_ids) OR oid=report_seq),
            (SELECT jsonb_agg(jsonb_build_array(oid,tgrelid,tgfoid,tgenabled) ORDER BY oid)
              FROM pg_trigger WHERE tgrelid=ANY(table_ids)),
            (SELECT jsonb_agg(jsonb_build_array(oid,conrelid,confrelid,convalidated) ORDER BY oid)
              FROM pg_constraint WHERE conrelid=ANY(table_ids) OR confrelid=ANY(table_ids)),
            (SELECT jsonb_agg(jsonb_build_array(indexrelid,indrelid,indisvalid) ORDER BY indexrelid)
              FROM pg_index WHERE indrelid=ANY(table_ids))) INTO observed;
          IF pass=2 THEN
            IF observed IS DISTINCT FROM before_move THEN RAISE EXCEPTION 'footvers_storage_metadata_changed'; END IF;
            EXIT;
          END IF;
          before_move:=observed;
          FOREACH rel IN ARRAY objects LOOP
            EXECUTE format('ALTER TABLE club.%I SET SCHEMA footvers',rel);
            IF to_regclass('club.'||rel) IS NOT NULL OR to_regclass('footvers.'||rel)::oid
              IS DISTINCT FROM table_ids[array_position(objects,rel)]
              THEN RAISE EXCEPTION 'footvers_storage_move_failed'; END IF;
          END LOOP;
        END LOOP;
        IF to_regclass('footvers.footvers_post_reports_report_no_seq')::oid IS DISTINCT FROM report_seq
          OR pg_get_serial_sequence('footvers.footvers_post_reports','report_no')::regclass IS DISTINCT FROM report_seq
          OR 'club.footvers_credit_matches(footvers.footvers_campaigns,bytea)'::regprocedure IS NULL
          OR 'club.footvers_unreversed_credit(footvers.footvers_campaigns,bytea)'::regprocedure IS NULL
          OR NOT ('club.footvers_alert_due(footvers.footvers_alert_devices,timestamptz)'::regprocedure::oid=ANY(routines))
          OR NOT ('club.footvers_can_withdraw_meetup(text,uuid,footvers.footvers_meetups)'::regprocedure::oid=ANY(routines))
          THEN RAISE EXCEPTION 'footvers_storage_dependency_changed'; END IF;

        -- PostgreSQL tracks signature types by OID. Function bodies are stored as
        -- text, so rebind only the exact old identifiers in the approved functions.
        FOREACH fn IN ARRAY routines LOOP
          SELECT p.* INTO STRICT original FROM pg_proc p WHERE p.oid=fn AND p.proowner=owner_id
            AND p.prokind='f' AND p.prosrc ~ pattern
            AND replace(array_to_string(p.proconfig,','),' ','')='search_path=pg_catalog,pg_temp';
          new_body:=regexp_replace(original.prosrc,pattern,$sub$footvers.\1$sub$,'g');
          EXECUTE regexp_replace(pg_get_functiondef(fn),pattern,$sub$footvers.\1$sub$,'g');
          IF NOT EXISTS(SELECT 1 FROM pg_proc p WHERE p.oid=fn AND p.proowner=owner_id AND p.prosrc=new_body
             AND p.proacl IS NOT DISTINCT FROM original.proacl AND p.prosecdef=original.prosecdef
             AND p.proargtypes=original.proargtypes AND p.prorettype=original.prorettype
             AND p.proconfig=original.proconfig AND p.provolatile=original.provolatile)
            THEN RAISE EXCEPTION 'footvers_storage_routine_changed'; END IF;
        END LOOP;
        IF EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
          WHERE n.nspname IN ('club','footvers','identity','audit','public_content') AND p.prosrc ~ pattern)
          THEN RAISE EXCEPTION 'footvers_storage_stale_reference'; END IF;
        PERFORM set_config('search_path',old_path,true);
      END $move$;
      """);

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      DO $protect$ BEGIN RAISE EXCEPTION 'footvers_operational_storage_requires_forward_recovery'; END $protect$;
      """);
}
