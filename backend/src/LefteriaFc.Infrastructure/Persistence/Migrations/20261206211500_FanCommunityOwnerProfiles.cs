using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261206211500_FanCommunityOwnerProfiles")]
public sealed class FanCommunityOwnerProfiles : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE club.fan_community_profiles (
        identity_id uuid PRIMARY KEY REFERENCES identity.mobile_identities(id) ON DELETE CASCADE,
        handle text UNIQUE CHECK (handle ~ '^[a-z0-9][a-z0-9_.-]{1,28}[a-z0-9]$'),
        display_name text NOT NULL CHECK (length(display_name) BETWEEN 1 AND 60),
        bio text NOT NULL DEFAULT '' CHECK (length(bio)<=240),
        city text NOT NULL DEFAULT '' CHECK (length(city)<=80),
        cover_jpeg bytea CHECK (octet_length(cover_jpeg) BETWEEN 4 AND 1048576),
        revision integer NOT NULL CHECK (revision>0),
        updated_at timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP
      );
      ALTER TABLE club.fan_community_profiles ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.fan_community_profiles FROM PUBLIC;

      -- Resolve age only inside the database. A linked player record takes precedence
      -- over a self-editable fan birthday. Never return dates of birth to the app.
      CREATE FUNCTION club.fan_community_adult(_identity uuid) RETURNS boolean
      LANGUAGE plpgsql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $age$
      DECLARE fan identity.mobile_identities%ROWTYPE; linked record; birth date; raw_birth text;
        today date := (CURRENT_TIMESTAMP AT TIME ZONE 'Asia/Nicosia')::date;
      BEGIN
        SELECT * INTO fan FROM identity.mobile_identities WHERE id=_identity AND role='fan' AND is_active;
        IF NOT FOUND THEN RETURN false; END IF;
        IF EXISTS(SELECT 1 FROM identity.mobile_identities WHERE normalized_phone=fan.normalized_phone
          AND role<>'player' AND birthday>(today-interval '18 years')::date) THEN RETURN false; END IF;
        IF NOT EXISTS(SELECT 1 FROM identity.mobile_identities WHERE normalized_phone=fan.normalized_phone AND role='player')
        THEN RETURN coalesce(fan.birthday <= (today-interval '18 years')::date,false); END IF;

        FOR linked IN SELECT m.id AS account_id, p.id, p.organization_id, raw.source_json::jsonb AS source
          FROM identity.mobile_identities m
          LEFT JOIN identity.mobile_record_links l ON l.identity_id=m.id AND l.normalized_phone=m.normalized_phone
            AND l.role='player' AND l.collection='players' AND l.kind='player_own'
          LEFT JOIN identity.canonical_contact_bindings b ON b.source_id=l.record_id AND b.collection=l.collection
            AND b.kind=l.kind AND b.normalized_phone=m.normalized_phone
          LEFT JOIN club.players p ON p.id=b.source_id AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
          LEFT JOIN migration.roster_source_documents raw ON raw.collection='players' AND raw.source_id=p.id
          WHERE m.normalized_phone=fan.normalized_phone AND m.role='player'
        LOOP
          IF linked.id IS NULL THEN RETURN false; END IF;
          SELECT pp.birth_date_override INTO birth FROM club.academy_player_private_profiles pp
            WHERE pp.player_id=linked.id AND pp.organization_id=linked.organization_id;
          IF birth IS NULL THEN
            SELECT min(r.applicant_birth_date) INTO birth FROM academy_intake.registration_placements p
              JOIN academy_intake.registrations r ON r.id=p.registration_id AND r.organization_id=p.organization_id
                AND r.onboarded_player_id=p.player_id AND r.status='approved'
              WHERE p.player_id=linked.id AND p.organization_id=linked.organization_id
              HAVING count(*)=1;
          END IF;
          IF birth IS NULL THEN
            raw_birth:=coalesce(linked.source->>'date_of_birth',linked.source->>'birthday',linked.source->>'dob');
            IF raw_birth IS NULL OR raw_birth !~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}($|T)'
            THEN RETURN false; END IF;
            BEGIN birth:=left(raw_birth,10)::date;
            EXCEPTION WHEN invalid_datetime_format OR datetime_field_overflow THEN RETURN false; END;
          END IF;
          IF birth IS NULL OR birth>(today-interval '18 years')::date THEN RETURN false; END IF;
        END LOOP;
        RETURN true;
      END $age$;
      REVOKE ALL ON FUNCTION club.fan_community_adult(uuid) FROM PUBLIC;

      CREATE FUNCTION club.fan_community_owner(_sid uuid,_generation bigint,_id uuid,_phone text,
        _role text,_expires timestamptz,_action text,_version integer,_handle text,_display text,_bio text,_city text,_image bytea)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $profile$
      DECLARE item club.fan_community_profiles%ROWTYPE; adult boolean; fallback_name text;
      BEGIN
        IF _role IS DISTINCT FROM 'fan' THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_id,_phone,_role,_expires);
        IF _action IS NULL OR _action NOT IN ('read','save','cover_set','cover_remove')
          THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        IF _action<>'read' THEN PERFORM pg_advisory_xact_lock(hashtextextended('fan-community/'||_id::text,0)); END IF;
        SELECT * INTO item FROM club.fan_community_profiles WHERE identity_id=_id;
        SELECT left(display_name,60) INTO STRICT fallback_name FROM identity.mobile_identities WHERE id=_id;
        adult:=club.fan_community_adult(_id);
        IF _action<>'read' THEN
          IF _version IS DISTINCT FROM coalesce(item.revision,0) THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
          IF _action='save' THEN
            IF _handle IS NULL OR _handle IN ('lefteria-fc','lefteria-academy') OR _handle !~ '^[a-z0-9][a-z0-9_.-]{1,28}[a-z0-9]$' OR _display IS NULL
              OR length(_display) NOT BETWEEN 1 AND 60 OR btrim(_display)<>_display
              OR _bio IS NULL OR length(_bio)>240 OR _city IS NULL OR length(_city)>80
              OR (_display||_city)~'[[:cntrl:]]' OR _image IS NOT NULL
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
            INSERT INTO club.fan_community_profiles(identity_id,handle,display_name,bio,city,revision)
              VALUES(_id,_handle,_display,_bio,_city,1)
              ON CONFLICT(identity_id) DO UPDATE SET handle=EXCLUDED.handle,display_name=EXCLUDED.display_name,
                bio=EXCLUDED.bio,city=EXCLUDED.city,updated_at=clock_timestamp(),revision=fan_community_profiles.revision+1
              RETURNING * INTO item;
          ELSIF _action='cover_set' THEN
            IF NOT adult THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
            IF _image IS NULL OR octet_length(_image) NOT BETWEEN 4 AND 1048576
              OR substring(_image FROM 1 FOR 2)<>decode('ffd8','hex')
              OR substring(_image FROM octet_length(_image)-1 FOR 2)<>decode('ffd9','hex')
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
            INSERT INTO club.fan_community_profiles(identity_id,display_name,cover_jpeg,revision)
              VALUES(_id,fallback_name,_image,1)
              ON CONFLICT(identity_id) DO UPDATE SET cover_jpeg=EXCLUDED.cover_jpeg,updated_at=clock_timestamp(),
                revision=fan_community_profiles.revision+1 RETURNING * INTO item;
          ELSIF item.cover_jpeg IS NOT NULL THEN
            UPDATE club.fan_community_profiles SET cover_jpeg=NULL,revision=revision+1,updated_at=clock_timestamp()
              WHERE identity_id=_id RETURNING * INTO item;
          END IF;
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,reason_code)
            VALUES(gen_random_uuid(),'mobile',clock_timestamp(),_id,_sid,'mobile.fan.community_profile','succeeded',_action);
        END IF;
        RETURN jsonb_build_object('handle',item.handle,'display_name',coalesce(item.display_name,fallback_name),
          'bio',coalesce(item.bio,''),'city',coalesce(item.city,''),'revision',coalesce(item.revision,0),
          'has_cover',item.cover_jpeg IS NOT NULL,'can_use_cover',adult);
      END $profile$;
      REVOKE ALL ON FUNCTION club.fan_community_owner(uuid,bigint,uuid,text,text,timestamptz,text,integer,text,text,text,text,bytea) FROM PUBLIC;

      CREATE FUNCTION club.read_fan_owner_cover(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,_expires timestamptz)
      RETURNS bytea LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $cover$
      BEGIN
        IF _role IS DISTINCT FROM 'fan' THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_id,_phone,_role,_expires);
        IF NOT club.fan_community_adult(_id) THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
        RETURN (SELECT cover_jpeg FROM club.fan_community_profiles WHERE identity_id=_id);
      END $cover$;
      REVOKE ALL ON FUNCTION club.read_fan_owner_cover(uuid,bigint,uuid,text,text,timestamptz) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      LOCK TABLE club.fan_community_profiles IN ACCESS EXCLUSIVE MODE;
      DO $rollback$ BEGIN
        IF EXISTS(SELECT 1 FROM club.fan_community_profiles) THEN
          RAISE EXCEPTION 'Stored fan profiles require forward recovery or an explicit backup and removal before rollback';
        END IF;
      END $rollback$;
      DROP FUNCTION club.read_fan_owner_cover(uuid,bigint,uuid,text,text,timestamptz);
      DROP FUNCTION club.fan_community_owner(uuid,bigint,uuid,text,text,timestamptz,text,integer,text,text,text,text,bytea);
      DROP FUNCTION club.fan_community_adult(uuid);
      DROP TABLE club.fan_community_profiles;
      """);
}
