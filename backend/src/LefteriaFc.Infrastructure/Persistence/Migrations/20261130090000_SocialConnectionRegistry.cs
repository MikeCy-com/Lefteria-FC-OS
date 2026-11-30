using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Session-bound Meta consent and explicit Page selection. Never
/// returns credential ciphertext to a browser-facing read or selection.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261130090000_SocialConnectionRegistry")]
public sealed class SocialConnectionRegistry : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE marketing.social_authorizations(
        state_digest text PRIMARY KEY CHECK(state_digest ~ '^[0-9a-f]{64}$'),
        organization_id text NOT NULL CHECK(organization_id IN ('lefteria_fc','lefteria_fc_academy')),
        session_id uuid NOT NULL UNIQUE REFERENCES identity.admin_sessions(id) ON DELETE CASCADE,
        expires_at timestamptz NOT NULL,
        phase text NOT NULL CHECK(phase IN ('pending','exchanging','selecting','finished')),
        candidates jsonb NOT NULL DEFAULT '[]'::jsonb CHECK(jsonb_typeof(candidates)='array')
      );
      CREATE INDEX social_authorizations_session ON marketing.social_authorizations(session_id,expires_at);
      CREATE TABLE marketing.social_connections(
        id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
        organization_id text NOT NULL CHECK(organization_id IN ('lefteria_fc','lefteria_fc_academy')),
        provider text NOT NULL CHECK(provider IN ('facebook','instagram','google_business','tiktok','youtube','linkedin','x')),
        external_account_id text NOT NULL CHECK(external_account_id ~ '^[A-Za-z0-9_:.\-]{1,160}$'),
        display_name text NOT NULL CHECK(length(display_name) BETWEEN 1 AND 200),
        credential_envelope text CHECK(length(credential_envelope) BETWEEN 40 AND 12000),
        tasks text[] NOT NULL DEFAULT ARRAY[]::text[],
        linked_instagram_id text CHECK(linked_instagram_id ~ '^[0-9]{1,32}$'),
        revision integer NOT NULL DEFAULT 1 CHECK(revision>0),
        updated_at timestamptz NOT NULL DEFAULT statement_timestamp(),
        UNIQUE(provider,external_account_id)
      );
      CREATE INDEX social_connections_owner ON marketing.social_connections(organization_id,provider,id);
      REVOKE ALL ON marketing.social_authorizations,marketing.social_connections FROM PUBLIC;

      CREATE FUNCTION marketing.require_social_settings(_digest text,_owner text)
      RETURNS uuid LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $authority$
      DECLARE v_session uuid;
      BEGIN
        IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$' OR _owner IS NULL
          OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy')
          THEN RAISE EXCEPTION 'social_invalid_scope' USING ERRCODE='22023'; END IF;
        BEGIN
          PERFORM identity.lock_admin_club_authority(_digest,_owner);
        EXCEPTION WHEN raise_exception THEN
          RAISE EXCEPTION 'social_access_denied' USING ERRCODE='42501';
        END;
        SELECT s.id INTO v_session FROM identity.admin_sessions s
          JOIN identity.admin_accounts a ON a.id=s.admin_account_id
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=_owner
          WHERE s.token_digest=_digest AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
          AND a.is_active AND a.role='super_admin' AND NOT a.invite_pending AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL;
        IF v_session IS NULL THEN RAISE EXCEPTION 'social_access_denied' USING ERRCODE='42501'; END IF;
        RETURN v_session;
      END $authority$;

      CREATE FUNCTION marketing.social_authorization_begin(_digest text,_owner text,_state text)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $begin$
      DECLARE v_session uuid;
      BEGIN
        v_session:=marketing.require_social_settings(_digest,_owner);
        IF _state IS NULL OR _state !~ '^[0-9a-f]{64}$'
          THEN RAISE EXCEPTION 'social_invalid_state' USING ERRCODE='22023'; END IF;
        -- Serialize starts for this session; keep only its current challenge.
        PERFORM pg_advisory_xact_lock(hashtextextended(v_session::text,0));
        DELETE FROM marketing.social_authorizations WHERE session_id=v_session;
        INSERT INTO marketing.social_authorizations(state_digest,organization_id,session_id,expires_at,phase)
          VALUES(_state,_owner,v_session,clock_timestamp()+interval '10 minutes','pending');
        RETURN true;
      END $begin$;

      CREATE FUNCTION marketing.social_authorization_consume(_digest text,_state text)
      RETURNS text LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $consume$
      DECLARE v_owner text;v_session uuid;
      BEGIN
        IF _state IS NULL OR _state !~ '^[0-9a-f]{64}$' OR _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
          THEN RAISE EXCEPTION 'social_invalid_state' USING ERRCODE='22023'; END IF;
        SELECT r.organization_id INTO v_owner FROM marketing.social_authorizations r
          JOIN identity.admin_sessions s ON s.id=r.session_id
          WHERE r.state_digest=_state AND s.token_digest=_digest AND r.phase='pending' AND r.expires_at>clock_timestamp();
        IF v_owner IS NULL THEN RAISE EXCEPTION 'social_state_denied' USING ERRCODE='42501'; END IF;
        v_session:=marketing.require_social_settings(_digest,v_owner);
        UPDATE marketing.social_authorizations SET phase='exchanging'
          WHERE state_digest=_state AND session_id=v_session AND organization_id=v_owner
            AND phase='pending' AND expires_at>clock_timestamp();
        IF NOT FOUND THEN RAISE EXCEPTION 'social_state_denied' USING ERRCODE='42501'; END IF;
        RETURN v_owner;
      END $consume$;

      -- Candidates are server-derived. Only encrypted envelopes enter this
      -- routine. A fresh consent challenge is required for another selection.
      CREATE FUNCTION marketing.social_authorization_stage(_digest text,_owner text,_state text,_candidates jsonb)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $stage$
      DECLARE v_session uuid;v_item jsonb;
      BEGIN
        v_session:=marketing.require_social_settings(_digest,_owner);
        IF _state IS NULL OR _state !~ '^[0-9a-f]{64}$' OR _candidates IS NULL OR jsonb_typeof(_candidates)<>'array'
          THEN RAISE EXCEPTION 'social_invalid_candidates' USING ERRCODE='22023'; END IF;
        IF jsonb_array_length(_candidates) NOT BETWEEN 1 AND 100 OR octet_length(_candidates::text)>1500000
          THEN RAISE EXCEPTION 'social_invalid_candidates' USING ERRCODE='22023'; END IF;
        FOR v_item IN SELECT value FROM jsonb_array_elements(_candidates) LOOP
          IF jsonb_typeof(v_item)<>'object' OR NOT (v_item ?& ARRAY['id','name','envelope','tasks','instagram_id'])
            OR (v_item-ARRAY['id','name','envelope','tasks','instagram_id'])<>'{}'::jsonb
            OR jsonb_typeof(v_item->'id')<>'string' OR (v_item->>'id') !~ '^[0-9]{1,32}$'
            OR jsonb_typeof(v_item->'name')<>'string' OR length(v_item->>'name') NOT BETWEEN 1 AND 200
            OR (v_item->>'name') ~ '[[:cntrl:]]'
            OR jsonb_typeof(v_item->'envelope')<>'string' OR length(v_item->>'envelope') NOT BETWEEN 40 AND 12000
            OR (v_item->>'envelope') !~ '^[A-Za-z0-9+/]+={0,2}$'
            OR jsonb_typeof(v_item->'tasks')<>'array'
            OR (v_item->'instagram_id'<>'null'::jsonb AND
                (jsonb_typeof(v_item->'instagram_id')<>'string' OR (v_item->>'instagram_id') !~ '^[0-9]{1,32}$'))
            THEN RAISE EXCEPTION 'social_invalid_candidates' USING ERRCODE='22023'; END IF;
          IF jsonb_array_length(v_item->'tasks')>50 OR EXISTS(SELECT 1 FROM jsonb_array_elements(v_item->'tasks') t
            WHERE jsonb_typeof(t)<>'string' OR (t#>>'{}') !~ '^[A-Z_]{1,64}$')
            THEN RAISE EXCEPTION 'social_invalid_candidates' USING ERRCODE='22023'; END IF;
        END LOOP;
        IF (SELECT count(DISTINCT value->>'id') FROM jsonb_array_elements(_candidates))<>jsonb_array_length(_candidates)
          THEN RAISE EXCEPTION 'social_invalid_candidates' USING ERRCODE='22023'; END IF;
        UPDATE marketing.social_authorizations SET phase='selecting',candidates=_candidates
          WHERE state_digest=_state AND organization_id=_owner AND session_id=v_session
            AND phase='exchanging' AND expires_at>clock_timestamp();
        IF NOT FOUND THEN RAISE EXCEPTION 'social_state_denied' USING ERRCODE='42501'; END IF;
        RETURN true;
      END $stage$;

      CREATE FUNCTION marketing.social_settings_read(_digest text,_owner text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $read$
      DECLARE v_session uuid;v_candidates jsonb;v_connections jsonb;
      BEGIN
        v_session:=marketing.require_social_settings(_digest,_owner);
        -- Expired consent data is never returned. The cleanup below is
        -- restricted to this session; no foreign rows are modified.
        DELETE FROM marketing.social_authorizations WHERE session_id=v_session AND expires_at<=clock_timestamp();
        SELECT COALESCE(jsonb_agg(value-'envelope' ORDER BY value->>'name',value->>'id'),'[]'::jsonb)
          INTO v_candidates FROM marketing.social_authorizations r
          CROSS JOIN LATERAL jsonb_array_elements(r.candidates)
          WHERE r.session_id=v_session AND r.organization_id=_owner AND r.phase='selecting'
            AND r.expires_at>clock_timestamp();
        SELECT COALESCE(jsonb_agg(jsonb_build_object('id',id,'organization_id',organization_id,'provider',provider,
          'external_account_id',external_account_id,'display_name',display_name,'revision',revision,
          'authorized',credential_envelope IS NOT NULL,'tasks',tasks,'linked_instagram_id',linked_instagram_id,
          'updated_at',updated_at) ORDER BY provider,display_name,id),'[]'::jsonb)
          INTO v_connections FROM marketing.social_connections WHERE organization_id=_owner;
        RETURN jsonb_build_object('organization_id',_owner,'candidates',v_candidates,'connections',v_connections);
      END $read$;

      CREATE FUNCTION marketing.social_authorization_select(_digest text,_owner text,_page text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $select$
      DECLARE v_session uuid;v_state text;v_item jsonb;v_connection marketing.social_connections%ROWTYPE;
      BEGIN
        v_session:=marketing.require_social_settings(_digest,_owner);
        IF _page IS NULL OR _page !~ '^[0-9]{1,32}$'
          THEN RAISE EXCEPTION 'social_invalid_page' USING ERRCODE='22023'; END IF;
        SELECT state_digest INTO v_state FROM marketing.social_authorizations
          WHERE session_id=v_session AND organization_id=_owner AND phase='selecting'
            AND expires_at>clock_timestamp() FOR UPDATE;
        IF v_state IS NULL THEN RAISE EXCEPTION 'social_state_denied' USING ERRCODE='42501'; END IF;
        SELECT value INTO v_item FROM marketing.social_authorizations r
          CROSS JOIN LATERAL jsonb_array_elements(r.candidates)
          WHERE r.state_digest=v_state AND value->>'id'=_page;
        IF v_item IS NULL THEN RAISE EXCEPTION 'social_state_denied' USING ERRCODE='42501'; END IF;
        INSERT INTO marketing.social_connections(organization_id,provider,external_account_id,display_name,
          credential_envelope,tasks,linked_instagram_id)
          VALUES(_owner,'facebook',_page,v_item->>'name',v_item->>'envelope',
            ARRAY(SELECT jsonb_array_elements_text(v_item->'tasks')),v_item->>'instagram_id')
          ON CONFLICT(provider,external_account_id) DO UPDATE SET
            display_name=EXCLUDED.display_name,credential_envelope=EXCLUDED.credential_envelope,
            tasks=EXCLUDED.tasks,linked_instagram_id=EXCLUDED.linked_instagram_id,
            revision=social_connections.revision+1,updated_at=statement_timestamp()
          WHERE social_connections.organization_id=_owner RETURNING * INTO v_connection;
        IF v_connection.id IS NULL THEN RAISE EXCEPTION 'social_asset_conflict' USING ERRCODE='40001'; END IF;
        UPDATE marketing.social_authorizations SET phase='finished',candidates='[]'::jsonb WHERE state_digest=v_state;
        INSERT INTO audit.security_events(id,occurred_at,actor_identity_id,device_session_id,action,outcome,subject_digest,reason_code,actor_realm)
          SELECT gen_random_uuid(),statement_timestamp(),admin_account_id,id,'admin.social.connect','succeeded',
            md5(v_connection.id::text),'explicit_page_selection','admin' FROM identity.admin_sessions WHERE id=v_session;
        RETURN jsonb_build_object('id',v_connection.id,'organization_id',_owner,'provider','facebook',
          'external_account_id',_page,'revision',v_connection.revision,'authorized',true);
      END $select$;

      CREATE FUNCTION marketing.social_connection_disconnect(_digest text,_owner text,_id uuid,_revision integer)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $disconnect$
      DECLARE v_session uuid;
      BEGIN
        v_session:=marketing.require_social_settings(_digest,_owner);
        IF _id IS NULL OR _revision IS NULL OR _revision<1
          THEN RAISE EXCEPTION 'social_invalid_connection' USING ERRCODE='22023'; END IF;
        UPDATE marketing.social_connections SET credential_envelope=NULL,tasks=ARRAY[]::text[],
          linked_instagram_id=NULL,revision=revision+1,updated_at=statement_timestamp()
          WHERE id=_id AND organization_id=_owner AND revision=_revision AND credential_envelope IS NOT NULL;
        IF NOT FOUND THEN RAISE EXCEPTION 'social_connection_conflict' USING ERRCODE='40001'; END IF;
        INSERT INTO audit.security_events(id,occurred_at,actor_identity_id,device_session_id,action,outcome,subject_digest,reason_code,actor_realm)
          SELECT gen_random_uuid(),statement_timestamp(),admin_account_id,id,'admin.social.disconnect','succeeded',
            md5(_id::text),'local_connection_removed','admin' FROM identity.admin_sessions WHERE id=v_session;
        RETURN true;
      END $disconnect$;
      REVOKE ALL ON FUNCTION marketing.require_social_settings(text,text),
        marketing.social_authorization_begin(text,text,text),marketing.social_authorization_consume(text,text),
        marketing.social_authorization_stage(text,text,text,jsonb),marketing.social_settings_read(text,text),
        marketing.social_authorization_select(text,text,text),marketing.social_connection_disconnect(text,text,uuid,integer) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $guard$ BEGIN
        IF EXISTS(SELECT 1 FROM marketing.social_connections) THEN
          RAISE EXCEPTION 'social_connections_require_forward_recovery';
        END IF;
      END $guard$;
      DROP FUNCTION marketing.social_connection_disconnect(text,text,uuid,integer);
      DROP FUNCTION marketing.social_authorization_select(text,text,text);
      DROP FUNCTION marketing.social_settings_read(text,text);
      DROP FUNCTION marketing.social_authorization_stage(text,text,text,jsonb);
      DROP FUNCTION marketing.social_authorization_consume(text,text);
      DROP FUNCTION marketing.social_authorization_begin(text,text,text);
      DROP FUNCTION marketing.require_social_settings(text,text);
      DROP TABLE marketing.social_connections,marketing.social_authorizations;
      """);
}
