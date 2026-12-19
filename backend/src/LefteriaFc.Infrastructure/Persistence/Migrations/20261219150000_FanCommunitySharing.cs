using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261219150000_FanCommunitySharing")]
public sealed partial class FanCommunitySharing : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Schema);
        migrationBuilder.Sql(Posts);
        migrationBuilder.Sql(Network);
        migrationBuilder.Sql(Video);
        migrationBuilder.Sql(Moderation);
        migrationBuilder.Sql(LegacyIsolation);
        migrationBuilder.Sql("""
          DO $grants$ DECLARE f record; BEGIN
            FOR f IN SELECT p.oid::regprocedure AS signature FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
              WHERE n.nspname='club' AND (p.proname LIKE 'fan_social_%' OR p.proname IN
                ('enqueue_fan_video','claim_fan_video','finish_fan_video'))
            LOOP EXECUTE 'REVOKE ALL ON FUNCTION '||f.signature||' FROM PUBLIC'; END LOOP;
          END $grants$;
          """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Community ownership, moderation and delivery evidence must never be
      -- erased as a side effect of a software rollback. Roll back application
      -- binaries while retaining this additive schema, or forward-recover.
      DO $protect$ BEGIN
        RAISE EXCEPTION 'fan_social_requires_forward_recovery_preserve_private_and_published_history';
      END $protect$;
      """);

    private const string Schema = """
      ALTER TABLE club.fan_community_posts
        ADD COLUMN audience text NOT NULL DEFAULT 'private' CHECK(audience IN ('private','followers','friends','public')),
        ADD COLUMN publication_state text NOT NULL DEFAULT 'draft' CHECK(publication_state IN ('draft','pending','published','rejected')),
        ADD COLUMN published_revision integer,
        ADD COLUMN published_at timestamptz,
        ADD COLUMN video_id uuid;
      CREATE INDEX fan_shared_posts_feed ON club.fan_community_posts(published_at DESC,id DESC)
        WHERE publication_state='published' AND deleted_at IS NULL;
      CREATE TABLE club.fan_social_target_follows(
        fan_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE CASCADE,
        kind text NOT NULL CHECK(kind IN ('official','player')),target_id text NOT NULL,
        created_at timestamptz NOT NULL DEFAULT clock_timestamp(),PRIMARY KEY(fan_id,kind,target_id));
      CREATE TABLE club.fan_social_player_links(
        player_id text PRIMARY KEY REFERENCES club.players(id) ON DELETE CASCADE,
        fan_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE CASCADE,
        created_at timestamptz NOT NULL DEFAULT clock_timestamp());
      CREATE TABLE club.fan_social_likes(
        post_id uuid NOT NULL REFERENCES club.fan_community_posts(id) ON DELETE CASCADE,
        fan_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE CASCADE,PRIMARY KEY(post_id,fan_id));
      CREATE TABLE club.fan_social_comments(
        id uuid PRIMARY KEY,post_id uuid NOT NULL REFERENCES club.fan_community_posts(id) ON DELETE CASCADE,
        fan_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE CASCADE,
        parent_id uuid REFERENCES club.fan_social_comments(id),body text NOT NULL CHECK(length(btrim(body)) BETWEEN 1 AND 1000),
        state text NOT NULL DEFAULT 'pending' CHECK(state IN ('pending','approved','removed')),
        created_at timestamptz NOT NULL DEFAULT clock_timestamp());
      CREATE INDEX fan_social_comments_post ON club.fan_social_comments(post_id,created_at,id);
      CREATE TABLE club.fan_social_video_jobs(
        id uuid PRIMARY KEY,post_id uuid NOT NULL REFERENCES club.fan_community_posts(id) ON DELETE CASCADE,
        author_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE CASCADE,
        post_revision integer NOT NULL,source_content_type text NOT NULL CHECK(source_content_type IN ('video/mp4','video/webm','video/quicktime')),
        source_size integer NOT NULL CHECK(source_size BETWEEN 1 AND 52428800),source_sha256 bytea NOT NULL CHECK(octet_length(source_sha256)=32),
        state text NOT NULL DEFAULT 'quarantined' CHECK(state IN ('quarantined','processing','ready','rejected','discarded')),
        attempts integer NOT NULL DEFAULT 0 CHECK(attempts BETWEEN 0 AND 3),lease_token uuid,lease_expires_at timestamptz,
        created_at timestamptz NOT NULL DEFAULT clock_timestamp(),finished_at timestamptz,
        CONSTRAINT fan_video_lease CHECK(
          state='processing' AND lease_token IS NOT NULL AND lease_expires_at IS NOT NULL AND finished_at IS NULL OR
          state='quarantined' AND lease_token IS NULL AND lease_expires_at IS NULL AND finished_at IS NULL OR
          state IN ('ready','rejected','discarded') AND lease_token IS NULL AND lease_expires_at IS NULL AND finished_at IS NOT NULL));
      CREATE INDEX fan_video_work_queue ON club.fan_social_video_jobs(created_at,id)
        WHERE state IN ('quarantined','processing');
      CREATE INDEX fan_video_author_admission ON club.fan_social_video_jobs(author_id,created_at DESC);
      ALTER TABLE club.fan_community_posts ADD CONSTRAINT fan_post_video
        FOREIGN KEY(video_id) REFERENCES club.fan_social_video_jobs(id) ON DELETE SET NULL;
      CREATE TABLE club.fan_social_video_sources(
        job_id uuid PRIMARY KEY REFERENCES club.fan_social_video_jobs(id) ON DELETE CASCADE,
        source_bytes bytea NOT NULL CHECK(octet_length(source_bytes) BETWEEN 1 AND 52428800));
      CREATE TABLE club.fan_social_video_results(
        job_id uuid PRIMARY KEY REFERENCES club.fan_social_video_jobs(id) ON DELETE CASCADE,
        mp4 bytea NOT NULL CHECK(octet_length(mp4) BETWEEN 12 AND 26214400),
        thumbnail bytea NOT NULL CHECK(octet_length(thumbnail) BETWEEN 4 AND 1048576),
        duration_ms integer NOT NULL CHECK(duration_ms BETWEEN 1 AND 60000),
        width integer NOT NULL CHECK(width BETWEEN 2 AND 1920),height integer NOT NULL CHECK(height BETWEEN 2 AND 1920));
      ALTER TABLE club.fan_social_target_follows ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.fan_social_player_links ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.fan_social_likes ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.fan_social_comments ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.fan_social_video_jobs ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.fan_social_video_sources ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.fan_social_video_results ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.fan_social_target_follows,club.fan_social_player_links,club.fan_social_likes,
        club.fan_social_comments,club.fan_social_video_jobs,club.fan_social_video_sources,club.fan_social_video_results FROM PUBLIC;

      CREATE FUNCTION club.fan_social_session(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,_expires timestamptz)
      RETURNS void LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        IF _role IS DISTINCT FROM 'fan' THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_id,_phone,_role,_expires);
      END $f$;
      CREATE FUNCTION club.fan_social_player_eligible(_player text) RETURNS boolean
      LANGUAGE plpgsql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE raw text;birth date;override_birth date;
      BEGIN
        IF NOT EXISTS(SELECT 1 FROM club.players p JOIN public_sections.current c ON c.id='current'
          JOIN public_sections.documents d ON d.snapshot_version=c.snapshot_version AND d.kind='player'
            AND d.id=p.id AND d.organization_id=p.organization_id
          WHERE p.id=_player AND p.organization_id='lefteria_fc' AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
            AND p.team_type='First Team' AND d.data_json->>'team_type'='First Team'
            AND nullif(btrim(d.data_json->>'name'),'') IS NOT NULL) THEN RETURN false; END IF;
        SELECT coalesce(s.source_json::jsonb->>'date_of_birth',s.source_json::jsonb->>'birthday',s.source_json::jsonb->>'dob') INTO raw
          FROM migration.roster_source_documents s WHERE s.collection='players' AND s.source_id=_player;
        SELECT p.birth_date_override INTO override_birth FROM club.academy_player_private_profiles p
          WHERE p.player_id=_player AND p.organization_id='lefteria_fc';
        IF raw IS NOT NULL AND raw ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}($|T)' AND pg_input_is_valid(left(raw,10),'date')
          THEN birth:=left(raw,10)::date; END IF;
        -- Contradictory younger evidence denies; no self-editable fan birthday grants player visibility.
        IF birth IS NOT NULL AND birth>((CURRENT_TIMESTAMP AT TIME ZONE 'Asia/Nicosia')::date-interval '18 years')::date
          OR override_birth IS NOT NULL AND override_birth>((CURRENT_TIMESTAMP AT TIME ZONE 'Asia/Nicosia')::date-interval '18 years')::date
          THEN RETURN false; END IF;
        RETURN coalesce(coalesce(override_birth,birth) BETWEEN DATE '1900-01-01' AND ((CURRENT_TIMESTAMP AT TIME ZONE 'Asia/Nicosia')::date-interval '18 years')::date,false);
      END $f$;
      CREATE FUNCTION club.fan_social_owns_player(_fan uuid,_player text) RETURNS boolean
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT club.fan_social_player_eligible(_player) AND club.fan_network_active(_fan) AND EXISTS(
          SELECT 1 FROM identity.mobile_identities f JOIN identity.mobile_identities m
            ON m.normalized_phone=f.normalized_phone AND m.role='player' AND m.is_active
          JOIN identity.mobile_record_links l ON l.identity_id=m.id AND l.normalized_phone=m.normalized_phone
            AND l.role='player' AND l.collection='players' AND l.kind='player_own'
          JOIN identity.canonical_contact_bindings b ON b.source_id=l.record_id AND b.collection=l.collection
            AND b.kind=l.kind AND b.normalized_phone=m.normalized_phone
          WHERE f.id=_fan AND f.role='fan' AND f.is_active AND b.source_id=_player);
      $f$;
      CREATE FUNCTION club.fan_social_visible(_viewer uuid,_post uuid) RETURNS boolean
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT EXISTS(SELECT 1 FROM club.fan_community_posts p WHERE p.id=_post AND p.deleted_at IS NULL AND
          (p.author_id=_viewer OR (p.publication_state='published' AND p.published_revision=p.revision
            AND club.fan_network_active(p.author_id) AND NOT club.fan_network_hidden(_viewer,p.author_id)
            AND (p.video_id IS NULL OR EXISTS(SELECT 1 FROM club.fan_social_video_jobs v WHERE v.id=p.video_id AND v.state='ready'))
            AND (p.audience='public' OR p.audience IN ('followers','friends') AND club.fan_network_active(_viewer) AND
              EXISTS(SELECT 1 FROM club.fan_network_follows r WHERE r.sender=_viewer AND r.recipient=p.author_id AND r.state='active') AND
              (p.audience='followers' OR EXISTS(SELECT 1 FROM club.fan_network_follows r WHERE r.sender=p.author_id AND r.recipient=_viewer AND r.state='active'))))));
      $f$;
      CREATE FUNCTION club.fan_social_comment_visible(_viewer uuid,_comment uuid) RETURNS boolean
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT EXISTS(SELECT 1 FROM club.fan_social_comments c WHERE c.id=_comment AND c.state<>'removed'
          AND club.fan_social_visible(_viewer,c.post_id) AND (c.fan_id=_viewer OR c.state='approved' AND
            NOT club.fan_network_hidden(_viewer,c.fan_id) AND NOT EXISTS(SELECT 1 FROM club.fan_network_members n WHERE n.identity_id=c.fan_id AND n.state='suspended'))
          AND (c.parent_id IS NULL OR EXISTS(SELECT 1 FROM club.fan_social_comments parent WHERE parent.id=c.parent_id
            AND parent.parent_id IS NULL AND parent.state='approved' AND (parent.fan_id=_viewer OR
              NOT club.fan_network_hidden(_viewer,parent.fan_id) AND NOT EXISTS(SELECT 1 FROM club.fan_network_members n
                WHERE n.identity_id=parent.fan_id AND n.state='suspended')))));
      $f$;
      CREATE FUNCTION club.fan_social_post_view(_post club.fan_community_posts,_viewer uuid) RETURNS jsonb
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT jsonb_build_object('id',_post.id,'body',_post.body,'tags',_post.tags,'revision',_post.revision,
          'created_at',_post.created_at,'changed_at',_post.changed_at,'audience',_post.audience,
          'state',CASE WHEN _post.publication_state='published' AND _post.published_revision IS DISTINCT FROM _post.revision THEN 'draft' ELSE _post.publication_state END,
          'published_at',_post.published_at,'own',coalesce(_post.author_id=_viewer,false),
          'author',jsonb_build_object('member_id',n.member_id,'handle',p.handle,'display_name',coalesce(p.display_name,'Φίλαθλος'),'avatar_url',NULL),
          'images',coalesce((SELECT jsonb_agg(slot ORDER BY slot) FROM club.fan_community_post_images WHERE post_id=_post.id),'[]'::jsonb),
          'video',(SELECT jsonb_build_object('id',v.id,'state',CASE WHEN v.state='discarded' THEN 'rejected' ELSE v.state END,'mime_type',CASE WHEN v.state='ready' THEN 'video/mp4' END,
            'duration_ms',r.duration_ms,'width',r.width,'height',r.height,'bytes',octet_length(r.mp4))
            FROM club.fan_social_video_jobs v LEFT JOIN club.fan_social_video_results r ON r.job_id=v.id WHERE v.id=_post.video_id),
          'likes_count',(SELECT count(*) FROM club.fan_social_likes l WHERE l.post_id=_post.id),
          'comments_count',(SELECT count(*) FROM club.fan_social_comments c WHERE c.post_id=_post.id AND club.fan_social_comment_visible(_viewer,c.id)),
          'liked',EXISTS(SELECT 1 FROM club.fan_social_likes l WHERE l.post_id=_post.id AND l.fan_id=_viewer))
          FROM (SELECT _post.author_id id) a LEFT JOIN club.fan_community_profiles p ON p.identity_id=a.id
          LEFT JOIN club.fan_network_members n ON n.identity_id=a.id;
      $f$;
      """;
}
