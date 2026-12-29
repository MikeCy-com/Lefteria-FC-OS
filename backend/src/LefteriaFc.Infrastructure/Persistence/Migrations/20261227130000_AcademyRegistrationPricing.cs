using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261227130000_AcademyRegistrationPricing")]
public sealed class AcademyRegistrationPricingMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE SCHEMA academy_pricing;
        REVOKE ALL ON SCHEMA academy_pricing FROM PUBLIC;

        -- Append-only publication history. No applicant, document or payment data.
        CREATE TABLE academy_pricing.cards (
          revision integer PRIMARY KEY CHECK(revision>0),
          actor_id uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
          request_id uuid NOT NULL CHECK(request_id<>'00000000-0000-0000-0000-000000000000'),
          expected_version text NOT NULL CHECK(length(expected_version) BETWEEN 1 AND 100),
          monthly integer[] NOT NULL CHECK(array_dims(monthly) IS NOT DISTINCT FROM '[1:5]'
            AND array_position(monthly,NULL) IS NULL AND 0<=ALL(monthly) AND 100000>=ALL(monthly)),
          registration integer NOT NULL CHECK(registration BETWEEN 0 AND 100000),
          kit integer NOT NULL CHECK(kit BETWEEN 0 AND 100000),
          printing integer NOT NULL CHECK(printing BETWEEN 0 AND 100000),
          confirmed_exception boolean NOT NULL,
          published_at timestamptz NOT NULL DEFAULT clock_timestamp(),
          UNIQUE(actor_id,request_id),
          CHECK(confirmed_exception OR (registration>0 AND kit>0 AND printing>0 AND monthly[1]>0
            AND monthly[1]<=monthly[2] AND monthly[2]<=monthly[3] AND monthly[3]<=monthly[4]
            AND monthly[4]<=monthly[5]))
        );
        -- This row exists even before the first publication. A shared lock
        -- held by a family submission therefore also blocks the first save.
        CREATE TABLE academy_pricing.current_revision (
          singleton boolean PRIMARY KEY CHECK(singleton),
          revision integer REFERENCES academy_pricing.cards(revision) ON DELETE RESTRICT
        );
        INSERT INTO academy_pricing.current_revision(singleton) VALUES(true);
        ALTER TABLE academy_pricing.current_revision ENABLE ROW LEVEL SECURITY;
        ALTER TABLE academy_pricing.cards ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON ALL TABLES IN SCHEMA academy_pricing FROM PUBLIC;

        CREATE FUNCTION academy_pricing.current_card() RETURNS jsonb
        LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp
        AS $current$
        DECLARE n integer; card academy_pricing.cards%ROWTYPE;
        BEGIN
          SELECT revision INTO STRICT n FROM academy_pricing.current_revision WHERE singleton FOR SHARE;
          IF n IS NULL THEN RETURN jsonb_build_object('revision',0,'rates',NULL); END IF;
          SELECT * INTO STRICT card FROM academy_pricing.cards WHERE revision=n;
          RETURN jsonb_build_object('revision',n,'rates',jsonb_build_object(
            'monthly',card.monthly,'registration',card.registration,'kit',card.kit,'printing',card.printing));
        END $current$;

        CREATE FUNCTION academy_pricing.admin_card(
          _digest text,_write boolean,_request uuid,_expected text,_baseline text,
          _monthly integer[],_registration integer,_kit integer,_printing integer,_confirmed boolean
        ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $admin$
        DECLARE
          actor uuid; session_id uuid; n integer; prior academy_pricing.cards%ROWTYPE;
          owner_id constant text:='lefteria_fc_academy';
        BEGIN
          IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$' THEN
            RAISE EXCEPTION 'pricing_denied' USING ERRCODE='42501';
          END IF;
          BEGIN
            PERFORM identity.lock_admin_club_authority(_digest,owner_id);
          EXCEPTION WHEN raise_exception THEN
            RAISE EXCEPTION 'pricing_denied' USING ERRCODE='42501';
          END;
          IF _write THEN
            SELECT revision INTO STRICT n FROM academy_pricing.current_revision WHERE singleton FOR UPDATE;
          END IF;
          SELECT a.id,s.id INTO actor,session_id
          FROM identity.admin_sessions s JOIN identity.admin_accounts a ON a.id=s.admin_account_id
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=owner_id
          WHERE s.token_digest=_digest AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
            AND a.is_active AND NOT a.invite_pending AND NOT a.otp2fa_enabled
            AND a.password_hash IS NOT NULL AND a.role='super_admin';
          IF NOT FOUND THEN RAISE EXCEPTION 'pricing_denied' USING ERRCODE='42501'; END IF;
          IF _write IS FALSE THEN RETURN academy_pricing.current_card(); END IF;
          IF _write IS NULL OR _request IS NULL OR _request='00000000-0000-0000-0000-000000000000'
            OR _expected IS NULL OR length(_expected) NOT BETWEEN 1 AND 100 OR _confirmed IS NULL
            OR array_dims(_monthly) IS DISTINCT FROM '[1:5]'
            OR _registration IS NULL OR _kit IS NULL OR _printing IS NULL
          THEN RAISE EXCEPTION 'invalid_pricing' USING ERRCODE='22023'; END IF;
          SELECT * INTO prior FROM academy_pricing.cards WHERE actor_id=actor AND request_id=_request;
          IF FOUND THEN
            IF (prior.expected_version,prior.monthly,prior.registration,prior.kit,prior.printing,prior.confirmed_exception)
               IS DISTINCT FROM (_expected,_monthly,_registration,_kit,_printing,_confirmed)
            THEN RAISE EXCEPTION 'request_conflict' USING ERRCODE='P4090'; END IF;
            -- Do not overwrite or misrepresent a newer publication on retry.
            RETURN academy_pricing.current_card();
          END IF;
          IF n IS NULL AND _baseline IS NULL THEN RAISE EXCEPTION 'pricing_unavailable'; END IF;
          IF _expected IS DISTINCT FROM (CASE WHEN n IS NULL THEN _baseline ELSE 'db-'||n END)
          THEN RAISE EXCEPTION 'pricing_changed' USING ERRCODE='P4090'; END IF;
          n:=coalesce(n,0)+1;
          BEGIN
            INSERT INTO academy_pricing.cards(revision,actor_id,request_id,expected_version,
              monthly,registration,kit,printing,confirmed_exception)
            VALUES(n,actor,_request,_expected,_monthly,_registration,_kit,_printing,_confirmed);
          EXCEPTION WHEN check_violation THEN
            RAISE EXCEPTION 'invalid_pricing' USING ERRCODE='22023';
          END;
          UPDATE academy_pricing.current_revision SET revision=n WHERE singleton;
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,
            action,outcome,organization_id,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),actor,session_id,
            'admin.academy.registration_pricing','succeeded',owner_id,
            CASE WHEN _confirmed THEN 'pricing_exception' ELSE 'pricing_published' END);
          RETURN academy_pricing.current_card();
        END $admin$;
        REVOKE ALL ON ALL FUNCTIONS IN SCHEMA academy_pricing FROM PUBLIC;
        """);

    // Empty installations may roll back. After publication restore prior amounts
    // as a new revision so that evidence and administrator history stay intact.
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE academy_pricing.current_revision IN ACCESS EXCLUSIVE MODE;
        DO $guard$ BEGIN
          IF EXISTS (SELECT 1 FROM academy_pricing.cards) THEN
            RAISE EXCEPTION 'Published Academy registration fees require forward recovery.';
          END IF;
        END $guard$;
        DROP FUNCTION academy_pricing.admin_card(text,boolean,uuid,text,text,integer[],integer,integer,integer,boolean);
        DROP FUNCTION academy_pricing.current_card();
        DROP TABLE academy_pricing.current_revision;
        DROP TABLE academy_pricing.cards;
        DROP SCHEMA academy_pricing;
        """);
}
