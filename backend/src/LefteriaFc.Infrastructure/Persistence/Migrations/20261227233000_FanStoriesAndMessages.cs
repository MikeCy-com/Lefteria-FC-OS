using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Stories share the moderated draft and media lifecycle. Messages store only a scoped reference.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261227233000_FanStoriesAndMessages")]
public sealed partial class FanStoriesAndMessages : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Schema);
        migrationBuilder.Sql(Stories);
        PreserveBoundaries(migrationBuilder);
        migrationBuilder.Sql(Sources);
        migrationBuilder.Sql(Mail);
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
        RAISE EXCEPTION 'Preserve story-only visibility and message revocations. Use a coordinated restore or forward correction.';
      END $forward$;
      """);

    private const string Schema = """
      ALTER TABLE club.fan_community_posts ADD COLUMN is_story boolean NOT NULL DEFAULT false;
      CREATE INDEX fan_social_active_stories ON club.fan_community_posts(published_at DESC,id DESC)
        WHERE is_story AND deleted_at IS NULL AND publication_state='published';
      CREATE TABLE club.fan_social_message_sources(
        message_no bigint PRIMARY KEY REFERENCES club.fan_network_messages(sequence) ON DELETE CASCADE,
        kind text NOT NULL CHECK(kind IN ('story','post')),
        post_id uuid NOT NULL REFERENCES club.fan_community_posts(id) ON DELETE RESTRICT,
        post_revision integer NOT NULL CHECK(post_revision>0),
        has_note boolean NOT NULL, revoked boolean NOT NULL DEFAULT false,
        CHECK(kind<>'story' OR has_note));
      CREATE INDEX fan_social_message_post ON club.fan_social_message_sources(post_id,post_revision) WHERE NOT revoked;
      ALTER TABLE club.fan_social_message_sources ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.fan_social_message_sources FROM PUBLIC;

      CREATE FUNCTION club.fan_social_source_changed() RETURNS trigger
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        IF NEW.is_story IS DISTINCT FROM OLD.is_story THEN RAISE EXCEPTION 'immutable story type' USING ERRCODE='22023'; END IF;
        IF OLD.publication_state='published' AND (NEW.revision<>OLD.revision OR NEW.deleted_at IS NOT NULL
          OR NEW.publication_state<>'published' OR NEW.published_revision IS DISTINCT FROM OLD.published_revision
          OR NEW.audience<>OLD.audience) THEN
          UPDATE club.fan_social_message_sources SET revoked=true WHERE post_id=OLD.id AND NOT revoked;
        END IF;
        RETURN NEW;
      END $f$;
      CREATE TRIGGER fan_social_withdraw_message_source AFTER UPDATE OF is_story,revision,publication_state,
        published_revision,deleted_at,audience ON club.fan_community_posts
        FOR EACH ROW EXECUTE FUNCTION club.fan_social_source_changed();

      CREATE FUNCTION club.fan_social_sharing_changed() RETURNS trigger
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        IF NOT NEW.sharing THEN
          UPDATE club.fan_social_message_sources r SET revoked=true FROM club.fan_community_posts p
            WHERE r.post_id=p.id AND p.author_id=NEW.fan_id AND r.kind='post' AND NOT r.revoked;
        END IF;
        RETURN NEW;
      END $f$;
      CREATE TRIGGER fan_social_withdraw_sharing AFTER INSERT OR UPDATE OF sharing ON club.fan_social_choices
        FOR EACH ROW EXECUTE FUNCTION club.fan_social_sharing_changed();

      -- A public member reference is not an identity or a permission.
      CREATE FUNCTION club.fan_social_chat_allowed(_actor uuid,_peer uuid) RETURNS boolean
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT _actor<>_peer AND EXISTS(SELECT 1 FROM club.fan_network_policy WHERE singleton AND messaging_enabled)
          AND club.fan_network_active(_actor) AND club.fan_network_active(_peer)
          AND NOT club.fan_network_hidden(_actor,_peer)
          AND (SELECT count(*) FROM club.fan_network_members WHERE identity_id IN (_actor,_peer) AND allow_messages)=2
          AND EXISTS(SELECT 1 FROM club.fan_network_follows WHERE sender=_actor AND recipient=_peer AND state='active')
          AND EXISTS(SELECT 1 FROM club.fan_network_follows WHERE sender=_peer AND recipient=_actor AND state='active');
      $f$;
      CREATE FUNCTION club.fan_social_topic_allowed(_actor uuid,_body text) RETURNS boolean
      LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
        SELECT NOT EXISTS(SELECT 1 FROM club.fan_social_interests i WHERE i.fan_id=_actor
          AND cardinality(i.muted)>0 AND club.fan_social_tags(_body) && i.muted);
      $f$;
      """;
}
