using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261208143000_OfficialFanReels")]
public sealed class OfficialFanReels : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE club.official_fan_reels (
          id uuid PRIMARY KEY,
          organization_id text NOT NULL CHECK (organization_id IN ('lefteria_fc','lefteria_fc_academy')),
          title text NOT NULL CHECK (length(title) BETWEEN 1 AND 120),
          caption text NOT NULL CHECK (length(caption)<=1000),
          provider text NOT NULL CHECK (provider IN ('direct','youtube','instagram','facebook','tiktok')),
          media_url text NOT NULL CHECK (length(media_url) BETWEEN 1 AND 2048),
          revision integer NOT NULL DEFAULT 1 CHECK (revision>0),
          published jsonb, published_at timestamptz, updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),
          CHECK ((published IS NULL)=(published_at IS NULL))
        );
        CREATE INDEX official_fan_reels_feed ON club.official_fan_reels(published_at DESC,id DESC) WHERE published IS NOT NULL;
        CREATE TABLE club.official_reel_likes (
          reel_id uuid NOT NULL REFERENCES club.official_fan_reels ON DELETE CASCADE,
          fan_id uuid NOT NULL REFERENCES identity.mobile_identities ON DELETE CASCADE,
          PRIMARY KEY(reel_id,fan_id)
        );
        CREATE TABLE club.official_reel_comments (
          id uuid PRIMARY KEY, reel_id uuid NOT NULL REFERENCES club.official_fan_reels ON DELETE CASCADE,
          fan_id uuid NOT NULL REFERENCES identity.mobile_identities ON DELETE CASCADE,
          parent_id uuid, body text NOT NULL CHECK(length(body) BETWEEN 1 AND 1000),
          state text NOT NULL DEFAULT 'pending' CHECK(state IN ('pending','approved','removed')),
          created_at timestamptz NOT NULL DEFAULT clock_timestamp(), UNIQUE(reel_id,id),
          FOREIGN KEY(reel_id,parent_id) REFERENCES club.official_reel_comments(reel_id,id) ON DELETE CASCADE
        );
        CREATE INDEX official_reel_comment_feed ON club.official_reel_comments(reel_id,parent_id,created_at,id);
        CREATE INDEX official_reel_comment_rate ON club.official_reel_comments(fan_id,created_at DESC);
        ALTER TABLE club.official_fan_reels ENABLE ROW LEVEL SECURITY;
        ALTER TABLE club.official_reel_likes ENABLE ROW LEVEL SECURITY;
        ALTER TABLE club.official_reel_comments ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON club.official_fan_reels,club.official_reel_likes,club.official_reel_comments FROM PUBLIC;

        -- A removed, restricted or unapproved ancestor also hides its descendants.
        CREATE FUNCTION club.visible_reel_comments(_reel uuid,_fan uuid)
        RETURNS SETOF club.official_reel_comments
        LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $visible$
          WITH RECURSIVE eligible AS MATERIALIZED (
            SELECT c.* FROM club.official_reel_comments c WHERE c.reel_id=_reel AND
              (c.state='approved' OR c.state='pending' AND c.fan_id=_fan) AND
              (c.fan_id=_fan OR NOT club.fan_network_hidden(_fan,c.fan_id) AND NOT EXISTS(
                SELECT 1 FROM club.fan_network_members n WHERE n.identity_id=c.fan_id AND n.state='suspended'))
          ), tree AS (
            SELECT * FROM eligible WHERE parent_id IS NULL
            UNION ALL
            SELECT c.* FROM eligible c JOIN tree p ON p.id=c.parent_id AND p.state='approved'
          ) SELECT * FROM tree
        $visible$;
        CREATE FUNCTION club.reel_comment_payload(_c club.official_reel_comments,_fan uuid) RETURNS jsonb
        LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $payload$
          SELECT jsonb_build_object('id',_c.id,'parent_id',_c.parent_id,'body',_c.body,'created_at',_c.created_at,
            'state',_c.state,'own',_c.fan_id=_fan,'author_name',coalesce((
              SELECT n.submitted_name FROM club.fan_network_members n WHERE n.identity_id=_c.fan_id AND
                n.discoverable AND club.fan_network_active(n.identity_id)
            ),'Φίλαθλος'))
        $payload$;

        CREATE FUNCTION club.fan_reel_action(_sid uuid,_generation bigint,_fan uuid,_phone text,_role text,
          _expires timestamptz,_action text,_reel uuid,_comment uuid,_parent uuid,_body text,_liked boolean,_offset integer)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $mobile$
        DECLARE entries jsonb; more boolean; comment_row club.official_reel_comments%ROWTYPE;
        BEGIN
          IF _role IS DISTINCT FROM 'fan' THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
          IF _sid IS NULL OR _sid='00000000-0000-0000-0000-000000000000' OR _generation IS NULL OR _generation<0
             THEN RAISE EXCEPTION 'invalid session' USING ERRCODE='42501'; END IF;
          IF _generation>0 OR EXISTS(SELECT 1 FROM identity.training_mobile_sessions WHERE device_session_id=_sid) THEN
            PERFORM identity.assert_training_mobile_session(_sid,_generation,_fan,_phone,_role,_expires);
          ELSE
            PERFORM club.lock_potm_fan(_fan,_phone,_role,_expires);
          END IF;
          IF _offset IS NULL OR _offset NOT BETWEEN 0 AND 10000 THEN RAISE EXCEPTION 'offset' USING ERRCODE='22023'; END IF;
          IF _action='list' THEN
            SELECT coalesce(jsonb_agg(entry ORDER BY stamp DESC,id DESC) FILTER(WHERE rn<=20),'[]'),count(*)>20 INTO entries,more FROM (
              SELECT r.*,row_number() OVER(ORDER BY stamp DESC,id DESC) rn FROM (
                SELECT r.id,r.published_at stamp,r.published||jsonb_build_object('id',r.id,'organization_id',r.organization_id,
                  'published_at',r.published_at,'liked',EXISTS(SELECT 1 FROM club.official_reel_likes l WHERE l.reel_id=r.id AND l.fan_id=_fan),
                  'likes_count',(SELECT count(*) FROM club.official_reel_likes l WHERE l.reel_id=r.id),
                  'comments_count',(SELECT count(*) FROM club.visible_reel_comments(r.id,_fan))) entry
                FROM club.official_fan_reels r WHERE r.published IS NOT NULL
                ORDER BY r.published_at DESC,r.id DESC LIMIT 21 OFFSET _offset) r) page;
            RETURN jsonb_build_object('items',entries,'next_offset',CASE WHEN more AND _offset<10000 THEN _offset+20 END);
          END IF;
          PERFORM 1 FROM club.official_fan_reels WHERE id=_reel AND published IS NOT NULL FOR SHARE;
          IF NOT FOUND THEN RETURN NULL; END IF;
          IF _action='comments' THEN
            SELECT coalesce(jsonb_agg(entry ORDER BY stamp,id) FILTER(WHERE rn<=50),'[]'),count(*)>50 INTO entries,more FROM (
              SELECT page.*,row_number() OVER(ORDER BY stamp,id) rn FROM (
                SELECT c.id,c.created_at stamp,club.reel_comment_payload(c,_fan) entry
                FROM club.visible_reel_comments(_reel,_fan) c ORDER BY created_at,id LIMIT 51 OFFSET _offset) page) listed;
            RETURN jsonb_build_object('items',entries,'next_offset',CASE WHEN more AND _offset<10000 THEN _offset+50 END);
          END IF;
          PERFORM pg_advisory_xact_lock(hashtextextended('fan-reels/'||_fan::text,0));
          IF _action='like' AND _liked IS NOT NULL THEN
            IF _liked THEN INSERT INTO club.official_reel_likes VALUES(_reel,_fan) ON CONFLICT DO NOTHING;
            ELSE DELETE FROM club.official_reel_likes WHERE reel_id=_reel AND fan_id=_fan; END IF;
            RETURN jsonb_build_object('liked',_liked,'likes_count',(SELECT count(*) FROM club.official_reel_likes WHERE reel_id=_reel));
          END IF;
          SELECT * INTO comment_row FROM club.official_reel_comments WHERE reel_id=_reel AND id=_comment FOR UPDATE;
          IF _action='remove' THEN
            IF comment_row.id IS NULL OR comment_row.fan_id<>_fan THEN RETURN NULL; END IF;
            UPDATE club.official_reel_comments SET state='removed' WHERE id=_comment;
            RETURN 'true';
          END IF;
          IF _action IS DISTINCT FROM 'comment' OR _comment IS NULL OR _body IS NULL OR length(btrim(_body)) NOT BETWEEN 1 AND 1000
             OR translate(_body,chr(10)||chr(13)||chr(9),'') ~ '[[:cntrl:]]' THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
          IF EXISTS(SELECT 1 FROM club.fan_network_members WHERE identity_id=_fan AND state='suspended') THEN
            RAISE EXCEPTION 'suspended' USING ERRCODE='42501'; END IF;
          IF _parent IS NOT NULL AND NOT EXISTS(SELECT 1 FROM club.visible_reel_comments(_reel,_fan) WHERE id=_parent AND state='approved')
            THEN RETURN NULL; END IF;
          IF comment_row.id IS NOT NULL THEN
            IF comment_row.fan_id=_fan AND comment_row.parent_id IS NOT DISTINCT FROM _parent AND comment_row.body=btrim(_body)
               AND comment_row.state<>'removed' THEN RETURN club.reel_comment_payload(comment_row,_fan); END IF;
            RAISE EXCEPTION 'conflict' USING ERRCODE='40001';
          END IF;
          IF (SELECT count(*) FROM club.official_reel_comments WHERE fan_id=_fan AND created_at>clock_timestamp()-interval '1 hour')>=30
             THEN RAISE EXCEPTION 'limit' USING ERRCODE='P0429'; END IF;
          INSERT INTO club.official_reel_comments(id,reel_id,fan_id,parent_id,body) VALUES(_comment,_reel,_fan,_parent,btrim(_body))
            RETURNING * INTO comment_row;
          RETURN club.reel_comment_payload(comment_row,_fan);
        END $mobile$;
        REVOKE ALL ON FUNCTION club.visible_reel_comments(uuid,uuid),club.reel_comment_payload(club.official_reel_comments,uuid),
          club.fan_reel_action(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,text,boolean,integer) FROM PUBLIC;

        CREATE FUNCTION club.manage_fan_reels(_digest text,_owner text,_action text,_reel uuid,_comment uuid,
          _version integer,_title text,_caption text,_provider text,_url text,_offset integer)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $admin$
        DECLARE actor uuid; sid uuid; admin_role text; row_data club.official_fan_reels%ROWTYPE;
          prior_state text; entries jsonb; more boolean;
        BEGIN
          IF _owner IS NULL OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy') OR _offset IS NULL OR _offset NOT BETWEEN 0 AND 10000
             THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
          BEGIN PERFORM identity.lock_admin_club_authority(_digest,_owner);
          EXCEPTION WHEN raise_exception THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END;
          SELECT a.id,s.id,a.role INTO actor,sid,admin_role FROM identity.admin_sessions s
            JOIN identity.admin_accounts a ON a.id=s.admin_account_id
            JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=_owner
            WHERE s.token_digest=_digest AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
              AND a.is_active AND NOT a.invite_pending AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL;
          IF admin_role IS NULL OR admin_role NOT IN ('super_admin','manager','editor','marketing')
             OR _action IN ('publish','withdraw','comments','approve','remove') AND admin_role NOT IN ('super_admin','manager')
             THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
          IF _action='list' THEN
            SELECT coalesce(jsonb_agg(entry ORDER BY stamp DESC,id DESC) FILTER(WHERE rn<=20),'[]'),count(*)>20 INTO entries,more FROM (
              SELECT p.*,row_number() OVER(ORDER BY stamp DESC,id DESC) rn FROM (
                SELECT id,updated_at stamp,jsonb_build_object('id',id,'title',title,'caption',caption,'provider',provider,'media_url',media_url,
                  'revision',revision,'published_at',published_at,'published_matches_draft',
                  published=jsonb_build_object('title',title,'caption',caption,'provider',provider,'media_url',media_url)) entry
                  FROM club.official_fan_reels WHERE organization_id=_owner ORDER BY updated_at DESC,id DESC LIMIT 21 OFFSET _offset) p) page;
            RETURN jsonb_build_object('items',entries,'next_offset',CASE WHEN more AND _offset<10000 THEN _offset+20 END);
          END IF;
          SELECT * INTO row_data FROM club.official_fan_reels WHERE id=_reel AND organization_id=_owner FOR UPDATE;
          IF _action='draft' THEN
            IF _title IS NULL OR length(btrim(_title)) NOT BETWEEN 1 AND 120 OR _title~'[[:cntrl:]]' OR
               _caption IS NULL OR length(_caption)>1000 OR translate(_caption,chr(10)||chr(13)||chr(9),'')~'[[:cntrl:]]' OR
               _url IS NULL OR length(_url)>2048 OR _provider IS NULL OR NOT (CASE _provider
                 WHEN 'direct' THEN _url ~ '^https://(www\.|media\.)?lefteriafc\.cy/(media|uploads/reels|club)/[a-zA-Z0-9_./-]+\.(mp4|webm)$' AND _url !~ '/\.\.?/'
                 WHEN 'youtube' THEN _url ~ '^https://www\.youtube\.com/watch\?v=[a-zA-Z0-9_-]{11}$'
                 WHEN 'instagram' THEN _url ~ '^https://www\.instagram\.com/reel/[a-zA-Z0-9_-]{1,80}/$'
                 WHEN 'tiktok' THEN _url ~ '^https://www\.tiktok\.com/@[a-zA-Z0-9_.]{1,32}/video/[0-9]{5,25}$'
                 WHEN 'facebook' THEN _url ~ '^https://www\.facebook\.com/reel/[0-9]{5,25}/$'
                 ELSE false END)
              THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
            IF row_data.id IS NULL THEN
              IF _version IS DISTINCT FROM 0 THEN RETURN NULL; END IF;
              INSERT INTO club.official_fan_reels(id,organization_id,title,caption,provider,media_url)
                VALUES(_reel,_owner,btrim(_title),_caption,_provider,_url);
            ELSE
              IF _version IS DISTINCT FROM row_data.revision THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
              UPDATE club.official_fan_reels SET title=btrim(_title),caption=_caption,provider=_provider,media_url=_url,
                revision=revision+1,updated_at=clock_timestamp() WHERE id=_reel;
            END IF;
          ELSIF row_data.id IS NULL THEN RETURN NULL;
          ELSIF _action IN ('publish','withdraw') THEN
            IF _version IS DISTINCT FROM row_data.revision THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
            UPDATE club.official_fan_reels SET published=CASE WHEN _action='publish' THEN jsonb_build_object(
              'title',title,'caption',caption,'provider',provider,'media_url',media_url) END,
              published_at=CASE WHEN _action='publish' THEN clock_timestamp() END,revision=revision+1,updated_at=clock_timestamp() WHERE id=_reel;
          ELSIF _action='comments' THEN
            SELECT coalesce(jsonb_agg(entry ORDER BY pending DESC,stamp,id) FILTER(WHERE rn<=50),'[]'),count(*)>50 INTO entries,more FROM (
              SELECT p.*,row_number() OVER(ORDER BY pending DESC,stamp,id) rn FROM (
                SELECT c.id,c.created_at stamp,c.state='pending' pending,
                  jsonb_build_object('id',c.id,'parent_id',c.parent_id,'body',c.body,'created_at',c.created_at,'state',c.state) entry
                FROM club.official_reel_comments c WHERE c.reel_id=_reel AND c.state<>'removed'
                ORDER BY pending DESC,stamp,c.id LIMIT 51 OFFSET _offset) p) page;
            RETURN jsonb_build_object('items',entries,'next_offset',CASE WHEN more AND _offset<10000 THEN _offset+50 END);
          ELSIF _action IN ('approve','remove') THEN
            SELECT state INTO prior_state FROM club.official_reel_comments WHERE reel_id=_reel AND id=_comment FOR UPDATE;
            IF prior_state IS NULL THEN RETURN NULL; END IF;
            IF prior_state='removed' THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
            UPDATE club.official_reel_comments SET state=CASE WHEN _action='approve' THEN 'approved' ELSE 'removed' END WHERE id=_comment;
          ELSE RAISE EXCEPTION 'action' USING ERRCODE='22023';
          END IF;
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,organization_id,action,outcome,reason_code)
            VALUES(gen_random_uuid(),'admin',clock_timestamp(),actor,sid,_owner,'admin.fan_reels.'||_action,'succeeded','official_reels');
          RETURN jsonb_build_object('updated',true);
        END $admin$;
        REVOKE ALL ON FUNCTION club.manage_fan_reels(text,text,text,uuid,uuid,integer,text,text,text,text,integer) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP FUNCTION club.manage_fan_reels(text,text,text,uuid,uuid,integer,text,text,text,text,integer);
        DROP FUNCTION club.fan_reel_action(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,text,boolean,integer);
        DROP FUNCTION club.reel_comment_payload(club.official_reel_comments,uuid),club.visible_reel_comments(uuid,uuid);
        DROP TABLE club.official_reel_comments,club.official_reel_likes,club.official_fan_reels;
        """);
}
