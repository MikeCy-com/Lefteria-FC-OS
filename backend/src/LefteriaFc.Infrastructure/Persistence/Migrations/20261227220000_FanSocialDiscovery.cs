using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Explicit interests only. Highlights and activity are projections of current sources.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261227220000_FanSocialDiscovery")]
public sealed partial class FanSocialDiscovery : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Interests);
        migrationBuilder.Sql(Timelines);
        migrationBuilder.Sql(Day);
        migrationBuilder.Sql(Activity);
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
        RAISE EXCEPTION 'Preserve topic mutes and choices. Restore a coordinated backup or roll forward.';
      END $forward$;
      """);

    private const string Interests = """
      CREATE TABLE club.fan_social_interests(
        fan_id uuid PRIMARY KEY REFERENCES identity.mobile_identities(id) ON DELETE CASCADE,
        revision integer NOT NULL CHECK(revision>0),
        followed text[] NOT NULL CHECK(cardinality(followed)<=50 AND array_position(followed,NULL) IS NULL),
        muted text[] NOT NULL CHECK(cardinality(muted)<=50 AND array_position(muted,NULL) IS NULL),
        CHECK(NOT followed && muted));
      ALTER TABLE club.fan_social_interests ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.fan_social_interests FROM PUBLIC;
      CREATE INDEX fan_social_fresh_posts ON club.fan_community_posts(published_at DESC,id DESC)
        WHERE deleted_at IS NULL AND publication_state='published' AND audience<>'private';
      CREATE INDEX fan_social_my_comments ON club.fan_social_comments(fan_id,post_id,id) WHERE state='approved';
      CREATE INDEX fan_social_replies ON club.fan_social_comments(parent_id,created_at DESC,id)
        WHERE state='approved' AND parent_id IS NOT NULL;

      CREATE FUNCTION club.fan_social_my_topics(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,_expires timestamptz,
        _expected integer,_tag text,_action text) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE current_version integer;chosen text[];hidden text[];topic text;
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        IF _action IS DISTINCT FROM 'read' THEN
          IF _action IS NULL OR _action NOT IN ('follow','mute','clear') OR _tag IS NULL OR length(_tag)>128
            OR _expected IS NULL OR _expected NOT BETWEEN 0 AND 2147483646 THEN
            RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
          topic:=club.fan_social_tag(_tag);
          IF topic COLLATE "C" !~ '^[a-z0-9_α-ωάέήίόύώϊϋΐΰ]{1,64}$' THEN RAISE EXCEPTION 'tag' USING ERRCODE='22023'; END IF;
          PERFORM pg_advisory_xact_lock(hashtextextended('fan-social/topics/'||_id::text,0));
        END IF;
        SELECT revision,followed,muted INTO current_version,chosen,hidden FROM club.fan_social_interests WHERE fan_id=_id;
        current_version:=coalesce(current_version,0);
        chosen:=coalesce(chosen,ARRAY[]::text[]);hidden:=coalesce(hidden,ARRAY[]::text[]);
        IF _action<>'read' THEN
          IF current_version<>_expected THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
          chosen:=array_remove(chosen,topic);hidden:=array_remove(hidden,topic);
          IF _action='follow' THEN chosen:=array_prepend(topic,chosen);
          ELSIF _action='mute' THEN hidden:=array_prepend(topic,hidden); END IF;
          IF cardinality(chosen)>50 OR cardinality(hidden)>50 THEN RAISE EXCEPTION 'limit' USING ERRCODE='22023'; END IF;
          current_version:=current_version+1;
          INSERT INTO club.fan_social_interests(fan_id,revision,followed,muted) VALUES(_id,current_version,chosen,hidden)
            ON CONFLICT(fan_id) DO UPDATE SET revision=excluded.revision,followed=excluded.followed,muted=excluded.muted;
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,reason_code)
            VALUES(gen_random_uuid(),'mobile',clock_timestamp(),_id,_sid,'mobile.fan.social','succeeded','social_topics');
        END IF;
        RETURN jsonb_build_object('revision',current_version,'followed',chosen,'muted',hidden);
      END $f$;
      """;
}
