using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228175500_FootVersWorldUhd")]
public sealed class FootVersWorldUhd : Migration
{
    // One reviewed master per revision. No second, unreviewed delivery path.
    // The encoder accepts at most 10 s of native UHD with 100 ms for mux padding.
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql("""
          ALTER TABLE club.fan_social_video_results
            DROP CONSTRAINT fan_social_video_results_width_check,
            DROP CONSTRAINT fan_social_video_results_height_check,
            ADD CONSTRAINT fan_social_video_results_output_check CHECK (
              (width BETWEEN 2 AND 1920 AND height BETWEEN 2 AND 1920) OR
              (duration_ms <= 10100 AND (width,height) IN ((3840,2160),(2160,3840))));
          """);
        builder.Sql(Finish("OR (_duration_ms<=10100 AND (_width,_height) IN ((3840,2160),(2160,3840)))"));
    }

    protected override void Down(MigrationBuilder builder)
    {
        // Revalidating the old checks refuses a destructive downgrade while UHD masters exist.
        builder.Sql("""
          ALTER TABLE club.fan_social_video_results
            DROP CONSTRAINT fan_social_video_results_output_check,
            ADD CONSTRAINT fan_social_video_results_width_check CHECK(width BETWEEN 2 AND 1920),
            ADD CONSTRAINT fan_social_video_results_height_check CHECK(height BETWEEN 2 AND 1920);
          """);
        builder.Sql(Finish(""));
    }

    // CREATE OR REPLACE retains the job worker's existing owner and execute grants.
    private static string Finish(string extra) => $$"""
      CREATE OR REPLACE FUNCTION club.finish_fan_video(_job uuid,_lease uuid,_outcome text,_mp4 bytea,_thumbnail bytea,
        _duration_ms integer,_width integer,_height integer) RETURNS text
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE j club.fan_social_video_jobs%ROWTYPE;post_ref uuid;final_state text;
      BEGIN
        SELECT post_id INTO post_ref FROM club.fan_social_video_jobs WHERE id=_job;
        IF post_ref IS NULL THEN RAISE EXCEPTION 'lease' USING ERRCODE='42501'; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-social/post/'||post_ref::text,0));
        SELECT * INTO j FROM club.fan_social_video_jobs WHERE id=_job AND state='processing' AND lease_token=_lease
          AND lease_expires_at>clock_timestamp() FOR UPDATE;
        IF NOT FOUND OR j.lease_expires_at<=clock_timestamp() THEN RAISE EXCEPTION 'lease' USING ERRCODE='42501'; END IF;
        IF _outcome IS NULL OR _outcome NOT IN ('ready','retry','rejected') THEN RAISE EXCEPTION 'outcome' USING ERRCODE='22023'; END IF;
        IF _outcome='ready' THEN
          IF _mp4 IS NULL OR octet_length(_mp4) NOT BETWEEN 12 AND 26214400 OR substring(_mp4 FROM 5 FOR 4)<>decode('66747970','hex')
            OR _thumbnail IS NULL OR octet_length(_thumbnail) NOT BETWEEN 4 AND 1048576 OR substring(_thumbnail FROM 1 FOR 2)<>decode('ffd8','hex')
            OR substring(_thumbnail FROM octet_length(_thumbnail)-1 FOR 2)<>decode('ffd9','hex')
            OR _duration_ms IS NULL OR _duration_ms NOT BETWEEN 1 AND 60000 OR _width IS NULL OR _height IS NULL
            OR NOT ((_width BETWEEN 2 AND 1920 AND _height BETWEEN 2 AND 1920) {{extra}})
            THEN RAISE EXCEPTION 'result' USING ERRCODE='22023'; END IF;
        ELSIF _mp4 IS NOT NULL OR _thumbnail IS NOT NULL OR _duration_ms IS NOT NULL OR _width IS NOT NULL OR _height IS NOT NULL
          THEN RAISE EXCEPTION 'result' USING ERRCODE='22023'; END IF;
        IF NOT club.fan_social_video_current(j.post_id,j.id,j.post_revision) THEN final_state:='discarded';
        ELSIF _outcome='retry' THEN final_state:=CASE WHEN j.attempts<3 THEN 'quarantined' ELSE 'rejected' END;
        ELSE final_state:=_outcome; END IF;
        IF final_state='ready' THEN
          PERFORM pg_advisory_xact_lock(1749624101,712);
          IF (SELECT coalesce(sum(octet_length(mp4)),0) FROM club.fan_social_video_results)+octet_length(_mp4)>2147483648
            OR (SELECT count(*) FROM club.fan_social_video_results r JOIN club.fan_social_video_jobs v ON v.id=r.job_id WHERE v.author_id=j.author_id)>=100
            THEN final_state:='rejected';
          ELSE INSERT INTO club.fan_social_video_results VALUES(_job,_mp4,_thumbnail,_duration_ms,_width,_height); END IF;
        END IF;
        UPDATE club.fan_social_video_jobs SET state=final_state,lease_token=NULL,lease_expires_at=NULL,
          finished_at=CASE WHEN final_state='quarantined' THEN NULL ELSE clock_timestamp() END WHERE id=_job;
        IF final_state<>'quarantined' THEN DELETE FROM club.fan_social_video_sources WHERE job_id=_job; END IF;
        RETURN final_state;
      END $f$;
      """;
}
