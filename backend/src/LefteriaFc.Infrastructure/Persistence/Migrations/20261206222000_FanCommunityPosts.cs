using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261206222000_FanCommunityPosts")]
public sealed class FanCommunityPosts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE club.fan_community_posts (
        id uuid PRIMARY KEY,
        author_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE CASCADE,
        body text NOT NULL CHECK (length(body)<=2000),
        revision integer NOT NULL CHECK (revision>0),
        created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        changed_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        deleted_at timestamptz,
        tags text[] NOT NULL DEFAULT ARRAY[]::text[] CHECK (cardinality(tags)<=20)
      );
      CREATE INDEX fan_community_posts_author ON club.fan_community_posts(author_id, created_at DESC, id DESC) WHERE deleted_at IS NULL;
      CREATE TABLE club.fan_community_post_images (
        post_id uuid NOT NULL REFERENCES club.fan_community_posts(id) ON DELETE CASCADE,
        slot smallint NOT NULL CHECK(slot BETWEEN 1 AND 4),
        sanitized_jpeg bytea NOT NULL CHECK(octet_length(sanitized_jpeg) BETWEEN 4 AND 1048576),
        PRIMARY KEY(post_id,slot)
      );
      ALTER TABLE club.fan_community_posts ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.fan_community_post_images ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.fan_community_posts,club.fan_community_post_images FROM PUBLIC;

      CREATE FUNCTION club.fan_owner_post_view(_post club.fan_community_posts) RETURNS jsonb
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $view$
        SELECT jsonb_build_object('id',_post.id,'body',_post.body,'tags',_post.tags,'revision',_post.revision,
          'created_at',_post.created_at,'changed_at',_post.changed_at,'audience','private',
          'images',coalesce((SELECT jsonb_agg(slot ORDER BY slot) FROM club.fan_community_post_images WHERE post_id=_post.id),'[]'::jsonb));
      $view$;
      REVOKE ALL ON FUNCTION club.fan_owner_post_view(club.fan_community_posts) FROM PUBLIC;

      CREATE FUNCTION club.fan_owner_posts(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,
        _expires timestamptz,_action text,_post uuid,_version integer,_body text,_tag text,_offset integer,
        _slot integer,_image bytea) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $posts$
      DECLARE item club.fan_community_posts%ROWTYPE; occurred timestamptz:=clock_timestamp(); new_tags text[];
        items jsonb; more boolean; image_count integer;
      BEGIN
        IF _role IS DISTINCT FROM 'fan' THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_id,_phone,_role,_expires);
        IF _action IS NULL OR _action NOT IN ('list','read','create','edit','delete','attach','detach') THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        IF _action='list' THEN
          IF _offset IS NULL OR _offset NOT BETWEEN 0 AND 10000 OR (_tag IS NOT NULL AND length(_tag) NOT BETWEEN 1 AND 64)
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          SELECT coalesce(jsonb_agg(entry ORDER BY rn) FILTER(WHERE rn<=20),'[]'::jsonb),count(*)>20 INTO items,more
          FROM (SELECT club.fan_owner_post_view(p::club.fan_community_posts) AS entry,row_number() OVER(ORDER BY p.created_at DESC,p.id DESC) AS rn
            FROM (SELECT * FROM club.fan_community_posts WHERE author_id=_id AND deleted_at IS NULL
              AND (_tag IS NULL OR lower(_tag)=ANY(tags)) ORDER BY created_at DESC,id DESC OFFSET _offset LIMIT 21) p) listed;
          RETURN jsonb_build_object('items',items,'next_offset',CASE WHEN more AND _offset<10000 THEN _offset+20 END);
        END IF;
        IF _post IS NULL THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        IF _action<>'read' THEN PERFORM pg_advisory_xact_lock(hashtextextended('fan-posts/'||_id::text,0)); END IF;
        SELECT * INTO item FROM club.fan_community_posts WHERE id=_post AND author_id=_id AND deleted_at IS NULL;
        IF _action='read' THEN RETURN CASE WHEN item.id IS NULL THEN NULL ELSE club.fan_owner_post_view(item) END; END IF;
        IF _action IN ('create','edit') THEN
          IF _body IS NULL OR length(btrim(_body)) NOT BETWEEN 1 AND 2000 OR translate(_body,chr(10)||chr(13)||chr(9),'') ~ '[[:cntrl:]]'
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          SELECT coalesce(array_agg(tag ORDER BY tag),ARRAY[]::text[]) INTO new_tags FROM
            (SELECT DISTINCT lower(matches[1]) AS tag FROM regexp_matches(_body,'#([[:alnum:]_]{1,64})','g') AS capture(matches) LIMIT 21) s;
          IF cardinality(new_tags)>20 THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        END IF;
        IF _action='create' THEN
          IF _version IS DISTINCT FROM 0 THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
          IF item.id IS NOT NULL THEN
            IF item.body=_body AND item.revision=1 THEN RETURN club.fan_owner_post_view(item); END IF;
            RAISE EXCEPTION 'conflict' USING ERRCODE='40001';
          END IF;
          IF (SELECT count(*) FROM club.fan_community_posts WHERE author_id=_id AND created_at>=occurred-interval '1 hour')>=10
            THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
          INSERT INTO club.fan_community_posts(id,author_id,body,revision,tags) VALUES(_post,_id,_body,1,new_tags) RETURNING * INTO item;
        ELSE
          IF item.id IS NULL THEN RETURN NULL; END IF;
          IF _version IS DISTINCT FROM item.revision THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
          IF _action='edit' THEN
            UPDATE club.fan_community_posts SET body=_body,tags=new_tags,revision=revision+1,changed_at=occurred WHERE id=item.id RETURNING * INTO item;
          ELSIF _action='delete' THEN
            DELETE FROM club.fan_community_post_images WHERE post_id=item.id;
            UPDATE club.fan_community_posts SET body='',tags=ARRAY[]::text[],deleted_at=occurred,changed_at=occurred,revision=revision+1 WHERE id=item.id;
          ELSE
            IF _slot IS NULL OR _slot NOT BETWEEN 1 AND 4 THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
            IF _action='attach' THEN
              IF NOT club.fan_community_adult(_id) THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
              IF _image IS NULL OR octet_length(_image) NOT BETWEEN 4 AND 1048576
                OR substring(_image FROM 1 FOR 2)<>decode('ffd8','hex')
                OR substring(_image FROM octet_length(_image)-1 FOR 2)<>decode('ffd9','hex') THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
              IF (SELECT count(*) FROM audit.security_events WHERE actor_identity_id=_id AND action='mobile.fan.post' AND reason_code='attach' AND occurred_at>=occurred-interval '24 hours')>=8
                THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
              SELECT count(*) INTO image_count FROM club.fan_community_post_images im JOIN club.fan_community_posts fp ON im.post_id=fp.id WHERE fp.author_id=_id;
              IF image_count>=500 AND NOT EXISTS(SELECT 1 FROM club.fan_community_post_images WHERE post_id=item.id AND slot=_slot)
                THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
              INSERT INTO club.fan_community_post_images(post_id,slot,sanitized_jpeg) VALUES(item.id,_slot,_image)
                ON CONFLICT(post_id,slot) DO UPDATE SET sanitized_jpeg=EXCLUDED.sanitized_jpeg;
            ELSE
              DELETE FROM club.fan_community_post_images WHERE post_id=item.id AND slot=_slot;
            END IF;
            UPDATE club.fan_community_posts SET revision=revision+1,changed_at=occurred WHERE id=item.id RETURNING * INTO item;
          END IF;
        END IF;
        INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,reason_code)
          VALUES(gen_random_uuid(),'mobile',occurred,_id,_sid,'mobile.fan.post','succeeded',_action);
        IF _action='delete' THEN RETURN jsonb_build_object('deleted',true); END IF;
        RETURN club.fan_owner_post_view(item);
      END $posts$;
      REVOKE ALL ON FUNCTION club.fan_owner_posts(uuid,bigint,uuid,text,text,timestamptz,text,uuid,integer,text,text,integer,integer,bytea) FROM PUBLIC;

      CREATE FUNCTION club.fan_owner_post_image(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,_expires timestamptz,_post uuid,_slot integer)
      RETURNS bytea LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $image$
      BEGIN
        IF _role IS DISTINCT FROM 'fan' THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_id,_phone,_role,_expires);
        IF NOT club.fan_community_adult(_id) THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
        RETURN (SELECT im.sanitized_jpeg FROM club.fan_community_post_images im JOIN club.fan_community_posts p ON p.id=im.post_id
          WHERE p.id=_post AND p.author_id=_id AND p.deleted_at IS NULL AND im.slot=_slot);
      END $image$;
      REVOKE ALL ON FUNCTION club.fan_owner_post_image(uuid,bigint,uuid,text,text,timestamptz,uuid,integer) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      LOCK TABLE club.fan_community_posts IN ACCESS EXCLUSIVE MODE;
      DO $rollback$ BEGIN
        IF EXISTS(SELECT 1 FROM club.fan_community_posts) THEN RAISE EXCEPTION 'Stored fan posts require forward recovery'; END IF;
      END $rollback$;
      DROP FUNCTION club.fan_owner_post_image(uuid,bigint,uuid,text,text,timestamptz,uuid,integer);
      DROP FUNCTION club.fan_owner_posts(uuid,bigint,uuid,text,text,timestamptz,text,uuid,integer,text,text,integer,integer,bytea);
      DROP FUNCTION club.fan_owner_post_view(club.fan_community_posts);
      DROP TABLE club.fan_community_post_images;
      DROP TABLE club.fan_community_posts;
      """);
}
