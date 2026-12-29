namespace LefteriaFc.Infrastructure.PublicContent;

public static class AcademyGroupContact
{
    // One PostgreSQL statement sees the same published directory, CMS and
    // Cyprus day for the final decision and the existing intake operation.
    // Use only canonical public slugs. Neither draft data nor private
    // attendance, registration or capacity records enter the message.
    public const string Submit = """
        WITH directory AS MATERIALIZED (
          SELECT item FROM jsonb_array_elements(club.read_public_academy_group_directory()) AS rows(item)
          WHERE item->>'organization_id' = 'lefteria_fc_academy'
        ), matches AS (
          SELECT item FROM directory
          WHERE item->>'public_slug' = @slug
             OR item->'public_slug_aliases' @> jsonb_build_array(@slug::text)
             OR item->>'id' = @slug
        ), target AS (
          SELECT item FROM matches
          WHERE item->>'public_slug' = @slug AND item->>'id' <> @slug
            AND nullif(btrim(item->>'name'),'') IS NOT NULL AND (SELECT count(*) FROM matches) = 1
        ), publication AS (
          SELECT CASE WHEN @intent = 'trial' THEN
            public_content.read_published_website_pages('lefteria_fc_academy','canonical-academy-sections')
            ELSE '[]'::jsonb END AS pages,
            (statement_timestamp() AT TIME ZONE 'Asia/Nicosia')::date AS today
        ), schedule AS (
          SELECT today, pages#>>'{0,page,native_sections,trial_window,starts_on}' AS starts,
            pages#>>'{0,page,native_sections,trial_window,ends_on}' AS ends
          FROM publication WHERE jsonb_array_length(pages)=1
            AND pages#>>'{0,organization_id}' = 'lefteria_fc_academy'
            AND pages#>>'{0,slug}' = 'canonical-academy-sections'
        ), reference AS (
          SELECT (CASE WHEN @intent='trial' THEN 'Δοκιμαστικά' ELSE 'Πληροφορίες τμήματος' END)
            || ' — ' || concat_ws(' · ', btrim(item->>'name'),nullif(btrim(item->>'age_range'),''),
              nullif(btrim(item->>'season'),''),nullif(btrim(item->>'city'),''),
              nullif(btrim(item->>'location_name'),''))
            || ' (/academy/' || (item->>'public_slug') || ')' AS label
          FROM target
        )
        SELECT CASE
          WHEN @owner <> 'lefteria_fc_academy' OR @subject <> 'academy'
            OR @intent NOT IN ('information','trial') OR label IS NULL OR length(label)>640
            OR label ~ '[[:cntrl:]]' THEN 'group_unavailable'
          WHEN @intent='trial' AND NOT EXISTS (
            SELECT FROM schedule WHERE CASE WHEN
              starts ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$' AND ends ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$'
              AND pg_input_is_valid(starts,'date') AND pg_input_is_valid(ends,'date')
              THEN starts::date > DATE '0001-01-01' AND today BETWEEN starts::date AND ends::date
              ELSE false END
          ) THEN 'trial_closed'
          WHEN length(label)+2+length(@message)>2000 THEN 'invalid'
          ELSE public_content.submit_website_contact(@id,@owner,@name,@email,@subject,
            label || E'\n\n' || @message,@fingerprint)
        END FROM (SELECT (SELECT label FROM reference) AS label) resolved
        """;
}
