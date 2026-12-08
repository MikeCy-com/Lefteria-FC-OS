using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261208110000_HomepagePlayerBirthdays")]
public sealed class HomepagePlayerBirthdays : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE club.home_birthday_permissions (
          organization_id varchar(32) NOT NULL, player_id varchar(128) COLLATE "C" NOT NULL,
          consented boolean NOT NULL DEFAULT false, entered_birth_date date,
          revision integer NOT NULL CHECK (revision > 0),
          updated_by uuid NOT NULL REFERENCES identity.admin_accounts(id), updated_at timestamptz NOT NULL,
          PRIMARY KEY (organization_id,player_id),
          FOREIGN KEY (organization_id,player_id) REFERENCES club.players(organization_id,id)
        );
        ALTER TABLE club.home_birthday_permissions ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON club.home_birthday_permissions FROM PUBLIC;

        -- Resolve the same Academy profile/enrollment date used on the player's profile.
        -- The legacy fallback is limited to the exact currently published player and snapshot.
        CREATE FUNCTION club.home_birthday_source_date(_owner text,_player text)
        RETURNS date LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog,pg_temp AS $fn$
          SELECT coalesce(
            (SELECT p.birth_date_override FROM club.academy_player_private_profiles p
             WHERE p.organization_id=_owner AND p.player_id=_player),
            (SELECT CASE WHEN count(*)=1 THEN min(r.applicant_birth_date) END
             FROM academy_intake.registration_placements x JOIN academy_intake.registrations r
               ON r.id=x.registration_id AND r.organization_id=x.organization_id
               AND r.onboarded_player_id=x.player_id AND r.status='approved'
             WHERE x.organization_id=_owner AND x.player_id=_player),
            (SELECT CASE WHEN count(*)=1 THEN min(CASE WHEN (s.source_json::jsonb->>'date_of_birth')
                 ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}$'
                 AND pg_input_is_valid(s.source_json::jsonb->>'date_of_birth','date')
                 THEN (s.source_json::jsonb->>'date_of_birth')::date END) END
             FROM public_sections.current c JOIN public_sections.documents d USING(snapshot_version)
             JOIN migration.public_sections_source s ON s.snapshot_version=c.snapshot_version
               AND s.collection='players' AND s.source_json::jsonb->>'id'=d.id
             WHERE c.id='current' AND d.kind='player' AND d.organization_id=_owner AND d.id=_player))
        $fn$;
        REVOKE ALL ON FUNCTION club.home_birthday_source_date(text,text) FROM PUBLIC;

        CREATE FUNCTION club.admin_home_birthday(_digest text,_owner text,_player text,
          _expected integer DEFAULT NULL,_consented boolean DEFAULT NULL,_date date DEFAULT NULL)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $fn$
        DECLARE actor uuid; item club.home_birthday_permissions%ROWTYPE; source_date date;
          today date:=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date;
        BEGIN
          actor:=club.require_player_birthday_manager(_digest,_owner,_player);
          PERFORM 1 FROM club.players WHERE organization_id=_owner AND id=_player FOR UPDATE;
          SELECT * INTO item FROM club.home_birthday_permissions WHERE organization_id=_owner AND player_id=_player;
          source_date:=club.home_birthday_source_date(_owner,_player);
          IF _expected IS NOT NULL THEN
            IF _expected<>coalesce(item.revision,0) THEN RAISE EXCEPTION 'birthday_conflict' USING ERRCODE='23505'; END IF;
            IF _consented IS NULL OR (_date IS NOT NULL AND (_date<DATE '1900-01-01' OR _date>today))
              OR (_consented AND (coalesce(source_date,_date) IS NULL OR coalesce(source_date,_date)>today
                OR coalesce(source_date,_date)<DATE '1900-01-01'))
              THEN RAISE EXCEPTION 'birthday_invalid' USING ERRCODE='22023'; END IF;
            INSERT INTO club.home_birthday_permissions AS h
              (organization_id,player_id,consented,entered_birth_date,revision,updated_by,updated_at)
              VALUES(_owner,_player,_consented,CASE WHEN source_date IS NULL THEN _date END,1,actor,clock_timestamp())
              ON CONFLICT(organization_id,player_id) DO UPDATE SET consented=excluded.consented,
                entered_birth_date=excluded.entered_birth_date,revision=h.revision+1,
                updated_by=excluded.updated_by,updated_at=excluded.updated_at RETURNING * INTO item;
          END IF;
          RETURN jsonb_build_object('organization_id',_owner,'player_id',_player,
            'revision',coalesce(item.revision,0),'consented',coalesce(item.consented,false),
            'birth_date',coalesce(source_date,item.entered_birth_date),'from_profile',source_date IS NOT NULL);
        END $fn$;
        REVOKE ALL ON FUNCTION club.admin_home_birthday(text,text,text,integer,boolean,date) FROM PUBLIC;

        CREATE FUNCTION public_content.current_home_birthdays() RETURNS jsonb
        LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $fn$
          WITH calendar AS (SELECT (statement_timestamp() AT TIME ZONE 'Asia/Nicosia')::date AS today),
          approved AS MATERIALIZED (
            SELECT p.organization_id,p.id,
              CASE WHEN p.organization_id='lefteria_fc_academy' THEN
                (regexp_match(p.name,U&'[^[:space:]\0085\00A0\1680\2000-\200A\2028\2029\202F\205F\3000]+'))[1]
                ELSE p.name END AS display_name,
              coalesce(club.home_birthday_source_date(p.organization_id,p.id),h.entered_birth_date) AS birthday
            FROM club.home_birthday_permissions h JOIN club.players p
              ON (p.organization_id,p.id)=(h.organization_id,h.player_id)
            WHERE h.consented AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
          )
          SELECT coalesce(jsonb_agg(jsonb_build_object('name',a.display_name,
              'month',extract(month FROM a.birthday)::integer,'day',extract(day FROM a.birthday)::integer,
              'today',extract(day FROM a.birthday)=extract(day FROM c.today))
              ORDER BY extract(day FROM a.birthday),a.display_name,a.organization_id,a.id),'[]'::jsonb)
          FROM approved a CROSS JOIN calendar c WHERE a.display_name IS NOT NULL AND a.birthday BETWEEN DATE '1900-01-01' AND c.today
            AND extract(month FROM a.birthday)=extract(month FROM c.today)
        $fn$;
        REVOKE ALL ON FUNCTION public_content.current_home_birthdays() FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $guard$ BEGIN
          IF EXISTS (SELECT 1 FROM club.home_birthday_permissions) THEN
            RAISE EXCEPTION 'preserve_birthday_permissions_before_rollback';
          END IF;
        END $guard$;
        DROP FUNCTION public_content.current_home_birthdays();
        DROP FUNCTION club.admin_home_birthday(text,text,text,integer,boolean,date);
        DROP FUNCTION club.home_birthday_source_date(text,text);
        DROP TABLE club.home_birthday_permissions;
        """);
}
