using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228035000_FootVersPostReports")]
public sealed class FootVersPostReports : Migration
{
    protected override void Up(MigrationBuilder builder) => builder.Sql("""
      -- No copies of posts, media, free text, contact details or session credentials.
      -- A hard account deletion unlinks the reporter without silently closing a case.
      CREATE TABLE club.footvers_post_reports (
        report_no bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
        batch uuid NOT NULL UNIQUE DEFAULT gen_random_uuid(),
        club_id text NOT NULL REFERENCES club.footvers_controls(club_id) CHECK (club_id='lefteria_fc'),
        post_id uuid NOT NULL REFERENCES club.fan_community_posts(id) ON DELETE CASCADE,
        post_revision integer NOT NULL CHECK (post_revision>0),
        reporter_id uuid REFERENCES identity.mobile_identities(id) ON DELETE SET NULL,
        reason text NOT NULL CHECK (reason IN ('spam','harassment','hate','sexual','violence','child_safety')),
        received_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        dismissed_by uuid,
        dismissed_at timestamptz,
        CHECK ((dismissed_by IS NULL)=(dismissed_at IS NULL)),
        UNIQUE(club_id,post_id,post_revision,reporter_id,reason)
      );
      ALTER TABLE club.footvers_post_reports ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.footvers_post_reports FROM PUBLIC;
      REVOKE ALL ON SEQUENCE club.footvers_post_reports_report_no_seq FROM PUBLIC;
      CREATE INDEX footvers_report_limits ON club.footvers_post_reports(reporter_id,received_at DESC);
      CREATE INDEX footvers_report_open ON club.footvers_post_reports(club_id,post_id,post_revision,report_no DESC)
        WHERE dismissed_at IS NULL;

      CREATE FUNCTION club.footvers_report_post(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,
          _expires timestamptz,_club text,_post uuid,_version integer,_reason text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE stamp timestamptz; receipt jsonb:='{"accepted":true}'::jsonb;
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        IF _club IS DISTINCT FROM 'lefteria_fc' THEN RAISE EXCEPTION 'club' USING ERRCODE='42501'; END IF;
        IF _post IS NULL OR _version IS NULL OR _version<1 OR _reason IS NULL OR
          _reason NOT IN ('spam','harassment','hate','sexual','violence','child_safety')
          THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;

        -- The per-fan lock spans every device. The post lock is shared with OS
        -- review and dismissal. Reporting itself never changes publication.
        PERFORM pg_advisory_xact_lock(hashtextextended('footvers/report/'||_id::text,0));
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-social/post/'||_post::text,0));
        IF EXISTS(SELECT 1 FROM club.fan_network_members WHERE identity_id=_id AND state='suspended')
          THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM club.fan_community_posts p
          WHERE p.id=_post AND p.author_id<>_id AND p.revision=_version AND NOT p.is_story
            AND p.deleted_at IS NULL AND p.audience<>'private'
            AND p.publication_state='published' AND p.published_revision=p.revision
            AND club.fan_social_visible(_id,p.id) AND club.fan_social_topic_allowed(_id,p.body)
          FOR SHARE OF p;
        IF NOT FOUND THEN RETURN NULL; END IF;
        -- A repeat of the same reason is idempotent. A different reason, including a
        -- child-safety escalation after spam, enters the queue under the same rate caps.
        IF EXISTS(SELECT 1 FROM club.footvers_post_reports WHERE club_id=_club AND post_id=_post
          AND post_revision=_version AND reporter_id=_id AND reason=_reason) THEN RETURN receipt; END IF;
        stamp:=clock_timestamp();
        IF EXISTS(SELECT 1 FROM club.footvers_post_reports WHERE reporter_id=_id
          AND received_at>=stamp-interval '24 hours'
          HAVING count(*)>=75 OR count(*) FILTER(WHERE received_at>=stamp-interval '1 hour')>=20)
          THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
        INSERT INTO club.footvers_post_reports(club_id,post_id,post_revision,reporter_id,reason,received_at)
          VALUES(_club,_post,_version,_id,_reason,stamp);
        RETURN receipt;
      END $f$;

      CREATE FUNCTION club.footvers_report_queue(_digest text,_club text,_offset integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE result jsonb;
      BEGIN
        PERFORM club.footvers_operator(_digest,_club);
        IF _offset IS NULL OR _offset NOT BETWEEN 0 AND 10000 THEN RAISE EXCEPTION 'offset' USING ERRCODE='22023'; END IF;
        -- Only return the OS moderator projection of a currently published
        -- revision. Never expose a reporting account or a sequential identifier.
        WITH counts AS (
          SELECT r.post_id,r.post_revision,r.reason,count(*) AS total,
            min(r.received_at) AS first_at,max(r.report_no) AS newest
          FROM club.footvers_post_reports r JOIN club.fan_community_posts p
            ON p.id=r.post_id AND p.revision=r.post_revision
          WHERE r.club_id=_club AND r.dismissed_at IS NULL AND NOT p.is_story
            AND p.deleted_at IS NULL AND p.audience<>'private'
            AND p.publication_state='published' AND p.published_revision=p.revision
          GROUP BY r.post_id,r.post_revision,r.reason
        ), grouped AS (
          SELECT post_id,post_revision,min(first_at) AS first_at,max(newest) AS newest,
            bool_or(reason='child_safety') AS urgent,
            jsonb_agg(jsonb_build_object('reason',reason,'count',total) ORDER BY reason) AS reasons
          FROM counts GROUP BY post_id,post_revision
        ), page AS (
          SELECT g.*,row_number() OVER (ORDER BY urgent DESC,first_at,post_id) AS rn
          FROM grouped g ORDER BY urgent DESC,first_at,post_id OFFSET _offset LIMIT 21
        )
        SELECT jsonb_build_object('items',coalesce(jsonb_agg(jsonb_build_object(
            'post',club.fan_social_post_view(p,NULL),'batch',r.batch,
            'reasons',q.reasons,'first_at',q.first_at) ORDER BY q.rn)
            FILTER(WHERE q.rn<=_offset+20),'[]'::jsonb),
          'next_offset',CASE WHEN count(*)>20 AND _offset<=9980 THEN _offset+20 END)
        INTO result FROM page q JOIN club.fan_community_posts p ON p.id=q.post_id AND p.revision=q.post_revision
          JOIN club.footvers_post_reports r ON r.report_no=q.newest AND r.club_id=_club;
        RETURN result;
      END $f$;

      CREATE FUNCTION club.footvers_report_dismiss(_digest text,_club text,_post uuid,_version integer,_batch uuid)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE actor uuid; latest uuid;
      BEGIN
        actor:=club.footvers_operator(_digest,_club);
        IF _post IS NULL OR _version IS NULL OR _version<1 OR _batch IS NULL
          THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-social/post/'||_post::text,0));
        -- Intake assigns report_no while holding this lock. The newest random
        -- token changes with every additional report, even for the same reason.
        SELECT r.batch INTO latest FROM club.footvers_post_reports r JOIN club.fan_community_posts p
          ON p.id=r.post_id AND p.revision=r.post_revision
          WHERE r.club_id=_club AND r.post_id=_post AND r.post_revision=_version AND r.dismissed_at IS NULL
            AND NOT p.is_story AND p.deleted_at IS NULL AND p.audience<>'private'
            AND p.publication_state='published' AND p.published_revision=p.revision
          ORDER BY r.report_no DESC LIMIT 1 FOR SHARE OF p;
        IF latest IS DISTINCT FROM _batch THEN RAISE EXCEPTION 'changed' USING ERRCODE='40001'; END IF;
        UPDATE club.footvers_post_reports SET dismissed_by=actor,dismissed_at=statement_timestamp()
          WHERE club_id=_club AND post_id=_post AND post_revision=_version AND dismissed_at IS NULL;
        INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,
            organization_id,action,outcome,reason_code)
          SELECT gen_random_uuid(),'admin',clock_timestamp(),actor,s.id,_club,'admin.footvers.reports',
            'succeeded','reports_dismissed' FROM identity.admin_sessions s
            WHERE s.token_digest=_digest AND s.admin_account_id=actor;
        RETURN jsonb_build_object('accepted',true);
      END $f$;

      REVOKE ALL ON FUNCTION club.footvers_report_post(uuid,bigint,uuid,text,text,timestamptz,text,uuid,integer,text),
        club.footvers_report_queue(text,text,integer),
        club.footvers_report_dismiss(text,text,uuid,integer,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      DO $protect$ BEGIN RAISE EXCEPTION 'footvers_reports_require_forward_recovery'; END $protect$;
      """);
}
