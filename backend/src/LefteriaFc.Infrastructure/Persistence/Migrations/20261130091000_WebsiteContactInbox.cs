using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261130091000_WebsiteContactInbox")]
public sealed class WebsiteContactInbox : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      CREATE TABLE marketing.website_contact_messages(
        id uuid PRIMARY KEY,
        organization_id text NOT NULL CHECK(organization_id IN ('lefteria_fc','lefteria_fc_academy')),
        sender_name text NOT NULL CHECK(length(sender_name) BETWEEN 2 AND 120),
        sender_email text NOT NULL CHECK(length(sender_email) BETWEEN 3 AND 254),
        subject text NOT NULL CHECK(subject IN ('general','academy','tickets','partnership','other')),
        message text NOT NULL CHECK(length(message) BETWEEN 1 AND 2000),
        received_at timestamptz NOT NULL DEFAULT statement_timestamp(),
        archived boolean NOT NULL DEFAULT false
      );
      CREATE INDEX website_contact_owner_received ON marketing.website_contact_messages(organization_id,received_at DESC,id);
      CREATE TABLE marketing.website_contact_rate(
        bucket_date date NOT NULL,
        fingerprint text NOT NULL,
        attempts integer NOT NULL CHECK(attempts BETWEEN 1 AND 500),
        PRIMARY KEY(bucket_date,fingerprint)
      );
      ALTER TABLE marketing.website_contact_messages ENABLE ROW LEVEL SECURITY;
      ALTER TABLE marketing.website_contact_rate ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON marketing.website_contact_messages,marketing.website_contact_rate FROM PUBLIC;

      -- Mobile/public runtime may execute only this intake routine through its
      -- existing public_content schema grant. No marketing schema access.
      CREATE FUNCTION public_content.submit_website_contact(_id uuid,_owner text,_name text,_email text,
        _subject text,_message text,_fingerprint text)
      RETURNS text LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $submit$
      DECLARE v_day date:=(clock_timestamp() AT TIME ZONE 'UTC')::date;v_count integer;
      BEGIN
        IF _id IS NULL OR _owner IS NULL OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy')
          OR _name IS NULL OR length(_name) NOT BETWEEN 2 AND 120 OR _name<>btrim(_name) OR _name~'[[:cntrl:]]'
          OR _email IS NULL OR length(_email) NOT BETWEEN 3 AND 254 OR _email !~ '^[^[:space:]@]+@[^[:space:]@]+[.][^[:space:]@]+$'
          OR _subject IS NULL OR _subject NOT IN ('general','academy','tickets','partnership','other')
          OR _message IS NULL OR length(_message) NOT BETWEEN 1 AND 2000 OR length(btrim(_message))=0
          OR _fingerprint IS NULL OR _fingerprint !~ '^[0-9a-f]{64}$'
        THEN RETURN 'invalid'; END IF;
        -- Global limit first; a single ordered row serializes quota updates
        -- and bounds fingerprint cardinality even under rotating addresses.
        INSERT INTO marketing.website_contact_rate VALUES(v_day,'global',1)
        ON CONFLICT(bucket_date,fingerprint) DO UPDATE SET attempts=website_contact_rate.attempts+1
          WHERE website_contact_rate.attempts<500 RETURNING attempts INTO v_count;
        IF v_count IS NULL THEN RETURN 'rate_limited'; END IF;
        INSERT INTO marketing.website_contact_rate VALUES(v_day,_fingerprint,1)
        ON CONFLICT(bucket_date,fingerprint) DO UPDATE SET attempts=website_contact_rate.attempts+1
          WHERE website_contact_rate.attempts<5 RETURNING attempts INTO v_count;
        IF v_count IS NULL THEN RETURN 'rate_limited'; END IF;
        DELETE FROM marketing.website_contact_rate WHERE bucket_date<v_day-2;
        INSERT INTO marketing.website_contact_messages(id,organization_id,sender_name,sender_email,subject,message)
          VALUES(_id,_owner,_name,_email,_subject,_message);
        RETURN 'stored';
      END $submit$;

      CREATE FUNCTION marketing.read_website_contact_inbox(_digest text,_owner text,_offset integer,_limit integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $read$
      DECLARE v_result jsonb;
      BEGIN
        PERFORM marketing.require_social_settings(_digest,_owner);
        IF _offset IS NULL OR _offset NOT BETWEEN 0 AND 20000 OR _limit IS NULL OR _limit NOT BETWEEN 1 AND 50
          THEN RAISE EXCEPTION 'contact_invalid_page' USING ERRCODE='22023'; END IF;
        WITH items AS (SELECT id,organization_id,sender_name,sender_email,subject,message,received_at,archived
          FROM marketing.website_contact_messages WHERE organization_id=_owner),
        page AS (SELECT * FROM items ORDER BY received_at DESC,id LIMIT _limit OFFSET _offset)
        SELECT jsonb_build_object('organization_id',_owner,'offset',_offset,'limit',_limit,
          'total',(SELECT count(*) FROM items),'items',COALESCE((SELECT jsonb_agg(to_jsonb(page) ORDER BY received_at DESC,id) FROM page),'[]'::jsonb))
          INTO v_result;
        RETURN v_result;
      END $read$;

      CREATE FUNCTION marketing.archive_website_contact(_digest text,_owner text,_id uuid,_expected boolean,_archive boolean)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $archive$
      DECLARE v_session uuid;
      BEGIN
        v_session:=marketing.require_social_settings(_digest,_owner);
        IF _id IS NULL OR _expected IS NULL OR _archive IS NULL OR _expected=_archive
          THEN RAISE EXCEPTION 'contact_invalid_transition' USING ERRCODE='22023'; END IF;
        UPDATE marketing.website_contact_messages SET archived=_archive
          WHERE id=_id AND organization_id=_owner AND archived=_expected;
        IF NOT FOUND THEN RAISE EXCEPTION 'contact_conflict' USING ERRCODE='40001'; END IF;
        INSERT INTO audit.security_events(id,occurred_at,actor_identity_id,device_session_id,action,outcome,subject_digest,reason_code,actor_realm)
          SELECT gen_random_uuid(),statement_timestamp(),admin_account_id,id,'admin.contact.archive','succeeded',
          md5(_id::text),CASE WHEN _archive THEN 'archived' ELSE 'reopened' END,'admin'
          FROM identity.admin_sessions WHERE id=v_session;
        RETURN true;
      END $archive$;
      REVOKE ALL ON FUNCTION public_content.submit_website_contact(uuid,text,text,text,text,text,text),
        marketing.read_website_contact_inbox(text,text,integer,integer),
        marketing.archive_website_contact(text,text,uuid,boolean,boolean) FROM PUBLIC;
      """);
    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $guard$ BEGIN
        IF EXISTS(SELECT 1 FROM marketing.website_contact_messages) THEN
          RAISE EXCEPTION 'contact_messages_require_forward_recovery';
        END IF;
      END $guard$;
      DROP FUNCTION marketing.archive_website_contact(text,text,uuid,boolean,boolean);
      DROP FUNCTION marketing.read_website_contact_inbox(text,text,integer,integer);
      DROP FUNCTION public_content.submit_website_contact(uuid,text,text,text,text,text,text);
      DROP TABLE marketing.website_contact_messages,marketing.website_contact_rate;
      """);
}
