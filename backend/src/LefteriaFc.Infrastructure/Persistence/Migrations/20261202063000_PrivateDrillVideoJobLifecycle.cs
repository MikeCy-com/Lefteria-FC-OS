using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261202063000_PrivateDrillVideoJobLifecycle")]
public sealed class PrivateDrillVideoJobLifecycle : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      ALTER TABLE club.academy_drill_video_jobs DROP CONSTRAINT academy_drill_video_jobs_state_check;
      ALTER TABLE club.academy_drill_video_jobs
        ADD COLUMN attempts integer NOT NULL DEFAULT 0 CHECK(attempts BETWEEN 0 AND 3),
        ADD COLUMN lease_token uuid,
        ADD COLUMN lease_expires_at timestamptz,
        ADD COLUMN finished_at timestamptz,
        ADD CONSTRAINT drill_video_job_state CHECK(state IN ('quarantined','processing','ready','rejected','discarded')),
        ADD CONSTRAINT drill_video_job_lease CHECK(
          (state='processing' AND lease_token IS NOT NULL AND lease_expires_at IS NOT NULL AND finished_at IS NULL)
          OR (state='quarantined' AND lease_token IS NULL AND lease_expires_at IS NULL AND finished_at IS NULL)
          OR (state IN ('ready','rejected','discarded') AND lease_token IS NULL AND lease_expires_at IS NULL AND finished_at IS NOT NULL));
      CREATE TABLE club.academy_drill_video_results (
        job_id uuid PRIMARY KEY REFERENCES club.academy_drill_video_jobs(id) ON DELETE RESTRICT,
        mp4 bytea NOT NULL CHECK(octet_length(mp4) BETWEEN 12 AND 26214400),
        thumbnail bytea NOT NULL CHECK(octet_length(thumbnail) BETWEEN 4 AND 1048576),
        duration_ms integer NOT NULL CHECK(duration_ms BETWEEN 1 AND 60000),
        width integer NOT NULL CHECK(width BETWEEN 2 AND 1280),
        height integer NOT NULL CHECK(height BETWEEN 2 AND 1280)
      );
      ALTER TABLE club.academy_drill_video_results ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.academy_drill_video_results FROM PUBLIC;

      -- This helper is called only with the job locked. The drill SHARE lock
      -- prevents a revision from racing the worker's authorization decision.
      CREATE FUNCTION club.drill_video_target_current(_drill uuid,_version integer)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $target$
      BEGIN
        PERFORM 1 FROM club.academy_coaching_drills d
          WHERE d.id=_drill AND d.version=_version AND d.organization_id='lefteria_fc_academy'
            AND d.status IN ('draft','approved')
            AND NOT EXISTS(SELECT 1 FROM club.academy_coach_drill_proposals p
              WHERE p.drill_id=d.id AND p.proposal_kind='revision') FOR SHARE OF d;
        RETURN FOUND;
      END $target$;

      CREATE FUNCTION club.claim_drill_video()
      RETURNS TABLE(job_id uuid,lease uuid,source_bytes bytea,source_sha256 bytea)
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $claim$
      DECLARE j club.academy_drill_video_jobs%ROWTYPE;v_bytes bytea;v_lease uuid;
      BEGIN
        LOOP
          SELECT q.* INTO j FROM club.academy_drill_video_jobs q
            WHERE q.state='quarantined' OR (q.state='processing' AND q.lease_expires_at<=clock_timestamp())
            ORDER BY q.created_at,q.id LIMIT 1 FOR UPDATE OF q SKIP LOCKED;
          IF NOT FOUND THEN RETURN; END IF;
          IF NOT club.drill_video_target_current(j.drill_id,j.drill_version) OR j.attempts>=3 THEN
            UPDATE club.academy_drill_video_jobs SET state=CASE WHEN j.attempts>=3 THEN 'rejected' ELSE 'discarded' END,
              lease_token=NULL,lease_expires_at=NULL,finished_at=clock_timestamp() WHERE id=j.id;
            DELETE FROM club.academy_drill_video_sources s WHERE s.job_id=j.id;
            CONTINUE;
          END IF;
          SELECT s.source_bytes INTO v_bytes FROM club.academy_drill_video_sources s WHERE s.job_id=j.id;
          IF NOT FOUND OR octet_length(v_bytes)<>j.source_size OR sha256(v_bytes)<>j.source_sha256 THEN
            UPDATE club.academy_drill_video_jobs SET state='rejected',lease_token=NULL,lease_expires_at=NULL,
              finished_at=clock_timestamp() WHERE id=j.id;
            DELETE FROM club.academy_drill_video_sources s WHERE s.job_id=j.id;
            CONTINUE;
          END IF;
          v_lease:=gen_random_uuid();
          UPDATE club.academy_drill_video_jobs SET state='processing',attempts=attempts+1,
            lease_token=v_lease,lease_expires_at=clock_timestamp()+interval '5 minutes' WHERE id=j.id;
          RETURN QUERY SELECT j.id,v_lease,v_bytes,j.source_sha256;
          RETURN;
        END LOOP;
      END $claim$;

      -- Only the separately provisioned worker may submit outcomes. Bytes are
      -- trusted codec outputs, not proof of decoding merely from SQL checks.
      CREATE FUNCTION club.finish_drill_video(_job uuid,_lease uuid,_outcome text,_mp4 bytea,_thumbnail bytea,
        _duration_ms integer,_width integer,_height integer)
      RETURNS text LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
      DECLARE j club.academy_drill_video_jobs%ROWTYPE;v_state text;
      BEGIN
        SELECT q.* INTO j FROM club.academy_drill_video_jobs q
          WHERE q.id=_job AND q.state='processing' AND q.lease_token=_lease
            AND q.lease_expires_at>clock_timestamp() FOR UPDATE OF q;
        -- A row-lock wait must not extend an expired lease.
        IF NOT FOUND OR j.lease_expires_at<=clock_timestamp()
          THEN RAISE EXCEPTION 'drill_video_lease_invalid' USING ERRCODE='42501'; END IF;
        IF _outcome IS NULL OR _outcome NOT IN ('ready','retry','rejected')
          THEN RAISE EXCEPTION 'drill_video_outcome_invalid' USING ERRCODE='22023'; END IF;
        IF _outcome='ready' THEN
          IF _mp4 IS NULL OR octet_length(_mp4) NOT BETWEEN 12 AND 26214400
            OR substring(_mp4 FROM 5 FOR 4)<>decode('66747970','hex')
            OR _thumbnail IS NULL OR octet_length(_thumbnail) NOT BETWEEN 4 AND 1048576
            OR substring(_thumbnail FROM 1 FOR 2)<>decode('ffd8','hex')
            OR substring(_thumbnail FROM octet_length(_thumbnail)-1 FOR 2)<>decode('ffd9','hex')
            OR _duration_ms IS NULL OR _duration_ms NOT BETWEEN 1 AND 60000
            OR _width IS NULL OR _width NOT BETWEEN 2 AND 1280
            OR _height IS NULL OR _height NOT BETWEEN 2 AND 1280
            THEN RAISE EXCEPTION 'drill_video_result_invalid' USING ERRCODE='22023'; END IF;
        ELSIF _mp4 IS NOT NULL OR _thumbnail IS NOT NULL OR _duration_ms IS NOT NULL OR _width IS NOT NULL OR _height IS NOT NULL
          THEN RAISE EXCEPTION 'drill_video_unexpected_result' USING ERRCODE='22023'; END IF;
        IF NOT club.drill_video_target_current(j.drill_id,j.drill_version) THEN v_state:='discarded';
        ELSIF _outcome='retry' THEN v_state:=CASE WHEN j.attempts<3 THEN 'quarantined' ELSE 'rejected' END;
        ELSE v_state:=_outcome; END IF;
        IF v_state='ready' THEN
          INSERT INTO club.academy_drill_video_results(job_id,mp4,thumbnail,duration_ms,width,height)
            VALUES(j.id,_mp4,_thumbnail,_duration_ms,_width,_height);
        END IF;
        UPDATE club.academy_drill_video_jobs SET state=v_state,lease_token=NULL,lease_expires_at=NULL,
          finished_at=CASE WHEN v_state='quarantined' THEN NULL ELSE clock_timestamp() END WHERE id=j.id;
        IF v_state<>'quarantined' THEN DELETE FROM club.academy_drill_video_sources s WHERE s.job_id=j.id; END IF;
        RETURN v_state;
      END $finish$;

      REVOKE ALL ON FUNCTION club.drill_video_target_current(uuid,integer),club.claim_drill_video(),
        club.finish_drill_video(uuid,uuid,text,bytea,bytea,integer,integer,integer) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM club.academy_drill_video_jobs WHERE attempts<>0 OR state<>'quarantined')
          OR EXISTS(SELECT 1 FROM club.academy_drill_video_results)
          THEN RAISE EXCEPTION 'drill_video_processing_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION club.finish_drill_video(uuid,uuid,text,bytea,bytea,integer,integer,integer);
      DROP FUNCTION club.claim_drill_video(),club.drill_video_target_current(uuid,integer);
      DROP TABLE club.academy_drill_video_results;
      ALTER TABLE club.academy_drill_video_jobs DROP CONSTRAINT drill_video_job_lease,
        DROP CONSTRAINT drill_video_job_state,DROP COLUMN attempts,DROP COLUMN lease_token,
        DROP COLUMN lease_expires_at,DROP COLUMN finished_at,
        ADD CONSTRAINT academy_drill_video_jobs_state_check CHECK(state='quarantined');
      """);
}
