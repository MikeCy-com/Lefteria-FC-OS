using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Separate school identity, independent of a device token and of club permissions.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228180000_PlayerXLearners")]
public sealed class PlayerXLearners : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Members);
        migrationBuilder.Sql(Reports);
        migrationBuilder.Sql(Controls);
    }

    private const string Members = """
        CREATE TABLE hub.playerx_members (
          id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
          school_code text COLLATE "C" GENERATED ALWAYS AS
            ('PX-' || upper(left(replace(id::text,'-',''),12))) STORED UNIQUE,
          organization_id varchar(32) NOT NULL REFERENCES club.organizations(id),
          kind text NOT NULL,
          subject_key bytea UNIQUE NOT NULL CHECK(octet_length(subject_key)=32),
          training_id uuid UNIQUE REFERENCES hub.training_learners(id) ON DELETE SET NULL,
          joined_at timestamptz NOT NULL DEFAULT clock_timestamp(),
          paused boolean NOT NULL DEFAULT false,
          revision bigint NOT NULL DEFAULT 0 CHECK(revision>=0),
          CHECK((organization_id='lefteria_fc_academy' AND kind IN ('academy_player','fan_player'))
             OR (organization_id='lefteria_fc' AND kind='first_team_player' AND training_id IS NULL))
        );
        CREATE INDEX ix_playerx_directory ON hub.playerx_members(organization_id,joined_at DESC,id);
        CREATE TABLE hub.playerx_access_events (
          member_id uuid NOT NULL REFERENCES hub.playerx_members(id),
          revision bigint NOT NULL CHECK(revision>0),
          actor_id uuid NOT NULL,
          action text NOT NULL,
          reason text NOT NULL,
          occurred_at timestamptz NOT NULL DEFAULT clock_timestamp(),
          PRIMARY KEY(member_id,revision),
          CHECK((action='pause' AND reason IN ('school_review','learner_request','safeguarding'))
             OR (action='resume' AND reason='resolved'))
        );
        ALTER TABLE hub.playerx_members ENABLE ROW LEVEL SECURITY;
        ALTER TABLE hub.playerx_access_events ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON hub.playerx_members,hub.playerx_access_events FROM PUBLIC;

        -- The directory is seeded only by an actual enrollment or verified
        -- school sign-in. Never enumerate roster, phone or subscription records.
        CREATE FUNCTION hub.playerx_subject(_owner text,_kind text,_record text)
          RETURNS bytea LANGUAGE sql IMMUTABLE STRICT SET search_path=pg_catalog,pg_temp AS $key$
          SELECT sha256(convert_to(_owner || '|' || _kind || '|' || _record,'UTF8'))
        $key$;
        REVOKE ALL ON FUNCTION hub.playerx_subject(text,text,text) FROM PUBLIC;
        INSERT INTO hub.playerx_members(organization_id,kind,subject_key,training_id,joined_at)
          SELECT l.organization_id,l.kind,
            hub.playerx_subject(l.organization_id,l.kind,coalesce(l.academy_player_id,l.fan_identity_id::text)),
            l.id,e.started_at
          FROM hub.training_enrollments e JOIN hub.training_learners l ON e.learner_id=l.id;

        CREATE FUNCTION hub.playerx_enrolled() RETURNS trigger LANGUAGE plpgsql
          SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $member$
        BEGIN
          INSERT INTO hub.playerx_members(organization_id,kind,subject_key,training_id,joined_at)
            SELECT l.organization_id,l.kind,
              hub.playerx_subject(l.organization_id,l.kind,coalesce(l.academy_player_id,l.fan_identity_id::text)),
              l.id,NEW.started_at
            FROM hub.training_learners l WHERE l.id=NEW.learner_id
          ON CONFLICT(subject_key) DO UPDATE SET training_id=EXCLUDED.training_id;
          RETURN NEW;
        END $member$;
        REVOKE ALL ON FUNCTION hub.playerx_enrolled() FROM PUBLIC;
        CREATE TRIGGER playerx_enrolled AFTER INSERT ON hub.training_enrollments
          FOR EACH ROW EXECUTE FUNCTION hub.playerx_enrolled();

        ALTER TABLE identity.playerx_sessions ADD COLUMN school_member uuid REFERENCES hub.playerx_members(id);
        ALTER TABLE identity.playerx_handoffs ADD COLUMN school_subject bytea;
        CREATE INDEX ix_playerx_member_sessions ON identity.playerx_sessions(school_member);
        CREATE INDEX ix_playerx_member_handoffs ON identity.playerx_handoffs(school_subject);
        -- The existing definer functions have already verified the live OTP
        -- session and binding. A pending approval must not create membership.
        CREATE FUNCTION hub.playerx_bind_login() RETURNS trigger LANGUAGE plpgsql
          SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $bind$
        DECLARE owner_id text; learner_kind text; source_key text; fingerprint bytea;
          member uuid; held boolean; phone text;
        BEGIN
          SELECT normalized_phone INTO phone FROM identity.mobile_identities WHERE id=NEW.actor AND is_active;
          IF phone IS NULL THEN RAISE EXCEPTION 'playerx_denied' USING ERRCODE='42501'; END IF;
          IF NEW.source_sid IS NULL THEN
            IF NOT EXISTS(SELECT 1 FROM identity.mobile_identities WHERE id=NEW.actor AND role='fan')
              THEN RAISE EXCEPTION 'playerx_denied' USING ERRCODE='42501'; END IF;
            owner_id:='lefteria_fc_academy'; learner_kind:='fan_player'; source_key:=NEW.actor::text;
          ELSE
            IF identity.playerx_own_player(NEW.actor,phone) IS DISTINCT FROM NEW.binding
              THEN RAISE EXCEPTION 'playerx_denied' USING ERRCODE='42501'; END IF;
            SELECT p.organization_id,p.id INTO STRICT owner_id,source_key
            FROM identity.mobile_record_links x JOIN club.players p ON p.id=x.record_id
              WHERE x.identity_id=NEW.actor AND x.collection='players' AND x.kind='player_own'
                AND x.normalized_phone=phone AND x.role='player';
            learner_kind:=CASE WHEN owner_id='lefteria_fc' THEN 'first_team_player' ELSE 'academy_player' END;
          END IF;
          fingerprint:=hub.playerx_subject(owner_id,learner_kind,source_key);
          IF TG_TABLE_NAME='playerx_sessions' THEN
            INSERT INTO hub.playerx_members(organization_id,kind,subject_key)
              VALUES(owner_id,learner_kind,fingerprint) ON CONFLICT(subject_key) DO NOTHING;
          END IF;
          SELECT id,paused INTO member,held FROM hub.playerx_members WHERE subject_key=fingerprint FOR SHARE;
          IF held THEN RAISE EXCEPTION 'playerx_denied' USING ERRCODE='42501'; END IF;
          IF TG_TABLE_NAME='playerx_sessions' THEN
            IF member IS NULL THEN RAISE EXCEPTION 'playerx_denied' USING ERRCODE='42501'; END IF;
            NEW.school_member:=member;
          ELSE NEW.school_subject:=fingerprint; END IF;
          RETURN NEW;
        EXCEPTION WHEN no_data_found OR too_many_rows THEN
          RAISE EXCEPTION 'playerx_denied' USING ERRCODE='42501';
        END $bind$;
        REVOKE ALL ON FUNCTION hub.playerx_bind_login() FROM PUBLIC;
        CREATE TRIGGER playerx_login BEFORE INSERT OR UPDATE OF school_member ON identity.playerx_sessions
          FOR EACH ROW EXECUTE FUNCTION hub.playerx_bind_login();
        CREATE TRIGGER playerx_approval BEFORE INSERT OR UPDATE OF school_subject ON identity.playerx_handoffs
          FOR EACH ROW EXECUTE FUNCTION hub.playerx_bind_login();

        -- Backfill active, validated tickets only. Stale child credentials are
        -- closed without modifying any original club login or learner history.
        DO $backfill$
        DECLARE ticket record;
        BEGIN
          FOR ticket IN SELECT token_digest,audience FROM identity.playerx_sessions LOOP
            BEGIN
              PERFORM identity.resolve_playerx_session(ticket.audience,ticket.token_digest);
              UPDATE identity.playerx_sessions SET school_member=NULL WHERE token_digest=ticket.token_digest;
            EXCEPTION WHEN insufficient_privilege THEN
              DELETE FROM identity.playerx_sessions WHERE token_digest=ticket.token_digest;
            END;
          END LOOP;
          FOR ticket IN SELECT code_digest FROM identity.playerx_handoffs LOOP
            BEGIN
              UPDATE identity.playerx_handoffs SET school_subject=NULL WHERE code_digest=ticket.code_digest;
            EXCEPTION WHEN insufficient_privilege THEN
              DELETE FROM identity.playerx_handoffs WHERE code_digest=ticket.code_digest;
            END;
          END LOOP;
        END $backfill$;
        ALTER TABLE identity.playerx_sessions ALTER COLUMN school_member SET NOT NULL;
        ALTER TABLE identity.playerx_handoffs ALTER COLUMN school_subject SET NOT NULL;
        CREATE FUNCTION identity.playerx_school_code(_audience text,_token bytea)
          RETURNS text LANGUAGE sql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $code$
          SELECT m.school_code FROM identity.playerx_sessions s JOIN hub.playerx_members m ON m.id=s.school_member
            WHERE s.audience=_audience AND s.token_digest=_token AND s.expires_at>clock_timestamp() AND NOT m.paused
        $code$;
        REVOKE ALL ON FUNCTION identity.playerx_school_code(text,bytea) FROM PUBLIC;
        """;

    private const string Reports = """
        -- One row per assigned unit, even for multi-lesson packs. Assessment
        -- evidence occurs once per assignment, never once per pack item.
        CREATE FUNCTION hub.playerx_units(_training uuid)
          RETURNS TABLE(unit_number integer,title text,lesson_count integer,completed_lessons bigint,
            assessed boolean,released_at timestamptz)
          LANGUAGE sql STABLE STRICT SET search_path=pg_catalog,pg_temp AS $units$
          SELECT u.unit_number,coalesce(c.title::text,v.objective),
            greatest(coalesce(s.item_count,0),1),
            CASE WHEN s.item_count>0 THEN (SELECT count(*) FROM hub.training_pack_item_completions pc
                      WHERE pc.assignment_id=u.id AND pc.unit_version_id=v.id)
                 WHEN EXISTS(SELECT 1 FROM hub.training_unit_lesson_completions t WHERE t.assignment_id=u.id)
                   THEN 1::bigint ELSE 0::bigint END,
            EXISTS(SELECT 1 FROM hub.training_unit_assessments a WHERE a.assignment_id=u.id),u.released_at
          FROM hub.training_learner_units u JOIN hub.training_unit_versions v ON v.id=u.unit_version_id
          LEFT JOIN hub.training_unit_delivery_shapes s ON s.unit_version_id=v.id
          LEFT JOIN hub.content c ON c.id=v.lesson_content_id AND c.organization_id='lefteria_fc_academy'
            AND c.audience_player AND c.status='published'
          WHERE u.learner_id=_training
        $units$;
        REVOKE ALL ON FUNCTION hub.playerx_units(uuid) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION hub.read_playerx_progress(_digest text,_owner text)
          RETURNS TABLE(learners bigint,assigned_units bigint,completed_lessons bigint,assessments bigint)
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $progress$
        BEGIN
          IF _owner IS DISTINCT FROM 'lefteria_fc_academy'
            THEN RAISE EXCEPTION 'playerx_progress_denied' USING ERRCODE='42501'; END IF;
          PERFORM hub.assert_playerx_editor(_digest,_owner);
          RETURN QUERY
            WITH enrolled AS (
              SELECT e.learner_id FROM hub.training_enrollments e JOIN hub.training_learners l ON l.id=e.learner_id
                WHERE l.organization_id=_owner
            ), assignments AS (
              SELECT u.completed_lessons,u.assessed FROM enrolled e CROSS JOIN LATERAL hub.playerx_units(e.learner_id) u
            )
            SELECT (SELECT count(*) FROM enrolled),count(*),coalesce(sum(x.completed_lessons),0)::bigint,
                   count(*) FILTER(WHERE x.assessed) FROM assignments x;
        END $progress$;

        CREATE FUNCTION hub.playerx_learner_row(_member uuid) RETURNS jsonb
          LANGUAGE sql STABLE STRICT SET search_path=pg_catalog,pg_temp AS $row$
          SELECT jsonb_build_object('organization_id',m.organization_id,'learner_id',m.id,'display_name',m.school_code,
            'kind',m.kind,'age_band',e.age_band,'position',e.position,'started_at',e.started_at,'joined_at',m.joined_at,
            'assigned_units',u.assigned,'completed_lessons',u.completed,'assessments',u.assessed,
            'access',CASE WHEN m.paused THEN 'paused' ELSE 'active' END,'revision',m.revision)
          FROM hub.playerx_members m LEFT JOIN hub.training_enrollments e ON e.learner_id=m.training_id
          CROSS JOIN LATERAL (
            SELECT count(*) assigned,coalesce(sum(t.completed_lessons),0) completed,count(*) FILTER(WHERE t.assessed) assessed
            FROM hub.playerx_units(m.training_id) t
          ) u WHERE m.id=_member
        $row$;
        REVOKE ALL ON FUNCTION hub.playerx_learner_row(uuid) FROM PUBLIC;
        CREATE FUNCTION hub.search_playerx_learners(_digest text,_owner text,_status text,_kind text,_q text,_offset integer,_limit integer)
          RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $search$
        BEGIN
          PERFORM hub.assert_playerx_editor(_digest,_owner);
          IF _status IS NULL OR _status NOT IN ('all','active','paused') OR _kind IS NULL OR
            _kind NOT IN ('all','academy_player','fan_player','first_team_player') OR _q IS NULL OR
            _q !~ '^[A-Za-z0-9-]{0,15}$' OR _offset IS NULL OR _offset NOT BETWEEN 0 AND 1000000 OR
            _limit IS NULL OR _limit NOT BETWEEN 1 AND 50
            THEN RAISE EXCEPTION 'playerx_search_invalid' USING ERRCODE='22023'; END IF;
          RETURN (
            WITH filtered AS (
              SELECT m.id,m.joined_at,m.paused FROM hub.playerx_members m WHERE m.organization_id=_owner
                AND (_kind='all' OR m.kind=_kind)
                AND strpos(replace(m.school_code,'-',''),upper(replace(_q,'-','')))>0
            ), page AS (
              SELECT * FROM filtered WHERE _status='all' OR paused=(_status='paused')
              ORDER BY joined_at DESC,id OFFSET _offset LIMIT _limit
            )
            SELECT jsonb_build_object('organization_id',_owner,'total',count(*),
              'active',count(*) FILTER(WHERE NOT paused),'paused',count(*) FILTER(WHERE paused),
              'items',coalesce((SELECT jsonb_agg(hub.playerx_learner_row(id) ORDER BY joined_at DESC,id) FROM page),'[]'::jsonb))
              FROM filtered
          );
        END $search$;
        REVOKE ALL ON FUNCTION hub.search_playerx_learners(text,text,text,text,text,integer,integer) FROM PUBLIC;
        """;

    private const string Controls = """
        CREATE FUNCTION hub.read_playerx_learner(_digest text,_owner text,_member uuid)
          RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
        DECLARE training uuid;
        BEGIN
          PERFORM hub.assert_playerx_editor(_digest,_owner);
          SELECT training_id INTO training FROM hub.playerx_members WHERE id=_member AND organization_id=_owner FOR SHARE;
          IF NOT FOUND THEN RAISE EXCEPTION 'playerx_member_missing' USING ERRCODE='P0002'; END IF;
          RETURN jsonb_build_object('organization_id',_owner,'learner',hub.playerx_learner_row(_member),
            'units',coalesce((SELECT jsonb_agg(to_jsonb(t) ORDER BY unit_number DESC) FROM hub.playerx_units(training) t),'[]'::jsonb),
            'history',coalesce((SELECT jsonb_agg(to_jsonb(h) ORDER BY revision DESC) FROM (
              SELECT action,reason,revision,occurred_at FROM hub.playerx_access_events
              WHERE member_id=_member ORDER BY revision DESC LIMIT 50) h),'[]'::jsonb));
        END $read$;
        REVOKE ALL ON FUNCTION hub.read_playerx_learner(text,text,uuid) FROM PUBLIC;

        CREATE FUNCTION hub.change_playerx_access(_digest text,_owner text,_member uuid,_action text,_reason text,_expected bigint)
          RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $access$
        DECLARE staff uuid; current_member hub.playerx_members%ROWTYPE;
        BEGIN
          staff:=hub.assert_playerx_editor(_digest,_owner);
          IF _action IS NULL OR _reason IS NULL OR _expected IS NULL OR _expected<0 OR NOT (
            (_action='pause' AND _reason IN ('school_review','learner_request','safeguarding')) OR
            (_action='resume' AND _reason='resolved'))
            THEN RAISE EXCEPTION 'playerx_access_invalid' USING ERRCODE='22023'; END IF;
          SELECT * INTO current_member FROM hub.playerx_members WHERE id=_member AND organization_id=_owner FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'playerx_member_missing' USING ERRCODE='P0002'; END IF;
          IF current_member.revision<>_expected OR current_member.paused=(_action='pause')
            THEN RAISE EXCEPTION 'playerx_access_changed' USING ERRCODE='40001'; END IF;
          UPDATE hub.playerx_members SET paused=(_action='pause'),revision=revision+1 WHERE id=_member;
          INSERT INTO hub.playerx_access_events(member_id,revision,actor_id,action,reason)
            VALUES(_member,_expected+1,staff,_action,_reason);
          IF _action='pause' THEN
            -- Do not touch the OS OTP session, related identities, fees or
            -- subscription. Resume requires a fresh school sign-in.
            DELETE FROM identity.playerx_sessions WHERE school_member=_member;
            DELETE FROM identity.playerx_handoffs WHERE school_subject=current_member.subject_key;
          END IF;
          RETURN hub.read_playerx_learner(_digest,_owner,_member);
        END $access$;
        REVOKE ALL ON FUNCTION hub.change_playerx_access(text,text,uuid,text,text,bigint) FROM PUBLIC;
        """;

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $protect$ BEGIN
          IF EXISTS(SELECT 1 FROM hub.playerx_access_events) OR EXISTS(SELECT 1 FROM hub.playerx_members)
            THEN RAISE EXCEPTION 'playerx_membership_requires_forward_recovery'; END IF;
        END $protect$;
        DROP FUNCTION hub.change_playerx_access(text,text,uuid,text,text,bigint);
        DROP FUNCTION hub.read_playerx_learner(text,text,uuid);
        DROP FUNCTION hub.search_playerx_learners(text,text,text,text,text,integer,integer);
        DROP FUNCTION hub.playerx_learner_row(uuid);
        CREATE OR REPLACE FUNCTION hub.read_playerx_progress(_digest text,_owner text)
          RETURNS TABLE(learners bigint,assigned_units bigint,completed_lessons bigint,assessments bigint)
          LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $progress$
        BEGIN
          IF _owner IS DISTINCT FROM 'lefteria_fc_academy'
            THEN RAISE EXCEPTION 'playerx_progress_denied' USING ERRCODE='42501'; END IF;
          PERFORM hub.assert_playerx_editor(_digest,_owner);
          -- Only cumulative counters. No learner selectors, names, dates, scores
          -- or choices, even for an administrator with two organization grants.
          RETURN QUERY
            SELECT count(DISTINCT e.learner_id),count(u.id),count(c.assignment_id),count(a.assignment_id)
            FROM hub.training_learners l
            JOIN hub.training_enrollments e ON e.learner_id=l.id
            LEFT JOIN hub.training_learner_units u ON u.learner_id=e.learner_id
            LEFT JOIN hub.training_unit_lesson_completions c ON c.assignment_id=u.id
            LEFT JOIN hub.training_unit_assessments a ON a.assignment_id=u.id
            WHERE l.organization_id=_owner;
        END $progress$;
        DROP FUNCTION hub.playerx_units(uuid);
        DROP FUNCTION identity.playerx_school_code(text,bytea);
        DROP TRIGGER playerx_approval ON identity.playerx_handoffs;
        DROP TRIGGER playerx_login ON identity.playerx_sessions;
        DROP FUNCTION hub.playerx_bind_login();
        ALTER TABLE identity.playerx_handoffs DROP COLUMN school_subject;
        ALTER TABLE identity.playerx_sessions DROP COLUMN school_member;
        DROP TRIGGER playerx_enrolled ON hub.training_enrollments;
        DROP FUNCTION hub.playerx_enrolled();
        DROP FUNCTION hub.playerx_subject(text,text,text);
        DROP TABLE hub.playerx_access_events,hub.playerx_members;
        """);
}
