using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Private Academy player details; original enrollment stays immutable.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261129210000_AcademyPlayerSportingDetails")]
public sealed class AcademyPlayerSportingDetails : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      ALTER TABLE club.academy_player_private_profiles
        ADD COLUMN registration_number varchar(80) CHECK(registration_number IS NULL OR (length(registration_number)>0 AND registration_number=btrim(registration_number) AND registration_number !~ '[[:cntrl:]]')),
        ADD COLUMN nationality varchar(80) CHECK(nationality IS NULL OR (length(nationality)>0 AND nationality=btrim(nationality) AND nationality !~ '[[:cntrl:]]')),
        ADD COLUMN birth_date_override date CHECK(birth_date_override >= DATE '1900-01-01'),
        ADD COLUMN preferred_foot varchar(5) CHECK(preferred_foot IN ('Right','Left','Both')),
        ADD COLUMN height_cm integer CHECK(height_cm BETWEEN 30 AND 250),
        ADD COLUMN weight_kg numeric(5,1) CHECK(weight_kg BETWEEN 2 AND 300);

      CREATE OR REPLACE FUNCTION club.read_admin_academy_player_profile(
        _digest text,_player text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $read_profile$
      DECLARE v_actor uuid;v_session uuid;v_name text;v_details jsonb;
      BEGIN
        SELECT actor_id,session_id,player_name INTO STRICT v_actor,v_session,v_name
          FROM club.authorize_academy_private_profile(_digest,_player,false);
        SELECT jsonb_build_object(
          'organization_id','lefteria_fc_academy','player_id',p.id,
          'official_name',v_name,'official_number',p.number,
          'official_position',p.position,
          'biography',coalesce(a.biography,''),
          'preferred_position',coalesce(a.preferred_position,''),
          'preferred_number',a.preferred_number,
          'has_portrait',a.portrait_jpeg IS NOT NULL,
          'revision',coalesce(a.revision,0),
          'updated_at',a.updated_at,
          'registration',r.details,
          'registration_number',a.registration_number,'nationality',a.nationality,
          'birth_date_override',a.birth_date_override,
          'birth_date',coalesce(a.birth_date_override,(r.details->>'applicant_birth_date')::date),
          'preferred_foot',a.preferred_foot,'height_cm',a.height_cm,'weight_kg',a.weight_kg,
          'current_contact',CASE WHEN c.player_id IS NULL THEN NULL ELSE jsonb_build_object(
            'name',c.contact_name,'relationship',c.relationship,'phone',c.phone,'email',c.email,
            'revision',c.revision,'updated_at',c.updated_at) END,
          'academy_group_ids',coalesce((SELECT jsonb_agg(m.group_id ORDER BY m.group_id)
            FROM (SELECT p.primary_academy_group_id AS group_id WHERE p.primary_academy_group_id IS NOT NULL
                  UNION SELECT g.academy_group_id FROM club.player_academy_groups g
                    WHERE g.organization_id=p.organization_id AND g.player_id=p.id) m),'[]'::jsonb))
        INTO v_details
        FROM club.players p
        LEFT JOIN club.academy_player_private_profiles a ON a.player_id=p.id
        LEFT JOIN club.academy_player_contact_details c ON c.player_id=p.id AND c.organization_id=p.organization_id
        LEFT JOIN LATERAL (
          SELECT jsonb_build_object(
            'id',i.id,'applicant_first_name',i.applicant_first_name,
            'applicant_last_name',i.applicant_last_name,
            'applicant_birth_date',i.applicant_birth_date,
            'guardian_name',i.guardian_name,
            'guardian_relationship',i.guardian_relationship,
            'guardian_phone',i.guardian_phone,
            'guardian_email',i.guardian_email,
            'submitted_at',i.submitted_at,'approved_at',i.decided_at
          ) AS details
          FROM academy_intake.registration_placements placement
          JOIN academy_intake.registrations i
            ON i.id=placement.registration_id
              AND i.organization_id=placement.organization_id
              AND i.onboarded_player_id=placement.player_id
              AND i.status='approved'
          WHERE placement.organization_id=p.organization_id
            AND placement.player_id=p.id
        ) r ON true
        WHERE p.id=_player AND p.organization_id='lefteria_fc_academy';
        RETURN v_details;
      END $read_profile$;

      CREATE FUNCTION club.write_admin_academy_player_details(
        _digest text,_player text,_expected integer,_bio text,_position text,_number integer,
        _registration text,_nationality text,_birth date,_foot text,_height integer,_weight numeric
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $details$
      DECLARE v_result jsonb;
      BEGIN
        IF (_registration IS NOT NULL AND (length(_registration) NOT BETWEEN 1 AND 80 OR _registration<>btrim(_registration) OR _registration ~ '[[:cntrl:]]'))
          OR (_nationality IS NOT NULL AND (length(_nationality) NOT BETWEEN 1 AND 80 OR _nationality<>btrim(_nationality) OR _nationality ~ '[[:cntrl:]]'))
          OR (_birth IS NOT NULL AND (_birth<DATE '1900-01-01' OR _birth>(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date))
          OR (_foot IS NOT NULL AND _foot NOT IN ('Right','Left','Both'))
          OR (_height IS NOT NULL AND _height NOT BETWEEN 30 AND 250)
          OR (_weight IS NOT NULL AND (_weight NOT BETWEEN 2 AND 300 OR _weight<>round(_weight,1)))
        THEN RAISE EXCEPTION 'player_profile_invalid_details' USING ERRCODE='22023'; END IF;
        -- Reuse the exact all-group authorization, audited revision check and
        -- row lock from the existing private profile write in one transaction.
        v_result:=club.write_admin_academy_player_profile(_digest,_player,_expected,_bio,_position,_number);
        UPDATE club.academy_player_private_profiles SET registration_number=_registration,
          nationality=_nationality,birth_date_override=_birth,preferred_foot=_foot,
          height_cm=_height,weight_kg=_weight
        WHERE player_id=_player AND organization_id='lefteria_fc_academy';
        RETURN v_result;
      END $details$;
      REVOKE ALL ON FUNCTION club.write_admin_academy_player_details(text,text,integer,text,text,integer,text,text,date,text,integer,numeric) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $guard$ BEGIN
        IF EXISTS(SELECT 1 FROM club.academy_player_private_profiles WHERE
          registration_number IS NOT NULL OR nationality IS NOT NULL OR birth_date_override IS NOT NULL
          OR preferred_foot IS NOT NULL OR height_cm IS NOT NULL OR weight_kg IS NOT NULL)
        THEN RAISE EXCEPTION 'player_details_requires_forward_recovery'; END IF;
      END $guard$;
      DROP FUNCTION club.write_admin_academy_player_details(text,text,integer,text,text,integer,text,text,date,text,integer,numeric);
      CREATE OR REPLACE FUNCTION club.read_admin_academy_player_profile(
        _digest text,_player text
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $read_profile$
      DECLARE v_actor uuid;v_session uuid;v_name text;v_details jsonb;
      BEGIN
        SELECT actor_id,session_id,player_name INTO STRICT v_actor,v_session,v_name
          FROM club.authorize_academy_private_profile(_digest,_player,false);
        SELECT jsonb_build_object(
          'organization_id','lefteria_fc_academy','player_id',p.id,
          'official_name',v_name,'official_number',p.number,
          'official_position',p.position,
          'biography',coalesce(a.biography,''),
          'preferred_position',coalesce(a.preferred_position,''),
          'preferred_number',a.preferred_number,
          'has_portrait',a.portrait_jpeg IS NOT NULL,
          'revision',coalesce(a.revision,0),
          'updated_at',a.updated_at,
          'registration',r.details,
          'current_contact',CASE WHEN c.player_id IS NULL THEN NULL ELSE jsonb_build_object(
            'name',c.contact_name,'relationship',c.relationship,'phone',c.phone,'email',c.email,
            'revision',c.revision,'updated_at',c.updated_at) END,
          'academy_group_ids',coalesce((SELECT jsonb_agg(m.group_id ORDER BY m.group_id)
            FROM (SELECT p.primary_academy_group_id AS group_id WHERE p.primary_academy_group_id IS NOT NULL
                  UNION SELECT g.academy_group_id FROM club.player_academy_groups g
                    WHERE g.organization_id=p.organization_id AND g.player_id=p.id) m),'[]'::jsonb))
        INTO v_details
        FROM club.players p
        LEFT JOIN club.academy_player_private_profiles a ON a.player_id=p.id
        LEFT JOIN club.academy_player_contact_details c ON c.player_id=p.id AND c.organization_id=p.organization_id
        LEFT JOIN LATERAL (
          SELECT jsonb_build_object(
            'id',i.id,'applicant_first_name',i.applicant_first_name,
            'applicant_last_name',i.applicant_last_name,
            'applicant_birth_date',i.applicant_birth_date,
            'guardian_name',i.guardian_name,
            'guardian_relationship',i.guardian_relationship,
            'guardian_phone',i.guardian_phone,
            'guardian_email',i.guardian_email,
            'submitted_at',i.submitted_at,'approved_at',i.decided_at
          ) AS details
          FROM academy_intake.registration_placements placement
          JOIN academy_intake.registrations i
            ON i.id=placement.registration_id
              AND i.organization_id=placement.organization_id
              AND i.onboarded_player_id=placement.player_id
              AND i.status='approved'
          WHERE placement.organization_id=p.organization_id
            AND placement.player_id=p.id
        ) r ON true
        WHERE p.id=_player AND p.organization_id='lefteria_fc_academy';
        RETURN v_details;
      END $read_profile$;
      ALTER TABLE club.academy_player_private_profiles
        DROP COLUMN registration_number,DROP COLUMN nationality,DROP COLUMN birth_date_override,
        DROP COLUMN preferred_foot,DROP COLUMN height_cm,DROP COLUMN weight_kg;
      """);
}
