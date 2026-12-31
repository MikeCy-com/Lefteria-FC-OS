using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261231110000_PlayerXWeeklyStudio")]
public sealed class PlayerXWeeklyStudio : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE SEQUENCE hub.playerx_studio_revision AS integer;
        CREATE TABLE hub.playerx_studio (
         id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
         version integer UNIQUE NOT NULL DEFAULT nextval('hub.playerx_studio_revision'),
         organization_id varchar(32) NOT NULL REFERENCES club.organizations(id),
         week_start date NOT NULL CHECK(isfinite(week_start) AND extract(isodow FROM week_start)=1),
         position text NOT NULL CHECK(position IN ('goalkeeper','defender','fullback','midfielder','winger','striker')),
         author uuid NOT NULL REFERENCES identity.admin_accounts(id),
         contributors uuid[] NOT NULL,
         created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
         origin text NOT NULL CHECK(origin IN ('manual','ai')),
         status text NOT NULL CHECK(status IN ('queued','working','failed','draft','submitted','approved','published','withdrawn')),
         brief jsonb, agent_revision bigint, lease uuid, until_at timestamptz, attempts integer NOT NULL DEFAULT 0,
         error text, model text,
         material jsonb CHECK(jsonb_typeof(material)='object' AND octet_length(material::text)<=131072),
         lesson_id uuid, quiz_id uuid REFERENCES hub.player_quizzes(id),
         reviewer uuid REFERENCES identity.admin_accounts(id), publisher uuid REFERENCES identity.admin_accounts(id),
         CHECK(status NOT IN ('draft','submitted','approved','published') OR material IS NOT NULL),
         CHECK((lesson_id IS NULL)=(quiz_id IS NULL)),
         CHECK(origin<>'ai' OR (brief IS NOT NULL AND agent_revision IS NOT NULL)),
         CHECK(reviewer IS NULL OR NOT reviewer=ANY(contributors)),
         CHECK(status NOT IN ('approved','published') OR reviewer IS NOT NULL),
         CHECK(status<>'published' OR publisher IS NOT NULL)
        );
        CREATE UNIQUE INDEX ux_playerx_studio_slot ON hub.playerx_studio(organization_id,week_start,position) WHERE status<>'withdrawn';
        CREATE INDEX ix_playerx_studio_work ON hub.playerx_studio(id) WHERE status IN ('queued','working');
        CREATE TABLE hub.playerx_studio_events (
         version int PRIMARY KEY, studio_id bigint NOT NULL REFERENCES hub.playerx_studio(id),
         action text NOT NULL, actor uuid REFERENCES identity.admin_accounts(id),
         occurred_at timestamptz NOT NULL DEFAULT clock_timestamp(), content jsonb
        );
        CREATE INDEX ix_playerx_studio_quota ON hub.playerx_studio_events(occurred_at) WHERE action IN ('queue','retry');
        CREATE TABLE hub.playerx_studio_codes (
         member_id uuid PRIMARY KEY REFERENCES hub.playerx_members(id) ON DELETE CASCADE,
         code_hash bytea NOT NULL UNIQUE CHECK(octet_length(code_hash)=32),
         session_hash bytea NOT NULL, version integer NOT NULL, expires_at timestamptz NOT NULL
        );
        CREATE INDEX ix_playerx_studio_expiry ON hub.playerx_studio_codes(expires_at);
        ALTER TABLE hub.playerx_studio ENABLE ROW LEVEL SECURITY;
        ALTER TABLE hub.playerx_studio_events ENABLE ROW LEVEL SECURITY;
        ALTER TABLE hub.playerx_studio_codes ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON hub.playerx_studio,hub.playerx_studio_events,hub.playerx_studio_codes FROM PUBLIC;
        REVOKE ALL ON SEQUENCE hub.playerx_studio_revision,hub.playerx_studio_id_seq FROM PUBLIC;

        -- Bind an engine seat to an existing school position, without collapsing school assignments.
        CREATE FUNCTION hub.playerx_studio_valid(_position text,_m jsonb) RETURNS boolean
        LANGUAGE plpgsql IMMUTABLE STRICT SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $valid$
        DECLARE n integer; seat integer; len integer; wid integer; backs integer; mids integer; x integer; y integer; i integer;
        BEGIN
         n:=(_m->>'size')::integer; seat:=(_m->>'controlled')::integer;
         SELECT l,w,d,m INTO STRICT len,wid,backs,mids FROM (VALUES
           (5,40,20,1,2),(7,45,40,2,3),(9,60,40,3,3),(11,105,65,4,3)) dims(s,l,w,d,m) WHERE s=n;
         IF jsonb_array_length(_m->'players') IS DISTINCT FROM 2*n OR
           length(btrim(_m->>'title')) NOT BETWEEN 5 AND 96 OR length(btrim(_m->>'objective')) NOT BETWEEN 5 AND 240 OR
           coalesce(_m->>'title','')='' OR coalesce(_m->>'objective','')='' OR
           concat(_m->>'title',_m->>'objective') ~ '[<>[:cntrl:]]' OR
           coalesce((_m->>'owner')::int,-1) NOT BETWEEN 0 AND 2*n-1 OR seat IS NULL OR
           NOT (CASE WHEN _position='goalkeeper' THEN seat=0
             WHEN _position IN ('defender','fullback') THEN seat BETWEEN 1 AND backs
             WHEN _position='midfielder' THEN seat BETWEEN backs+1 AND backs+mids
             ELSE seat BETWEEN backs+mids+1 AND n-1 END)
         THEN RETURN false; END IF;
         FOR i IN 0..2*n-1 LOOP
           x:=(_m->'players'->i->>'x')::integer;y:=(_m->'players'->i->>'y')::integer;
           IF x IS NULL OR y IS NULL OR x NOT BETWEEN 4 AND 96 OR y NOT BETWEEN 4 AND 96 OR
              (i=0 AND x<>4) OR (i=n AND x<>96) OR (i%n=0 AND y NOT BETWEEN 45 AND 55) OR
              EXISTS(SELECT FROM jsonb_array_elements(_m->'players') WITH ORDINALITY AS a(p,j)
                WHERE j<=i AND ((x-(p->>'x')::int)*len)^2+((y-(p->>'y')::int)*wid)^2<10000)
           THEN RETURN false; END IF;
         END LOOP;
         RETURN true;
        EXCEPTION WHEN data_exception OR no_data_found THEN RETURN false;
        END $valid$;
        REVOKE ALL ON FUNCTION hub.playerx_studio_valid(text,jsonb) FROM PUBLIC;

        -- Changing only a caption, swapping equivalent opponents or reordering a quiz is not fresh material.
        CREATE FUNCTION hub.playerx_studio_signature(_m jsonb) RETURNS jsonb
        LANGUAGE sql IMMUTABLE STRICT SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $sign$
         SELECT jsonb_agg(d ORDER BY d) FROM (SELECT jsonb_build_array(
            i<=(_m->>'size')::int,i-1=(_m->>'controlled')::int,i-1=(_m->>'owner')::int,p->'x',p->'y') d
            FROM jsonb_array_elements(_m->'players') WITH ORDINALITY a(p,i)) z
        $sign$;
        REVOKE ALL ON FUNCTION hub.playerx_studio_signature(jsonb) FROM PUBLIC;
        CREATE FUNCTION hub.playerx_studio_questions(_m jsonb) RETURNS text[]
        LANGUAGE sql IMMUTABLE STRICT SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $qs$
         SELECT array_agg(DISTINCT hub.playerx_normalize(q->>'prompt') ORDER BY hub.playerx_normalize(q->>'prompt'))
         FROM jsonb_array_elements(_m#>'{pack,questions}') q
        $qs$;
        REVOKE ALL ON FUNCTION hub.playerx_studio_questions(jsonb) FROM PUBLIC;
        CREATE FUNCTION hub.playerx_studio_fresh(_row hub.playerx_studio) RETURNS boolean
        LANGUAGE sql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $fresh$
         SELECT NOT EXISTS(SELECT FROM hub.playerx_studio n
           WHERE n.organization_id=_row.organization_id AND n.position=_row.position
           AND n.week_start IN (_row.week_start-7,_row.week_start+7) AND n.status IN ('submitted','approved','published')
           AND (hub.playerx_studio_signature(n.material)=hub.playerx_studio_signature(_row.material)
             OR hub.playerx_normalize(n.material#>>'{pack,lesson}')=hub.playerx_normalize(_row.material#>>'{pack,lesson}')
             OR hub.playerx_studio_questions(n.material)=hub.playerx_studio_questions(_row.material)))
        $fresh$;
        REVOKE ALL ON FUNCTION hub.playerx_studio_fresh(hub.playerx_studio) FROM PUBLIC;

        CREATE FUNCTION hub.admin_playerx_studio(_digest text,_owner text,_request jsonb) RETURNS jsonb
        LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $admin$
        DECLARE
         actor uuid; op text:=_request->>'action'; first_day date:=(_request->>'week_start')::date;
         current_monday date; role_key text:=_request->>'position'; rev integer:=(_request->>'version')::integer;
         m jsonb:=_request->'material'; batch jsonb:=_request->'batch'; p jsonb; entry hub.playerx_studio%ROWTYPE;
         agent hub.playerx_agents%ROWTYPE; added integer:=0; remaining integer; r text; w integer; wid integer;
         new_lesson uuid; new_revision uuid; new_quiz uuid; reply jsonb; preview jsonb;
        BEGIN
         actor:=hub.assert_playerx_editor(_digest,_owner);
         IF current_setting('transaction_isolation')<>'read committed' OR op IS NULL OR
            op NOT IN ('read','save','submit','approve','publish','withdraw','queue','retry') THEN
            RAISE EXCEPTION 'invalid_studio' USING ERRCODE='22023'; END IF;
         IF op<>'read' THEN PERFORM pg_advisory_xact_lock(hashtextextended('px-studio:'||_owner,0)); END IF;
         current_monday:=hub.playerx_school_monday();
         IF op='read' THEN first_day:=coalesce(first_day,current_monday); END IF;
         IF first_day IS NULL OR NOT isfinite(first_day) OR extract(isodow FROM first_day)<>1 OR
            first_day NOT BETWEEN current_monday-364 AND current_monday+728 OR
            (op<>'read' AND (first_day<current_monday OR role_key IS NULL OR
              role_key NOT IN ('goalkeeper','defender','fullback','midfielder','winger','striker') AND NOT (role_key='all' AND op='queue')))
         THEN RAISE EXCEPTION 'invalid_slot' USING ERRCODE='22023'; END IF;
         SELECT * INTO agent FROM hub.playerx_agents ag WHERE organization_id=_owner AND ag.agent='learning' AND enabled FOR SHARE;
         SELECT greatest(0,32-count(*)) INTO remaining FROM hub.playerx_studio_events e
           JOIN hub.playerx_studio t ON e.studio_id=t.id WHERE t.organization_id=_owner AND e.action IN ('queue','retry')
           AND e.occurred_at>clock_timestamp()-interval '7 days';
         IF op='queue' THEN
           IF agent.revision IS NULL THEN RAISE EXCEPTION 'agent_disabled' USING ERRCODE='PX005'; END IF;
           wid:=(batch->>'weeks')::integer;
           IF wid IS NULL OR wid NOT IN (1,2,4) OR first_day+(wid-1)*7>current_monday+728
              OR coalesce((batch->>'unit')::integer,0) NOT BETWEEN 1 AND 521-wid
              OR coalesce((batch->>'size')::integer,0) NOT IN (5,7,9,11)
              OR coalesce(batch->>'topic','') NOT IN ('passing','defending','attacking','positioning','transition','movement','teamwork','decision_making','goalkeeping')
           THEN RAISE EXCEPTION 'invalid_batch' USING ERRCODE='22023'; END IF;
           FOR w IN 0..wid-1 LOOP
            FOREACH r IN ARRAY ARRAY['goalkeeper','defender','fullback','midfielder','winger','striker'] LOOP
             CONTINUE WHEN role_key NOT IN ('all',r);
             IF EXISTS(SELECT FROM hub.playerx_studio WHERE organization_id=_owner AND position=r AND week_start=first_day+w*7)
               THEN CONTINUE; END IF;
             IF remaining<=0 THEN RAISE EXCEPTION 'quota' USING ERRCODE='PX006'; END IF;
             INSERT INTO hub.playerx_studio(organization_id,week_start,position,author,contributors,origin,status,agent_revision,brief)
               VALUES(_owner,first_day+7*w,r,actor,ARRAY[actor],'ai','queued',agent.revision,
                 jsonb_build_object('position',r,'size',(batch->>'size')::int,'unit',(batch->>'unit')::int+w,'topic',batch->>'topic',
                   'language',agent.language,'age_min',agent.age_min,'age_max',agent.age_max,
                   'variant',((first_day-date '2000-01-03')/7+w)%52))
               RETURNING * INTO entry;
             INSERT INTO hub.playerx_studio_events(version,studio_id,action,actor) VALUES(entry.version,entry.id,op,actor);
             remaining:=remaining-1;added:=added+1;
            END LOOP;
           END LOOP;
         ELSIF op<>'read' THEN
           SELECT * INTO entry FROM hub.playerx_studio t WHERE t.organization_id=_owner AND t.position=role_key
              AND t.week_start=first_day ORDER BY t.id DESC LIMIT 1 FOR UPDATE;
           IF rev IS DISTINCT FROM coalesce(entry.version,0) OR
              (op<>'save' AND (entry.id IS NULL OR entry.status='withdrawn'))
           THEN RAISE EXCEPTION 'stale_slot' USING ERRCODE='40001'; END IF;
           IF op='save' THEN
              IF hub.playerx_studio_valid(role_key,m) IS DISTINCT FROM true THEN
                 RAISE EXCEPTION 'invalid_layout' USING ERRCODE='22023'; END IF;
              IF entry.id IS NULL OR entry.status='withdrawn' THEN
                INSERT INTO hub.playerx_studio(organization_id,week_start,position,author,contributors,origin,status,material)
                  VALUES(_owner,first_day,role_key,actor,ARRAY[actor],'manual','draft',m) RETURNING * INTO entry;
              ELSIF entry.status IN ('draft','failed') THEN
                UPDATE hub.playerx_studio SET status='draft',version=nextval('hub.playerx_studio_revision'),material=m,error=NULL,
                  origin=CASE WHEN status='failed' THEN 'manual' ELSE origin END,
                  contributors=CASE WHEN actor=ANY(contributors) THEN contributors ELSE array_append(contributors,actor) END
                  WHERE id=entry.id RETURNING * INTO entry;
              ELSE RAISE EXCEPTION 'sealed' USING ERRCODE='40001'; END IF;
           ELSIF op='retry' AND entry.status='failed' AND entry.origin='ai' THEN
             IF remaining<=0 THEN RAISE EXCEPTION 'quota' USING ERRCODE='PX006'; END IF;
             IF agent.revision IS NULL THEN RAISE EXCEPTION 'agent_disabled' USING ERRCODE='PX005'; END IF;
             UPDATE hub.playerx_studio SET status='queued',version=nextval('hub.playerx_studio_revision'),attempts=0,error=NULL,
               author=actor,contributors=ARRAY[actor],agent_revision=agent.revision,
               brief=brief||jsonb_build_object('language',agent.language,'age_min',agent.age_min,'age_max',agent.age_max)
               WHERE id=entry.id RETURNING * INTO entry;
             remaining:=remaining-1;added:=1;
           ELSIF op='withdraw' THEN
              UPDATE hub.playerx_studio SET status='withdrawn',version=nextval('hub.playerx_studio_revision'),lease=NULL,until_at=NULL
                WHERE id=entry.id RETURNING * INTO entry;
           ELSIF (op='submit' AND entry.status='draft') OR (op='approve' AND entry.status='submitted') OR
              (op='publish' AND entry.status='approved') THEN
              IF NOT hub.playerx_week_staff(_owner,entry.contributors) OR
                 (op='approve' AND actor=ANY(entry.contributors)) OR
                 (op='publish' AND NOT hub.playerx_week_staff(_owner,ARRAY[entry.reviewer]))
              THEN RAISE EXCEPTION 'review_required' USING ERRCODE='40001'; END IF;
              IF NOT hub.playerx_studio_fresh(entry) THEN RAISE EXCEPTION 'repeat' USING ERRCODE='PX004'; END IF;
              IF op='submit' THEN
                p:=entry.material->'pack';
                IF jsonb_typeof(p)='object' THEN
                  new_lesson:=gen_random_uuid();new_quiz:=gen_random_uuid();
                  -- Only create private editorial drafts. No curriculum or published material can be changed here.
                  new_revision:=gen_random_uuid();
                  IF entry.origin='ai' THEN
                    -- The ordinary draft writer explicitly records a human source. Keep model provenance from the
                    -- accepted lease, even after staff edits, and create only a private first revision.
                    IF entry.model IS NULL OR coalesce(length(p->>'lesson'),0) NOT BETWEEN 80 AND 6000
                       OR p->>'lesson'<>btrim(p->>'lesson') OR p->>'lesson' ~ '[<>[:cntrl:]]'
                       OR coalesce((p->>'age_min')::int,0) NOT BETWEEN 6 AND 18
                       OR coalesce((p->>'age_max')::int,0) NOT BETWEEN (p->>'age_min')::int AND 18
                    THEN RAISE EXCEPTION 'invalid_studio_course' USING ERRCODE='22023'; END IF;
                    INSERT INTO hub.content(id,organization_id,kind,status,title,audience_parent,audience_player,age_min,age_max,provenance,version)
                      VALUES(new_lesson,_owner,'course','ai_draft',entry.material->>'title',false,true,
                        (p->>'age_min')::smallint,(p->>'age_max')::smallint,'ai',1);
                    INSERT INTO hub.revisions(id,content_id,revision,body_text,text_review,visual_review,source_provenance)
                      VALUES(new_revision,new_lesson,1,p->>'lesson','pending','pending',
                        'provider=openai;model='||entry.model||';prompt=playerx_weekly_v1;studio='||entry.id);
                    INSERT INTO hub.review_events(id,content_id,revision_id,admin_account_id,action,metadata)
                      VALUES(gen_random_uuid(),new_lesson,new_revision,NULL,'generated',
                        jsonb_build_object('source','ai_worker','studio_id',entry.id,'model',entry.model,'prompt_version','playerx_weekly_v1'));
                    INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,organization_id,reason_code)
                      VALUES(gen_random_uuid(),'admin',clock_timestamp(),actor,
                        (SELECT id FROM identity.admin_sessions WHERE token_digest=_digest AND admin_account_id=actor),
                        'admin.hub.draft.create','succeeded',_owner,'hub_editorial');
                  ELSE
                    PERFORM hub.create_admin_draft(_digest,_owner,new_lesson,new_revision,'course',entry.material->>'title',
                      p->>'lesson',false,true,(p->>'age_min')::smallint,(p->>'age_max')::smallint);
                  END IF;
                  PERFORM hub.create_admin_player_quiz(_digest,_owner,new_quiz,(p->>'unit')::int,p->>'topic',
                    role_key,entry.material->>'title',p->'questions');
                END IF;
                UPDATE hub.playerx_studio SET status='submitted',version=nextval('hub.playerx_studio_revision'),
                  lesson_id=new_lesson,quiz_id=new_quiz,
                  contributors=CASE WHEN actor=ANY(contributors) THEN contributors ELSE array_append(contributors,actor) END
                  WHERE id=entry.id RETURNING * INTO entry;
              ELSIF op='approve' THEN
                UPDATE hub.playerx_studio SET status='approved',reviewer=actor,version=nextval('hub.playerx_studio_revision')
                  WHERE id=entry.id RETURNING * INTO entry;
              ELSE
                UPDATE hub.playerx_studio SET status='published',publisher=actor,version=nextval('hub.playerx_studio_revision')
                  WHERE id=entry.id RETURNING * INTO entry;
              END IF;
           ELSE RAISE EXCEPTION 'stale_slot' USING ERRCODE='40001'; END IF;
           INSERT INTO hub.playerx_studio_events(version,studio_id,action,actor,content)
              VALUES(entry.version,entry.id,op,actor,CASE WHEN op='save' THEN entry.material END);
         END IF;
         SELECT coalesce(jsonb_agg(jsonb_build_object('position',slot.position,'version',slot.version,'origin',slot.origin,
           'status',slot.status,'error',slot.error,'material',slot.material,'lesson_id',slot.lesson_id,'quiz_id',slot.quiz_id,
           'can_approve',slot.status='submitted' AND NOT actor=ANY(slot.contributors) AND hub.playerx_week_staff(_owner,slot.contributors),
           'available',slot.status='published' AND hub.playerx_week_staff(_owner,slot.contributors||ARRAY[slot.reviewer,slot.publisher]))
           ORDER BY slot.position),'[]'::jsonb) INTO preview FROM (
           SELECT DISTINCT ON (position) * FROM hub.playerx_studio WHERE organization_id=_owner AND week_start=first_day
           ORDER BY position,id DESC) slot;
         PERFORM hub.assert_playerx_editor(_digest,_owner);
         IF current_monday<>hub.playerx_school_monday() THEN RAISE EXCEPTION 'stale_slot' USING ERRCODE='40001'; END IF;
         RETURN jsonb_build_object('organization_id',_owner,'week_start',first_day,'current_week',current_monday,
           'ai_enabled',false,'agent_enabled',agent.revision IS NOT NULL,'remaining',remaining,'added',added,'items',preview);
        END $admin$;
        REVOKE ALL ON FUNCTION hub.admin_playerx_studio(text,text,jsonb) FROM PUBLIC;

        -- Only the isolated education worker can claim and settle a lease. No table permissions.
        CREATE FUNCTION hub.playerx_studio_worker(_lease uuid,_version integer,_result jsonb,_model text,_error text)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $worker$
        DECLARE item hub.playerx_studio%ROWTYPE; ok boolean; fail text; a hub.playerx_agents%ROWTYPE;
        BEGIN
         IF _lease IS NULL OR current_setting('transaction_isolation')<>'read committed' THEN
           RAISE EXCEPTION 'invalid_claim' USING ERRCODE='22023'; END IF;
         IF _version IS NULL THEN
           IF _result IS NOT NULL OR _error IS NOT NULL OR _model IS NOT NULL THEN RAISE EXCEPTION 'invalid_claim' USING ERRCODE='22023'; END IF;
           SELECT * INTO item FROM hub.playerx_studio WHERE (status='queued' OR (status='working' AND until_at<=clock_timestamp()))
             ORDER BY week_start,id LIMIT 1 FOR UPDATE SKIP LOCKED;
           IF NOT FOUND THEN RETURN NULL; END IF;
         ELSE
           SELECT * INTO item FROM hub.playerx_studio WHERE status='working' AND version=_version
             AND lease=_lease AND until_at>clock_timestamp() FOR UPDATE;
           IF NOT FOUND THEN RAISE EXCEPTION 'expired_claim' USING ERRCODE='40001'; END IF;
         END IF;
         SELECT * INTO a FROM hub.playerx_agents WHERE agent='learning' AND enabled AND organization_id=item.organization_id
           AND revision=item.agent_revision FOR SHARE;
         IF a.revision IS NULL OR item.week_start<hub.playerx_school_monday()
           OR NOT hub.playerx_week_staff(item.organization_id,item.contributors) THEN fail:='settings_changed';
         ELSIF _version IS NULL AND item.attempts>=2 THEN fail:='provider_unavailable';
         ELSIF _version IS NULL THEN
           UPDATE hub.playerx_studio SET status='working',lease=_lease,until_at=clock_timestamp()+interval '3 minutes',
             attempts=attempts+1,version=nextval('hub.playerx_studio_revision') WHERE id=item.id RETURNING * INTO item;
           INSERT INTO hub.playerx_studio_events(version,studio_id,action) VALUES(item.version,item.id,'claim');
           RETURN jsonb_build_object('version',item.version,'brief',item.brief);
         ELSIF _error IS NOT NULL THEN
           fail:=CASE WHEN _error IN ('invalid_output','moderation_blocked','provider_rejected') THEN _error ELSE 'provider_unavailable' END;
         ELSIF hub.playerx_studio_valid(item.position,_result) IS DISTINCT FROM true OR _model IS NULL OR
           _model !~ '^[A-Za-z0-9_.-]{1,80}$' OR _result->'size' IS DISTINCT FROM item.brief->'size' OR
           _result#>'{pack,unit}' IS DISTINCT FROM item.brief->'unit' OR _result#>'{pack,topic}' IS DISTINCT FROM item.brief->'topic'
           OR _result#>'{pack,age_min}' IS DISTINCT FROM item.brief->'age_min' OR _result#>'{pack,age_max}' IS DISTINCT FROM item.brief->'age_max'
           OR coalesce(jsonb_array_length(_result#>'{pack,questions}'),0) NOT BETWEEN 3 AND 20 THEN fail:='invalid_output';
         END IF;
         UPDATE hub.playerx_studio SET status=CASE WHEN fail IS NULL THEN 'draft' ELSE 'failed' END,
           material=CASE WHEN fail IS NULL THEN _result END, error=fail,model=CASE WHEN fail IS NULL THEN _model END,
           version=nextval('hub.playerx_studio_revision'),lease=NULL,until_at=NULL WHERE id=item.id RETURNING * INTO item;
         INSERT INTO hub.playerx_studio_events(version,studio_id,action,content) VALUES(item.version,item.id,item.status,item.material);
         RETURN NULL;
        END $worker$;
        REVOKE ALL ON FUNCTION hub.playerx_studio_worker(uuid,integer,jsonb,text,text) FROM PUBLIC;

        -- The player requests a short-lived single-use transfer for the current exercise.
        -- A code is never a session. The standalone app receives only a playable layout.
        CREATE FUNCTION hub.playerx_studio_access(_audience text,_token bytea,_adult boolean,_position text,
          _version integer,_hash bytea,_allow_players boolean,_allow_fans boolean)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $access$
        DECLARE member hub.playerx_members%ROWTYPE; pass hub.playerx_studio_codes%ROWTYPE; slot hub.playerx_studio%ROWTYPE;
         fixed text; wanted text; monday date; redeem boolean:=_token IS NULL; expires timestamptz; scene jsonb; auth record;
        BEGIN
         IF current_setting('transaction_isolation')<>'read committed' OR _audience IS NULL OR
           (_version IS NOT NULL AND _version<=0) OR (_hash IS NOT NULL AND octet_length(_hash)<>32) OR
           (redeem AND (_hash IS NULL OR _position IS NOT NULL OR _version IS NOT NULL)) OR
           (NOT redeem AND ((_version IS NULL)<>(_hash IS NULL) OR (_version IS NOT NULL AND _position IS NULL)))
         THEN RAISE EXCEPTION 'invalid_transfer' USING ERRCODE='42501'; END IF;
         IF redeem THEN
           SELECT * INTO STRICT pass FROM hub.playerx_studio_codes WHERE code_hash=_hash AND expires_at>clock_timestamp();
           _token:=pass.session_hash; _version:=pass.version;
         END IF;
         member:=hub.playerx_reader(_audience,_token,_adult);
         IF (member.kind='fan_player' AND _allow_fans IS DISTINCT FROM true) OR
            (member.kind<>'fan_player' AND _allow_players IS DISTINCT FROM true) OR
            (redeem AND member.id<>pass.member_id) THEN RAISE EXCEPTION 'no_access' USING ERRCODE='42501'; END IF;
         PERFORM pg_advisory_xact_lock_shared(hashtextextended('px-studio:'||member.organization_id,0));
         monday:=hub.playerx_school_monday();
         IF member.training_id IS NOT NULL THEN
           SELECT nullif(e.position,'all') INTO fixed FROM hub.training_enrollments e WHERE e.learner_id=member.training_id FOR SHARE;
         ELSIF member.kind IN ('first_team_player','academy_player') THEN
           -- Pre-enrollment and First Team use the same verified specialization as school quizzes.
           -- A generic Forward does not prove that the learner is a winger or a striker.
           SELECT * INTO STRICT auth FROM identity.resolve_playerx_session(_audience,_token);
           PERFORM 1 FROM hub.player_learning_specializations t
             JOIN identity.mobile_record_links l ON l.record_id=t.player_id AND l.collection='players' AND l.kind='player_own'
             WHERE t.organization_id=member.organization_id AND l.identity_id=auth.actor_id AND l.role='player'
               AND l.normalized_phone=auth.phone FOR SHARE OF t;
           fixed:=nullif(hub.assert_current_quiz_player(auth.actor_id,auth.phone,auth.actor_role,auth.expiry,member.organization_id),'all');
         END IF;
         IF redeem THEN
           SELECT position INTO STRICT _position FROM hub.playerx_studio WHERE version=_version AND organization_id=member.organization_id;
         END IF;
         IF _position NOT IN ('goalkeeper','defender','fullback','midfielder','winger','striker') OR
           (fixed IS NOT NULL AND fixed<>_position) THEN RAISE EXCEPTION 'no_access' USING ERRCODE='42501'; END IF;
         wanted:=coalesce(fixed,_position);
         SELECT * INTO slot FROM hub.playerx_studio t
           WHERE t.organization_id=member.organization_id AND t.status='published' AND t.week_start=monday AND t.position=wanted
             AND hub.playerx_week_staff(t.organization_id,t.contributors||ARRAY[t.reviewer,t.publisher]) FOR SHARE;
         IF _version IS NOT NULL AND slot.version IS DISTINCT FROM _version THEN RAISE EXCEPTION 'no_access' USING ERRCODE='42501'; END IF;
         scene:=slot.material;
         IF redeem THEN
           DELETE FROM hub.playerx_studio_codes WHERE member_id=member.id AND code_hash=_hash AND expires_at>clock_timestamp();
           IF NOT FOUND THEN RAISE EXCEPTION 'no_access' USING ERRCODE='42501'; END IF;
           -- Acquisition of the school and assignment locks may outlast the learner session or paid access.
           -- Fail inside this transaction so a denied transfer also rolls back the single-use delete.
           PERFORM hub.playerx_reader(_audience,_token,_adult);
           IF pass.expires_at<=clock_timestamp() OR monday<>hub.playerx_school_monday() THEN
             RAISE EXCEPTION 'no_access' USING ERRCODE='42501'; END IF;
           RETURN jsonb_build_object('schema',1,'version',slot.version,'week_start',monday,
             'position',CASE WHEN wanted='fullback' THEN 'defender' WHEN wanted IN ('striker','winger') THEN 'forward' ELSE wanted END,
             'title',scene->'title','objective',scene->'objective','size',scene->'size','controlled',scene->'controlled',
             'owner',scene->'owner','players',(SELECT jsonb_agg(jsonb_build_object('x',p->'x','y',p->'y') ORDER BY i)
               FROM jsonb_array_elements(scene->'players') WITH ORDINALITY AS a(p,i)));
         END IF;
         IF _version IS NOT NULL THEN
           DELETE FROM hub.playerx_studio_codes WHERE expires_at<=clock_timestamp();
           SELECT least(s.expires_at,clock_timestamp()+interval '5 minutes',((monday+7)::timestamp AT TIME ZONE 'Asia/Nicosia'))
             INTO STRICT expires FROM identity.playerx_sessions s WHERE s.token_digest=_token AND s.audience=_audience AND s.school_member=member.id;
           INSERT INTO hub.playerx_studio_codes(member_id,code_hash,version,session_hash,expires_at)
             VALUES(member.id,_hash,_version,_token,expires)
             ON CONFLICT(member_id) DO UPDATE SET code_hash=EXCLUDED.code_hash,version=EXCLUDED.version,
               session_hash=EXCLUDED.session_hash,expires_at=EXCLUDED.expires_at;
         END IF;
         PERFORM hub.playerx_reader(_audience,_token,_adult);
         IF expires<=clock_timestamp() OR monday<>hub.playerx_school_monday() THEN RAISE EXCEPTION 'stale_slot' USING ERRCODE='40001'; END IF;
         RETURN jsonb_build_object('week_start',monday,'position',wanted,'fixed_position',fixed IS NOT NULL,
           'version',slot.version,'title',scene->'title','objective',scene->'objective','size',scene->'size','code',NULL,'expires_at',expires);
        EXCEPTION WHEN no_data_found OR too_many_rows THEN RAISE EXCEPTION 'no_access' USING ERRCODE='42501';
        END $access$;
        REVOKE ALL ON FUNCTION hub.playerx_studio_access(text,bytea,boolean,text,integer,bytea,boolean,boolean) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $recovery$ BEGIN
          IF EXISTS(SELECT FROM hub.playerx_studio) THEN RAISE EXCEPTION 'studio_contains_history_use_forward_fix'; END IF;
        END $recovery$;
        DROP FUNCTION hub.playerx_studio_access(text,bytea,boolean,text,integer,bytea,boolean,boolean);
        DROP FUNCTION hub.playerx_studio_worker(uuid,integer,jsonb,text,text);
        DROP FUNCTION hub.admin_playerx_studio(text,text,jsonb);
        DROP FUNCTION hub.playerx_studio_fresh(hub.playerx_studio);
        DROP FUNCTION hub.playerx_studio_questions(jsonb);
        DROP FUNCTION hub.playerx_studio_signature(jsonb);
        DROP FUNCTION hub.playerx_studio_valid(text,jsonb);
        DROP TABLE hub.playerx_studio_codes,hub.playerx_studio_events,hub.playerx_studio;
        DROP SEQUENCE hub.playerx_studio_revision;
        """);
}
