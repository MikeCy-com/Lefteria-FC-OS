using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228055000_FootVersSafetyCases")]
public sealed class FootVersSafetyCases : Migration
{
    protected override void Up(MigrationBuilder builder) => builder.Sql("""
      -- Hold intake and dismissal stable across the change of uniqueness and backfill.
      LOCK TABLE club.footvers_post_reports IN ACCESS EXCLUSIVE MODE;
      DO $key$
      DECLARE previous_key name;
      BEGIN
        -- PostgreSQL may have shortened the generated constraint name.
        SELECT k.conname INTO STRICT previous_key FROM pg_catalog.pg_constraint k
          WHERE k.conrelid='club.footvers_post_reports'::regclass AND k.contype='u'
            AND ARRAY(SELECT a.attname::text FROM unnest(k.conkey) WITH ORDINALITY AS col(num,pos)
              JOIN pg_catalog.pg_attribute a ON a.attrelid=k.conrelid AND a.attnum=col.num
              ORDER BY col.pos)=ARRAY['club_id','post_id','post_revision','reporter_id','reason'];
        EXECUTE format('ALTER TABLE club.footvers_post_reports DROP CONSTRAINT %I',previous_key);
      END $key$;
      CREATE UNIQUE INDEX footvers_report_retry
        ON club.footvers_post_reports(club_id,post_id,post_revision,reporter_id,reason)
        WHERE reason<>'child_safety' OR dismissed_at IS NULL;

      -- Intentionally independent of the post and reporter lifetimes. No copied
      -- content, reporter identifiers, contact fields or free-form review notes.
      CREATE TABLE club.footvers_safety_cases (
        id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
        club_id text NOT NULL REFERENCES club.footvers_controls(club_id) CHECK (club_id='lefteria_fc'),
        post_id uuid NOT NULL,
        post_revision integer NOT NULL CHECK (post_revision>0),
        first_at timestamptz NOT NULL,
        last_at timestamptz NOT NULL CHECK (last_at>=first_at),
        signals integer NOT NULL CHECK (signals>0),
        version integer NOT NULL CHECK (version>=signals),
        claimed_by uuid,
        claimed_at timestamptz,
        escalated_at timestamptz,
        CHECK ((claimed_by IS NULL)=(claimed_at IS NULL)),
        UNIQUE(club_id,post_id,post_revision)
      );
      CREATE INDEX footvers_safety_pending ON club.footvers_safety_cases(club_id,first_at,id);
      CREATE TABLE club.footvers_safety_decisions (
        case_id uuid NOT NULL REFERENCES club.footvers_safety_cases(id),
        version integer NOT NULL CHECK (version>1),
        actor_id uuid NOT NULL,
        decision text NOT NULL CHECK (decision IN ('claim','escalate')),
        decided_at timestamptz NOT NULL,
        PRIMARY KEY(case_id,version),
        UNIQUE(case_id,decision)
      );
      ALTER TABLE club.footvers_safety_cases ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.footvers_safety_decisions ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.footvers_safety_cases,club.footvers_safety_decisions FROM PUBLIC;

      -- Include dismissed batches, even when the post revision has changed.
      INSERT INTO club.footvers_safety_cases(club_id,post_id,post_revision,first_at,last_at,signals,version)
        SELECT club_id,post_id,post_revision,min(received_at),max(received_at),count(*)::integer,count(*)::integer
        FROM club.footvers_post_reports WHERE reason='child_safety'
        GROUP BY club_id,post_id,post_revision;
      DO $validate$
      BEGIN
        IF (SELECT coalesce(sum(signals),0) FROM club.footvers_safety_cases) IS DISTINCT FROM
           (SELECT count(*) FROM club.footvers_post_reports WHERE reason='child_safety')
          THEN RAISE EXCEPTION 'footvers_safety_backfill_mismatch'; END IF;
      END $validate$;

      CREATE OR REPLACE FUNCTION club.footvers_report_post(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,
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
        -- An open report is retry-safe. After batch dismissal a new child concern
        -- counts towards both limits and advances the separate unresolved case.
        IF EXISTS(SELECT 1 FROM club.footvers_post_reports WHERE club_id=_club AND post_id=_post
          AND post_revision=_version AND reporter_id=_id AND reason=_reason
          AND (reason<>'child_safety' OR dismissed_at IS NULL)) THEN RETURN receipt; END IF;
        stamp:=clock_timestamp();
        IF EXISTS(SELECT 1 FROM club.footvers_post_reports WHERE reporter_id=_id
          AND received_at>=stamp-interval '24 hours'
          HAVING count(*)>=75 OR count(*) FILTER(WHERE received_at>=stamp-interval '1 hour')>=20)
          THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
        INSERT INTO club.footvers_post_reports(club_id,post_id,post_revision,reporter_id,reason,received_at)
          VALUES(_club,_post,_version,_id,_reason,stamp);
        IF _reason='child_safety' THEN
          INSERT INTO club.footvers_safety_cases AS c(club_id,post_id,post_revision,first_at,last_at,signals,version)
            VALUES(_club,_post,_version,stamp,stamp,1,1)
          ON CONFLICT(club_id,post_id,post_revision) DO UPDATE SET
            first_at=least(c.first_at,excluded.first_at),last_at=greatest(c.last_at,excluded.last_at),
            signals=c.signals+1,version=c.version+1;
        END IF;
        RETURN receipt;
      END $f$;

      CREATE FUNCTION club.footvers_safety_queue(_digest text,_club text,_offset integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE actor uuid; result jsonb;
      BEGIN
        actor:=club.footvers_operator(_digest,_club);
        IF _offset IS NULL OR _offset<0 THEN RAISE EXCEPTION 'offset' USING ERRCODE='22023'; END IF;
        WITH page AS (
          SELECT * FROM club.footvers_safety_cases WHERE club_id=_club
            ORDER BY first_at,id OFFSET _offset LIMIT 21
        ), numbered AS (
          SELECT page.*,row_number() OVER (ORDER BY first_at,id) AS rn FROM page
        )
        SELECT jsonb_build_object('items',coalesce(jsonb_agg(jsonb_build_object(
            'id',c.id,'version',c.version,'signals',c.signals,'first_at',c.first_at,'last_at',c.last_at,
            'assigned',c.claimed_by IS NOT NULL,'mine',coalesce(c.claimed_by=actor,false),
            'claimed_at',c.claimed_at,'escalated_at',c.escalated_at,'post_revision',c.post_revision,
            -- Only correlate to the regular review queue while that exact child report is visible.
            'post_id',CASE WHEN EXISTS(
              SELECT 1 FROM club.footvers_post_reports r JOIN club.fan_community_posts p
                ON p.id=r.post_id AND p.revision=r.post_revision
              WHERE r.club_id=c.club_id AND r.post_id=c.post_id AND r.post_revision=c.post_revision
                AND r.reason='child_safety' AND r.dismissed_at IS NULL AND NOT p.is_story
                AND p.deleted_at IS NULL AND p.audience<>'private'
                AND p.publication_state='published' AND p.published_revision=p.revision
            ) THEN c.post_id END) ORDER BY c.rn) FILTER(WHERE c.rn<=20),'[]'::jsonb),
          'next_offset',CASE WHEN count(*)>20 THEN _offset+20 END)
        INTO result FROM numbered c;
        RETURN result;
      END $f$;

      CREATE FUNCTION club.footvers_safety_action(_digest text,_club text,_id uuid,_version integer,_action text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE actor uuid; stamp timestamptz;
      BEGIN
        actor:=club.footvers_operator(_digest,_club);
        IF _id IS NULL OR _version IS NULL OR _version<1 OR _action IS NULL OR _action NOT IN ('claim','escalate')
          THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
        stamp:=clock_timestamp();
        -- Any current operator can flag a concern internally, including when
        -- the original assignee has lost access. Assignment never transfers.
        UPDATE club.footvers_safety_cases SET version=version+1,
          claimed_by=CASE WHEN _action='claim' THEN actor ELSE claimed_by END,
          claimed_at=CASE WHEN _action='claim' THEN stamp ELSE claimed_at END,
          escalated_at=CASE WHEN _action='escalate' THEN stamp ELSE escalated_at END
          WHERE id=_id AND club_id=_club AND version=_version AND
            ((_action='claim' AND claimed_by IS NULL) OR (_action='escalate' AND escalated_at IS NULL));
        IF NOT FOUND THEN RAISE EXCEPTION 'changed' USING ERRCODE='40001'; END IF;
        INSERT INTO club.footvers_safety_decisions(case_id,version,actor_id,decision,decided_at)
          VALUES(_id,_version+1,actor,_action,stamp);
        INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,
            organization_id,action,outcome,reason_code)
          SELECT gen_random_uuid(),'admin',stamp,actor,s.id,_club,'admin.footvers.safety',
            'succeeded',CASE WHEN _action='claim' THEN 'case_claimed' ELSE 'case_escalated' END
          FROM identity.admin_sessions s WHERE s.token_digest=_digest AND s.admin_account_id=actor;
        IF NOT FOUND THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
        RETURN jsonb_build_object('accepted',true);
      END $f$;

      REVOKE ALL ON FUNCTION club.footvers_report_post(uuid,bigint,uuid,text,text,timestamptz,text,uuid,integer,text),
        club.footvers_safety_queue(text,text,integer),
        club.footvers_safety_action(text,text,uuid,integer,text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      DO $protect$ BEGIN RAISE EXCEPTION 'footvers_safety_requires_forward_recovery'; END $protect$;
      """);
}
