using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Account preferences and references to existing moderated content. No media or caption copies.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261227203000_FanSocialDistribution")]
public sealed partial class FanSocialDistribution : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Tables);
        migrationBuilder.Sql(Mentions);
        migrationBuilder.Sql(Projection);
        migrationBuilder.Sql(Distribution);
        migrationBuilder.Sql("""
          DO $lock$ DECLARE item record; BEGIN
            FOR item IN SELECT p.oid::regprocedure AS signature FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
              WHERE n.nspname='club' AND p.proname LIKE 'fan_social_%'
            LOOP EXECUTE format('REVOKE ALL ON FUNCTION %s FROM PUBLIC',item.signature); END LOOP;
          END $lock$;
          """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $forward$ BEGIN
        RAISE EXCEPTION 'Restore a coordinated backup or roll forward to preserve social privacy settings and revocations.';
      END $forward$;
      """);

    private const string Tables = """
      CREATE TABLE club.fan_social_choices(
        fan_id uuid PRIMARY KEY REFERENCES identity.mobile_identities(id) ON DELETE CASCADE,
        revision integer NOT NULL CHECK(revision>0),mentions boolean NOT NULL,reposts boolean NOT NULL,
        sharing boolean NOT NULL,portrait text CHECK (portrait ~ '^[0-9a-f]{32}_[0-9a-f]{64}[.]jpg$'));
      CREATE TABLE club.fan_social_marks(
        fan_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE CASCADE,
        kind text NOT NULL CHECK(kind IN ('save','repost')),
        post_id uuid NOT NULL REFERENCES club.fan_community_posts(id) ON DELETE CASCADE,
        post_revision integer NOT NULL CHECK(post_revision>0),created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        PRIMARY KEY(fan_id,kind,post_id));
      CREATE INDEX fan_social_mark_post ON club.fan_social_marks(post_id,kind,post_revision,created_at DESC);
      CREATE INDEX fan_social_mark_library ON club.fan_social_marks(fan_id,kind,created_at DESC,post_id);
      CREATE TABLE club.fan_social_links(
        post_id uuid PRIMARY KEY REFERENCES club.fan_community_posts(id) ON DELETE CASCADE,
        post_revision integer NOT NULL CHECK(post_revision>0),reference uuid UNIQUE NOT NULL DEFAULT gen_random_uuid());
      CREATE TABLE club.fan_social_mentions(
        post_id uuid NOT NULL REFERENCES club.fan_community_posts(id) ON DELETE CASCADE,
        comment_id uuid REFERENCES club.fan_social_comments(id) ON DELETE CASCADE,
        member_id uuid NOT NULL REFERENCES club.fan_network_members(member_id) ON DELETE CASCADE,
        handle text NOT NULL CHECK(length(handle) BETWEEN 3 AND 30),
        UNIQUE NULLS NOT DISTINCT(post_id,comment_id,handle));
      CREATE INDEX fan_social_mention_inbox ON club.fan_social_mentions(member_id,post_id);
      ALTER TABLE club.fan_social_choices ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.fan_social_marks ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.fan_social_links ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.fan_social_mentions ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.fan_social_choices,club.fan_social_marks,club.fan_social_links,club.fan_social_mentions FROM PUBLIC;

      -- Existing sanitized avatars are opt-in per file. A replacement needs new consent.
      CREATE FUNCTION club.fan_social_portrait(_id uuid) RETURNS text
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT a.file_name FROM identity.mobile_avatars a JOIN identity.mobile_identities i ON i.id=a.identity_id
        WHERE i.id=_id AND a.file_name ~ '^[0-9a-f]{32}_[0-9a-f]{64}[.]jpg$' AND i.avatar_url='/api/uploads/avatars/'||a.file_name;
      $f$;
      CREATE FUNCTION club.fan_social_settings(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,_expires timestamptz,
        _expected integer,_mentions boolean,_reposts boolean,_sharing boolean,_portrait boolean)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE settings club.fan_social_choices%ROWTYPE;photo text;
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-social/choices/'||_id::text,0));
        SELECT * INTO settings FROM club.fan_social_choices WHERE fan_id=_id;
        photo:=club.fan_social_portrait(_id);
        IF _expected IS NOT NULL THEN
          IF _expected NOT BETWEEN 0 AND 2147483646 OR _mentions IS NULL OR _reposts IS NULL OR _sharing IS NULL
            OR _portrait IS NULL OR (_portrait AND photo IS NULL) THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
          IF _expected<>coalesce(settings.revision,0) THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
          INSERT INTO club.fan_social_choices VALUES(_id,_expected+1,_mentions,_reposts,_sharing,CASE WHEN _portrait THEN photo END)
            ON CONFLICT(fan_id) DO UPDATE SET revision=excluded.revision,mentions=excluded.mentions,reposts=excluded.reposts,
              sharing=excluded.sharing,portrait=excluded.portrait RETURNING * INTO settings;
          IF NOT _sharing THEN
            DELETE FROM club.fan_social_links l USING club.fan_community_posts p WHERE p.id=l.post_id AND p.author_id=_id;
          END IF;
          IF NOT _reposts THEN
            DELETE FROM club.fan_social_marks m USING club.fan_community_posts p WHERE p.id=m.post_id AND p.author_id=_id AND m.kind='repost';
          END IF;
          IF NOT _mentions THEN
            DELETE FROM club.fan_social_mentions m USING club.fan_network_members n WHERE m.member_id=n.member_id AND n.identity_id=_id;
          END IF;
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,reason_code)
            VALUES(gen_random_uuid(),'mobile',clock_timestamp(),_id,_sid,'mobile.fan.social','succeeded','social_choices');
        END IF;
        RETURN jsonb_build_object('revision',coalesce(settings.revision,0),'mentions',coalesce(settings.mentions,true),
          'reposts',coalesce(settings.reposts,true),'sharing',coalesce(settings.sharing,true),'portrait_available',photo IS NOT NULL,
          'portrait',coalesce(settings.portrait=photo,false));
      END $f$;

      -- Keep Greek tags searchable even on a C-locale database. Query and display use this same extraction.
      CREATE FUNCTION club.fan_social_tag(_text text) RETURNS text LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE
      SET search_path=pg_catalog,pg_temp AS $f$
        SELECT translate(lower(normalize(_text,NFC) COLLATE "C"),'ΑΒΓΔΕΖΗΘΙΚΛΜΝΞΟΠΡΣΤΥΦΧΨΩΆΈΉΊΌΎΏΪΫς','αβγδεζηθικλμνξοπρστυφχψωάέήίόύώϊϋσ');
      $f$;
      CREATE FUNCTION club.fan_social_tags(_body text) RETURNS text[] LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE
      SET search_path=pg_catalog,pg_temp AS $f$
        SELECT coalesce(array_agg(tag ORDER BY tag),ARRAY[]::text[]) FROM (
          SELECT DISTINCT club.fan_social_tag(token[1]) AS tag FROM regexp_matches(normalize(_body,NFC) COLLATE "C",
            '(?:^|[^A-Za-z0-9_Α-Ωα-ωΆΈΉΊΌΎΏΪΫάέήίόύώϊϋΐΰ#])#([A-Za-z0-9_Α-Ωα-ωΆΈΉΊΌΎΏΪΫάέήίόύώϊϋΐΰ]{1,64})(?![A-Za-z0-9_Α-Ωα-ωΆΈΉΊΌΎΏΪΫάέήίόύώϊϋΐΰ])','g') AS t(token)
          ORDER BY tag LIMIT 21) distinct_tags;
      $f$;
      CREATE INDEX fan_social_tags_lookup ON club.fan_community_posts USING gin(club.fan_social_tags(body))
        WHERE deleted_at IS NULL AND publication_state='published';
      """;
}
