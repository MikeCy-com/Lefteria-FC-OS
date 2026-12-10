using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Dark public-profile projection. The owner-controlled release gate,
/// verified guardian/staff decisions and current public roster all fail closed.
/// No changes to the existing public roster or historical imported statistics.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209120500_AcademySportingProfileRead")]
public sealed class AcademySportingProfileRead : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE public_content.academy_sporting_profile_release (
        id text PRIMARY KEY CHECK(id='public'),
        enabled boolean NOT NULL DEFAULT false,
        policy_version integer NOT NULL CHECK(policy_version=1),
        reviewed_by uuid REFERENCES identity.admin_accounts(id),
        reviewed_at timestamptz,
        CHECK((NOT enabled AND reviewed_by IS NULL AND reviewed_at IS NULL)
          OR (enabled AND reviewed_by IS NOT NULL AND reviewed_at IS NOT NULL))
      );
      INSERT INTO public_content.academy_sporting_profile_release(id,enabled,policy_version)
        VALUES('public',false,1);
      ALTER TABLE public_content.academy_sporting_profile_release ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON public_content.academy_sporting_profile_release FROM PUBLIC;

      CREATE FUNCTION public_content.read_academy_sporting_profile(_player text)
      RETURNS jsonb LANGUAGE plpgsql STABLE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $profile$
      DECLARE v_all jsonb;v_season jsonb;v_season_id text;v_season_name text;v_count bigint;
      BEGIN
        IF _player IS NULL OR length(_player) NOT BETWEEN 1 AND 128 OR _player ~ '[[:cntrl:]]'
          OR NOT EXISTS(
            SELECT 1 FROM public_content.academy_sporting_profile_release r
            JOIN identity.admin_accounts a ON a.id=r.reviewed_by AND a.is_active
              AND a.role='super_admin' AND NOT a.invite_pending
            JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id
              AND g.organization_id='lefteria_fc_academy'
            WHERE r.id='public' AND r.enabled AND r.policy_version=1
              AND r.reviewed_at<=statement_timestamp())
          THEN RETURN NULL; END IF;
        -- The existing authority independently checks both current decisions
        -- and the exact published Academy player. Never grant its helpers.
        v_all:=club.read_approved_academy_official_statistics(_player,NULL);
        IF v_all IS NULL THEN RETURN NULL; END IF;

        -- The current season is an explicit published marker. Multiple or
        -- malformed markers mean unknown, never a guess based on dates.
        IF NOT EXISTS(
          SELECT 1 FROM public_sections.current c JOIN public_sections.documents d USING(snapshot_version)
          WHERE c.id='current' AND d.kind='season' AND d.organization_id='lefteria_fc_academy'
            AND (jsonb_typeof(d.data_json->'is_current') IS DISTINCT FROM 'boolean'
              OR jsonb_typeof(d.data_json->'is_archived') IS DISTINCT FROM 'boolean'
              OR jsonb_typeof(d.data_json->'name') IS DISTINCT FROM 'string'
              OR length(btrim(d.data_json->>'name')) NOT BETWEEN 1 AND 100
              OR d.data_json->>'name' ~ '[[:cntrl:]]'))
        THEN
          SELECT count(*),min(d.id),min(d.data_json->>'name')
          INTO v_count,v_season_id,v_season_name
          FROM public_sections.current c JOIN public_sections.documents d USING(snapshot_version)
          WHERE c.id='current' AND d.kind='season' AND d.organization_id='lefteria_fc_academy'
            AND d.data_json->'is_current'='true'::jsonb AND d.data_json->'is_archived'='false'::jsonb;
          IF v_count=1 AND length(v_season_id) BETWEEN 1 AND 128 THEN
            v_season:=club.read_approved_academy_official_statistics(_player,v_season_id);
            IF v_season IS NOT NULL THEN
              v_season:=jsonb_build_object('id',v_season_id,'name',v_season_name,
                'statistics',v_season-'coverage'-'season_id');
            END IF;
          END IF;
        END IF;
        -- Explicit public envelope; no consent, identity, report, vote or
        -- match identifiers are copied from any private tables.
        RETURN jsonb_build_object('organization_id','lefteria_fc_academy','player_id',_player,
          'coverage','verified_native_official_only','all_verified',v_all-'coverage'-'season_id',
          'current_season',v_season);
      END $profile$;
      REVOKE ALL ON FUNCTION public_content.read_academy_sporting_profile(text) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM public_content.academy_sporting_profile_release WHERE enabled OR reviewed_by IS NOT NULL)
          THEN RAISE EXCEPTION 'academy_sporting_profile_release_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION public_content.read_academy_sporting_profile(text);
      DROP TABLE public_content.academy_sporting_profile_release;
      """);
}
