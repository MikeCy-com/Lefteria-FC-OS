using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228091000_FootVersProfilePages")]
public sealed class FootVersProfilePages : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql(Storage);
        builder.Sql(Profiles);
        builder.Sql(Matches);
        builder.Sql(Directory);
        builder.Sql(Operations);
        builder.Sql(Accounting);
    }

    private const string Storage = """
      -- The private schema has no runtime USAGE grants. Only narrowly scoped, session-
      -- checked functions in club can read it. Membership and invoices stay at source.
      CREATE SCHEMA footvers;
      REVOKE ALL ON SCHEMA footvers FROM PUBLIC;
      CREATE TABLE footvers.cards(
        fan_id uuid PRIMARY KEY REFERENCES identity.mobile_identities(id) ON DELETE CASCADE,
        revision integer NOT NULL CHECK(revision>0), visible boolean NOT NULL DEFAULT false,
        position_code text NOT NULL CHECK(position_code IN ('fan','keeper','defence','midfield','attack')),
        foot text NOT NULL CHECK(foot IN ('none','left','right','both')),
        shirt integer NOT NULL CHECK(shirt BETWEEN 0 AND 99),
        theme text NOT NULL CHECK(theme IN ('gold','mint','violet'))
      );
      CREATE TABLE footvers.official_pages(
        id text PRIMARY KEY CHECK(id IN ('lefteria_fc','lefteria_fc_academy')),
        name text NOT NULL, description text NOT NULL, revision integer NOT NULL DEFAULT 1 CHECK(revision>0)
      );
      INSERT INTO footvers.official_pages(id,name,description) VALUES
        ('lefteria_fc','ΛΕΥΤΕΡΙΑ FC','Η επίσημη σελίδα της ΛΕΥΤΕΡΙΑΣ FC. Αγώνες και αποτελέσματα της ομάδας μας.'),
        ('lefteria_fc_academy','ΛΕΥΤΕΡΙΑ FC Academy','Η επίσημη σελίδα της Ακαδημίας μας. Εδώ θα βρεις τους αγώνες των τμημάτων μας.');
      CREATE TABLE footvers.shared_matches(
        page_id text NOT NULL REFERENCES footvers.official_pages(id),
        fixture_id text NOT NULL CHECK(length(fixture_id) BETWEEN 1 AND 200),
        shared_at timestamptz NOT NULL DEFAULT clock_timestamp(), PRIMARY KEY(page_id,fixture_id)
      );
      -- An approved business can opt into a free social page. Approval, announcements,
      -- paid map delivery, invitations, promotion and staff identity are separate.
      CREATE TABLE footvers.directory_opt_ins(
        business_id uuid PRIMARY KEY REFERENCES club.footvers_businesses(id) ON DELETE CASCADE
      );
      CREATE TABLE footvers.page_follows(
        fan_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE CASCADE,
        page_id text NOT NULL, PRIMARY KEY(fan_id,page_id),
        official_id text GENERATED ALWAYS AS
          (CASE WHEN page_id IN ('lefteria_fc','lefteria_fc_academy') THEN page_id END) STORED
          REFERENCES footvers.official_pages(id),
        business_id uuid GENERATED ALWAYS AS
          (CASE WHEN page_id NOT IN ('lefteria_fc','lefteria_fc_academy') THEN page_id::uuid END) STORED
          REFERENCES footvers.directory_opt_ins(business_id) ON DELETE CASCADE,
        CHECK(official_id IS NOT NULL OR business_id IS NOT NULL AND page_id=business_id::text)
      );
      CREATE INDEX footvers_following_page ON footvers.page_follows(page_id,fan_id);
      ALTER TABLE footvers.cards ENABLE ROW LEVEL SECURITY;
      ALTER TABLE footvers.official_pages ENABLE ROW LEVEL SECURITY;
      ALTER TABLE footvers.shared_matches ENABLE ROW LEVEL SECURITY;
      ALTER TABLE footvers.directory_opt_ins ENABLE ROW LEVEL SECURITY;
      ALTER TABLE footvers.page_follows ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON ALL TABLES IN SCHEMA footvers FROM PUBLIC;

      -- Changes of approval cannot silently republish a page or revive former followers.
      CREATE FUNCTION footvers.withdraw_business() RETURNS trigger
      LANGUAGE plpgsql SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        DELETE FROM footvers.directory_opt_ins WHERE business_id=OLD.id;
        RETURN NULL;
      END $f$;
      CREATE TRIGGER footvers_withdraw_page AFTER UPDATE ON club.footvers_businesses
        FOR EACH ROW WHEN (OLD.state='approved' AND (NEW.state<>'approved' OR NEW.owner_id<>OLD.owner_id))
        EXECUTE FUNCTION footvers.withdraw_business();

      -- Decouple page creation/approval only. The existing per-kind campaign guards,
      -- owner/actor checks, network status, price and payment checks remain in force.
      DO $separate$
      DECLARE source text; anchor text;
      BEGIN
        source:=pg_get_functiondef('club.footvers_request_page(text,uuid,text,jsonb,boolean,boolean)'::regprocedure);
        anchor:='IF NOT (_listings OR _ads) THEN';
        IF strpos(source,anchor)=0 THEN RAISE EXCEPTION 'footvers_business_request_changed'; END IF;
        EXECUTE replace(source,anchor,'IF _action IS DISTINCT FROM ''business'' AND NOT (_listings OR _ads) THEN');
        source:=pg_get_functiondef('club.footvers_decide(text,uuid,uuid,jsonb,boolean,boolean)'::regprocedure);
        anchor:='_operator IS NULL OR NOT (_ads OR _listings) OR NOT club.fan_network_active(page.owner_id)';
        IF strpos(source,anchor)=0 THEN RAISE EXCEPTION 'footvers_business_review_changed'; END IF;
        EXECUTE replace(source,anchor,'_operator IS NULL OR (object_kind<>''business'' AND NOT (_ads OR _listings))
          OR NOT club.fan_network_active(page.owner_id)');
      END $separate$;
      """;

    private const string Profiles = """
      -- A retired roster row may still be linked to the same verified adult fan.
      -- Keep the original authoritative birth checks, including negative evidence.
      -- Only the already-reviewed, unique adult owner can retain ordinary membership.
      -- This never satisfies the active-player checks in identity.footvers_player_fan.
      DO $age$
      DECLARE source text:=pg_get_functiondef('club.fan_community_adult(uuid)'::regprocedure);
        anchor text:='p.id=b.source_id AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred';
      BEGIN
        IF strpos(source,anchor)=0 OR strpos(source,'linked.id IS NULL')=0
          THEN RAISE EXCEPTION 'footvers_age_source_changed'; END IF;
        EXECUTE replace(source,anchor,$change$p.id=b.source_id AND (
          (p.is_active AND NOT p.is_archived AND NOT p.is_transferred) OR
          ((NOT p.is_active OR p.is_archived OR p.is_transferred)
           AND p.organization_id IN ('lefteria_fc','lefteria_fc_academy')
           AND fan.birthday<=(today-interval '18 years')::date
           AND (m.birthday IS NULL OR m.birthday<=(today-interval '18 years')::date)
           AND (SELECT count(*) FROM identity.mobile_identities WHERE normalized_phone=fan.normalized_phone)=2
           AND (SELECT count(*) FROM identity.canonical_contact_bindings WHERE normalized_phone=fan.normalized_phone)=1
           AND identity.has_current_guardian_phone_grant(fan.normalized_phone) IS FALSE
           AND EXISTS(SELECT 1 FROM club.fan_network_members n
             WHERE n.identity_id=fan.id AND n.state='listed' AND n.reviewed_adult)
           AND NOT EXISTS(SELECT 1 FROM identity.fan_registration_evidence e WHERE e.normalized_phone=fan.normalized_phone
             AND (NOT e.is_active OR e.birthday>(today-interval '18 years')::date))))
        $change$);
      END $age$;

      CREATE FUNCTION footvers.player_included(_id uuid) RETURNS boolean
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $resolve$
      DECLARE player_id uuid; phone text;
      BEGIN
        SELECT m.id,f.normalized_phone INTO STRICT player_id,phone FROM identity.mobile_identities f
          JOIN identity.mobile_identities m ON m.normalized_phone=f.normalized_phone AND m.role='player' AND m.is_active
          WHERE f.id=_id AND f.role='fan' AND f.is_active;
        -- This performs canonical binding, player ownership, roster, age, fan,
        -- guardian, transfer, suspension and ambiguity checks with row locks.
        RETURN identity.footvers_player_fan(player_id,phone,'lefteria_fc') IS NOT DISTINCT FROM _id;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN RETURN false;
        WHEN insufficient_privilege THEN
          IF SQLERRM='footvers_denied' THEN RETURN false; END IF;
          RAISE;
      END $resolve$;

      CREATE FUNCTION footvers.profile(_sid uuid,_generation bigint,_id uuid,_phone text,_expires timestamptz,
        _club text,_peer uuid,_edit jsonb) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $profile$
      DECLARE target uuid:=_id; directory jsonb; card footvers.cards%ROWTYPE;
        fields text[]:=ARRAY['revision','visible','position','foot','number','theme','withdraw_only'];
        until_at timestamptz; reason text:='basic'; display boolean; suspended boolean;
      BEGIN
        IF _peer IS NOT NULL THEN
          IF _edit IS NOT NULL THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
          -- Reuse the directory's single-member view, including both directions of
          -- blocking, the current profile revision, discovery choices and rate cap.
          directory:=club.fan_network_page(_sid,_generation,_id,_phone,'fan',_expires,'member','',_peer,0);
          IF (directory #>> '{items,0,member_id}') IS DISTINCT FROM _peer::text
            THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
          SELECT identity_id INTO STRICT target FROM club.fan_network_members WHERE member_id=_peer;
        END IF;
        IF _edit IS NOT NULL THEN
          PERFORM pg_advisory_xact_lock(hashtextextended('fan-network/'||target::text,0));
        END IF;
        SELECT * INTO card FROM footvers.cards WHERE fan_id=target;
        suspended:=EXISTS(SELECT 1 FROM club.fan_network_members WHERE identity_id=target AND state='suspended');
        IF NOT suspended AND (_peer IS NULL OR card.visible IS TRUE) THEN
          IF footvers.player_included(target) THEN reason:='player';
          ELSE
            until_at:=club.footvers_paid_term(_club,target);
            IF until_at IS NOT NULL THEN reason:='paid'; END IF;
          END IF;
        END IF;
        IF _edit IS NOT NULL THEN
          IF NOT (_edit ?& fields) OR _edit-fields<>'{}'::jsonb
            OR jsonb_typeof(_edit->'withdraw_only')<>'boolean'
            OR jsonb_typeof(_edit->'visible')<>'boolean' OR jsonb_typeof(_edit->'number')<>'number'
            OR jsonb_typeof(_edit->'revision')<>'number'
            OR _edit->>'position' NOT IN ('keeper','defence','midfield','attack','fan')
            OR _edit->>'foot' NOT IN ('none','left','right','both') OR _edit->>'theme' NOT IN ('gold','mint','violet')
            OR (_edit->>'number') !~ '^(0|[1-9][0-9]?)$'
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          IF (_edit->>'revision')::integer IS DISTINCT FROM coalesce(card.revision,0)
            THEN RAISE EXCEPTION 'stale' USING ERRCODE='40001'; END IF;
          IF (_edit->>'withdraw_only')::boolean THEN
            -- Preserve all choices even when eligibility returns between the member
            -- opening Basic and submitting this withdrawal.
            IF card.fan_id IS NULL OR (_edit->>'visible')::boolean IS NOT FALSE
              THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
            UPDATE footvers.cards SET visible=false,revision=revision+1 WHERE fan_id=target RETURNING * INTO card;
          ELSE
            IF reason='basic' OR ((_edit->>'visible')::boolean AND club.fan_network_active(target) IS NOT TRUE)
              THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
            INSERT INTO footvers.cards AS c(fan_id,revision,visible,position_code,foot,shirt,theme)
              VALUES(target,1,(_edit->>'visible')::boolean,_edit->>'position',_edit->>'foot',
                (_edit->>'number')::integer,_edit->>'theme')
            ON CONFLICT(fan_id) DO UPDATE SET revision=c.revision+1,visible=excluded.visible,
              position_code=excluded.position_code,foot=excluded.foot,shirt=excluded.shirt,theme=excluded.theme
            RETURNING * INTO card;
          END IF;
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,
            organization_id,action,outcome,reason_code)
            VALUES(gen_random_uuid(),'mobile',clock_timestamp(),_id,_sid,_club,'mobile.footvers.card','succeeded',
              CASE WHEN card.visible THEN 'show' ELSE 'hidden' END);
        END IF;
        -- Recheck after potentially waiting on eligibility locks. A late block, a
        -- stale card revision or a withdrawal cannot reuse the initial directory result.
        IF _peer IS NOT NULL AND NOT EXISTS (
          SELECT 1 FROM club.fan_network_members n
            WHERE n.identity_id=target AND n.member_id=_peer AND club.fan_network_active(_id)
              AND club.fan_network_active(target) AND NOT club.fan_network_hidden(_id,target)
              AND (n.discoverable OR EXISTS(SELECT 1 FROM club.fan_network_follows f
                WHERE (f.sender=_id AND f.recipient=target) OR (f.recipient=_id AND f.sender=target)))
              AND (card.visible IS NOT TRUE OR EXISTS(SELECT 1 FROM footvers.cards c
                WHERE c.fan_id=target AND c.visible AND c.revision=card.revision)))
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF reason='paid' AND club.footvers_paid_term(_club,target) IS DISTINCT FROM until_at
          THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        display:=reason<>'basic' AND (_peer IS NULL OR card.visible IS TRUE);
        RETURN jsonb_build_object('tier',CASE WHEN display THEN 'dedicated' ELSE 'basic' END,
          'source',CASE WHEN _peer IS NULL THEN reason ELSE 'private' END,
          'paid_until',CASE WHEN _peer IS NULL THEN until_at END,
          'revision',CASE WHEN display OR _peer IS NULL THEN coalesce(card.revision,0) ELSE 0 END,
          'visible',display AND card.visible IS TRUE,
          'position',CASE WHEN display THEN coalesce(card.position_code,'fan') ELSE 'fan' END,
          'foot',CASE WHEN display THEN coalesce(card.foot,'none') ELSE 'none' END,
          'number',CASE WHEN display THEN coalesce(card.shirt,0) ELSE 0 END,
          'theme',CASE WHEN display THEN coalesce(card.theme,'gold') ELSE 'gold' END);
      END $profile$;
      """;

    private const string Matches = """
      -- Never persist or accept a fixture snapshot. Resolve against the same
      -- organization-scoped public projection as the website on every read.
      CREATE VIEW footvers.matches AS
      WITH source AS (
        SELECT r.organization_id AS page_id,r.id AS fixture_id,r.fixture AS item,
          CASE
            WHEN lower(btrim(r.fixture->>'status')) IN ('scheduled','upcoming') THEN 'Scheduled'
            WHEN lower(btrim(r.fixture->>'status')) IN ('completed','finished','ft','final') THEN 'Completed'
            WHEN lower(btrim(r.fixture->>'status')) IN ('cancelled','canceled') THEN 'Cancelled'
            WHEN lower(btrim(r.fixture->>'status')) IN ('live','in_progress') THEN 'Live'
            WHEN lower(btrim(r.fixture->>'status')) IN ('half_time','halftime','ht') THEN 'HalfTime'
          END AS state
        FROM public_content.authoritative_match_routes r
        WHERE r.organization_id IN ('lefteria_fc','lefteria_fc_academy')
          AND r.id=btrim(r.id) AND length(r.id) BETWEEN 1 AND 200 AND r.id !~ '[[:cntrl:]]'
          AND r.fixture->>'organization_id'=r.organization_id AND r.fixture->>'id'=r.id
          AND club.fan_prediction_kickoff(r.fixture->>'match_date',r.fixture->>'match_time') IS NOT NULL
      )
      SELECT page_id,fixture_id,item->>'match_date' AS day,left(item->>'match_time',5) AS kickoff,
        jsonb_build_object('id',fixture_id,'home',item->>'home_team','away',item->>'away_team',
          'date',item->>'match_date','time',left(item->>'match_time',5),'status',state,
          'home_score',CASE WHEN state='Completed' AND item->>'home_score' ~ '^[0-9]{1,3}$'
            AND item->>'away_score' ~ '^[0-9]{1,3}$' THEN (item->>'home_score')::int END,
          'away_score',CASE WHEN state='Completed' AND item->>'home_score' ~ '^[0-9]{1,3}$'
            AND item->>'away_score' ~ '^[0-9]{1,3}$' THEN (item->>'away_score')::int END) AS summary
        FROM source WHERE state IS NOT NULL;
      REVOKE ALL ON footvers.matches FROM PUBLIC;

      CREATE FUNCTION footvers.match_cards(_page text,_staff boolean) RETURNS jsonb
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        WITH items AS (
          SELECT m.summary, s.fixture_id IS NOT NULL AS shared, m.day,m.kickoff,m.fixture_id,
            m.day >= (CURRENT_TIMESTAMP AT TIME ZONE 'Asia/Nicosia')::date::text AS upcoming
            FROM footvers.matches m LEFT JOIN footvers.shared_matches s USING(page_id,fixture_id)
            WHERE m.page_id=_page AND (_staff IS TRUE OR s.fixture_id IS NOT NULL)
        ), ordered AS (
          SELECT summary,shared,row_number() OVER (ORDER BY shared DESC,upcoming DESC,
            CASE WHEN upcoming THEN day END,day DESC,kickoff,fixture_id) AS n FROM items
        )
        SELECT coalesce(jsonb_agg(summary||jsonb_build_object('shared',shared) ORDER BY n),'[]'::jsonb)
          FROM ordered WHERE n<=100
      $f$;

      CREATE FUNCTION club.footvers_page_admin(_digest text,_club text,_edit jsonb) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE actor uuid; source_id text:=_edit->>'page_id'; game text:=_edit->>'fixture_id';
        expected integer; sharing boolean; fields text[]:=ARRAY['page_id','fixture_id','revision','shared'];
      BEGIN
        actor:=club.footvers_operator(_digest,_club);
        IF actor IS NULL OR _club IS DISTINCT FROM 'lefteria_fc'
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF _edit IS NOT NULL THEN
          IF jsonb_typeof(_edit)<>'object' OR NOT (_edit ?& fields) OR _edit-fields<>'{}'::jsonb
            OR jsonb_typeof(_edit->'shared')<>'boolean' OR jsonb_typeof(_edit->'revision')<>'number'
            OR jsonb_typeof(_edit->'fixture_id')<>'string' OR jsonb_typeof(_edit->'page_id')<>'string'
            OR source_id NOT IN ('lefteria_fc','lefteria_fc_academy') OR length(game) NOT BETWEEN 1 AND 200
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          expected:=(_edit->>'revision')::int;
          sharing:=(_edit->>'shared')::boolean;
          IF sharing AND club.footvers_enabled(_club,'posts') IS NOT TRUE
            THEN RAISE EXCEPTION 'paused' USING ERRCODE='42501'; END IF;
          PERFORM 1 FROM footvers.official_pages WHERE id=source_id AND revision=expected FOR UPDATE;
          IF NOT FOUND THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
          IF sharing THEN
            IF NOT EXISTS(SELECT 1 FROM footvers.matches WHERE page_id=source_id AND fixture_id=game)
              OR (SELECT count(*) FROM footvers.shared_matches s JOIN footvers.matches m USING(page_id,fixture_id)
                WHERE s.page_id=source_id)>=100 THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
            INSERT INTO footvers.shared_matches(page_id,fixture_id) VALUES(source_id,game);
          ELSE
            -- Withdrawal remains available after disappearance from the public source.
            DELETE FROM footvers.shared_matches WHERE page_id=source_id AND fixture_id=game;
            IF NOT FOUND THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
          END IF;
          UPDATE footvers.official_pages SET revision=revision+1 WHERE id=source_id;
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,organization_id,
            action,outcome,reason_code,subject_digest)
            VALUES(gen_random_uuid(),'admin',clock_timestamp(),actor,_club,'admin.footvers.fixture','succeeded',
              CASE WHEN sharing THEN 'share' ELSE 'withdraw' END,encode(sha256(convert_to(source_id||'/'||game,'UTF8')),'hex'));
        END IF;
        RETURN (SELECT jsonb_build_object('pages',jsonb_agg(jsonb_build_object(
          'id',p.id,'name',p.name,'description',p.description,'revision',p.revision,
          'followers',(SELECT count(*) FROM footvers.page_follows WHERE page_id=p.id),
          'matches',footvers.match_cards(p.id,true)) ORDER BY p.id)) FROM footvers.official_pages p);
      END $f$;
      REVOKE ALL ON FUNCTION club.footvers_page_admin(text,text,jsonb) FROM PUBLIC;
      """;

    private const string Directory = """
      CREATE FUNCTION footvers.directory(_club text,_id uuid,_edit jsonb) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE page_key text:=_edit->>'page_id'; operation text:=_edit->>'action'; owner_id_value uuid;
        eligible boolean; official boolean; business_key uuid; fields text[]:=ARRAY['page_id','action'];
      BEGIN
        IF _edit IS NOT NULL THEN
          IF NOT (_edit ?& fields) OR _edit-fields<>'{}'::jsonb
            OR jsonb_typeof(_edit->'action')<>'string' OR jsonb_typeof(_edit->'page_id')<>'string'
            OR operation NOT IN ('follow','unfollow','list','unlist')
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          PERFORM pg_advisory_xact_lock(hashtextextended('fan-network/'||_id::text,0));
          official:=page_key IN ('lefteria_fc','lefteria_fc_academy');
          IF NOT official THEN
            business_key:=page_key::uuid;
            IF business_key::text<>page_key THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          ELSIF operation IN ('list','unlist') THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501';
          END IF;
          IF operation='unfollow' THEN
            DELETE FROM footvers.page_follows WHERE page_id=page_key AND fan_id=_id;
          ELSIF operation='unlist' THEN
            PERFORM 1 FROM club.footvers_businesses WHERE club_id=_club AND id=business_key AND owner_id=_id FOR UPDATE;
            IF NOT FOUND THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
            DELETE FROM footvers.directory_opt_ins WHERE business_id=business_key;
          ELSE
            IF EXISTS(SELECT 1 FROM club.fan_network_members WHERE identity_id=_id AND state='suspended')
              THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
            IF NOT official THEN
              SELECT b.owner_id INTO owner_id_value FROM club.footvers_businesses b
                WHERE b.club_id=_club AND b.id=business_key AND b.state='approved' FOR UPDATE;
              IF NOT FOUND OR NOT club.fan_network_active(_id) OR NOT club.fan_network_active(owner_id_value)
                OR club.fan_network_hidden(_id,owner_id_value)
                THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
            END IF;
            IF operation='list' THEN
              IF owner_id_value IS DISTINCT FROM _id THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
              INSERT INTO footvers.directory_opt_ins VALUES(business_key) ON CONFLICT DO NOTHING;
            ELSE
              IF NOT official AND (owner_id_value=_id OR NOT EXISTS(
                SELECT 1 FROM footvers.directory_opt_ins WHERE business_id=business_key))
                THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
              INSERT INTO footvers.page_follows(fan_id,page_id) VALUES(_id,page_key) ON CONFLICT DO NOTHING;
            END IF;
          END IF;
        END IF;
        eligible:=club.fan_network_active(_id) IS TRUE;
        RETURN (
          WITH choices AS (
            SELECT p.id,p.name,p.description,true AS official,false AS owned,true AS listed
              FROM footvers.official_pages p
            UNION ALL
            SELECT b.id::text,b.name,b.description,false,b.owner_id=_id,o.business_id IS NOT NULL
              FROM club.footvers_businesses b LEFT JOIN footvers.directory_opt_ins o ON o.business_id=b.id
              WHERE b.club_id=_club AND b.state='approved'
                AND (b.owner_id=_id OR (eligible AND o.business_id IS NOT NULL AND club.fan_network_active(b.owner_id)
                  AND NOT club.fan_network_hidden(_id,b.owner_id)))
          ), selected AS (
            SELECT c.*,f.page_id IS NOT NULL AS following FROM choices c
              LEFT JOIN footvers.page_follows f ON f.page_id=c.id AND f.fan_id=_id
              ORDER BY c.official DESC,c.owned DESC,(f.page_id IS NOT NULL) DESC,c.id LIMIT 200
          )
          SELECT jsonb_build_object('pages',jsonb_agg(to_jsonb(p)||jsonb_build_object(
            'followers',(SELECT count(*) FROM footvers.page_follows WHERE page_id=p.id),
            'matches',CASE WHEN p.official THEN footvers.match_cards(p.id,false) ELSE '[]'::jsonb END)
            ORDER BY p.official DESC,p.owned DESC,p.following DESC,p.id)) FROM selected p
        );
      END $f$;

      -- Stop a block or mute from resurrecting an old page subscription after removal.
      CREATE FUNCTION footvers.clear_excluded_follows() RETURNS trigger
      LANGUAGE plpgsql SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        DELETE FROM footvers.page_follows f USING club.footvers_businesses b
          WHERE f.business_id=b.id AND b.club_id='lefteria_fc'
            AND ((f.fan_id=NEW.actor AND b.owner_id=NEW.target) OR (f.fan_id=NEW.target AND b.owner_id=NEW.actor));
        RETURN NULL;
      END $f$;
      CREATE TRIGGER footvers_clear_exclusions AFTER INSERT OR UPDATE ON club.fan_network_exclusions
        FOR EACH ROW EXECUTE FUNCTION footvers.clear_excluded_follows();
      """;

    private const string Operations = """
      REVOKE ALL ON ALL FUNCTIONS IN SCHEMA footvers FROM PUBLIC;
      CREATE INDEX footvers_page_action_rate ON audit.security_events(actor_identity_id,occurred_at DESC)
        WHERE action IN ('mobile.footvers.card','mobile.footvers.page');
      CREATE FUNCTION club.footvers_member_page(_sid uuid,_generation bigint,_id uuid,_phone text,_expires timestamptz,
        _club text,_kind text,_peer uuid,_edit jsonb) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE result jsonb;
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_id,_phone,'fan',_expires);
        IF _club IS DISTINCT FROM 'lefteria_fc' OR NOT EXISTS(
          SELECT 1 FROM audit.security_events WHERE actor_realm='mobile' AND device_session_id=_sid
            AND actor_identity_id=_id AND action IN ('mobile.footvers.login','mobile.footvers.exchange')
            AND ((action='mobile.footvers.login' AND outcome='success') OR
                 (action='mobile.footvers.exchange' AND outcome='succeeded')))
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF _edit IS NOT NULL THEN
          IF jsonb_typeof(_edit)<>'object' OR octet_length(_edit::text)>1024 OR _peer IS NOT NULL
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          PERFORM pg_advisory_xact_lock(hashtextextended('footvers/pages/'||_id::text,0));
          IF (SELECT count(*) FROM audit.security_events WHERE actor_identity_id=_id
            AND action IN ('mobile.footvers.card','mobile.footvers.page')
            AND occurred_at>=clock_timestamp()-interval '1 minute')>=40
            THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
        END IF;
        IF _kind='profile' THEN
          RETURN footvers.profile(_sid,_generation,_id,_phone,_expires,_club,_peer,_edit);
        ELSIF _kind='pages' AND _peer IS NULL THEN
          result:=footvers.directory(_club,_id,_edit);
          IF _edit IS NOT NULL THEN
            INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,
              organization_id,action,outcome,reason_code)
              VALUES(gen_random_uuid(),'mobile',clock_timestamp(),_id,_sid,_club,'mobile.footvers.page','succeeded',
                _edit->>'action');
          END IF;
          RETURN result;
        END IF;
        RAISE EXCEPTION 'invalid' USING ERRCODE='22023';
      END $f$;
      REVOKE ALL ON FUNCTION club.footvers_member_page(uuid,bigint,uuid,text,timestamptz,text,text,uuid,jsonb) FROM PUBLIC;
      """;

    private const string Accounting = """
      -- The OS sees totals and anonymous accounting rows only. A dedicated operator
      -- has no method-setting or finance rights. The login and role are checked again
      -- under the same staff authority lock as other administrative actions.
      CREATE FUNCTION club.footvers_finance(_digest text,_club text,_edit jsonb) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE actor uuid; methods club.footvers_method_policy%ROWTYPE;
        fields text[]:=ARRAY['revision','bank_transfer','card'];
      BEGIN
        actor:=club.footvers_operator(_digest,_club);
        IF _club IS DISTINCT FROM 'lefteria_fc' OR NOT EXISTS(
          SELECT 1 FROM identity.admin_accounts WHERE id=actor AND is_active AND role='super_admin')
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF _edit IS NOT NULL THEN
          IF jsonb_typeof(_edit) IS DISTINCT FROM 'object' OR NOT (_edit ?& fields) OR _edit-fields<>'{}'::jsonb
            OR jsonb_typeof(_edit->'revision')<>'number' OR jsonb_typeof(_edit->'bank_transfer')<>'boolean'
            OR jsonb_typeof(_edit->'card')<>'boolean'
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          UPDATE club.footvers_method_policy SET revision=revision+1,bank_transfer=(_edit->>'bank_transfer')::boolean,
            card=(_edit->>'card')::boolean WHERE club_id=_club AND revision=(_edit->>'revision')::int
            RETURNING * INTO methods;
          IF NOT FOUND THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
          INSERT INTO club.footvers_method_history(club_id,revision,bank_transfer,card,changed_by)
            VALUES(_club,methods.revision,methods.bank_transfer,methods.card,actor);
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,organization_id,
            action,outcome,reason_code) VALUES(gen_random_uuid(),'admin',clock_timestamp(),actor,_club,
            'admin.footvers.methods','succeeded','r'||methods.revision);
        ELSE
          SELECT * INTO STRICT methods FROM club.footvers_method_policy WHERE club_id=_club;
        END IF;
        RETURN (
          WITH ledger AS (
            SELECT payment_digest,kind,amount_cents,occurred_at,'unknown'::text AS method
              FROM club.footvers_payment_credits WHERE club_id=_club
            UNION ALL
            SELECT payment_digest,'dedicated',amount_cents,occurred_at,method
              FROM club.footvers_profile_credits WHERE club_id=_club
          ), recent AS (
            SELECT * FROM ledger ORDER BY occurred_at DESC,payment_digest LIMIT 100
          )
          SELECT jsonb_build_object('revision',methods.revision,'bank_transfer',methods.bank_transfer,'card',methods.card,
            'members',(SELECT count(DISTINCT e.actor_identity_id) FROM audit.security_events e
              JOIN identity.mobile_identities f ON f.id=e.actor_identity_id AND f.is_active AND f.role='fan'
              WHERE e.actor_realm='mobile' AND e.action IN ('mobile.footvers.login','mobile.footvers.exchange')
                AND ((e.action='mobile.footvers.login' AND e.outcome='success') OR
                     (e.action='mobile.footvers.exchange' AND e.outcome='succeeded'))),
            'businesses',(SELECT count(*) FROM club.footvers_businesses WHERE club_id=_club AND state='approved'),
            'shared_matches',(SELECT count(*) FROM footvers.shared_matches JOIN footvers.matches USING(page_id,fixture_id)),
            'paid_profiles',(SELECT count(DISTINCT c.fan_id) FROM club.footvers_profile_credits c
              WHERE c.club_id=_club AND c.occurred_at<=clock_timestamp() AND c.paid_until>clock_timestamp()
                AND NOT EXISTS(SELECT 1 FROM club.footvers_payment_reversals r
                  WHERE r.club_id=_club AND r.payment_digest=c.payment_digest)),
            'payments',coalesce(jsonb_agg(jsonb_build_object(
              'reference','FV-'||upper(left(encode(sha256(p.payment_digest),'hex'),20)),
              'kind',p.kind,'amount_cents',p.amount_cents,'paid_at',p.occurred_at,'method',p.method,
              'reversed',EXISTS(SELECT 1 FROM club.footvers_payment_reversals r
                WHERE r.club_id=_club AND r.payment_digest=p.payment_digest))
              ORDER BY p.occurred_at DESC,p.payment_digest),'[]'::jsonb)) FROM recent p
        );
      END $f$;
      REVOKE ALL ON FUNCTION club.footvers_finance(text,text,jsonb) FROM PUBLIC;
      DO $verify$
      BEGIN
        IF (SELECT count(*) FROM footvers.official_pages)<>2 OR EXISTS(SELECT 1 FROM footvers.shared_matches)
          OR EXISTS(SELECT 1 FROM footvers.cards) OR EXISTS(SELECT 1 FROM footvers.directory_opt_ins)
          OR EXISTS(SELECT 1 FROM footvers.page_follows)
          THEN RAISE EXCEPTION 'footvers_initial_state_invalid'; END IF;
      END $verify$;
      """;

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      -- Destructive rollback could lose revocations and revive a paid feature.
      DO $protect$ BEGIN RAISE EXCEPTION 'footvers_pages_require_forward_recovery'; END $protect$;
      """);
}
