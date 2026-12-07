using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261206222000_PublishedNewsPermalinks")]
public sealed class PublishedNewsPermalinks : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- News already has versioned persistent claims. Keep any existing editor
      -- selection and give previously unassigned articles their own readable URL.
      CREATE FUNCTION public_content.ensure_news_permalink(_org text,_id text,_title text)
      RETURNS void LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $assign$
      DECLARE stem text; candidate text; ending text; ordinal integer := 1;
        current_slug text; current_revision bigint;
      BEGIN
        -- A publication already holds ROW EXCLUSIVE on documents. Keep it
        -- throughout the deferred claim; independent inserts can both commit.
        -- Manual renames take SHARE on documents first, which excludes these
        -- writes. Both paths serialize only the alias check and reservation.
        LOCK TABLE public_content.news_slug_aliases IN SHARE ROW EXCLUSIVE MODE;
        IF EXISTS(SELECT 1 FROM public_content.news_slug_aliases WHERE slug=_id)
          THEN RAISE EXCEPTION 'news_slug_legacy_collision' USING ERRCODE='23505'; END IF;
        SELECT c.slug,c.revision INTO current_slug,current_revision FROM public_content.news_slug_current c
          WHERE c.organization_id=_org AND c.article_id=_id;
        IF current_slug IS NOT NULL AND current_slug !~ '[a-f0-9]{8}-([a-f0-9]{4}-){3}[a-f0-9]{12}' THEN RETURN; END IF;
        stem := public_content.route_slug_stem(coalesce(_title,''),'nea');
        -- Normalization can join space/underscore-separated hex groups into
        -- a UUID even when the original title contained no hyphenated UUID.
        -- Never publish any substring of that derived identifier.
        IF stem ~ '[a-f0-9]{8}-([a-f0-9]{4}-){3}[a-f0-9]{12}' THEN stem := 'nea'; END IF;
        LOOP
          ending := CASE WHEN ordinal=1 THEN '' ELSE '-'||ordinal::text END;
          candidate := rtrim(left(stem,80-length(ending)),'-')||ending;
          EXIT WHEN candidate NOT IN ('new','edit','search','feed','archive','latest','rss','sitemap')
            AND NOT EXISTS(SELECT 1 FROM public_content.documents WHERE kind='news' AND id=candidate)
            AND NOT EXISTS(SELECT 1 FROM public_content.news_slug_aliases WHERE slug=candidate);
          ordinal := ordinal+1;
        END LOOP;
        INSERT INTO public_content.news_slug_aliases(slug,organization_id,article_id) VALUES(candidate,_org,_id);
        INSERT INTO public_content.news_slug_current(organization_id,article_id,slug,revision)
          VALUES(_org,_id,candidate,coalesce(current_revision,0)+1)
          ON CONFLICT(kind,organization_id,article_id) DO UPDATE SET slug=excluded.slug,revision=excluded.revision;
      END $assign$;
      REVOKE ALL ON FUNCTION public_content.ensure_news_permalink(text,text,text) FROM PUBLIC;

      DO $backfill$ DECLARE article record;
      BEGIN
        FOR article IN SELECT d.organization_id,d.id,coalesce(e.data_json,d.data_json)->>'title' AS title
          FROM public_content.documents d LEFT JOIN public_content.edits e USING(kind,organization_id,id)
          WHERE d.kind='news' ORDER BY d.organization_id COLLATE "C",d.id COLLATE "C"
        LOOP
          PERFORM public_content.ensure_news_permalink(article.organization_id,article.id,article.title);
        END LOOP;
      END $backfill$;
      ALTER TABLE public_content.news_slug_current ADD CONSTRAINT news_canonical_url_readable
        CHECK (slug !~ '[a-f0-9]{8}-([a-f0-9]{4}-){3}[a-f0-9]{12}');

      -- Deferred until all original raw IDs in a publication transaction exist.
      CREATE FUNCTION public_content.reserve_inserted_news_permalink()
      RETURNS trigger LANGUAGE plpgsql VOLATILE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $insert$
      BEGIN
        PERFORM public_content.ensure_news_permalink(NEW.organization_id,NEW.id,NEW.data_json->>'title');
        RETURN NULL;
      END $insert$;
      REVOKE ALL ON FUNCTION public_content.reserve_inserted_news_permalink() FROM PUBLIC;
      CREATE CONSTRAINT TRIGGER reserve_inserted_news_permalink AFTER INSERT ON public_content.documents
        DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW.kind='news')
        EXECUTE FUNCTION public_content.reserve_inserted_news_permalink();

      CREATE VIEW public_content.published_news_routes WITH (security_barrier=true) AS
        SELECT a.organization_id,a.article_id,a.slug AS alias,c.slug AS canonical_slug
        FROM public_content.news_slug_aliases a JOIN public_content.news_slug_current c USING(kind,organization_id,article_id)
        JOIN public_content.documents d ON d.kind=a.kind AND d.organization_id=a.organization_id AND d.id=a.article_id
        WHERE d.kind='news';
      REVOKE ALL ON public_content.published_news_routes FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP VIEW public_content.published_news_routes;
      ALTER TABLE public_content.news_slug_current DROP CONSTRAINT news_canonical_url_readable;
      DROP TRIGGER reserve_inserted_news_permalink ON public_content.documents;
      DROP FUNCTION public_content.reserve_inserted_news_permalink();
      DROP FUNCTION public_content.ensure_news_permalink(text,text,text);
      -- The older registry retains the published names and their history.
      """);
}
