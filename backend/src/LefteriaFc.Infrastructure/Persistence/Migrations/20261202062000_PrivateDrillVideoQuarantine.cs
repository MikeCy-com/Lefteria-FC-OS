using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261202062000_PrivateDrillVideoQuarantine")]
public sealed class PrivateDrillVideoQuarantine : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Untrusted sources are never served. No worker or HTTP route is enabled.
      CREATE TABLE club.academy_drill_video_jobs (
        id uuid PRIMARY KEY,
        drill_id uuid NOT NULL,
        drill_version integer NOT NULL,
        actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        state text NOT NULL DEFAULT 'quarantined' CHECK(state='quarantined'),
        source_size integer NOT NULL CHECK(source_size BETWEEN 1 AND 52428800),
        source_sha256 bytea NOT NULL CHECK(octet_length(source_sha256)=32),
        FOREIGN KEY(drill_id,drill_version)
          REFERENCES club.academy_coaching_drill_versions(drill_id,version) ON DELETE RESTRICT
      );
      CREATE INDEX academy_drill_video_jobs_target ON club.academy_drill_video_jobs(drill_id,drill_version);
      CREATE TABLE club.academy_drill_video_sources (
        job_id uuid PRIMARY KEY REFERENCES club.academy_drill_video_jobs(id) ON DELETE RESTRICT,
        source_bytes bytea NOT NULL CHECK(octet_length(source_bytes) BETWEEN 1 AND 52428800)
      );
      ALTER TABLE club.academy_drill_video_jobs ENABLE ROW LEVEL SECURITY;
      ALTER TABLE club.academy_drill_video_sources ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.academy_drill_video_jobs,club.academy_drill_video_sources FROM PUBLIC;

      CREATE FUNCTION club.enqueue_drill_video(_digest text,_drill uuid,_version integer,_job uuid,_source bytea)
      RETURNS uuid LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $enqueue$
      DECLARE v_actor uuid;v_session uuid;
      BEGIN
        SELECT actor_id,session_id INTO v_actor,v_session FROM club.require_central_academy_drills(_digest,true);
        IF _job IS NULL OR _job='00000000-0000-0000-0000-000000000000'::uuid
          OR _source IS NULL OR octet_length(_source) NOT BETWEEN 1 AND 52428800
          THEN RAISE EXCEPTION 'drill_video_invalid' USING ERRCODE='22023'; END IF;
        -- Reuse the exact current drill lifecycle and academy authority.
        PERFORM club.authorize_drill_image_upload(_digest,_drill,_version);
        -- Serialize admission to enforce global and per-drill storage limits.
        PERFORM pg_advisory_xact_lock(1749624101,620);
        IF (SELECT count(*) FROM club.academy_drill_video_jobs)>=20
          OR (SELECT count(*) FROM club.academy_drill_video_jobs WHERE drill_id=_drill)>=3
          THEN RAISE EXCEPTION 'drill_video_quarantine_full' USING ERRCODE='54000'; END IF;
        INSERT INTO club.academy_drill_video_jobs(id,drill_id,drill_version,actor_id,source_size,source_sha256)
          VALUES(_job,_drill,_version,v_actor,octet_length(_source),sha256(_source));
        INSERT INTO club.academy_drill_video_sources(job_id,source_bytes) VALUES(_job,_source);
        INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,organization_id,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,v_session,'admin.drill.video.quarantine','succeeded',
            'lefteria_fc_academy','private_versioned_drill_video');
        RETURN _job;
      END $enqueue$;
      REVOKE ALL ON FUNCTION club.enqueue_drill_video(text,uuid,integer,uuid,bytea) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM club.academy_drill_video_jobs)
          THEN RAISE EXCEPTION 'drill_video_quarantine_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION club.enqueue_drill_video(text,uuid,integer,uuid,bytea);
      DROP TABLE club.academy_drill_video_sources,club.academy_drill_video_jobs;
      """);
}
