using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209025500_TrainingHubLegacyQuizYouthCutoff")]
public sealed class TrainingHubLegacyQuizYouthCutoff : Migration
{
    private const string Start = "start_mobile_player_quiz_track";
    private const string Read = "read_mobile_player_weekly_quiz";
    private const string Submit = "submit_mobile_player_weekly_quiz";

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Apply only after the fixed Academy classroom facade. Its private
        // aggregate, not a raw public alias, retains the original quiz context.
        migrationBuilder.Sql("""
          DO $require_classroom$ BEGIN
            IF to_regprocedure('hub.read_mobile_player_classrooms_private(uuid,text,text,timestamptz,text)') IS NULL
              THEN RAISE EXCEPTION 'training_legacy_quiz_requires_owned_classroom_facade'; END IF;
          END $require_classroom$;
          """);
        migrationBuilder.Sql(Private(StartSql,Start));
        migrationBuilder.Sql(Private(ReadSql,Read));
        migrationBuilder.Sql(Private(PrivateQuizReader(SubmitSql),Submit));
        migrationBuilder.Sql(PrivateQuizReader(ClassroomSql));
        migrationBuilder.Sql(PrivateQuizReader(ReconcileSql));

        migrationBuilder.Sql(OldFacade(Start));
        migrationBuilder.Sql(OldFacade(Read));
        migrationBuilder.Sql(OldFacade(Submit,true));
        migrationBuilder.Sql(TrackedFacade(Start,"start_mobile_academy_player_quiz_track"));
        migrationBuilder.Sql(TrackedFacade(Read,"read_mobile_academy_player_weekly_quiz"));
        migrationBuilder.Sql(TrackedFacade(Submit,"submit_mobile_academy_player_weekly_quiz",true));
        migrationBuilder.Sql("""
          REVOKE ALL ON FUNCTION hub.start_mobile_player_quiz_track_private(uuid,text,text,timestamptz,text),
            hub.read_mobile_player_weekly_quiz_private(uuid,text,text,timestamptz,text),
            hub.submit_mobile_player_weekly_quiz_private(uuid,text,text,timestamptz,text,uuid,jsonb),
            hub.start_mobile_academy_player_quiz_track(uuid,bigint,uuid,text,timestamptz),
            hub.read_mobile_academy_player_weekly_quiz(uuid,bigint,uuid,text,timestamptz),
            hub.submit_mobile_academy_player_weekly_quiz(uuid,bigint,uuid,text,timestamptz,uuid,jsonb) FROM PUBLIC;
          """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
          LOCK TABLE hub.training_delivery_release IN ACCESS EXCLUSIVE MODE;
          DO $protect$ BEGIN
            IF EXISTS (SELECT 1 FROM hub.training_delivery_release WHERE academy_youth_cutoff_enabled)
              THEN RAISE EXCEPTION 'training_academy_legacy_quiz_disable_before_rollback'; END IF;
          END $protect$;
          """);
        foreach(var sql in new[]{ReadSql,StartSql,SubmitSql,ClassroomSql,ReconcileSql}) migrationBuilder.Sql(sql);
        migrationBuilder.Sql("""
          DROP FUNCTION hub.start_mobile_academy_player_quiz_track(uuid,bigint,uuid,text,timestamptz);
          DROP FUNCTION hub.read_mobile_academy_player_weekly_quiz(uuid,bigint,uuid,text,timestamptz);
          DROP FUNCTION hub.submit_mobile_academy_player_weekly_quiz(uuid,bigint,uuid,text,timestamptz,uuid,jsonb);
          DROP FUNCTION hub.start_mobile_player_quiz_track_private(uuid,text,text,timestamptz,text);
          DROP FUNCTION hub.submit_mobile_player_weekly_quiz_private(uuid,text,text,timestamptz,text,uuid,jsonb);
          DROP FUNCTION hub.read_mobile_player_weekly_quiz_private(uuid,text,text,timestamptz,text);
          """);
    }

    private static string PrivateQuizReader(string sql)=>
        Replace(sql,"hub.read_mobile_player_weekly_quiz(","hub.read_mobile_player_weekly_quiz_private(");
    private static string Private(string sql,string name)=>
        Replace(Replace(sql,"CREATE OR REPLACE FUNCTION hub."+name+"(","CREATE FUNCTION hub."+name+"_private("),
            "LANGUAGE plpgsql VOLATILE SECURITY DEFINER","LANGUAGE plpgsql VOLATILE SECURITY INVOKER");
    private static string Replace(string sql,string source,string target)
    {
        var index=sql.IndexOf(source,StringComparison.Ordinal);
        if(index<0||sql.IndexOf(source,index+source.Length,StringComparison.Ordinal)>=0)
            throw new InvalidOperationException("The pinned legacy quiz routine no longer matches.");
        return sql.Replace(source,target,StringComparison.Ordinal);
    }

    // Only the exact pinned constant procedure names above populate these DDL
    // slots. There is no client-supplied SQL identifier or optional age override.
    private static string OldFacade(string name,bool writesAnswers=false)=>$$"""
      CREATE OR REPLACE FUNCTION hub.{{name}}(
        _identity uuid,_phone text,_role text,_expires timestamptz,_owner text{{(writesAnswers?",_quiz uuid,_answers jsonb":"")}}
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $legacy$
      DECLARE v_academy boolean;v_projection jsonb;
      BEGIN
        IF _owner IS NULL OR _role IS NULL THEN
          RAISE EXCEPTION 'player_quiz_scope_denied' USING ERRCODE='42501'; END IF;
        v_academy:=_owner='lefteria_fc_academy' AND _role='player';
        IF v_academy THEN
          PERFORM 1 FROM identity.mobile_identities i WHERE i.id=_identity AND i.normalized_phone=_phone
            AND i.role=_role AND i.is_active FOR SHARE;
          IF NOT FOUND THEN RAISE EXCEPTION 'player_quiz_scope_denied' USING ERRCODE='42501'; END IF;
          IF hub.training_academy_youth_cutoff_enabled() THEN
            RAISE EXCEPTION 'player_quiz_tracked_session_required' USING ERRCODE='42501'; END IF;
        END IF;
        v_projection:=hub.{{name}}_private(_identity,_phone,_role,_expires,_owner{{(writesAnswers?",_quiz,_answers":"")}});
        IF v_academy THEN
          IF hub.training_academy_youth_cutoff_enabled() THEN
            RAISE EXCEPTION 'player_quiz_tracked_session_required' USING ERRCODE='42501'; END IF;
        END IF;
        RETURN v_projection;
      END $legacy$;
      """;

    private static string TrackedFacade(string original,string name,bool writesAnswers=false)=>$$"""
      CREATE FUNCTION hub.{{name}}(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_expires timestamptz{{(writesAnswers?",_quiz uuid,_answers jsonb":"")}}
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $tracked$
      DECLARE v_projection jsonb;
      BEGIN
        PERFORM 1 FROM identity.mobile_identities i WHERE i.id=_identity AND i.normalized_phone=_phone
          AND i.role='player' AND i.is_active FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'player_quiz_scope_denied' USING ERRCODE='42501'; END IF;
        IF hub.training_academy_youth_cutoff_enabled() THEN
          PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,'player',_expires);
        END IF;
        v_projection:=hub.{{original}}_private(_identity,_phone,'player',_expires,'lefteria_fc_academy'{{(writesAnswers?",_quiz,_answers":"")}});
        IF hub.training_academy_youth_cutoff_enabled() THEN
          -- A request delayed across the civil birthday must neither project
          -- questions nor retain the original grader's tentative evidence.
          PERFORM hub.assert_training_academy_youth_delivery(_sid,_generation,_identity,_phone,'player',_expires);
        END IF;
        RETURN v_projection;
      END $tracked$;
      """;

    private const string StartSql = """
      CREATE OR REPLACE FUNCTION hub.start_mobile_player_quiz_track(
        _identity uuid,_phone text,_role text,_expires timestamptz,_owner text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp
      AS $quiz_start$
      DECLARE v_started timestamptz;
      BEGIN
        PERFORM hub.assert_current_quiz_player(
          _identity,_phone,_role,_expires,_owner);
        IF _owner='lefteria_fc_academy' AND _role='player' THEN
          PERFORM pg_advisory_xact_lock(hashtextextended('training-academy-legacy-source:'||_identity::text,0));
          IF EXISTS(SELECT 1 FROM hub.training_academy_legacy_cutovers WHERE source_identity_id=_identity)
            THEN RAISE EXCEPTION 'academy_learning_has_transferred' USING ERRCODE='42501'; END IF;
        END IF;
        INSERT INTO hub.player_quiz_tracks(identity_id,organization_id)
          VALUES(_identity,_owner) ON CONFLICT DO NOTHING;
        SELECT started_at INTO v_started FROM hub.player_quiz_tracks
          WHERE identity_id=_identity AND organization_id=_owner;
        RETURN jsonb_build_object('organization_id',_owner,
          'started_at',v_started);
      END $quiz_start$;
      """;

    private const string ReadSql = """
      CREATE OR REPLACE FUNCTION hub.read_mobile_player_weekly_quiz(
        _identity uuid,_phone text,_role text,_expires timestamptz,_owner text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp
      AS $quiz_read$
      DECLARE v_started timestamptz; v_quiz jsonb; v_position text;
      BEGIN
        v_position:=hub.assert_current_quiz_player(
          _identity,_phone,_role,_expires,_owner);
        SELECT started_at INTO v_started FROM hub.player_quiz_tracks
          WHERE identity_id=_identity AND organization_id=_owner;
        -- The legacy grader uses this reader under its track row lock.
        -- After cutover no old future quiz can bypass the new clock.
        IF _owner='lefteria_fc_academy' AND _role='player' AND EXISTS(
          SELECT 1 FROM hub.training_academy_legacy_cutovers WHERE source_identity_id=_identity)
        THEN RETURN jsonb_build_object('organization_id',_owner,'started',v_started IS NOT NULL,'quiz',NULL); END IF;
        IF v_started IS NULL THEN
          RETURN jsonb_build_object('organization_id',_owner,
            'started',false,'quiz',NULL);
        END IF;
        SELECT jsonb_build_object(
            'id',q.id,'title',q.title,'topic',q.topic,
            'position',q.position,'week_number',q.week_number,
            'questions',(
              SELECT jsonb_agg(jsonb_build_object(
                'id',qq.id,'sequence',qq.sequence,'prompt',qq.prompt,
                'choices',qq.choices) ORDER BY qq.sequence)
              FROM hub.player_quiz_questions qq WHERE qq.quiz_id=q.id))
          INTO v_quiz
          FROM hub.player_quizzes q
          WHERE q.organization_id=_owner AND q.status='published'
            AND q.reviewed_by IS NOT NULL AND q.reviewed_at IS NOT NULL
            AND q.published_at IS NOT NULL AND q.published_at<=clock_timestamp()
            AND (q.position=v_position OR
                 (q.position='all' AND NOT EXISTS (
                   SELECT 1 FROM hub.player_quizzes specialized
                   WHERE specialized.organization_id=_owner
                     AND specialized.week_number=q.week_number
                     AND specialized.position=v_position
                     AND specialized.status='published'
                     AND specialized.reviewed_by IS NOT NULL
                     AND specialized.reviewed_at IS NOT NULL
                     AND specialized.published_at<=clock_timestamp()
                     AND (SELECT count(*) FROM hub.player_quiz_questions sq
                          WHERE sq.quiz_id=specialized.id) BETWEEN 3 AND 20
                 )))
            -- No player can skip an unpublished or withdrawn Week 1.
            -- Completion count, not public release dates or other players,
            -- determines the exact next curriculum step.
            AND q.week_number=1+(
              SELECT count(DISTINCT completed.week_number)::integer
              FROM hub.player_quiz_attempts a
              JOIN hub.player_quizzes completed ON completed.id=a.quiz_id
              WHERE a.identity_id=_identity AND a.organization_id=_owner
                AND completed.organization_id=_owner)
            -- Only this learner's own weekly clock unlocks the next step.
            AND q.week_number<=1+floor(extract(epoch from
              (clock_timestamp()-v_started))/604800)::integer
            AND (SELECT count(*) FROM hub.player_quiz_questions qq
                 WHERE qq.quiz_id=q.id) BETWEEN 3 AND 20
            -- One private graded quiz per curriculum week, even if a
            -- manager later publishes a new position-specific variant.
            AND NOT EXISTS(
              SELECT 1 FROM hub.player_quiz_attempts a
              JOIN hub.player_quizzes completed ON completed.id=a.quiz_id
              WHERE a.identity_id=_identity AND a.organization_id=_owner
                AND completed.organization_id=_owner
                AND completed.week_number=q.week_number)
          ORDER BY q.week_number ASC,q.published_at ASC,q.id ASC
          LIMIT 1;
        RETURN jsonb_build_object('organization_id',_owner,
          'started',true,'quiz',v_quiz);
      END $quiz_read$;
      """;

    private const string SubmitSql = """
      CREATE OR REPLACE FUNCTION hub.submit_mobile_player_weekly_quiz(
        _identity uuid,_phone text,_role text,_expires timestamptz,
        _owner text,_quiz uuid,_answers jsonb
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp
      AS $quiz_submit$
      DECLARE
        v_track timestamptz; v_page jsonb; v_current uuid;
        v_item jsonb; v_question uuid; v_choice integer;
        v_correct integer; v_seen uuid[]:=ARRAY[]::uuid[];
        v_score integer:=0; v_total integer;
      BEGIN
        PERFORM hub.assert_current_quiz_player(
          _identity,_phone,_role,_expires,_owner);
        IF _quiz IS NULL OR _answers IS NULL OR
           jsonb_typeof(_answers) IS DISTINCT FROM 'array' THEN
          RAISE EXCEPTION 'quiz_answers_invalid' USING ERRCODE='22023';
        END IF;
        IF jsonb_array_length(_answers) NOT BETWEEN 3 AND 20 THEN
          RAISE EXCEPTION 'quiz_answers_invalid' USING ERRCODE='22023';
        END IF;
      
        SELECT started_at INTO v_track FROM hub.player_quiz_tracks
          WHERE identity_id=_identity AND organization_id=_owner FOR UPDATE;
        IF NOT FOUND THEN
          RAISE EXCEPTION 'quiz_track_missing' USING ERRCODE='42501';
        END IF;
        v_page:=hub.read_mobile_player_weekly_quiz(
          _identity,_phone,_role,_expires,_owner);
        IF v_page->'quiz' IS NULL OR v_page->'quiz'='null'::jsonb THEN
          RAISE EXCEPTION 'quiz_not_available' USING ERRCODE='40001';
        END IF;
        v_current:=(v_page->'quiz'->>'id')::uuid;
        IF v_current<>_quiz THEN
          RAISE EXCEPTION 'quiz_out_of_sequence' USING ERRCODE='40001';
        END IF;
        SELECT count(*) INTO v_total FROM hub.player_quiz_questions
          WHERE quiz_id=_quiz;
        IF v_total<>jsonb_array_length(_answers) THEN
          RAISE EXCEPTION 'quiz_incomplete_answers' USING ERRCODE='22023';
        END IF;
      
        FOR v_item IN SELECT value FROM jsonb_array_elements(_answers)
        LOOP
          IF jsonb_typeof(v_item)<>'object'
            OR NOT (v_item ? 'question_id')
            OR NOT (v_item ? 'selected_index')
            OR jsonb_typeof(v_item->'question_id')<>'string'
            OR jsonb_typeof(v_item->'selected_index')<>'number'
            OR (v_item->>'question_id') !~
              '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$'
            OR (v_item->>'selected_index') !~ '^[0-3]$' THEN
            RAISE EXCEPTION 'quiz_answer_shape_invalid' USING ERRCODE='22023';
          END IF;
          v_question:=(v_item->>'question_id')::uuid;
          v_choice:=(v_item->>'selected_index')::integer;
          IF v_question=ANY(v_seen) THEN
            RAISE EXCEPTION 'quiz_duplicate_answer' USING ERRCODE='22023';
          END IF;
          v_seen:=array_append(v_seen,v_question);
          SELECT correct_index INTO v_correct
            FROM hub.player_quiz_questions
            WHERE quiz_id=_quiz AND id=v_question;
          IF NOT FOUND THEN
            RAISE EXCEPTION 'quiz_foreign_answer' USING ERRCODE='22023';
          END IF;
          IF v_choice=v_correct THEN v_score:=v_score+1; END IF;
        END LOOP;
        INSERT INTO hub.player_quiz_attempts(
          identity_id,organization_id,quiz_id,score,total)
        VALUES(_identity,_owner,_quiz,v_score,v_total);
        RETURN jsonb_build_object('organization_id',_owner,
          'quiz_id',_quiz,'score',v_score,'total',v_total,
          'submitted',true);
      END $quiz_submit$;
      """;

    private const string ClassroomSql = """
      CREATE OR REPLACE FUNCTION hub.read_mobile_player_classrooms_private(
        _identity uuid,_phone text,_role text,_expires timestamptz,_owner text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY INVOKER
      SET search_path=pg_catalog,pg_temp AS $player_classrooms$
      DECLARE
        v_position text; v_learning jsonb; v_quiz jsonb;
        v_lessons integer; v_completed integer; v_topics jsonb;
        v_completed_weeks integer;
      BEGIN
        -- Both independent live boundary checks revalidate identity,
        -- canonical player/phone ownership, active roster and organization.
        -- A JWT role hint, a supplied position, or a parent/guardian
        -- relationship is never sufficient.
        v_position:=hub.assert_current_quiz_player(
          _identity,_phone,_role,_expires,_owner);
        v_learning:=hub.current_mobile_education_lesson(
          _identity,_phone,_role,_expires,_owner);
        v_quiz:=hub.read_mobile_player_weekly_quiz(
          _identity,_phone,_role,_expires,_owner);
      
        -- The approved catalogue is the same age-unrestricted, reviewed
        -- revision set eligible for the ordinary personal lesson pathway.
        -- Count current revisions only; withdrawn or revised lessons are
        -- not incorrectly credited as completed in today's catalogue.
        SELECT count(*)::integer,
          count(done.content_id)::integer INTO v_lessons,v_completed
        FROM hub.content c
        JOIN LATERAL (
          SELECT rr.id,rr.text_review,rr.visual_review
          FROM hub.revisions rr WHERE rr.content_id=c.id
          ORDER BY rr.revision DESC LIMIT 1
        ) rev ON true
        LEFT JOIN hub.education_completions done
          ON done.identity_id=_identity AND done.organization_id=_owner
          AND done.viewer_role='player' AND done.audience='player'
          AND done.content_id=c.id AND done.revision_id=rev.id
        WHERE c.organization_id=_owner AND c.kind IN ('article','course')
          AND c.audience_player AND c.status='published'
          AND c.approved_by IS NOT NULL AND c.approved_at IS NOT NULL
          AND c.published_at IS NOT NULL
          AND c.published_at<=clock_timestamp()
          AND c.age_min IS NULL AND c.age_max IS NULL
          AND rev.text_review='passed' AND rev.visual_review='passed'
          AND NOT EXISTS (
            SELECT 1 FROM hub.media_assets media
            WHERE media.revision_id=rev.id
              AND (media.kind<>'image' OR media.moderation<>'reviewed')
          );
      
        SELECT count(DISTINCT q.week_number)::integer
        INTO v_completed_weeks
        FROM hub.player_quiz_attempts a
        JOIN hub.player_quizzes q ON q.id=a.quiz_id
        WHERE a.identity_id=_identity AND a.organization_id=_owner
          AND q.organization_id=_owner;
      
        -- A classroom room is a football topic, not a promise of a
        -- released lesson. Count only fully reviewed, published quizzes
        -- applicable to the player's VERIFIED position. The normal
        -- weekly reader still enforces each learner's Week 1 clock.
        WITH rooms(topic,ordinal) AS (VALUES
          ('positioning',1),('defending',2),('attacking',3),
          ('transition',4),('passing',5),('movement',6),
          ('teamwork',7),('rules',8),('decision_making',9),
          ('goalkeeping',10),('general',11)
        ), eligible AS (
          SELECT q.id,q.topic
          FROM hub.player_quizzes q
          WHERE q.organization_id=_owner AND q.status='published'
            AND q.reviewed_by IS NOT NULL AND q.reviewed_at IS NOT NULL
            AND q.published_at IS NOT NULL
            AND q.published_at<=clock_timestamp()
            AND (SELECT count(*) FROM hub.player_quiz_questions qq
                 WHERE qq.quiz_id=q.id) BETWEEN 3 AND 20
            AND (
              q.position=v_position OR
              (q.position='all' AND NOT EXISTS (
                SELECT 1 FROM hub.player_quizzes specialized
                WHERE specialized.organization_id=q.organization_id
                  AND specialized.week_number=q.week_number
                  AND specialized.position=v_position
                  AND specialized.status='published'
                  AND specialized.reviewed_by IS NOT NULL
                  AND specialized.reviewed_at IS NOT NULL
                  AND specialized.published_at<=clock_timestamp()
                  AND (SELECT count(*) FROM hub.player_quiz_questions sq
                       WHERE sq.quiz_id=specialized.id) BETWEEN 3 AND 20
              ))
            )
        ), marks AS (
          SELECT e.topic,count(*)::integer AS published_quizzes,
            count(a.quiz_id)::integer AS completed_quizzes,
            coalesce(sum(a.score),0)::integer AS correct_answers,
            coalesce(sum(a.total),0)::integer AS total_answers
          FROM eligible e
          LEFT JOIN hub.player_quiz_attempts a
            ON a.quiz_id=e.id AND a.identity_id=_identity
              AND a.organization_id=_owner
          GROUP BY e.topic
        )
        , lesson_marks AS (
          SELECT map.topic,count(*)::integer AS approved_lessons,
            count(done.content_id)::integer AS completed_lessons
          FROM hub.classroom_lesson_subjects map
          JOIN hub.content c ON c.id=map.content_id
            AND c.organization_id=map.organization_id
          JOIN LATERAL (
            SELECT rev.id,rev.text_review,rev.visual_review
            FROM hub.revisions rev WHERE rev.content_id=c.id
            ORDER BY rev.revision DESC LIMIT 1
          ) rev ON rev.id=map.revision_id
          LEFT JOIN hub.education_completions done
            ON done.identity_id=_identity AND done.organization_id=_owner
            AND done.viewer_role='player' AND done.audience='player'
            AND done.content_id=c.id AND done.revision_id=rev.id
          WHERE map.organization_id=_owner AND map.topic IS NOT NULL
            AND c.kind IN ('article','course')
            AND c.audience_player AND c.status='published'
            AND c.approved_by IS NOT NULL AND c.approved_at IS NOT NULL
            AND c.published_at IS NOT NULL AND c.published_at<=clock_timestamp()
            AND c.age_min IS NULL AND c.age_max IS NULL
            AND rev.text_review='passed' AND rev.visual_review='passed'
            AND NOT EXISTS (
              SELECT 1 FROM hub.media_assets media WHERE media.revision_id=rev.id
                AND (media.kind<>'image' OR media.moderation<>'reviewed'))
          GROUP BY map.topic
        )
        SELECT coalesce(jsonb_agg(jsonb_build_object(
          'topic',room.topic,
          'published_quizzes',coalesce(mark.published_quizzes,0),
          'completed_quizzes',coalesce(mark.completed_quizzes,0),
          'correct_answers',coalesce(mark.correct_answers,0),
          'total_answers',coalesce(mark.total_answers,0),
          'approved_lessons',coalesce(lesson_marks.approved_lessons,0),
          'completed_lessons',coalesce(lesson_marks.completed_lessons,0)
        ) ORDER BY room.ordinal),'[]'::jsonb) INTO v_topics
        FROM rooms room LEFT JOIN marks mark ON mark.topic=room.topic
          LEFT JOIN lesson_marks ON lesson_marks.topic=room.topic;
      
        RETURN jsonb_build_object(
          'organization_id',_owner,'audience','player',
          'verified_position',v_position,
          'lessons',jsonb_build_object(
            'approved',v_lessons,'completed',v_completed,
            'next_title',v_learning->'next'->>'title',
            'next_kind',v_learning->'next'->>'kind'),
          'quizzes',jsonb_build_object(
            'started',(v_quiz->>'started')::boolean,
            'completed_weeks',v_completed_weeks,
            'current_week',least(521,v_completed_weeks+1),
            'next_quiz_title',v_quiz->'quiz'->>'title',
            'next_quiz_topic',v_quiz->'quiz'->>'topic'),
          'subjects',v_topics);
      END $player_classrooms$;
      """;

    private const string ReconcileSql = """
      CREATE OR REPLACE FUNCTION hub.reconcile_training_legacy(
        _sid uuid,_generation bigint,_identity uuid,_phone text,_role text,_expires timestamptz
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $reconcile$
      DECLARE v_owner constant text:='lefteria_fc_academy';
        v_player text;v_fan uuid;v_policy integer;v_band text;v_position text;
        v_source jsonb;v_review hub.training_legacy_reviews%ROWTYPE;
        v_learner uuid;v_started timestamptz;v_now timestamptz;
        v_lesson_start timestamptz;v_lesson_due timestamptz;v_quiz_start timestamptz;v_quiz_due timestamptz;
        v_quiz uuid;v_due timestamptz;
      BEGIN
        IF _role='player' THEN
          SELECT c.player_id,c.policy_version,c.age_band,c.verified_position
            INTO STRICT v_player,v_policy,v_band,v_position
            FROM hub.resolve_training_academy_classification(_sid,_generation,_identity,_phone,_role,_expires,v_owner) c;
          PERFORM pg_advisory_xact_lock(hashtextextended('training-academy:'||v_player,0));
        ELSIF _role='fan' THEN
          SELECT c.fan_identity_id,c.policy_version,c.age_band INTO STRICT v_fan,v_policy,v_band
            FROM hub.resolve_training_fan_classification(_sid,_generation,_identity,_phone,_role,_expires,v_owner) c;
          v_position:='all';
          PERFORM pg_advisory_xact_lock(hashtextextended('training-fan:'||v_fan::text,0));
        ELSE RAISE EXCEPTION 'training_legacy_denied' USING ERRCODE='42501'; END IF;
        v_source:=hub.training_legacy_snapshot(_identity,_role);
        IF (v_source->>'has_history')::boolean IS DISTINCT FROM true
        THEN RETURN jsonb_build_object('status','legacy_review_required','created',false); END IF;
        SELECT r.* INTO v_review FROM hub.training_legacy_reviews r
          JOIN identity.admin_accounts a ON a.id=r.reviewed_by
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=v_owner
          WHERE r.source_identity_id=_identity AND r.organization_id=v_owner AND r.source_role=_role
            AND r.academy_player_id IS NOT DISTINCT FROM v_player
            AND r.source_fingerprint=v_source->>'fingerprint'
            AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
        IF NOT FOUND THEN RETURN jsonb_build_object('status','legacy_review_required','created',false); END IF;
        SELECT l.id INTO v_learner FROM hub.training_learners l WHERE l.organization_id=v_owner
          AND ((_role='player' AND l.kind='academy_player' AND l.academy_player_id=v_player)
            OR (_role='fan' AND l.kind='fan_player' AND l.fan_identity_id=v_fan)) FOR SHARE;
        IF v_learner IS NOT NULL AND EXISTS(SELECT 1 FROM hub.training_enrollments e WHERE e.learner_id=v_learner)
          THEN RETURN jsonb_build_object('status','legacy_review_required','created',false); END IF;
        v_lesson_start:=(v_source->>'lesson_started_at')::timestamptz;
        v_lesson_due:=(v_source->>'lesson_next_due_at')::timestamptz;
        v_quiz_start:=(v_source->>'quiz_started_at')::timestamptz;
        v_quiz_due:=(v_source->>'quiz_next_due_at')::timestamptz;
        IF _role='player' AND v_quiz_start IS NOT NULL THEN
          -- Only keep a reference to the exact already available legacy quiz.
          -- It remains on the original authorized quiz reader/grader.
          v_quiz:=(hub.read_mobile_player_weekly_quiz(_identity,_phone,_role,_expires,v_owner)->'quiz'->>'id')::uuid;
        END IF;
        v_now:=clock_timestamp();
        v_due:=greatest(v_now,v_lesson_due,v_quiz_due);
        IF v_learner IS NULL THEN
          v_learner:=gen_random_uuid();
          INSERT INTO hub.training_learners(id,organization_id,kind,academy_player_id,fan_identity_id)
            VALUES(v_learner,v_owner,CASE WHEN _role='player' THEN 'academy_player' ELSE 'fan_player' END,v_player,v_fan);
        END IF;
        -- The new path begins at explicit Start; original independent dates
        -- live in the immutable link, not overwritten with a new common date.
        INSERT INTO hub.training_enrollments(learner_id,policy_version,age_band,position,started_at)
          VALUES(v_learner,v_policy,v_band,v_position,v_now) RETURNING started_at INTO v_started;
        INSERT INTO hub.training_legacy_links(learner_id,source_identity_id,source_fingerprint,
          lesson_started_at,lesson_next_due_at,quiz_started_at,quiz_next_due_at,next_unit_not_before,legacy_quiz_id,linked_at)
          VALUES(v_learner,_identity,v_review.source_fingerprint,v_lesson_start,v_lesson_due,v_quiz_start,v_quiz_due,
            v_due,v_quiz,v_now);
        RETURN jsonb_build_object('status','enrolled','created',true,'learner_id',v_learner,
          'started_at',v_started,'policy_version',v_policy,'age_band',v_band,'verified_position',v_position,
          'classification_changed',false);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_legacy_denied' USING ERRCODE='42501';
      END $reconcile$;
      """;
}
