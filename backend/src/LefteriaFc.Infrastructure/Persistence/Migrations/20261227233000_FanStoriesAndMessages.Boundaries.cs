using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FanStoriesAndMessages
{
    // Keep the installed moderation, upload, lock and quota paths, including the conditional
    // publication migration. Fail the transaction on an unexpected function body.
    private static void PreserveBoundaries(MigrationBuilder builder)
    {
        const string posts = "club.fan_social_posts(uuid,bigint,uuid,text,text,timestamptz,text,uuid,integer,text,text,integer,bytea,text,integer,uuid)";
        Replace(builder, posts, "DECLARE post_row club.fan_community_posts%ROWTYPE;",
            "DECLARE creating_story boolean:=_action='story';post_row club.fan_community_posts%ROWTYPE;");
        Replace(builder, posts, "IF _action='feed' THEN", """
            IF creating_story THEN
              IF _version IS DISTINCT FROM 0 THEN RAISE EXCEPTION 'new story' USING ERRCODE='22023'; END IF;
              _action:='write';
            END IF;
            IF _action='feed' THEN
            """);
        Replace(builder, posts, "INSERT INTO club.fan_community_posts(id,author_id,body,revision) VALUES(_post,_id,btrim(_body),1)",
            "INSERT INTO club.fan_community_posts(id,author_id,body,revision,is_story) VALUES(_post,_id,btrim(_body),1,creating_story)");
        Replace(builder, posts, "AND post_row.revision=1 AND post_row.body=btrim(_body)",
            "AND post_row.is_story=creating_story AND post_row.revision=1 AND post_row.body=btrim(_body)");
        Replace(builder, posts, "CASE WHEN _view='mine' THEN p.author_id=_id ELSE",
            "CASE WHEN _view='mine' THEN p.author_id=_id ELSE NOT p.is_story AND");

        Replace(builder, "club.fan_social_timeline(uuid,bigint,uuid,text,text,timestamptz,text,integer,uuid,text)",
            "WHERE p.deleted_at IS NULL AND p.publication_state='published'",
            "WHERE NOT p.is_story AND p.deleted_at IS NULL AND p.publication_state='published'");
        Replace(builder, "club.fan_social_day(uuid,bigint,uuid,text,text,timestamptz)",
            "WHERE p.deleted_at IS NULL AND p.publication_state='published'",
            "WHERE NOT p.is_story AND p.deleted_at IS NULL AND p.publication_state='published'");
        Replace(builder, "club.fan_social_open_source(uuid,club.fan_community_posts)",
            "SELECT coalesce(_p.deleted_at IS NULL", "SELECT coalesce(NOT _p.is_story AND _p.deleted_at IS NULL");
        Replace(builder, "club.fan_social_mention_list(uuid,uuid,uuid)",
            "WHERE m.post_id=_post AND m.comment_id", "WHERE NOT p.is_story AND m.post_id=_post AND m.comment_id");
        Replace(builder, "club.fan_social_distribution(uuid,bigint,uuid,text,text,timestamptz,text,uuid,integer,boolean,uuid)",
            "IF source.id IS NULL OR NOT club.fan_social_visible", "IF source.id IS NULL OR source.is_story OR NOT club.fan_social_visible");
        Replace(builder, "club.fan_social_engagement(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid,text,boolean,integer)",
            "IF NOT club.fan_social_visible(_id,_post) THEN",
            "IF EXISTS(SELECT 1 FROM club.fan_community_posts WHERE id=_post AND is_story) OR NOT club.fan_social_visible(_id,_post) THEN");
        Replace(builder, "club.fan_social_media(uuid,bigint,uuid,text,text,timestamptz,uuid,integer,uuid,text)",
            "AND club.fan_social_visible(_id,p.id) AND club.fan_community_adult(p.author_id)",
            "AND (club.fan_social_visible(_id,p.id) OR club.fan_social_story_live(_id,p)) AND club.fan_community_adult(p.author_id)", 2);

        const string legacy = "club.fan_owner_posts(uuid,bigint,uuid,text,text,timestamptz,text,uuid,integer,text,text,integer,integer,bytea)";
        Replace(builder, legacy, "AND audience='private' AND video_id IS NULL",
            "AND audience='private' AND video_id IS NULL AND NOT is_story", 2);
        Replace(builder, "club.fan_owner_post_image(uuid,bigint,uuid,text,text,timestamptz,uuid,integer)",
            "AND p.audience='private' AND p.video_id IS NULL",
            "AND p.audience='private' AND p.video_id IS NULL AND NOT p.is_story");
    }

    private static void Replace(MigrationBuilder builder, string signature, string before, string after, int count = 1) =>
        builder.Sql($$"""
          DO $change$
          DECLARE definition text:=pg_get_functiondef('{{signature}}'::regprocedure);
            needle text:=$old${{before}}$old$;
          BEGIN
            IF length(definition)-length(replace(definition,needle,''))<>{{count}}*length(needle)
              THEN RAISE EXCEPTION 'Unexpected story boundary in {{signature}}'; END IF;
            EXECUTE replace(definition,needle,$new${{after}}$new$);
          END $change$;
          """);
}
