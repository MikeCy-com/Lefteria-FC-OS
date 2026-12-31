using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261231080000_PlayerXWeeklyReading")]
public sealed class PlayerXWeeklyReading : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        -- One immutable submission per version. The version is also the native
        -- attempt key. The legacy library alone owns version 1 and the master switch.
        CREATE TABLE hub.playerx_reading_weeks (
          version integer GENERATED ALWAYS AS IDENTITY (START WITH 2) PRIMARY KEY,
          organization_id varchar(32) NOT NULL REFERENCES club.organizations(id),
          topic text NOT NULL,
          week_start date NOT NULL CHECK(isfinite(week_start) AND extract(isodow FROM week_start)=1),
          material jsonb NOT NULL CHECK(jsonb_typeof(material)='object' AND octet_length(material::text)<=65536),
          author uuid NOT NULL REFERENCES identity.admin_accounts(id),
          submitted_at timestamptz NOT NULL DEFAULT clock_timestamp(),
          reviewer uuid REFERENCES identity.admin_accounts(id) CHECK(reviewer<>author),
          approved_at timestamptz,
          publisher uuid REFERENCES identity.admin_accounts(id),
          published_at timestamptz,
          withdrawn_by uuid REFERENCES identity.admin_accounts(id),
          withdrawn_at timestamptz,
          CHECK(organization_id IN ('lefteria_fc','lefteria_fc_academy')),
          CHECK((reviewer IS NULL)=(approved_at IS NULL) AND (publisher IS NULL)=(published_at IS NULL)
            AND (withdrawn_by IS NULL)=(withdrawn_at IS NULL) AND (publisher IS NULL OR reviewer IS NOT NULL)),
          CHECK((material#>>'{scene,topic}') IS NOT DISTINCT FROM topic),
          CHECK(topic IN ('shoulder_check','free_turn','keeper_exit','passing_angle','return_run','third_player',
            'wide_outlet','switch_bridge','far_wing','first_cover','delay_break','regain_exit'))
        );
        CREATE UNIQUE INDEX ux_playerx_reading_reserved
          ON hub.playerx_reading_weeks(organization_id,week_start,topic) WHERE withdrawn_at IS NULL;
        CREATE INDEX ix_playerx_reading_schedule ON hub.playerx_reading_weeks(organization_id,topic,week_start,version DESC);
        ALTER TABLE hub.playerx_reading_weeks ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON hub.playerx_reading_weeks FROM PUBLIC;
        REVOKE ALL ON SEQUENCE hub.playerx_reading_weeks_version_seq FROM PUBLIC;

        CREATE FUNCTION hub.playerx_school_monday() RETURNS date LANGUAGE sql VOLATILE SECURITY INVOKER
          SET search_path=pg_catalog,pg_temp AS $monday$
          SELECT date_trunc('week',clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date
        $monday$;
        REVOKE ALL ON FUNCTION hub.playerx_school_monday() FROM PUBLIC;

        -- Revocation of any participating editor or school grant hides the edition.
        CREATE FUNCTION hub.playerx_week_staff(_owner text,_staff uuid[]) RETURNS boolean
          LANGUAGE sql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $staff$
          SELECT count(*)=cardinality(_staff) FROM (
            SELECT a.id FROM unnest(_staff) AS u(id)
            JOIN identity.admin_accounts a ON a.id=u.id AND a.is_active AND NOT a.invite_pending
              AND a.role IN ('school_manager','super_admin') AND a.password_hash IS NOT NULL AND NOT a.otp2fa_enabled
            JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=_owner
            ORDER BY a.id FOR SHARE OF a,g
          ) permitted
        $staff$;
        REVOKE ALL ON FUNCTION hub.playerx_week_staff(text,uuid[]) FROM PUBLIC;

        -- A title, feedback edit or reordering of answers is not a new problem.
        CREATE FUNCTION hub.playerx_problem(_m jsonb) RETURNS jsonb
          LANGUAGE sql IMMUTABLE STRICT SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $problem$
          SELECT jsonb_build_array(
            lower(regexp_replace(normalize(_m#>>'{scene,scene}',NFC),'[[:space:]]+',' ','g')),
            lower(regexp_replace(normalize(_m#>>'{scene,question}',NFC),'[[:space:]]+',' ','g')),
            _m#>'{scene,ball}',
            (SELECT jsonb_agg(p ORDER BY p) FROM (
              SELECT jsonb_build_array(m->'number',m->'kind',m->'x',m->'y') p
              FROM jsonb_array_elements(_m#>'{scene,markers}') m) points),
            (SELECT jsonb_agg(label ORDER BY label) FROM (
              SELECT lower(regexp_replace(normalize(c->>'label',NFC),'[[:space:]]+',' ','g')) label
              FROM jsonb_array_elements(_m#>'{scene,choices}') c) labels))
        $problem$;
        REVOKE ALL ON FUNCTION hub.playerx_problem(jsonb) FROM PUBLIC;

        CREATE FUNCTION hub.admin_playerx_reading_week(_digest text,_owner text,_action text,_week date,
          _topic text,_version integer,_material jsonb) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $calendar$
        DECLARE actor uuid; monday date; slot hub.playerx_reading_weeks%ROWTYPE; result jsonb;
        BEGIN
          actor:=hub.assert_playerx_editor(_digest,_owner);
          IF current_setting('transaction_isolation')<>'read committed' OR _action IS NULL OR
            _action NOT IN ('read','submit','approve','publish','withdraw') OR
            (_action='read' AND (_topic IS NOT NULL OR _version IS NOT NULL OR _material IS NOT NULL)) OR
            (_action<>'read' AND (_topic IS NULL OR _week IS NULL OR _version IS NULL OR _version<0
              OR _version=1 OR (_action='submit')<>(_material IS NOT NULL)))
          THEN RAISE EXCEPTION 'invalid_reading_week' USING ERRCODE='22023'; END IF;
          IF _action<>'read' THEN
            PERFORM pg_advisory_xact_lock(hashtextextended('px-weeks:'||_owner,0));
          END IF;
          monday:=hub.playerx_school_monday();
          _week:=coalesce(_week,monday);
          IF NOT isfinite(_week) OR extract(isodow FROM _week)<>1 OR _week NOT BETWEEN monday-364 AND monday+728
            OR (_action<>'read' AND _week<monday)
          THEN RAISE EXCEPTION 'invalid_reading_week' USING ERRCODE='22023'; END IF;
          IF _action<>'read' THEN
            SELECT w.* INTO slot FROM hub.playerx_reading_weeks w WHERE w.organization_id=_owner
              AND w.topic=_topic AND w.week_start=_week ORDER BY w.version DESC LIMIT 1 FOR UPDATE;
            IF _version<>coalesce(slot.version,0) OR
              (_action='submit' AND slot.version IS NOT NULL AND slot.withdrawn_at IS NULL) OR
              (_action<>'submit' AND (slot.version IS NULL OR slot.withdrawn_at IS NOT NULL))
            THEN RAISE EXCEPTION 'stale_reading_week' USING ERRCODE='40001'; END IF;
            IF _action='submit' THEN
              IF jsonb_typeof(_material->'scene') IS DISTINCT FROM 'object'
                OR jsonb_typeof(_material->'hints') IS DISTINCT FROM 'object'
                OR _material#>>'{scene,topic}' IS DISTINCT FROM _topic
                OR jsonb_array_length(_material#>'{scene,markers}') NOT BETWEEN 5 AND 7
                OR jsonb_array_length(_material#>'{scene,choices}') IS DISTINCT FROM 3
                OR (SELECT count(*) FROM jsonb_array_elements(_material#>'{scene,choices}') c WHERE c->'correct'='true')<>1
                OR (SELECT array_agg(c->>'id' ORDER BY c->>'id') FROM jsonb_array_elements(_material#>'{scene,choices}') c)
                  IS DISTINCT FROM ARRAY['a','b','c']
              THEN RAISE EXCEPTION 'invalid_reading_week' USING ERRCODE='22023'; END IF;
              IF EXISTS(SELECT 1 FROM hub.playerx_reading_weeks w WHERE w.organization_id=_owner
                AND w.week_start IN (_week-7,_week,_week+7) AND w.withdrawn_at IS NULL
                AND hub.playerx_problem(w.material)=hub.playerx_problem(_material))
              THEN RAISE EXCEPTION 'repeat_reading' USING ERRCODE='PX001'; END IF;
              INSERT INTO hub.playerx_reading_weeks(organization_id,topic,week_start,material,author)
                VALUES(_owner,_topic,_week,_material,actor);
            ELSIF _action='approve' THEN
              IF actor=slot.author OR slot.reviewer IS NOT NULL OR NOT hub.playerx_week_staff(_owner,ARRAY[slot.author])
                THEN RAISE EXCEPTION 'review_conflict' USING ERRCODE='40001'; END IF;
              UPDATE hub.playerx_reading_weeks SET reviewer=actor,approved_at=clock_timestamp() WHERE version=slot.version;
            ELSIF _action='publish' THEN
              IF slot.publisher IS NOT NULL OR slot.reviewer IS NULL OR
                NOT hub.playerx_week_staff(_owner,ARRAY[slot.author,slot.reviewer])
                THEN RAISE EXCEPTION 'review_conflict' USING ERRCODE='40001'; END IF;
              UPDATE hub.playerx_reading_weeks SET publisher=actor,published_at=clock_timestamp() WHERE version=slot.version;
            ELSE
              UPDATE hub.playerx_reading_weeks SET withdrawn_by=actor,withdrawn_at=clock_timestamp() WHERE version=slot.version;
            END IF;
          END IF;
          SELECT jsonb_build_object('organization_id',_owner,'current_week',monday,'week_start',_week,
            'scheduled_topics',(SELECT coalesce(jsonb_agg(DISTINCT topic ORDER BY topic),'[]')
              FROM hub.playerx_reading_weeks WHERE organization_id=_owner AND week_start<=_week AND published_at IS NOT NULL),
            'items',coalesce(jsonb_agg(jsonb_build_object(
              'version',w.version,'material',w.material,
              'status',CASE WHEN w.withdrawn_at IS NOT NULL THEN 'withdrawn' WHEN w.publisher IS NOT NULL THEN 'published'
                  WHEN w.reviewer IS NOT NULL THEN 'approved' ELSE 'submitted' END,
              'can_approve',w.author<>actor AND w.reviewer IS NULL AND w.withdrawn_at IS NULL,
              'available',live.topic IS NOT NULL AND w.publisher IS NOT NULL AND w.withdrawn_at IS NULL
                AND hub.playerx_week_staff(_owner,ARRAY[w.author,w.reviewer,w.publisher])
            ) ORDER BY w.topic),'[]')) INTO result FROM (
              SELECT DISTINCT ON (topic) * FROM hub.playerx_reading_weeks
              WHERE organization_id=_owner AND week_start=_week ORDER BY topic,version DESC
            ) w LEFT JOIN hub.approved_playerx_reading(_owner,NULL) live ON live.topic=w.topic;
          PERFORM hub.assert_playerx_editor(_digest,_owner);
          IF monday<>hub.playerx_school_monday() THEN RAISE EXCEPTION 'stale_reading_week' USING ERRCODE='40001'; END IF;
          RETURN result;
        EXCEPTION WHEN check_violation THEN RAISE EXCEPTION 'invalid_reading_week' USING ERRCODE='22023';
        END $calendar$;
        REVOKE ALL ON FUNCTION hub.admin_playerx_reading_week(text,text,text,date,text,integer,jsonb) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION hub.playerx_reading(_audience text,_token bytea,_adult_enabled boolean,
          _topic text,_version integer,_revision bigint,_attempts integer,_choice text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $study$
        DECLARE member hub.playerx_members%ROWTYPE; t record; saved hub.playerx_reading_progress%ROWTYPE;
          result jsonb:='[]'::jsonb; monday date; edition jsonb;
        BEGIN
          IF current_setting('transaction_isolation')<>'read committed' OR _version IS NULL OR _version<1
            OR (_topic IS NULL AND (_revision IS NOT NULL OR _attempts IS NOT NULL OR _choice IS NOT NULL))
            OR (_topic IS NOT NULL AND (_revision IS NULL OR _revision NOT BETWEEN 1 AND 9007199254740991
              OR _attempts IS NULL OR _attempts NOT BETWEEN 0 AND 2147483646 OR _choice IS NULL OR _choice NOT IN ('a','b','c')))
            THEN RAISE EXCEPTION 'invalid_reading' USING ERRCODE='22023'; END IF;
          member:=hub.playerx_reader(_audience,_token,_adult_enabled);
          PERFORM pg_advisory_xact_lock_shared(hashtextextended('px-weeks:'||member.organization_id,0));
          monday:=hub.playerx_school_monday();
          FOR t IN
            SELECT c.organization_id,c.topic,c.revision,coalesce(w.version,c.version) AS version,w.material
              FROM hub.approved_playerx_reading(member.organization_id,_topic) c
              LEFT JOIN hub.playerx_reading_weeks w ON w.organization_id=c.organization_id AND w.topic=c.topic
                AND w.week_start=monday AND w.publisher IS NOT NULL AND w.withdrawn_at IS NULL
              -- A topic stays in the library until its first published Monday.
              -- Gaps, revocations and withdrawals never silently replay the template.
              WHERE (w.version IS NOT NULL AND hub.playerx_week_staff(c.organization_id,ARRAY[w.author,w.reviewer,w.publisher]))
                OR NOT EXISTS(SELECT 1 FROM hub.playerx_reading_weeks prior
                  WHERE prior.organization_id=c.organization_id AND prior.topic=c.topic
                    AND prior.week_start<=monday AND prior.published_at IS NOT NULL)
          LOOP
            IF _topic IS NULL THEN
              SELECT * INTO saved FROM hub.playerx_reading_progress p WHERE p.member_id=member.id
                AND p.organization_id=t.organization_id AND p.topic=t.topic AND p.version=t.version;
            ELSE
              IF _version<>t.version OR _revision<>t.revision THEN RAISE EXCEPTION 'stale_reading' USING ERRCODE='40001'; END IF;
              -- Compare-and-set both the first attempt and retries. A stale
              -- tab or a replay can never move the next review time forward.
              IF _attempts=0 THEN
                INSERT INTO hub.playerx_reading_progress(member_id,organization_id,topic,version,attempts,last_choice,answered_at)
                  VALUES(member.id,t.organization_id,t.topic,t.version,1,_choice,clock_timestamp())
                  ON CONFLICT DO NOTHING RETURNING * INTO saved;
              ELSE
                UPDATE hub.playerx_reading_progress SET attempts=attempts+1,last_choice=_choice,answered_at=clock_timestamp()
                  WHERE member_id=member.id AND organization_id=t.organization_id AND topic=t.topic
                    AND version=t.version AND attempts=_attempts RETURNING * INTO saved;
              END IF;
              IF NOT FOUND THEN RAISE EXCEPTION 'stale_reading' USING ERRCODE='40001'; END IF;
            END IF;
            edition:='{}'::jsonb;
            IF t.material IS NOT NULL THEN
              -- Do not grant the mobile service an answer bank. Release only this
              -- member's selected explanation and the public labels of the alternatives.
              SELECT jsonb_build_object('hints',t.material->'hints','face',
                jsonb_set(t.material->'scene','{choices}',jsonb_agg(jsonb_build_object(
                  'id',c->>'id','label',c->>'label') ORDER BY c->>'id')),
                'feedback',(jsonb_agg(c) FILTER (WHERE c->>'id'=saved.last_choice))->0)
                INTO edition FROM jsonb_array_elements(t.material#>'{scene,choices}') c;
            END IF;
            result:=result||jsonb_build_array(edition||jsonb_build_object('topic',t.topic,'version',t.version,'revision',t.revision,
              'attempts',coalesce(saved.attempts,0),'last_choice',saved.last_choice,'answered_at',saved.answered_at));
          END LOOP;
          IF _topic IS NOT NULL AND jsonb_array_length(result)<>1 THEN
            RAISE EXCEPTION 'stale_reading' USING ERRCODE='40001'; END IF;
          -- Expiry can pass during an approval or simultaneous response lock.
          PERFORM hub.playerx_reader(_audience,_token,_adult_enabled);
          IF monday<>hub.playerx_school_monday() THEN RAISE EXCEPTION 'stale_reading' USING ERRCODE='40001'; END IF;
          RETURN result;
        END $study$;
        REVOKE ALL ON FUNCTION hub.playerx_reading(text,bytea,boolean,text,integer,bigint,integer,text) FROM PUBLIC;

        -- Changes only at the admin transition. Never mutate historical assignments
        -- or attempts, and never prevent revision of the same unit or a later recap.
        CREATE FUNCTION hub.playerx_normalize(_s text) RETURNS text
          LANGUAGE sql IMMUTABLE STRICT SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $normal$
          SELECT lower(btrim(regexp_replace(normalize(_s,NFC),'[[:space:]]+',' ','g')))
        $normal$;
        REVOKE ALL ON FUNCTION hub.playerx_normalize(text) FROM PUBLIC;

        CREATE FUNCTION hub.playerx_distinct_quiz() RETURNS trigger
          LANGUAGE plpgsql SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $quiz$
        DECLARE bank text[];
        BEGIN
          IF current_setting('transaction_isolation')<>'read committed' THEN
            RAISE EXCEPTION 'quiz_conflict' USING ERRCODE='40001'; END IF;
          PERFORM pg_advisory_xact_lock(hashtextextended('px-questions:'||NEW.organization_id,0));
          SELECT array_agg(DISTINCT hub.playerx_normalize(prompt) ORDER BY hub.playerx_normalize(prompt)) INTO bank
            FROM hub.player_quiz_questions WHERE quiz_id=NEW.id;
          IF EXISTS(SELECT 1 FROM hub.player_quizzes q WHERE q.organization_id=NEW.organization_id
            AND q.week_number IN (NEW.week_number-1,NEW.week_number+1) AND q.status='published'
            AND (q.position=NEW.position OR 'all' IN (q.position,NEW.position))
            AND bank=(SELECT array_agg(DISTINCT hub.playerx_normalize(prompt) ORDER BY hub.playerx_normalize(prompt))
              FROM hub.player_quiz_questions WHERE quiz_id=q.id))
          THEN RAISE EXCEPTION 'repeat_quiz' USING ERRCODE='PX002'; END IF;
          RETURN NEW;
        END $quiz$;
        REVOKE ALL ON FUNCTION hub.playerx_distinct_quiz() FROM PUBLIC;
        CREATE TRIGGER playerx_distinct_quiz BEFORE UPDATE OF status ON hub.player_quizzes
          FOR EACH ROW WHEN (OLD.status='approved' AND NEW.status='published') EXECUTE FUNCTION hub.playerx_distinct_quiz();

        CREATE FUNCTION hub.playerx_distinct_lesson() RETURNS trigger
          LANGUAGE plpgsql SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $lesson$
        DECLARE body text; neighbor record;
        BEGIN
          IF current_setting('transaction_isolation')<>'read committed' THEN
            RAISE EXCEPTION 'training_unit_stale' USING ERRCODE='40001'; END IF;
          PERFORM pg_advisory_xact_lock(hashtextextended('px-lesson:'||NEW.policy_version||':'||NEW.age_band||':'||NEW.locale,0));
          SELECT hub.playerx_normalize(r.body_text) INTO STRICT body FROM hub.training_lesson_band_events e
            JOIN hub.revisions r ON r.id=e.revision_id AND r.content_id=e.content_id
            WHERE e.content_id=NEW.lesson_content_id AND e.policy_version=NEW.policy_version AND e.age_band=NEW.age_band
              AND e.locale=NEW.locale AND e.decision_version=NEW.lesson_decision_version;
          FOR neighbor IN
            SELECT DISTINCT ON (u.position,u.unit_number) u.* FROM hub.training_unit_versions u
              WHERE u.policy_version=NEW.policy_version AND u.age_band=NEW.age_band AND u.locale=NEW.locale
                AND u.unit_number IN (NEW.unit_number-1,NEW.unit_number+1)
                AND (u.position=NEW.position OR 'all' IN (u.position,NEW.position))
              ORDER BY u.position,u.unit_number,u.version DESC
          LOOP
            IF neighbor.action='approved' AND EXISTS(
              SELECT 1 FROM hub.training_lesson_band_events e JOIN hub.revisions r
                ON r.id=e.revision_id AND r.content_id=e.content_id
                WHERE e.content_id=neighbor.lesson_content_id AND e.policy_version=NEW.policy_version
                  AND e.age_band=NEW.age_band AND e.locale=NEW.locale AND e.decision_version=neighbor.lesson_decision_version
                  AND hub.playerx_normalize(r.body_text)=body)
              AND hub.current_training_unit_version(NEW.policy_version,NEW.age_band,NEW.locale,neighbor.position,neighbor.unit_number)=neighbor.id
            THEN RAISE EXCEPTION 'repeat_lesson' USING ERRCODE='PX003'; END IF;
          END LOOP;
          RETURN NEW;
        END $lesson$;
        REVOKE ALL ON FUNCTION hub.playerx_distinct_lesson() FROM PUBLIC;
        CREATE TRIGGER playerx_distinct_lesson BEFORE INSERT ON hub.training_unit_versions
          FOR EACH ROW WHEN (NEW.action='approved') EXECUTE FUNCTION hub.playerx_distinct_lesson();
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE hub.playerx_reading_weeks IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM hub.playerx_reading_weeks) OR EXISTS(SELECT 1 FROM hub.playerx_reading_progress WHERE version<>1)
          THEN RAISE EXCEPTION 'playerx_weekly_reading_requires_forward_recovery'; END IF;
        END $protect$;
        DROP TRIGGER playerx_distinct_quiz ON hub.player_quizzes;
        DROP TRIGGER playerx_distinct_lesson ON hub.training_unit_versions;
        DROP FUNCTION hub.playerx_distinct_quiz(),hub.playerx_distinct_lesson(),hub.playerx_normalize(text);
        DROP FUNCTION hub.admin_playerx_reading_week(text,text,text,date,text,integer,jsonb);
        CREATE OR REPLACE FUNCTION hub.playerx_reading(_audience text,_token bytea,_adult_enabled boolean,
          _topic text,_version integer,_revision bigint,_attempts integer,_choice text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $study$
        DECLARE member hub.playerx_members%ROWTYPE; t record; saved hub.playerx_reading_progress%ROWTYPE;
          result jsonb:='[]'::jsonb;
        BEGIN
          IF current_setting('transaction_isolation')<>'read committed' OR _version IS DISTINCT FROM 1
            OR (_topic IS NULL AND (_revision IS NOT NULL OR _attempts IS NOT NULL OR _choice IS NOT NULL))
            OR (_topic IS NOT NULL AND (_revision IS NULL OR _revision NOT BETWEEN 1 AND 9007199254740991
              OR _attempts IS NULL OR _attempts NOT BETWEEN 0 AND 2147483646 OR _choice IS NULL OR _choice NOT IN ('a','b','c')))
            THEN RAISE EXCEPTION 'invalid_reading' USING ERRCODE='22023'; END IF;
          member:=hub.playerx_reader(_audience,_token,_adult_enabled);
          FOR t IN
            SELECT c.* FROM hub.approved_playerx_reading(member.organization_id,_topic) c WHERE c.version=_version
          LOOP
            IF _topic IS NULL THEN
              SELECT * INTO saved FROM hub.playerx_reading_progress p WHERE p.member_id=member.id
                AND p.organization_id=t.organization_id AND p.topic=t.topic AND p.version=t.version;
            ELSE
              IF _revision<>t.revision THEN RAISE EXCEPTION 'stale_reading' USING ERRCODE='40001'; END IF;
              -- Compare-and-set both the first attempt and retries. A stale
              -- tab or a replay can never move the next review time forward.
              IF _attempts=0 THEN
                INSERT INTO hub.playerx_reading_progress(member_id,organization_id,topic,version,attempts,last_choice,answered_at)
                  VALUES(member.id,t.organization_id,t.topic,t.version,1,_choice,clock_timestamp())
                  ON CONFLICT DO NOTHING RETURNING * INTO saved;
              ELSE
                UPDATE hub.playerx_reading_progress SET attempts=attempts+1,last_choice=_choice,answered_at=clock_timestamp()
                  WHERE member_id=member.id AND organization_id=t.organization_id AND topic=t.topic
                    AND version=t.version AND attempts=_attempts RETURNING * INTO saved;
              END IF;
              IF NOT FOUND THEN RAISE EXCEPTION 'stale_reading' USING ERRCODE='40001'; END IF;
            END IF;
            result:=result||jsonb_build_array(jsonb_build_object('topic',t.topic,'version',t.version,'revision',t.revision,
              'attempts',coalesce(saved.attempts,0),'last_choice',saved.last_choice,'answered_at',saved.answered_at));
          END LOOP;
          IF _topic IS NOT NULL AND jsonb_array_length(result)<>1 THEN
            RAISE EXCEPTION 'stale_reading' USING ERRCODE='40001'; END IF;
          -- Expiry can pass during an approval or simultaneous response lock.
          PERFORM hub.playerx_reader(_audience,_token,_adult_enabled);
          RETURN result;
        END $study$;
        REVOKE ALL ON FUNCTION hub.playerx_reading(text,bytea,boolean,text,integer,bigint,integer,text) FROM PUBLIC;
        DROP FUNCTION hub.playerx_school_monday(),hub.playerx_week_staff(text,uuid[]),hub.playerx_problem(jsonb);
        DROP TABLE hub.playerx_reading_weeks;
        """);
}
