using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261201231000_TrainingHubPrivateLearners")]
public sealed class TrainingHubPrivateLearners : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Subject ownership is not permission. Future session-bound functions
      -- must reauthorize every operation before looking up or creating a row.
      CREATE TABLE hub.training_learners (
        id uuid PRIMARY KEY,
        organization_id varchar(32) NOT NULL
          REFERENCES club.organizations(id) ON DELETE RESTRICT
          CHECK(organization_id='lefteria_fc_academy'),
        kind text NOT NULL CHECK(kind IN ('academy_player','fan_player')),
        academy_player_id varchar(128) COLLATE "C",
        fan_identity_id uuid REFERENCES identity.mobile_identities(id) ON DELETE RESTRICT,
        created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        CONSTRAINT ck_training_learner_owner CHECK (
          (kind='academy_player' AND academy_player_id IS NOT NULL AND fan_identity_id IS NULL)
          OR (kind='fan_player' AND academy_player_id IS NULL AND fan_identity_id IS NOT NULL)),
        FOREIGN KEY(organization_id,academy_player_id)
          REFERENCES club.players(organization_id,id) ON DELETE RESTRICT,
        UNIQUE(organization_id,academy_player_id),
        UNIQUE(organization_id,fan_identity_id)
      );
      CREATE TABLE hub.training_enrollments (
        learner_id uuid PRIMARY KEY REFERENCES hub.training_learners(id) ON DELETE RESTRICT,
        policy_version integer NOT NULL CHECK(policy_version>0),
        age_band text NOT NULL CHECK(age_band IN ('U6','U8','U10','U12','U14','U16','U18')),
        position text NOT NULL CHECK(position IN (
          'all','goalkeeper','defender','fullback','midfielder','winger','striker')),
        started_at timestamptz NOT NULL DEFAULT clock_timestamp()
      );
      ALTER TABLE hub.training_learners ENABLE ROW LEVEL SECURITY;
      ALTER TABLE hub.training_enrollments ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_learners,hub.training_enrollments FROM PUBLIC;

      -- Internal building block only: not a session check, not an API and
      -- never granted to the runtime. No subject or enrollment is created here.
      CREATE FUNCTION hub.resolve_training_learner_candidate(
        _identity uuid,_phone text,_role text,_expires timestamptz,_owner text
      ) RETURNS TABLE(kind text,academy_player_id text,fan_identity_id uuid)
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $candidate$
      DECLARE v_player text;
      BEGIN
        IF _owner IS DISTINCT FROM 'lefteria_fc_academy'
          OR _identity IS NULL OR _phone IS NULL
          OR _phone !~ '^[1-9][0-9]{7,14}$'
          OR _expires IS NULL OR _expires<=clock_timestamp()
        THEN RAISE EXCEPTION 'training_learner_denied' USING ERRCODE='42501'; END IF;
        IF _role='player' THEN
          SELECT p.id INTO STRICT v_player
            FROM identity.mobile_identities i
            JOIN identity.mobile_record_links l
              ON l.identity_id=i.id AND l.role='player'
              AND l.normalized_phone=i.normalized_phone
              AND l.collection='players' AND l.kind='player_own'
            JOIN identity.canonical_contact_bindings b
              ON b.collection=l.collection AND b.kind=l.kind
              AND b.source_id=l.record_id AND b.normalized_phone=i.normalized_phone
            JOIN club.players p ON p.id=l.record_id
              AND p.organization_id=_owner AND p.team_type='Academy'
              AND p.is_active AND NOT p.is_archived AND NOT p.is_transferred
            WHERE i.id=_identity AND i.normalized_phone=_phone
              AND i.role='player' AND i.is_active
            FOR SHARE OF i,l,b,p;
          RETURN QUERY SELECT 'academy_player'::text,v_player,NULL::uuid;
        ELSIF _role='fan' THEN
          PERFORM hub.assert_mobile_fan(_identity,_phone,_role,_expires);
          PERFORM hub.sync_mobile_fan_payabl(_identity,_owner);
          PERFORM 1 FROM hub.fan_subscriptions s
            JOIN hub.fan_checkout_links link ON link.subscription_id=s.id
            JOIN finance.payment_requests p ON p.id=link.payment_request_id
            WHERE s.subscriber_identity_id=_identity AND s.organization_id=_owner
              AND s.status='active' AND s.cancelled_at IS NULL
              AND s.verified_at IS NOT NULL AND s.expires_at>clock_timestamp()
              AND s.provider='payabl' AND s.audience_player
              AND link.track IN ('player','both')
              AND p.actor_id=_identity AND p.organization_id=_owner
              AND p.status='paid' AND p.captured_transaction_id IS NOT NULL
              AND p.captured_transaction_id=s.provider_reference
              AND p.currency='EUR' AND p.purpose='fan_hub_'||link.track
              AND p.amount_cents BETWEEN 100 AND 1000000
              AND NOT EXISTS (
                SELECT 1 FROM finance.payment_notifications n
                WHERE n.request_id=p.id AND n.event_type IN ('refund','reversal')
                  AND n.error_code=0)
            FOR SHARE OF s,link,p;
          IF NOT FOUND THEN
            RAISE EXCEPTION 'training_learner_denied' USING ERRCODE='42501';
          END IF;
          RETURN QUERY SELECT 'fan_player'::text,NULL::text,_identity;
        ELSE
          RAISE EXCEPTION 'training_learner_denied' USING ERRCODE='42501';
        END IF;
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'training_learner_denied' USING ERRCODE='42501';
      END $candidate$;
      REVOKE ALL ON FUNCTION hub.resolve_training_learner_candidate(
        uuid,text,text,timestamptz,text) FROM PUBLIC;
      -- No data backfill, runtime grants, endpoints, flags or provider calls.
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        IF EXISTS(SELECT 1 FROM hub.training_learners)
          OR EXISTS(SELECT 1 FROM hub.training_enrollments) THEN
          RAISE EXCEPTION 'training_learning_history_requires_forward_recovery';
        END IF;
      END $protect$;
      DROP FUNCTION hub.resolve_training_learner_candidate(uuid,text,text,timestamptz,text);
      DROP TABLE hub.training_enrollments;
      DROP TABLE hub.training_learners;
      """);
}
