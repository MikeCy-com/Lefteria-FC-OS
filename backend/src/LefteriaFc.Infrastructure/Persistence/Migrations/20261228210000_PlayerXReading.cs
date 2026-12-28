using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Private, voluntary reading exercises independent of the graded school assignments.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228210000_PlayerXReading")]
public sealed class PlayerXReading : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Tables);
        migrationBuilder.Sql(Staff);
        migrationBuilder.Sql(Reader);
        migrationBuilder.Sql(Practice);
    }

    private const string Tables = """
        -- No publication rows are seeded. Approval is specific to one school,
        -- topic and content edition. Changing editions needs a new review.
        CREATE TABLE hub.playerx_reading_topics (
          organization_id varchar(32) NOT NULL REFERENCES club.organizations(id),
          topic text NOT NULL,
          version integer NOT NULL CHECK(version=1),
          revision bigint NOT NULL CHECK(revision BETWEEN 1 AND 9007199254740991),
          enabled boolean NOT NULL,
          PRIMARY KEY(organization_id,topic),
          CHECK(organization_id IN ('lefteria_fc','lefteria_fc_academy')),
          CHECK(topic IN ('shoulder_check','free_turn','keeper_exit','passing_angle','return_run','third_player',
            'wide_outlet','switch_bridge','far_wing','first_cover','delay_break','regain_exit'))
        );
        CREATE TABLE hub.playerx_reading_events (
          organization_id varchar(32) NOT NULL,
          topic text NOT NULL,
          revision bigint NOT NULL CHECK(revision>0),
          version integer NOT NULL CHECK(version>0),
          enabled boolean NOT NULL,
          actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id),
          occurred_at timestamptz NOT NULL DEFAULT clock_timestamp(),
          PRIMARY KEY(organization_id,topic,revision),
          FOREIGN KEY(organization_id,topic) REFERENCES hub.playerx_reading_topics(organization_id,topic)
        );

        -- Store one resumable response per learner, topic and edition. There
        -- is no answer history, score, notification job or school-wide ranking.
        CREATE TABLE hub.playerx_reading_progress (
          member_id uuid NOT NULL REFERENCES hub.playerx_members(id),
          organization_id varchar(32) NOT NULL,
          topic text NOT NULL,
          version integer NOT NULL CHECK(version>0),
          attempts integer NOT NULL CHECK(attempts>0),
          last_choice text NOT NULL CHECK(last_choice IN ('a','b','c')),
          answered_at timestamptz NOT NULL CHECK(isfinite(answered_at)),
          PRIMARY KEY(member_id,topic,version),
          FOREIGN KEY(organization_id,topic) REFERENCES hub.playerx_reading_topics(organization_id,topic)
        );
        CREATE INDEX ix_playerx_reading_summary ON hub.playerx_reading_progress(organization_id,topic,version);
        ALTER TABLE hub.playerx_reading_topics ENABLE ROW LEVEL SECURITY;
        ALTER TABLE hub.playerx_reading_events ENABLE ROW LEVEL SECURITY;
        ALTER TABLE hub.playerx_reading_progress ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON hub.playerx_reading_topics,hub.playerx_reading_events,hub.playerx_reading_progress FROM PUBLIC;
        """;

    private const string Staff = """
        -- Both delivery and the editor's effective switch depend on the exact
        -- live approval. This invoker-only helper is private to the two facades.
        CREATE FUNCTION hub.approved_playerx_reading(_owner text,_topic text)
          RETURNS SETOF hub.playerx_reading_topics LANGUAGE sql VOLATILE SECURITY INVOKER
          SET search_path=pg_catalog,pg_temp AS $approved$
            SELECT c.* FROM hub.playerx_reading_topics c
            JOIN hub.playerx_reading_events e ON e.organization_id=c.organization_id AND e.topic=c.topic
              AND e.revision=c.revision AND e.version=c.version AND e.enabled AND e.occurred_at<=clock_timestamp()
            JOIN identity.admin_accounts a ON a.id=e.actor_id AND a.is_active AND NOT a.invite_pending
              AND a.role IN ('school_manager','super_admin') AND a.password_hash IS NOT NULL AND NOT a.otp2fa_enabled
            JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=c.organization_id
            WHERE c.organization_id=_owner AND c.enabled
              AND (_topic IS NULL OR c.topic=_topic) ORDER BY c.topic FOR SHARE OF c,a,g
        $approved$;
        REVOKE ALL ON FUNCTION hub.approved_playerx_reading(text,text) FROM PUBLIC;

        CREATE FUNCTION hub.read_admin_playerx_reading(_digest text,_owner text) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $board$
        BEGIN
          PERFORM hub.assert_playerx_editor(_digest,_owner);
          -- Keep the stored revision available to reapprove a withdrawn topic.
          -- Only live topics with five or more learners show participation.
          RETURN (
            SELECT coalesce(jsonb_agg(jsonb_build_object('topic',t.topic,'version',t.version,
              'revision',t.revision,'enabled',live.topic IS NOT NULL,'learners',p.learners,'attempts',p.attempts)),'[]'::jsonb)
            FROM hub.playerx_reading_topics t
            LEFT JOIN hub.approved_playerx_reading(_owner,NULL) live
              USING(organization_id,topic,revision,version)
            LEFT JOIN LATERAL (
              SELECT count(*) learners,sum(r.attempts) attempts FROM hub.playerx_reading_progress r
              JOIN hub.playerx_members m ON m.id=r.member_id AND m.organization_id=r.organization_id
              WHERE r.organization_id=_owner AND r.topic=live.topic AND r.version=live.version HAVING count(*)>=5
            ) p ON true WHERE t.organization_id=_owner);
        END $board$;
        REVOKE ALL ON FUNCTION hub.read_admin_playerx_reading(text,text) FROM PUBLIC;

        CREATE FUNCTION hub.configure_playerx_reading(_digest text,_owner text,_topic text,_version integer,
          _expected bigint,_enabled boolean) RETURNS jsonb
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $toggle$
        DECLARE actor uuid; rev bigint;
        BEGIN
          actor:=hub.assert_playerx_editor(_digest,_owner);
          IF _expected IS NULL OR _expected NOT BETWEEN 0 AND 9007199254740990 OR _enabled IS NULL OR
            _topic IS NULL OR _version IS DISTINCT FROM 1
            THEN RAISE EXCEPTION 'invalid_reading' USING ERRCODE='22023'; END IF;
          IF _expected=0 THEN
            INSERT INTO hub.playerx_reading_topics(organization_id,topic,revision,version,enabled)
              VALUES(_owner,_topic,1,_version,_enabled) ON CONFLICT DO NOTHING RETURNING revision INTO rev;
          ELSE
            UPDATE hub.playerx_reading_topics SET enabled=_enabled,revision=revision+1,version=_version
              WHERE organization_id=_owner AND topic=_topic AND revision=_expected RETURNING revision INTO rev;
          END IF;
          IF NOT FOUND THEN RAISE EXCEPTION 'stale_reading' USING ERRCODE='40001'; END IF;
          INSERT INTO hub.playerx_reading_events(organization_id,topic,revision,version,enabled,actor_id)
            VALUES(_owner,_topic,rev,_version,_enabled,actor);
          RETURN hub.read_admin_playerx_reading(_digest,_owner);
        EXCEPTION WHEN check_violation THEN RAISE EXCEPTION 'invalid_reading' USING ERRCODE='22023';
        END $toggle$;
        REVOKE ALL ON FUNCTION hub.configure_playerx_reading(text,text,text,integer,bigint,boolean) FROM PUBLIC;
        """;

    private const string Reader = """
        -- Private to the exercise function. A player or organization ID from
        -- the client is never an input. Lock member before session (pause order).
        CREATE FUNCTION hub.playerx_reader(_audience text,_token bytea,_adult_enabled boolean)
          RETURNS hub.playerx_members LANGUAGE plpgsql VOLATILE SECURITY INVOKER
          SET search_path=pg_catalog,pg_temp AS $reader$
        DECLARE member hub.playerx_members%ROWTYPE; auth record; subject text;
        BEGIN
          SELECT m.* INTO STRICT member FROM identity.playerx_sessions s
            JOIN hub.playerx_members m ON m.id=s.school_member AND NOT m.paused
            WHERE s.audience=_audience AND s.token_digest=_token AND s.expires_at>clock_timestamp() FOR SHARE OF m;
          SELECT * INTO STRICT auth FROM identity.resolve_playerx_session(_audience,_token);
          IF member.organization_id='lefteria_fc_academy' THEN
            -- Preserve the reviewed Academy delivery gate, age policy, group
            -- authority and the independent release of the adult pathway.
            PERFORM 1 FROM hub.training_delivery_release r
              JOIN identity.admin_accounts a ON a.id=r.approved_by
              JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=member.organization_id
              WHERE r.singleton AND r.enabled AND r.approved_at<=clock_timestamp()
                AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending FOR SHARE OF r,a,g;
            IF NOT FOUND THEN RAISE EXCEPTION 'reading_disabled' USING ERRCODE='42501'; END IF;
            IF auth.actor_role='fan' AND member.kind='fan_player' THEN
              -- Includes settled player-track authority, refund review and
              -- current age/guardian evidence even on previously saved lessons.
              SELECT c.fan_identity_id::text INTO STRICT subject
                FROM hub.resolve_training_fan_classification(auth.sid,1,auth.actor_id,auth.phone,
                  auth.actor_role,auth.expiry,member.organization_id) c;
            ELSIF auth.actor_role='player' AND member.kind='academy_player' THEN
              PERFORM hub.training_academy_youth_cutoff_enabled();
              IF hub.training_academy_youth_cutoff_adult(auth.sid,1,auth.actor_id,auth.phone,auth.actor_role,auth.expiry) THEN
                IF _adult_enabled IS DISTINCT FROM true THEN RAISE EXCEPTION 'reading_denied' USING ERRCODE='42501'; END IF;
                PERFORM hub.mobile_training_academy_adult_pathway(auth.sid,1,auth.actor_id,auth.phone,auth.actor_role,auth.expiry);
                SELECT c.academy_player_id INTO STRICT subject
                  FROM hub.resolve_training_session_candidate(auth.sid,1,auth.actor_id,auth.phone,
                    auth.actor_role,auth.expiry,member.organization_id) c;
              ELSE
                SELECT c.player_id INTO STRICT subject FROM hub.resolve_training_academy_classification(
                  auth.sid,1,auth.actor_id,auth.phone,auth.actor_role,auth.expiry,member.organization_id) c;
              END IF;
            END IF;
          ELSIF member.organization_id='lefteria_fc' AND member.kind='first_team_player' AND auth.actor_role='player' THEN
            -- No Academy enrollment or age is inferred for First Team. Use
            -- the same verified own-player scope as the First Team quizzes.
            PERFORM hub.assert_current_quiz_player(auth.actor_id,auth.phone,auth.actor_role,auth.expiry,member.organization_id);
            SELECT record_id INTO STRICT subject FROM identity.mobile_record_links
              WHERE identity_id=auth.actor_id AND collection='players' AND kind='player_own'
                AND role='player' AND normalized_phone=auth.phone;
          END IF;
          IF member.subject_key IS DISTINCT FROM hub.playerx_subject(member.organization_id,member.kind,subject)
              OR auth.expiry<=clock_timestamp()
            THEN RAISE EXCEPTION 'reading_denied' USING ERRCODE='42501'; END IF;
          RETURN member;
        EXCEPTION WHEN no_data_found OR too_many_rows OR object_not_in_prerequisite_state THEN
          RAISE EXCEPTION 'reading_denied' USING ERRCODE='42501';
        END $reader$;
        REVOKE ALL ON FUNCTION hub.playerx_reader(text,bytea,boolean) FROM PUBLIC;
        """;

    private const string Practice = """
        CREATE FUNCTION hub.playerx_reading(_audience text,_token bytea,_adult_enabled boolean,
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
        """;

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE hub.playerx_reading_topics,hub.playerx_reading_events,hub.playerx_reading_progress IN ACCESS EXCLUSIVE MODE;
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM hub.playerx_reading_events) OR EXISTS(SELECT 1 FROM hub.playerx_reading_topics)
            OR EXISTS(SELECT 1 FROM hub.playerx_reading_progress)
            THEN RAISE EXCEPTION 'playerx_reading_history_requires_forward_recovery'; END IF;
        END $protect$;
        DROP FUNCTION hub.playerx_reading(text,bytea,boolean,text,integer,bigint,integer,text);
        DROP FUNCTION hub.playerx_reader(text,bytea,boolean);
        DROP FUNCTION hub.configure_playerx_reading(text,text,text,integer,bigint,boolean);
        DROP FUNCTION hub.read_admin_playerx_reading(text,text);
        DROP FUNCTION hub.approved_playerx_reading(text,text);
        DROP TABLE hub.playerx_reading_progress,hub.playerx_reading_events,hub.playerx_reading_topics;
        """);
}
