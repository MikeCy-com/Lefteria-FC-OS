using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261207001500_FanCommunityDirectory")]
public sealed class FanCommunityDirectory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE club.fan_network_members (
        identity_id uuid PRIMARY KEY REFERENCES identity.mobile_identities(id) ON DELETE CASCADE,
        member_id uuid NOT NULL UNIQUE DEFAULT gen_random_uuid(),
        state text NOT NULL DEFAULT 'private' CHECK(state IN ('private','requested','listed','declined','suspended')),
        submitted_profile_revision integer NOT NULL,
        submitted_handle text NOT NULL CHECK(length(submitted_handle) BETWEEN 3 AND 30),
        submitted_name text NOT NULL CHECK(length(submitted_name) BETWEEN 1 AND 60),
        submitted_bio text NOT NULL CHECK(length(submitted_bio)<=240),
        reviewed_adult boolean NOT NULL DEFAULT false,
        discoverable boolean NOT NULL DEFAULT false,
        allow_follows boolean NOT NULL DEFAULT false,
        allow_messages boolean NOT NULL DEFAULT false,
        revision integer NOT NULL CHECK(revision>0),
        updated_at timestamptz NOT NULL DEFAULT clock_timestamp()
      );
      CREATE INDEX fan_network_review ON club.fan_network_members(state,updated_at,member_id);
      CREATE TABLE club.fan_network_follows (
        sender uuid NOT NULL REFERENCES club.fan_network_members(identity_id) ON DELETE CASCADE,
        recipient uuid NOT NULL REFERENCES club.fan_network_members(identity_id) ON DELETE CASCADE,
        state text NOT NULL CHECK(state IN ('pending','active')),
        created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        PRIMARY KEY(sender,recipient), CHECK(sender<>recipient)
      );
      CREATE INDEX fan_network_inbox ON club.fan_network_follows(recipient,state,created_at);
      CREATE TABLE club.fan_network_exclusions (
        actor uuid NOT NULL REFERENCES club.fan_network_members(identity_id) ON DELETE CASCADE,
        target uuid NOT NULL REFERENCES club.fan_network_members(identity_id) ON DELETE CASCADE,
        kind text NOT NULL CHECK(kind IN ('block','mute')), display_handle text NOT NULL, PRIMARY KEY(actor,target,kind), CHECK(actor<>target)
      );
      ALTER TABLE club.fan_network_members ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.fan_network_follows ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.fan_network_exclusions ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.fan_network_members,club.fan_network_follows,club.fan_network_exclusions FROM PUBLIC;

      -- The private fan birthday can restrict access, but cannot confer it. A
      -- club-reviewed adult decision is additionally required, and contradictory
      -- imported or canonically linked age evidence overrides that decision.
      CREATE FUNCTION club.fan_network_age(_identity uuid) RETURNS boolean
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $age$
        SELECT club.fan_community_adult(_identity) AND NOT EXISTS (
          SELECT 1 FROM identity.mobile_identities i JOIN identity.fan_registration_evidence f ON f.normalized_phone=i.normalized_phone
          WHERE i.id=_identity AND (NOT f.is_active OR f.birthday > ((CURRENT_TIMESTAMP AT TIME ZONE 'Asia/Nicosia')::date-interval '18 years')::date));
      $age$;
      CREATE FUNCTION club.fan_network_active(_identity uuid) RETURNS boolean
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $active$
        SELECT EXISTS(SELECT 1 FROM club.fan_network_members n JOIN club.fan_community_profiles p ON p.identity_id=n.identity_id
          WHERE n.identity_id=_identity AND n.state='listed' AND n.reviewed_adult AND n.submitted_profile_revision=p.revision
            AND p.handle IS NOT NULL AND club.fan_network_age(n.identity_id));
      $active$;
      CREATE FUNCTION club.fan_network_hidden(_actor uuid,_target uuid) RETURNS boolean
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $hidden$
        SELECT EXISTS(SELECT 1 FROM club.fan_network_exclusions e WHERE (e.actor=_actor AND e.target=_target)
          OR (e.actor=_target AND e.target=_actor));
      $hidden$;

      CREATE FUNCTION club.fan_network_owner_view(_id uuid) RETURNS jsonb
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $view$
        SELECT jsonb_build_object('state',CASE WHEN n.state='listed' AND n.submitted_profile_revision<>coalesce(p.revision,0) THEN 'changed'
          ELSE coalesce(n.state,'private') END,'revision',coalesce(n.revision,0),'has_profile',p.handle IS NOT NULL,
          'can_request',p.handle IS NOT NULL AND coalesce(n.state<>'suspended',true) AND club.fan_network_age(_id),
          'reference',n.member_id,'listed',club.fan_network_active(_id),
          'discoverable',coalesce(n.discoverable,false),'allow_follows',coalesce(n.allow_follows,false),'allow_messages',coalesce(n.allow_messages,false))
          FROM (SELECT _id AS id) a LEFT JOIN club.fan_network_members n ON n.identity_id=a.id
            LEFT JOIN club.fan_community_profiles p ON p.identity_id=a.id;
      $view$;
      CREATE FUNCTION club.fan_network_owner(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,_expires timestamptz,
        _action text,_version integer,_discover boolean,_follows boolean,_messages boolean)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $owner$
      DECLARE item club.fan_network_members%ROWTYPE; profile club.fan_community_profiles%ROWTYPE;
      BEGIN
        IF _role IS DISTINCT FROM 'fan' THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_id,_phone,_role,_expires);
        IF _action IS NULL OR _action NOT IN ('read','submit','preferences','withdraw') THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        IF _action='read' THEN RETURN club.fan_network_owner_view(_id); END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-network/'||_id::text,0));
        SELECT * INTO item FROM club.fan_network_members WHERE identity_id=_id FOR UPDATE;
        IF coalesce(item.revision,0) IS DISTINCT FROM _version THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
        IF _action='withdraw' THEN
          IF item.identity_id IS NOT NULL THEN
            UPDATE club.fan_network_members SET state=CASE WHEN state='suspended' THEN state ELSE 'private' END,reviewed_adult=false,
              discoverable=false,allow_follows=false,allow_messages=false,revision=revision+1,updated_at=clock_timestamp() WHERE identity_id=_id;
            DELETE FROM club.fan_network_follows WHERE sender=_id OR recipient=_id;
          END IF;
        ELSE
          IF _discover IS NULL OR _follows IS NULL OR _messages IS NULL THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          IF item.state='suspended' OR NOT club.fan_network_age(_id) THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
          IF _action='submit' THEN
            SELECT * INTO profile FROM club.fan_community_profiles WHERE identity_id=_id FOR SHARE;
            IF profile.handle IS NULL THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
            IF item.state='requested' AND item.submitted_profile_revision=profile.revision THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
            INSERT INTO club.fan_network_members(identity_id,state,submitted_profile_revision,submitted_handle,submitted_name,submitted_bio,discoverable,allow_follows,allow_messages,revision)
              VALUES(_id,'requested',profile.revision,profile.handle,profile.display_name,profile.bio,_discover,_follows,_messages,1)
              ON CONFLICT(identity_id) DO UPDATE SET state='requested',submitted_profile_revision=EXCLUDED.submitted_profile_revision,
                submitted_handle=EXCLUDED.submitted_handle,submitted_name=EXCLUDED.submitted_name,submitted_bio=EXCLUDED.submitted_bio,
                reviewed_adult=false,discoverable=EXCLUDED.discoverable,allow_follows=EXCLUDED.allow_follows,allow_messages=EXCLUDED.allow_messages,
                revision=fan_network_members.revision+1,updated_at=clock_timestamp();
          ELSE
            IF NOT club.fan_network_active(_id) THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
            UPDATE club.fan_network_members SET discoverable=_discover,allow_follows=_follows,allow_messages=_messages,
              revision=revision+1,updated_at=clock_timestamp() WHERE identity_id=_id;
            IF NOT _follows THEN DELETE FROM club.fan_network_follows WHERE recipient=_id AND state='pending'; END IF;
          END IF;
        END IF;
        INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,reason_code)
          VALUES(gen_random_uuid(),'mobile',clock_timestamp(),_id,_sid,'mobile.fan.network','succeeded',_action);
        RETURN club.fan_network_owner_view(_id);
      END $owner$;

      CREATE FUNCTION club.fan_network_review(_digest text,_action text,_state text,_member uuid,_version integer,_verify_adult boolean,_offset integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $review$
      DECLARE sid uuid; item club.fan_network_members%ROWTYPE; target uuid; result jsonb;
      BEGIN
        sid:=marketing.require_social_settings(_digest,'lefteria_fc');
        IF _action='list' THEN
          IF _state IS NULL OR _state NOT IN ('requested','listed','suspended','declined') OR _offset IS NULL OR _offset NOT BETWEEN 0 AND 10000
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          WITH page AS (SELECT n.member_id,n.submitted_handle AS handle,n.submitted_name AS display_name,n.submitted_bio AS bio,n.state,n.revision,n.updated_at,
              n.submitted_profile_revision=p.revision AS current_version,club.fan_network_age(n.identity_id) AS age_eligible
            FROM club.fan_network_members n JOIN club.fan_community_profiles p USING(identity_id) WHERE n.state=_state
            ORDER BY n.updated_at,n.member_id OFFSET _offset LIMIT 21),
          rows AS (SELECT page.*,row_number() OVER(ORDER BY updated_at,member_id) rn FROM page)
          SELECT jsonb_build_object('items',coalesce(jsonb_agg(to_jsonb(rows)-'rn' ORDER BY rn) FILTER(WHERE rn<=20),'[]'::jsonb),
            'next_offset',CASE WHEN count(*)>20 AND _offset<10000 THEN _offset+20 END) INTO result FROM rows;
          RETURN result;
        END IF;
        IF _action IS NULL OR _action NOT IN ('approve','decline','suspend','release') OR _member IS NULL OR _version IS NULL THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        SELECT identity_id INTO target FROM club.fan_network_members WHERE member_id=_member;
        IF target IS NULL THEN RETURN NULL; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-network/'||target::text,0));
        SELECT * INTO STRICT item FROM club.fan_network_members WHERE identity_id=target FOR UPDATE;
        IF item.revision<>_version OR (_action IN ('approve','decline') AND item.state<>'requested')
           OR (_action='release' AND item.state<>'suspended') THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
        IF _action='approve' THEN
          IF _verify_adult IS DISTINCT FROM true OR NOT club.fan_network_age(target) THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
          PERFORM 1 FROM club.fan_community_profiles WHERE identity_id=target AND revision=item.submitted_profile_revision AND handle IS NOT NULL FOR SHARE;
          IF NOT FOUND THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
        END IF;
        UPDATE club.fan_network_members SET state=CASE _action WHEN 'approve' THEN 'listed' WHEN 'decline' THEN 'declined'
          WHEN 'suspend' THEN 'suspended' ELSE 'private' END,reviewed_adult=(_action='approve'),revision=revision+1,updated_at=clock_timestamp()
          WHERE identity_id=target;
        IF _action<>'approve' THEN DELETE FROM club.fan_network_follows WHERE sender=target OR recipient=target; END IF;
        INSERT INTO audit.security_events(id,occurred_at,actor_identity_id,device_session_id,action,outcome,subject_digest,reason_code,actor_realm)
          SELECT gen_random_uuid(),clock_timestamp(),admin_account_id,id,'admin.fan.network','succeeded',md5(_member::text),_action,'admin'
          FROM identity.admin_sessions WHERE id=sid;
        RETURN jsonb_build_object('updated',true);
      END $review$;

      CREATE TABLE club.fan_network_search_rates (
        identity_id uuid PRIMARY KEY REFERENCES club.fan_network_members(identity_id) ON DELETE CASCADE,
        window_at timestamptz NOT NULL, requests integer NOT NULL CHECK(requests BETWEEN 1 AND 20)
      );
      ALTER TABLE club.fan_network_search_rates ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.fan_network_search_rates FROM PUBLIC;


      CREATE TABLE club.fan_network_policy (
        singleton boolean PRIMARY KEY DEFAULT true CHECK(singleton), messaging_enabled boolean NOT NULL DEFAULT false,
        version integer NOT NULL CHECK(version>=0)
      );
      INSERT INTO club.fan_network_policy(singleton,messaging_enabled,version) VALUES(true,false,0);
      CREATE TABLE club.fan_network_messages (
        sequence bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
        client_id uuid NOT NULL, sender uuid NOT NULL REFERENCES club.fan_network_members(identity_id) ON DELETE CASCADE,
        recipient uuid NOT NULL REFERENCES club.fan_network_members(identity_id) ON DELETE CASCADE,
        body text NOT NULL CHECK(length(btrim(body)) BETWEEN 1 AND 1000), created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        UNIQUE(sender,client_id), CHECK(sender<>recipient)
      );
      CREATE INDEX fan_network_message_pair ON club.fan_network_messages(sender,recipient,sequence DESC);
      ALTER TABLE club.fan_network_policy ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.fan_network_messages ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.fan_network_policy,club.fan_network_messages FROM PUBLIC;

      CREATE FUNCTION club.fan_message_policy(_digest text,_version integer,_enable boolean) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $policy$
      DECLARE sid uuid; result jsonb;
      BEGIN
        sid:=marketing.require_social_settings(_digest,'lefteria_fc');
        IF _enable IS NOT NULL THEN
          UPDATE club.fan_network_policy SET messaging_enabled=_enable,version=version+1 WHERE singleton AND version=_version;
          IF NOT FOUND THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
          INSERT INTO audit.security_events(id,occurred_at,actor_identity_id,device_session_id,action,outcome,reason_code,actor_realm)
            SELECT gen_random_uuid(),clock_timestamp(),admin_account_id,id,'admin.fan.messaging','succeeded',
              CASE WHEN _enable THEN 'enabled' ELSE 'disabled' END,'admin' FROM identity.admin_sessions WHERE id=sid;
        END IF;
        SELECT jsonb_build_object('messaging_enabled',messaging_enabled,'version',version) INTO result FROM club.fan_network_policy WHERE singleton;
        RETURN result;
      END $policy$;
      CREATE FUNCTION club.fan_network_mail(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,
        _expires timestamptz,_member uuid,_before bigint,_client uuid,_body text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $mail$
      DECLARE peer uuid; saved club.fan_network_messages%ROWTYPE; result jsonb;
      BEGIN
        IF _role IS DISTINCT FROM 'fan' THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_id,_phone,_role,_expires);
        IF _member IS NULL OR (_before IS NOT NULL AND _before<1) THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        SELECT identity_id INTO peer FROM club.fan_network_members WHERE member_id=_member;
        IF peer IS NULL OR peer=_id THEN RETURN NULL; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-network/'||least(_id::text,peer::text),0));
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-network/'||greatest(_id::text,peer::text),0));
        PERFORM 1 FROM club.fan_network_policy WHERE singleton AND messaging_enabled FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
        IF NOT club.fan_network_active(_id) OR NOT club.fan_network_active(peer) OR club.fan_network_hidden(_id,peer)
          OR (SELECT count(*) FROM club.fan_network_members WHERE identity_id IN (_id,peer) AND allow_messages)<>2
          OR NOT EXISTS(SELECT 1 FROM club.fan_network_follows WHERE sender=_id AND recipient=peer AND state='active')
          OR NOT EXISTS(SELECT 1 FROM club.fan_network_follows WHERE sender=peer AND recipient=_id AND state='active') THEN RETURN NULL; END IF;
        IF _client IS NOT NULL THEN
          IF _body IS NULL OR length(btrim(_body)) NOT BETWEEN 1 AND 1000 OR translate(_body,chr(10)||chr(13)||chr(9),'')~'[[:cntrl:]]'
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          SELECT * INTO saved FROM club.fan_network_messages WHERE sender=_id AND client_id=_client;
          IF saved.sequence IS NULL THEN
            IF (SELECT count(*) FROM club.fan_network_messages WHERE sender=_id AND created_at>=clock_timestamp()-interval '1 minute')>=12
              THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
            INSERT INTO club.fan_network_messages(client_id,sender,recipient,body) VALUES(_client,_id,peer,btrim(_body)) RETURNING * INTO saved;
          ELSIF saved.recipient<>peer OR saved.body<>btrim(_body) THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
        ELSIF _body IS NOT NULL THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        WITH picked AS (SELECT m.sequence AS number,m.created_at,m.body,m.sender=_id AS outgoing FROM club.fan_network_messages m
          WHERE ((m.sender=_id AND m.recipient=peer) OR (m.sender=peer AND m.recipient=_id)) AND (_before IS NULL OR m.sequence<_before)
          ORDER BY m.sequence DESC LIMIT 31),
        rows AS (SELECT picked.*,row_number() OVER(ORDER BY number DESC) rn FROM picked)
        SELECT jsonb_build_object('items',coalesce(jsonb_agg(to_jsonb(rows)-'rn' ORDER BY number) FILTER(WHERE rn<=30),'[]'::jsonb),
          'next_before',CASE WHEN count(*)>30 THEN min(number) FILTER(WHERE rn<=30) END) INTO result FROM rows;
        RETURN result;
      END $mail$;
      REVOKE ALL ON FUNCTION club.fan_message_policy(text,integer,boolean),
        club.fan_network_mail(uuid,bigint,uuid,text,text,timestamptz,uuid,bigint,uuid,text) FROM PUBLIC;

      CREATE FUNCTION club.fan_network_page(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,
        _expires timestamptz,_view text,_query text,_member uuid,_offset integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $page$
      DECLARE result jsonb; count_now integer;
      BEGIN
        IF _role IS DISTINCT FROM 'fan' THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_id,_phone,_role,_expires);
        IF _view IS NULL OR _view NOT IN ('discover','member','requests','sent','following','followers','blocked','muted') OR
          _offset IS NULL OR _offset NOT BETWEEN 0 AND 10000 OR _query IS NULL OR length(_query)>64
          OR (_view='member' AND _member IS NULL) THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        IF _view IN ('blocked','muted') THEN
          WITH picked AS (SELECT m.member_id,e.display_handle AS handle
            FROM club.fan_network_exclusions e JOIN club.fan_network_members m ON m.identity_id=e.target
            WHERE e.actor=_id AND e.kind=CASE _view WHEN 'blocked' THEN 'block' ELSE 'mute' END
            ORDER BY e.display_handle,m.member_id OFFSET _offset LIMIT 21),
          rows AS (SELECT picked.*,row_number() OVER(ORDER BY handle,member_id) rn FROM picked)
          SELECT jsonb_build_object('items',coalesce(jsonb_agg(jsonb_build_object('member_id',member_id,'handle',handle,
            'display_name',handle,'bio','','relationship','none','inbound','none','allows_follows',false,'can_message',false) ORDER BY rn)
            FILTER(WHERE rn<=20),'[]'::jsonb),'next_offset',CASE WHEN count(*)>20 AND _offset<10000 THEN _offset+20 END)
            INTO result FROM rows;
          RETURN result;
        END IF;
        IF NOT club.fan_network_active(_id) THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
        IF _view IN ('discover','member') THEN
          INSERT INTO club.fan_network_search_rates(identity_id,window_at,requests) VALUES(_id,clock_timestamp(),1)
            ON CONFLICT(identity_id) DO UPDATE SET
              requests=CASE WHEN fan_network_search_rates.window_at<=clock_timestamp()-interval '1 minute' THEN 1 ELSE fan_network_search_rates.requests+1 END,
              window_at=CASE WHEN fan_network_search_rates.window_at<=clock_timestamp()-interval '1 minute' THEN clock_timestamp() ELSE fan_network_search_rates.window_at END
            WHERE fan_network_search_rates.window_at<=clock_timestamp()-interval '1 minute' OR fan_network_search_rates.requests<20
            RETURNING requests INTO count_now;
          IF count_now IS NULL THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
        END IF;
        WITH picked AS (SELECT n.member_id,p.handle,p.display_name,p.bio,coalesce(o.state,'none') relationship,
            coalesce(i.state,'none') inbound,n.allow_follows allows_follows,
            ((SELECT messaging_enabled FROM club.fan_network_policy WHERE singleton) AND n.allow_messages AND me.allow_messages AND o.state='active' AND i.state='active') IS TRUE AS can_message
          FROM club.fan_network_members n JOIN club.fan_community_profiles p ON p.identity_id=n.identity_id
          JOIN club.fan_network_members me ON me.identity_id=_id
          LEFT JOIN club.fan_network_follows o ON o.sender=_id AND o.recipient=n.identity_id
          LEFT JOIN club.fan_network_follows i ON i.sender=n.identity_id AND i.recipient=_id
          WHERE n.identity_id<>_id AND n.state='listed' AND n.submitted_profile_revision=p.revision AND n.reviewed_adult
            AND club.fan_network_age(n.identity_id) AND NOT club.fan_network_hidden(_id,n.identity_id) AND CASE _view
              WHEN 'discover' THEN n.discoverable AND (_query='' OR strpos(lower(p.handle),lower(_query))>0 OR strpos(lower(p.display_name),lower(_query))>0)
              WHEN 'member' THEN n.member_id=_member AND (n.discoverable OR o.state IS NOT NULL OR i.state IS NOT NULL)
              WHEN 'requests' THEN i.state='pending' WHEN 'sent' THEN o.state='pending'
              WHEN 'following' THEN o.state='active' WHEN 'followers' THEN i.state='active' ELSE false END
          ORDER BY p.handle,n.member_id OFFSET _offset LIMIT 21),
        rows AS (SELECT picked.*,row_number() OVER(ORDER BY handle,member_id) rn FROM picked)
        SELECT jsonb_build_object('items',coalesce(jsonb_agg(to_jsonb(rows)-'rn' ORDER BY rn) FILTER(WHERE rn<=20),'[]'::jsonb),
          'next_offset',CASE WHEN count(*)>20 AND _offset<10000 THEN _offset+20 END) INTO result FROM rows;
        RETURN result;
      END $page$;

      CREATE FUNCTION club.fan_network_relation(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,
        _expires timestamptz,_action text,_member uuid)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $rel$
      DECLARE peer_id uuid; name text; can_follow boolean; outgoing text; incoming text;
      BEGIN
        IF _role IS DISTINCT FROM 'fan' THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_id,_phone,_role,_expires);
        IF _action IS NULL OR _action NOT IN ('follow','accept','decline','unfollow','remove_follower','block','unblock','mute','unmute') OR _member IS NULL
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        SELECT identity_id INTO peer_id FROM club.fan_network_members WHERE member_id=_member;
        IF peer_id IS NULL OR peer_id=_id THEN RETURN NULL; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-network/'||least(_id::text,peer_id::text),0));
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-network/'||greatest(_id::text,peer_id::text),0));
        IF _action IN ('unblock','unmute') THEN
          DELETE FROM club.fan_network_exclusions WHERE actor=_id AND fan_network_exclusions.target=peer_id
            AND kind=CASE _action WHEN 'unblock' THEN 'block' ELSE 'mute' END;
          IF NOT FOUND THEN RETURN NULL; END IF;
        ELSE
          IF NOT club.fan_network_active(_id) OR NOT club.fan_network_active(peer_id) OR club.fan_network_hidden(_id,peer_id) THEN RETURN NULL; END IF;
          SELECT state INTO outgoing FROM club.fan_network_follows WHERE sender=_id AND recipient=peer_id;
          SELECT state INTO incoming FROM club.fan_network_follows WHERE sender=peer_id AND recipient=_id;
          SELECT p.handle,n.allow_follows INTO name,can_follow FROM club.fan_network_members n JOIN club.fan_community_profiles p USING(identity_id)
            WHERE n.identity_id=peer_id AND (n.discoverable OR outgoing IS NOT NULL OR incoming IS NOT NULL);
          IF NOT FOUND THEN RETURN NULL; END IF;
          IF _action='follow' THEN
            IF NOT can_follow THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
            IF outgoing IS NOT NULL THEN RETURN jsonb_build_object('updated',true); END IF;
            IF (SELECT count(*) FROM audit.security_events WHERE actor_identity_id=_id AND action='mobile.fan.relation'
              AND reason_code='follow' AND occurred_at>=clock_timestamp()-interval '1 hour')>=40 THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
            INSERT INTO club.fan_network_follows(sender,recipient,state) VALUES(_id,peer_id,'pending');
          ELSIF _action='accept' THEN
            UPDATE club.fan_network_follows SET state='active' WHERE sender=peer_id AND recipient=_id AND state='pending';
            IF NOT FOUND THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
          ELSIF _action='decline' THEN
            DELETE FROM club.fan_network_follows WHERE sender=peer_id AND recipient=_id AND state='pending';
          ELSIF _action='remove_follower' THEN
            DELETE FROM club.fan_network_follows WHERE sender=peer_id AND recipient=_id AND state='active';
          ELSIF _action='unfollow' THEN
            DELETE FROM club.fan_network_follows WHERE sender=_id AND recipient=peer_id;
          ELSE
            INSERT INTO club.fan_network_exclusions(actor,target,kind,display_handle) VALUES(_id,peer_id,_action,name) ON CONFLICT DO NOTHING;
            DELETE FROM club.fan_network_follows WHERE (sender=peer_id AND recipient=_id) OR (sender=_id AND recipient=peer_id);
          END IF;
        END IF;
        INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,reason_code)
          VALUES(gen_random_uuid(),'mobile',clock_timestamp(),_id,_sid,'mobile.fan.relation','succeeded',_action);
        RETURN jsonb_build_object('updated',true);
      END $rel$;
      REVOKE ALL ON FUNCTION club.fan_network_page(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,integer),
        club.fan_network_relation(uuid,bigint,uuid,text,text,timestamptz,text,uuid) FROM PUBLIC;

      REVOKE ALL ON FUNCTION club.fan_network_age(uuid),club.fan_network_active(uuid),club.fan_network_hidden(uuid,uuid),
        club.fan_network_owner_view(uuid),club.fan_network_owner(uuid,bigint,uuid,text,text,timestamptz,text,integer,boolean,boolean,boolean),
        club.fan_network_review(text,text,text,uuid,integer,boolean,integer) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      LOCK TABLE club.fan_network_members IN ACCESS EXCLUSIVE MODE;
      DO $rollback$ BEGIN
        IF EXISTS(SELECT 1 FROM club.fan_network_members) THEN RAISE EXCEPTION 'Stored fan network decisions require forward recovery'; END IF;
      END $rollback$;
      DROP FUNCTION club.fan_network_page(uuid,bigint,uuid,text,text,timestamptz,text,text,uuid,integer),
        club.fan_network_relation(uuid,bigint,uuid,text,text,timestamptz,text,uuid);
      DROP FUNCTION club.fan_message_policy(text,integer,boolean),club.fan_network_mail(uuid,bigint,uuid,text,text,timestamptz,uuid,bigint,uuid,text);
      DROP TABLE club.fan_network_messages,club.fan_network_policy;
      DROP TABLE club.fan_network_search_rates;
      DROP FUNCTION club.fan_network_review(text,text,text,uuid,integer,boolean,integer);
      DROP FUNCTION club.fan_network_owner(uuid,bigint,uuid,text,text,timestamptz,text,integer,boolean,boolean,boolean);
      DROP FUNCTION club.fan_network_owner_view(uuid),club.fan_network_hidden(uuid,uuid),club.fan_network_active(uuid),club.fan_network_age(uuid);
      DROP TABLE club.fan_network_exclusions,club.fan_network_follows,club.fan_network_members;
      """);
}
