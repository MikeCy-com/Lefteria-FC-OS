using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261202163000_TrainingHubReviewedLessonBands")]
public sealed class TrainingHubReviewedLessonBands : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- A publication review is not an age-band review. Bind every human
      -- decision to the exact content version, revision and season policy.
      -- No backfill or default band. The old HUB remains unchanged.
      CREATE TABLE hub.training_lesson_band_events (
        content_id uuid NOT NULL REFERENCES hub.content(id) ON DELETE RESTRICT,
        policy_version integer NOT NULL REFERENCES hub.training_age_policies(version) ON DELETE RESTRICT,
        age_band text NOT NULL CHECK(age_band IN ('U6','U8','U10','U12','U14','U16','U18')),
        locale text NOT NULL CHECK(locale IN ('el','en')),
        decision_version integer NOT NULL CHECK(decision_version>0),
        revision_id uuid NOT NULL REFERENCES hub.revisions(id) ON DELETE RESTRICT,
        content_version bigint NOT NULL CHECK(content_version>0),
        topic text NOT NULL CHECK(topic IN ('positioning','defending','attacking','transition','passing',
          'movement','teamwork','rules','decision_making','goalkeeping','general')),
        action text NOT NULL CHECK(action IN ('approved','withdrawn')),
        reviewed_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        reviewed_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        reason text NOT NULL CHECK(length(btrim(reason)) BETWEEN 8 AND 250 AND reason=btrim(reason)
          AND reason !~ '[[:cntrl:]]'),
        PRIMARY KEY(content_id,policy_version,age_band,locale,decision_version)
      );
      ALTER TABLE hub.training_lesson_band_events ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_lesson_band_events FROM PUBLIC;
      CREATE TRIGGER training_lesson_band_events_immutable BEFORE UPDATE OR DELETE
        ON hub.training_lesson_band_events FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE INDEX training_lesson_band_events_policy
        ON hub.training_lesson_band_events(policy_version,age_band,locale,content_id,decision_version DESC);

      -- Private helper returns identifiers and topic only; no lesson text,
      -- future-unit availability, quiz answers or other learner data.
      CREATE FUNCTION hub.current_training_lesson_bands(_policy integer,_band text)
      RETURNS TABLE(content_id uuid,revision_id uuid,locale text,topic text)
      LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $eligible$
        SELECT e.content_id,e.revision_id,e.locale,e.topic
          FROM (
            SELECT DISTINCT ON (x.content_id,x.locale) x.*
              FROM hub.training_lesson_band_events x
              WHERE x.policy_version=_policy AND x.age_band=_band
              ORDER BY x.content_id,x.locale,x.decision_version DESC
          ) e
          JOIN hub.content c ON c.id=e.content_id AND c.version=e.content_version
          JOIN hub.revisions r ON r.id=e.revision_id AND r.content_id=c.id
          JOIN hub.training_age_policies p ON p.version=e.policy_version
          JOIN identity.admin_accounts a ON a.id=e.reviewed_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
            AND g.organization_id='lefteria_fc_academy'
          WHERE e.action='approved' AND e.reviewed_at<=clock_timestamp()
            AND p.enabled AND (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date BETWEEN p.season_start AND p.season_end
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending
            AND c.organization_id='lefteria_fc_academy' AND c.kind IN ('article','course')
            AND c.audience_player AND c.status='published'
            AND c.approved_by IS NOT NULL AND c.approved_at<=clock_timestamp()
            AND c.published_at<=clock_timestamp()
            AND r.text_review='passed' AND r.visual_review='passed'
            AND NOT EXISTS(SELECT 1 FROM hub.revisions newer WHERE newer.content_id=c.id AND newer.revision>r.revision)
            AND NOT EXISTS(SELECT 1 FROM hub.media_assets m WHERE m.revision_id=r.id
              AND (m.kind<>'image' OR m.moderation<>'reviewed'))
            AND EXISTS(SELECT 1 FROM hub.training_age_policy_bands b WHERE b.policy_version=p.version AND b.age_band=e.age_band)
            AND (SELECT count(*) FROM hub.training_age_policy_bands b WHERE b.policy_version=p.version)=13
            AND ((c.age_min IS NULL AND c.age_max IS NULL) OR
              (c.age_min IS NOT NULL AND c.age_max IS NOT NULL AND c.age_min<=c.age_max))
            AND NOT EXISTS(SELECT 1 FROM hub.training_age_policy_bands b
              WHERE b.policy_version=p.version AND b.age_band=e.age_band AND c.age_min IS NOT NULL
              AND b.age_years NOT BETWEEN c.age_min AND c.age_max)
        FOR SHARE OF c,r,p,a,g;
      $eligible$;
      REVOKE ALL ON FUNCTION hub.current_training_lesson_bands(integer,text) FROM PUBLIC;

      CREATE FUNCTION hub.admin_manage_training_lesson_band(
        _digest text,_operation text,_content uuid,_policy integer,_band text,_locale text,
        _revision uuid,_content_version bigint,_expected integer,_topic text,_reason text,_attested boolean
      ) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $manage$
      DECLARE v_actor uuid;v_role text;v_content hub.content%ROWTYPE;v_revision hub.revisions%ROWTYPE;
        v_previous hub.training_lesson_band_events%ROWTYPE;v_version integer;
        v_policy hub.training_age_policies%ROWTYPE;v_items jsonb;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role
          FROM club.authorize_admin_football(_digest,'lefteria_fc_academy');
        IF v_role<>'super_admin' THEN RAISE EXCEPTION 'training_lesson_denied' USING ERRCODE='42501'; END IF;
        IF hub.admin_training_review(_digest,'availability',NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL)->>'status'
           IS DISTINCT FROM 'available'
        THEN RAISE EXCEPTION 'training_review_disabled' USING ERRCODE='55000'; END IF;
        IF _operation IS NULL OR _operation NOT IN ('read','approve','withdraw')
          OR _content IS NULL OR _policy IS NULL OR _policy<1
          OR _band IS NULL OR _band NOT IN ('U6','U8','U10','U12','U14','U16','U18')
          OR _locale IS NULL OR _locale NOT IN ('el','en')
        THEN RAISE EXCEPTION 'training_lesson_invalid' USING ERRCODE='22023'; END IF;
        SELECT * INTO STRICT v_content FROM hub.content
          WHERE id=_content AND organization_id='lefteria_fc_academy' AND kind IN ('article','course') FOR UPDATE;
        SELECT * INTO STRICT v_policy FROM hub.training_age_policies WHERE version=_policy FOR SHARE;
        SELECT * INTO STRICT v_revision FROM hub.revisions
          WHERE content_id=_content ORDER BY revision DESC LIMIT 1 FOR SHARE;
        SELECT * INTO v_previous FROM hub.training_lesson_band_events
          WHERE content_id=_content AND policy_version=_policy AND age_band=_band AND locale=_locale
          ORDER BY decision_version DESC LIMIT 1;
        v_version:=coalesce(v_previous.decision_version,0);
        IF _operation='read' THEN
          IF _revision IS NOT NULL OR _content_version IS NOT NULL OR _expected IS NOT NULL
            OR _topic IS NOT NULL OR _reason IS NOT NULL OR _attested IS NOT NULL
          THEN RAISE EXCEPTION 'training_lesson_invalid' USING ERRCODE='22023'; END IF;
          RETURN jsonb_build_object('status','review','content_id',_content,'title',v_content.title,
            'revision_id',v_revision.id,'content_version',v_content.version,'decision_version',v_version,
            'body',v_revision.body_text,'publication_status',v_content.status,
            'text_review',v_revision.text_review,'visual_review',v_revision.visual_review,
            'policy_version',_policy,'age_band',_band,'locale',_locale,
            'previous_action',v_previous.action,'previous_topic',v_previous.topic,
            'current_approval',EXISTS(SELECT 1 FROM hub.current_training_lesson_bands(_policy,_band) e
              WHERE e.content_id=_content AND e.locale=_locale));
        END IF;
        IF _expected IS NULL OR _expected<0 OR _revision IS NULL OR _content_version IS NULL
          OR _topic IS NULL OR _topic NOT IN ('positioning','defending','attacking','transition','passing',
            'movement','teamwork','rules','decision_making','goalkeeping','general')
          OR _reason IS NULL OR length(_reason) NOT BETWEEN 8 AND 250 OR _reason<>btrim(_reason)
          OR _reason ~ '[[:cntrl:]]' OR _attested IS DISTINCT FROM true
        THEN RAISE EXCEPTION 'training_lesson_invalid' USING ERRCODE='22023'; END IF;
        IF _expected<>v_version OR _revision<>v_revision.id OR _content_version<>v_content.version
        THEN RAISE EXCEPTION 'training_lesson_stale' USING ERRCODE='40001'; END IF;
        IF _operation='approve' THEN
          IF NOT v_policy.enabled OR (clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date NOT BETWEEN v_policy.season_start AND v_policy.season_end
            OR NOT EXISTS(SELECT 1 FROM identity.admin_accounts reviewer
              JOIN identity.admin_organization_grants g ON g.admin_account_id=reviewer.id
              WHERE reviewer.id=v_policy.reviewed_by AND reviewer.is_active AND reviewer.role='super_admin'
                AND NOT reviewer.invite_pending AND g.organization_id='lefteria_fc_academy')
            OR (v_content.age_min IS NULL)<>(v_content.age_max IS NULL)
            OR NOT v_content.audience_player OR v_content.status<>'published'
            OR v_content.approved_by IS NULL OR v_content.approved_at>clock_timestamp()
            OR v_content.published_at>clock_timestamp()
            OR v_revision.text_review<>'passed' OR v_revision.visual_review<>'passed'
            OR EXISTS(SELECT 1 FROM hub.media_assets m WHERE m.revision_id=v_revision.id AND
              (m.kind<>'image' OR m.moderation<>'reviewed'))
            OR (SELECT count(*) FROM hub.training_age_policy_bands b WHERE b.policy_version=_policy)<>13
            OR NOT EXISTS(SELECT 1 FROM hub.training_age_policy_bands b WHERE b.policy_version=_policy AND b.age_band=_band)
            OR EXISTS(SELECT 1 FROM hub.training_age_policy_bands b WHERE b.policy_version=_policy AND b.age_band=_band
              AND v_content.age_min IS NOT NULL AND b.age_years NOT BETWEEN v_content.age_min AND v_content.age_max)
          THEN RAISE EXCEPTION 'training_lesson_review_denied' USING ERRCODE='42501'; END IF;
        ELSIF v_previous.action IS DISTINCT FROM 'approved' OR _topic IS DISTINCT FROM v_previous.topic THEN
          RAISE EXCEPTION 'training_lesson_stale' USING ERRCODE='40001';
        END IF;
        INSERT INTO hub.training_lesson_band_events(content_id,policy_version,age_band,locale,decision_version,
          revision_id,content_version,topic,action,reviewed_by,reason)
          VALUES(_content,_policy,_band,_locale,v_version+1,_revision,_content_version,_topic,
            CASE WHEN _operation='approve' THEN 'approved' ELSE 'withdrawn' END,v_actor,_reason);
        RETURN jsonb_build_object('status',CASE WHEN _operation='approve' THEN 'approved' ELSE 'withdrawn' END,
          'decision_version',v_version+1);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_lesson_denied' USING ERRCODE='42501';
      END $manage$;
      REVOKE ALL ON FUNCTION hub.admin_manage_training_lesson_band(text,text,uuid,integer,text,text,uuid,bigint,integer,text,text,boolean) FROM PUBLIC;

      -- This is a classroom catalog readiness projection, NOT a weekly
      -- curriculum release. No current/future lesson bodies or quiz keys.
      CREATE FUNCTION hub.read_training_workspace(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $workspace$
      DECLARE v_enrollment jsonb;v_topics jsonb;
      BEGIN
        v_enrollment:=hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires);
        IF v_enrollment->>'status' IS DISTINCT FROM 'enrolled'
          OR (v_enrollment->>'classification_changed')::boolean IS DISTINCT FROM false
        THEN RETURN v_enrollment; END IF;
        SELECT coalesce(jsonb_agg(jsonb_build_object('topic',t.topic,'locale',t.locale,
          'reviewed_lessons',t.total) ORDER BY t.topic,t.locale),'[]'::jsonb) INTO v_topics
        FROM (SELECT e.topic,e.locale,count(*)::integer AS total
          FROM hub.current_training_lesson_bands((v_enrollment->>'policy_version')::integer,
            v_enrollment->>'age_band') e
          GROUP BY e.topic,e.locale) t;
        RETURN v_enrollment||jsonb_build_object('classrooms',v_topics);
      END $workspace$;
      REVOKE ALL ON FUNCTION hub.read_training_workspace(uuid,bigint,uuid,text,text,timestamptz) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_lesson_band_events)
          THEN RAISE EXCEPTION 'training_lesson_review_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.read_training_workspace(uuid,bigint,uuid,text,text,timestamptz);
      DROP FUNCTION hub.admin_manage_training_lesson_band(text,text,uuid,integer,text,text,uuid,bigint,integer,text,text,boolean);
      DROP FUNCTION hub.current_training_lesson_bands(integer,text);
      DROP TABLE hub.training_lesson_band_events;
      """);
}
