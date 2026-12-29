using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228133000_PlayerXPaymentMethods")]
public sealed class PlayerXPaymentMethods : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        -- Append only, one decision per revision. Pricing, invoices, and proof of
        -- capture stay in the existing Academy subscription and finance ledgers.
        CREATE TABLE hub.playerx_payment_settings (
            revision integer PRIMARY KEY CHECK (revision > 0),
            payabl_enabled boolean NOT NULL,
            changed_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            actor_id uuid NOT NULL
        );
        ALTER TABLE hub.playerx_payment_settings ENABLE ROW LEVEL SECURITY;
        REVOKE ALL ON hub.playerx_payment_settings FROM PUBLIC;

        CREATE FUNCTION hub.playerx_checkout_enabled() RETURNS boolean
        LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
            SELECT coalesce((SELECT s.payabl_enabled FROM hub.playerx_payment_settings s
                             ORDER BY revision DESC LIMIT 1), false)
        $read$;

        CREATE FUNCTION hub.admin_playerx_payments(_digest text,_expected integer,_enabled boolean)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $write$
        DECLARE actor uuid; current_revision integer; enabled boolean;
        BEGIN
            SELECT actor_id INTO actor FROM club.authorize_admin_football(_digest,'lefteria_fc_academy')
                WHERE account_role='super_admin';
            IF actor IS NULL THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
            IF (_expected IS NULL) <> (_enabled IS NULL) OR _expected < 0 THEN
                RAISE EXCEPTION 'invalid payment change' USING ERRCODE='22023';
            END IF;
            IF _enabled IS NOT NULL THEN
                LOCK TABLE hub.playerx_payment_settings IN SHARE ROW EXCLUSIVE MODE;
            END IF;
            SELECT coalesce(max(revision),0) INTO current_revision FROM hub.playerx_payment_settings;
            enabled := hub.playerx_checkout_enabled();
            IF _enabled IS NOT NULL THEN
                IF _expected <> current_revision THEN
                    RAISE EXCEPTION 'stale payment change' USING ERRCODE='40001';
                END IF;
                IF _enabled <> enabled THEN
                    current_revision := current_revision + 1;
                    enabled := _enabled;
                    INSERT INTO hub.playerx_payment_settings(revision,payabl_enabled,actor_id)
                        VALUES(current_revision,enabled,actor);
                    INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,action,outcome,organization_id,reason_code)
                        VALUES(gen_random_uuid(),'admin',clock_timestamp(),actor,'admin.playerx.payabl','succeeded',
                          'lefteria_fc_academy',CASE WHEN enabled THEN 'enabled' ELSE 'disabled' END);
                END IF;
            END IF;
            RETURN jsonb_build_object('revision',current_revision,'payabl_enabled',enabled);
        END $write$;
        REVOKE ALL ON FUNCTION hub.admin_playerx_payments(text,integer,boolean),hub.playerx_checkout_enabled() FROM PUBLIC;
        DO $verify$ BEGIN
            IF hub.playerx_checkout_enabled() THEN RAISE EXCEPTION 'payment method must default off'; END IF;
        END $verify$;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $guard$ BEGIN
            IF EXISTS (SELECT 1 FROM hub.playerx_payment_settings) THEN
                RAISE EXCEPTION 'Retain the PlayerX audit trail. Disable checkout and recover forward.';
            END IF;
        END $guard$;
        DROP FUNCTION hub.admin_playerx_payments(text,integer,boolean),hub.playerx_checkout_enabled();
        DROP TABLE hub.playerx_payment_settings;
        """);
}
