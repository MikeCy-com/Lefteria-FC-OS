namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FanSocialDistribution
{
    private const string Distribution = """
      CREATE FUNCTION club.fan_social_distribution(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,_expires timestamptz,
        _action text,_post uuid,_revision integer,_enabled boolean,_ref uuid)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE source club.fan_community_posts%ROWTYPE;settings club.fan_social_choices%ROWTYPE;link_id uuid;changed integer;
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        IF _action='resolve' THEN
          -- A reference locates one published revision. It never grants access to the viewer.
          RETURN (SELECT club.fan_social_post_view(p,_id) FROM club.fan_social_links l
            JOIN club.fan_community_posts p ON p.id=l.post_id AND p.revision=l.post_revision
            LEFT JOIN club.fan_social_choices c ON c.fan_id=p.author_id
            WHERE l.reference=_ref AND coalesce(c.sharing,true) AND club.fan_social_open_source(_id,p));
        END IF;
        IF _action IS NULL OR _action NOT IN ('repost','save','share') OR _post IS NULL OR _revision IS NULL OR _revision<1
          OR _enabled IS NULL OR (_action='share' AND NOT _enabled) THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-social/post/'||_post::text,0));
        SELECT * INTO source FROM club.fan_community_posts p WHERE p.id=_post AND p.deleted_at IS NULL FOR SHARE;
        IF source.id IS NULL OR NOT club.fan_social_visible(_id,_post) THEN RETURN NULL; END IF;
        IF source.revision<>_revision THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
        IF source.publication_state<>'published' OR source.published_revision IS DISTINCT FROM _revision
          OR source.audience='private' THEN RETURN NULL; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-social/choices/'||source.author_id::text,0));
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-social/distribute/'||_id::text,0));
        SELECT * INTO settings FROM club.fan_social_choices WHERE fan_id=source.author_id;
        IF _enabled AND _action IN ('repost','share') THEN
          IF NOT club.fan_network_active(_id) OR NOT club.fan_social_open_source(_id,source) OR
            (_action='repost' AND (source.author_id=_id OR NOT coalesce(settings.reposts,true))) OR
            (_action='share' AND NOT coalesce(settings.sharing,true)) THEN RETURN NULL; END IF;
        END IF;
        IF _action='share' THEN
          SELECT reference INTO link_id FROM club.fan_social_links WHERE post_id=_post AND post_revision=_revision;
          IF link_id IS NOT NULL THEN RETURN jsonb_build_object('reference',link_id); END IF;
        ELSIF _enabled AND EXISTS(SELECT 1 FROM club.fan_social_marks WHERE fan_id=_id AND post_id=_post
          AND kind=_action AND post_revision=_revision) THEN
          RETURN club.fan_social_post_view(source,_id);
        END IF;
        IF _enabled AND (SELECT count(*) FROM audit.security_events WHERE actor_identity_id=_id
          AND action='mobile.fan.social' AND reason_code='social_'||_action AND occurred_at>=clock_timestamp()-interval '1 hour')
          >= (CASE WHEN _action='repost' THEN 30 ELSE 120 END)
          THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
        IF _action='share' THEN
          INSERT INTO club.fan_social_links(post_id,post_revision) VALUES(_post,_revision)
            ON CONFLICT(post_id) DO UPDATE SET post_revision=excluded.post_revision,reference=excluded.reference RETURNING reference INTO link_id;
        ELSIF _enabled THEN
          INSERT INTO club.fan_social_marks(fan_id,kind,post_id,post_revision) VALUES(_id,_action,_post,_revision)
            ON CONFLICT(fan_id,kind,post_id) DO UPDATE SET post_revision=excluded.post_revision,created_at=excluded.created_at;
        ELSE
          DELETE FROM club.fan_social_marks WHERE fan_id=_id AND kind=_action AND post_id=_post;
        END IF;
        GET DIAGNOSTICS changed=ROW_COUNT;
        IF changed>0 THEN
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,reason_code)
            VALUES(gen_random_uuid(),'mobile',clock_timestamp(),_id,_sid,'mobile.fan.social','succeeded',
              CASE WHEN _enabled THEN 'social_' ELSE 'undo_' END||_action);
        END IF;
        IF _action='share' THEN RETURN jsonb_build_object('reference',link_id); END IF;
        RETURN club.fan_social_post_view(source,_id);
      END $f$;
      """;
}
