using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228102000_FootVersBusinessAccess")]
public sealed class FootVersBusinessAccess : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql(Verification);
        builder.Sql(Eligibility);
    }

    private const string Verification = """
      -- A previous 18+ social approval cannot attest verified identity and age 19+.
      -- No uploads, birth dates, phones or external document IDs enter this schema.
      CREATE TABLE footvers.business_checks(
        fan_id uuid PRIMARY KEY REFERENCES club.fan_network_members(identity_id) ON DELETE CASCADE,
        profile_revision integer NOT NULL CHECK(profile_revision>0),
        revision integer NOT NULL CHECK(revision>0), verified boolean NOT NULL,
        reviewed_by uuid NOT NULL, changed_at timestamptz NOT NULL DEFAULT clock_timestamp()
      );
      ALTER TABLE footvers.business_checks ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON footvers.business_checks FROM PUBLIC;

      -- Apply the same authoritative player-source precedence at the stricter age.
      -- The regular community rule stays unchanged, including for former players.
      DO $age$
      DECLARE src text:=pg_get_functiondef('club.fan_community_adult(uuid)'::regprocedure);
      BEGIN
        IF strpos(src,'club.fan_community_adult(')=0 OR strpos(src,'birth_date_override')=0
          OR strpos(src,'linked.id IS NULL')=0 OR strpos(src,'18 years')=0
          THEN RAISE EXCEPTION 'footvers_business_age_prerequisite_changed'; END IF;
        EXECUTE replace(replace(src,'club.fan_community_adult(','footvers.business_age('),'18 years','19 years');
      END $age$;
      REVOKE ALL ON FUNCTION footvers.business_age(uuid) FROM PUBLIC;

      CREATE FUNCTION footvers.business_identity(_fan uuid) RETURNS boolean
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT club.fan_network_active(_fan) AND footvers.business_age(_fan) AND EXISTS(
          SELECT 1 FROM identity.mobile_identities f WHERE f.id=_fan AND f.is_active AND f.role='fan'
            AND identity.has_current_guardian_phone_grant(f.normalized_phone) IS FALSE
            AND NOT EXISTS(SELECT 1 FROM identity.mobile_identities i WHERE i.normalized_phone=f.normalized_phone
              AND i.birthday>((CURRENT_TIMESTAMP AT TIME ZONE 'Asia/Nicosia')::date-interval '19 years')::date)
            AND NOT EXISTS(SELECT 1 FROM identity.fan_registration_evidence e WHERE e.normalized_phone=f.normalized_phone
              AND (NOT e.is_active OR e.birthday>((CURRENT_TIMESTAMP AT TIME ZONE 'Asia/Nicosia')::date-interval '19 years')::date)))
      $f$;
      CREATE FUNCTION footvers.business_until(_fan uuid) RETURNS timestamptz
      LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $f$
        SELECT club.footvers_paid_term('lefteria_fc',_fan)
          FROM footvers.business_checks c JOIN club.fan_network_members n ON n.identity_id=c.fan_id
          WHERE c.fan_id=_fan AND c.verified AND c.profile_revision=n.submitted_profile_revision
            AND footvers.business_identity(_fan)
      $f$;

      -- Withdraw the separate attestation on identity or membership changes. Changing
      -- ordinary directory visibility alone does not erase it.
      CREATE FUNCTION footvers.cancel_business_check() RETURNS trigger
      LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE target uuid;
      BEGIN
        IF TG_TABLE_NAME='mobile_identities' THEN
          target:=OLD.id;
          -- Invalidate an open first review too, before a check row exists.
          UPDATE club.fan_network_members SET revision=revision+1,updated_at=clock_timestamp()
            WHERE identity_id=target;
        ELSE target:=OLD.identity_id; END IF;
        UPDATE footvers.business_checks SET verified=false,revision=revision+1,changed_at=clock_timestamp()
          WHERE fan_id=target AND verified;
        RETURN NULL;
      END $f$;
      CREATE TRIGGER footvers_refresh_identity AFTER UPDATE ON identity.mobile_identities FOR EACH ROW
        WHEN (OLD.normalized_phone IS DISTINCT FROM NEW.normalized_phone OR OLD.birthday IS DISTINCT FROM NEW.birthday
          OR OLD.is_active IS DISTINCT FROM NEW.is_active OR OLD.role IS DISTINCT FROM NEW.role)
        EXECUTE FUNCTION footvers.cancel_business_check();
      CREATE TRIGGER footvers_refresh_member AFTER UPDATE ON club.fan_network_members FOR EACH ROW
        WHEN (OLD.state IS DISTINCT FROM NEW.state OR OLD.reviewed_adult IS DISTINCT FROM NEW.reviewed_adult
          OR OLD.submitted_profile_revision IS DISTINCT FROM NEW.submitted_profile_revision)
        EXECUTE FUNCTION footvers.cancel_business_check();

      CREATE FUNCTION club.footvers_business_verification(_digest text,_club text,_body jsonb) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE actor uuid; row_member club.fan_network_members%ROWTYPE; prior footvers.business_checks%ROWTYPE;
        fields text[]:=ARRAY['member_id','member_revision','revision','verified']; approve boolean;
      BEGIN
        actor:=club.footvers_operator(_digest,_club);
        IF actor IS NULL OR _club IS DISTINCT FROM 'lefteria_fc' THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF jsonb_typeof(_body) IS DISTINCT FROM 'object' OR jsonb_typeof(_body->'member_id') IS DISTINCT FROM 'string'
          OR octet_length(_body::text)>512 THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
        -- Same order as an identity update: identity, member, then attestation.
        PERFORM 1 FROM identity.mobile_identities f JOIN club.fan_network_members m ON f.id=m.identity_id
          WHERE m.member_id=(_body->>'member_id')::uuid FOR UPDATE OF f;
        IF NOT FOUND THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO row_member FROM club.fan_network_members WHERE member_id=(_body->>'member_id')::uuid FOR UPDATE;
        IF NOT FOUND THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO prior FROM footvers.business_checks WHERE fan_id=row_member.identity_id FOR UPDATE;
        IF _body-'member_id'<>'{}'::jsonb THEN
          IF NOT (_body ?& fields) OR _body-fields<>'{}'::jsonb OR jsonb_typeof(_body->'verified')<>'boolean'
            OR jsonb_typeof(_body->'member_revision')<>'number' OR jsonb_typeof(_body->'revision')<>'number'
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          IF row_member.revision<>(_body->>'member_revision')::int OR coalesce(prior.revision,0)<>(_body->>'revision')::int
            THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
          approve:=(_body->>'verified')::boolean;
          IF approve AND (footvers.business_identity(row_member.identity_id) IS NOT TRUE OR
            EXISTS(SELECT 1 FROM identity.admin_accounts a JOIN identity.mobile_identities f ON f.id=row_member.identity_id
              WHERE a.id=actor AND (a.normalized_phone=f.normalized_phone OR f.management_admin_id=actor OR EXISTS(
                SELECT 1 FROM identity.mobile_identities m WHERE m.management_admin_id=a.id AND m.normalized_phone=f.normalized_phone))))
            THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
          INSERT INTO footvers.business_checks AS v(fan_id,profile_revision,revision,verified,reviewed_by)
            VALUES(row_member.identity_id,row_member.submitted_profile_revision,1,approve,actor)
          ON CONFLICT(fan_id) DO UPDATE SET profile_revision=excluded.profile_revision,revision=v.revision+1,
            verified=excluded.verified,reviewed_by=actor,changed_at=clock_timestamp() RETURNING * INTO prior;
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,organization_id,
            action,outcome,reason_code,subject_digest)
            VALUES(gen_random_uuid(),'admin',clock_timestamp(),actor,_club,'admin.footvers.business.check','succeeded',
              CASE WHEN approve THEN 'verified_19' ELSE 'withdrawn' END,
              encode(sha256(convert_to(row_member.member_id::text,'UTF8')),'hex'));
        END IF;
        RETURN jsonb_build_object('member_id',row_member.member_id,'member_revision',row_member.revision,
          'revision',coalesce(prior.revision,0),'verified',coalesce(prior.verified AND
            prior.profile_revision=row_member.submitted_profile_revision,false));
      END $f$;
      REVOKE ALL ON FUNCTION club.footvers_business_verification(text,text,jsonb) FROM PUBLIC;
      """;

    private const string Eligibility = """
      -- The two reserved staff pages live outside this table. No ordinary
      -- owner, including a player with a complimentary card, receives an exception.
      CREATE FUNCTION footvers.require_business_owner() RETURNS trigger
      LANGUAGE plpgsql SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        IF NEW.state IN ('pending','approved') AND footvers.business_until(NEW.owner_id) IS NULL
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        RETURN NEW;
      END $f$;
      CREATE TRIGGER business_owner_required BEFORE INSERT OR UPDATE OF state,owner_id
        ON footvers.footvers_businesses FOR EACH ROW EXECUTE FUNCTION footvers.require_business_owner();

      DO $patch$
      DECLARE src text:=pg_get_functiondef('footvers.directory(text,uuid,jsonb)'::regprocedure);
      BEGIN
        IF strpos(src,'NOT club.fan_network_active(owner_id_value)')=0 OR strpos(src,'AND club.fan_network_active(b.owner_id)')=0
          OR strpos(src,'jsonb_build_object(''pages'',jsonb_agg')=0 THEN RAISE EXCEPTION 'business_directory_changed'; END IF;
        src:=replace(src,'NOT club.fan_network_active(owner_id_value)','footvers.business_until(owner_id_value) IS NULL');
        src:=replace(src,'AND club.fan_network_active(b.owner_id)','AND footvers.business_until(b.owner_id) IS NOT NULL');
        EXECUTE replace(src,'jsonb_build_object(''pages'',jsonb_agg',
          'jsonb_build_object(''can_create_business'',footvers.business_until(_id) IS NOT NULL,''pages'',jsonb_agg');
      END $patch$;
      REVOKE ALL ON ALL FUNCTIONS IN SCHEMA footvers FROM PUBLIC;
      DO $initial$ BEGIN
        IF EXISTS(SELECT 1 FROM footvers.business_checks) OR (SELECT count(*) FROM footvers.official_pages)<>2
          THEN RAISE EXCEPTION 'unexpected_business_access'; END IF;
      END $initial$;
      """;

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      DO $protect$ BEGIN RAISE EXCEPTION 'business_access_requires_forward_recovery'; END $protect$;
      """);
}
