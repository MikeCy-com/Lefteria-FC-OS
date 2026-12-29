using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal static class FootVersPlanChecks
{
    internal static async Task RunDatabaseAsync(FixtureConfiguration fixture)
    {
        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var checks = new NpgsqlCommand(Checks, connection, transaction);
        await checks.ExecuteNonQueryAsync();
        await transaction.RollbackAsync();
        Console.WriteLine("PASS FootVers subscription lifecycle, scope, revision, consent and billing isolation.");
    }

    private const string Checks = """
      SET LOCAL TIME ZONE 'Asia/Nicosia';
      DO $check$
      DECLARE
        org text:='lefteria_fc'; staff uuid:=gen_random_uuid(); manager uuid:=gen_random_uuid();
        token text:=repeat('1',64); limited text:=repeat('2',64); expiry timestamptz:=now()+interval '1 hour';
        a uuid:=gen_random_uuid(); b uuid:=gen_random_uuid(); item uuid:=gen_random_uuid();
        result jsonb; change jsonb; request jsonb; other jsonb; initial jsonb; n int;
      BEGIN
        IF EXISTS(SELECT 1 FROM footvers.subscription_plans) THEN RAISE EXCEPTION 'expected empty fixture'; END IF;
        INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,password_hash,invite_pending,otp2fa_enabled)
          VALUES(staff,'plans_staff','Fixture staff','super_admin',true,'fixture_only',false,false),
                (manager,'plans_manager','Fixture manager','footvers_manager',true,'fixture_only',false,false);
        INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id) VALUES(staff,org),(manager,org);
        INSERT INTO identity.admin_sessions(id,token_digest,admin_account_id,credential_digest,created_at,expires_at)
          VALUES(gen_random_uuid(),token,staff,repeat('a',64),now(),expiry),
                (gen_random_uuid(),limited,manager,repeat('b',64),now(),expiry);
        INSERT INTO identity.mobile_identities(id,platform,display_name,role,normalized_phone,created_at,is_active,birthday)
          VALUES(a,'android','Plan A','fan','999000001',now(),true,'1990-01-01'),
                (b,'ios','Plan B','fan','999000002',now(),true,'1990-01-01');
        INSERT INTO club.fan_community_profiles(identity_id,display_name,handle,revision)
          VALUES(a,'Plan A','planone',1),(b,'Plan B','plantwo',1);
        INSERT INTO club.fan_network_members(identity_id,state,reviewed_adult,submitted_handle,submitted_name,
          submitted_bio,submitted_profile_revision,revision)
          VALUES(a,'listed',true,'planone','Plan A','',1,1),(b,'listed',true,'plantwo','Plan B','',1,1);
        INSERT INTO identity.training_mobile_sessions(device_session_id,identity_id,generation,expires_at)
          VALUES(a,a,1,expiry),(b,b,1,expiry);
        BEGIN
          PERFORM club.footvers_member_plans(a,1,a,'999000001',expiry,org,NULL);
          RAISE EXCEPTION 'foreign client';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        INSERT INTO audit.security_events(id,actor_realm,actor_identity_id,device_session_id,organization_id,
          occurred_at,action,outcome) VALUES
          (gen_random_uuid(),'mobile',a,a,org,clock_timestamp(),'mobile.footvers.login','success'),
          (gen_random_uuid(),'mobile',b,b,org,clock_timestamp(),'mobile.footvers.exchange','succeeded');
        initial:=club.footvers_finance(token,org,NULL);
        change:=jsonb_build_object('plan_id',item,'name','Διαρκείας +','revision',0,'action','create',
          'duration_days',30,'amount_cents',499);
        BEGIN
          PERFORM club.footvers_subscription_plans(limited,org,change);
          RAISE EXCEPTION 'manager created a plan';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        BEGIN
          PERFORM club.footvers_subscription_plans(token,'lefteria_fc_academy',NULL);
          RAISE EXCEPTION 'wrong organization';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        BEGIN
          PERFORM club.footvers_subscription_plans(token,org,change||'{"paid":true}');
          RAISE EXCEPTION 'privileged field';
        EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
        result:=club.footvers_subscription_plans(token,org,change);
        IF right(result#>>'{plans,0,updated_at}',1) IS DISTINCT FROM 'Z'
          THEN RAISE EXCEPTION 'expected UTC timestamp under a Cyprus database session'; END IF;
        IF result#>>'{plans,0,status}' IS DISTINCT FROM 'draft' OR
          club.footvers_member_plans(a,1,a,'999000001',expiry,org,NULL)->'plans'<>'[]'::jsonb
          THEN RAISE EXCEPTION 'draft visibility'; END IF;
        BEGIN
          PERFORM club.footvers_subscription_plans(token,org,
            change||jsonb_build_object('plan_id',gen_random_uuid(),'name','ΔΙΑΡΚΕΊΑΣ +'));
          RAISE EXCEPTION 'case duplicate';
        EXCEPTION WHEN unique_violation THEN NULL; END;
        change:=change||'{"action":"publish","revision":1}';
        BEGIN
          PERFORM club.footvers_subscription_plans(token,org,change||'{"amount_cents":500}');
          RAISE EXCEPTION 'silent price change';
        EXCEPTION WHEN serialization_failure THEN NULL; END;
        PERFORM club.footvers_subscription_plans(token,org,change);
        BEGIN
          PERFORM club.footvers_subscription_plans(token,org,change);
          RAISE EXCEPTION 'stale publish';
        EXCEPTION WHEN serialization_failure THEN NULL; END;
        BEGIN
          PERFORM club.footvers_subscription_plans(token,org,change||'{"revision":2,"action":"edit","amount_cents":500}');
          RAISE EXCEPTION 'published edit';
        EXCEPTION WHEN serialization_failure THEN NULL; END;
        request:=jsonb_build_object('plan_id',item,'revision',2,'interested',true);
        BEGIN
          PERFORM club.footvers_member_plans(a,1,a,'999000001',expiry,org,request||jsonb_build_object('member_id',b));
          RAISE EXCEPTION 'another member';
        EXCEPTION WHEN invalid_parameter_value THEN NULL; END;
        UPDATE identity.mobile_identities SET birthday=current_date-interval '17 years' WHERE id=b;
        BEGIN
          PERFORM club.footvers_member_plans(b,1,b,'999000002',expiry,org,request);
          RAISE EXCEPTION 'minor opted in';
        EXCEPTION WHEN insufficient_privilege THEN NULL; END;
        result:=club.footvers_member_plans(a,1,a,'999000001',expiry,org,request);
        IF result IS DISTINCT FROM club.footvers_member_plans(a,1,a,'999000001',expiry,org,request)
          OR result#>>'{plans,0,interested}' IS DISTINCT FROM 'true'
          OR (SELECT count(*) FROM audit.security_events WHERE actor_identity_id=a AND action='mobile.footvers.interest')<>1
          THEN RAISE EXCEPTION 'repeated interest'; END IF;
        result:=club.footvers_member_plans(b,1,b,'999000002',expiry,org,NULL);
        IF result IS DISTINCT FROM jsonb_build_object('can_express_interest',false,'plans',jsonb_build_array(
          jsonb_build_object('plan_id',item,'revision',2,'name','Διαρκείας +','amount_cents',499,
            'duration_days',30,'interested',false))) THEN RAISE EXCEPTION 'private response'; END IF;
        result:=club.footvers_subscription_plans(token,org,NULL);
        IF result#>>'{plans,0,interested_count}' IS DISTINCT FROM '1' OR result::text LIKE '%'||a::text||'%'
          THEN RAISE EXCEPTION 'aggregate only'; END IF;
        UPDATE club.fan_network_members SET reviewed_adult=false WHERE identity_id=a;
        result:=club.footvers_member_plans(a,1,a,'999000001',expiry,org,request||'{"interested":false}');
        IF result#>>'{plans,0,interested}' IS DISTINCT FROM 'false' OR result->>'can_express_interest'<>'false'
          THEN RAISE EXCEPTION 'withdrawal after losing eligibility'; END IF;
        UPDATE club.fan_network_members SET reviewed_adult=true WHERE identity_id=a;
        PERFORM club.footvers_member_plans(a,1,a,'999000001',expiry,org,request);
        PERFORM club.footvers_subscription_plans(token,org,change||'{"action":"pause","revision":2}');
        IF EXISTS(SELECT 1 FROM footvers.subscription_interests)
          OR club.footvers_member_plans(a,1,a,'999000001',expiry,org,NULL)->'plans'<>'[]'::jsonb
          THEN RAISE EXCEPTION 'paused plan'; END IF;
        change:=change||'{"action":"edit","revision":3,"amount_cents":699}';
        PERFORM club.footvers_subscription_plans(token,org,change);
        PERFORM club.footvers_subscription_plans(token,org,change||'{"action":"publish","revision":4}');
        BEGIN
          PERFORM club.footvers_member_plans(a,1,a,'999000001',expiry,org,request);
          RAISE EXCEPTION 'old offer';
        EXCEPTION WHEN serialization_failure THEN NULL; END;
        PERFORM club.footvers_subscription_plans(token,org,change||'{"action":"pause","revision":5}');
        result:=club.footvers_subscription_plans(token,org,change||'{"action":"archive","revision":6}');
        IF result<>'{"plans":[]}'::jsonb OR (SELECT count(*) FROM footvers.subscription_plan_history)<>7
          OR club.footvers_paid_term(org,a) IS NOT NULL OR initial<>club.footvers_finance(token,org,NULL)
          THEN RAISE EXCEPTION 'archive, history or payment isolation'; END IF;
        FOR n IN 1..25 LOOP
          other:=change||jsonb_build_object('plan_id',gen_random_uuid(),'name','Plan '||n,'action','create','revision',0);
          PERFORM club.footvers_subscription_plans(token,org,other);
        END LOOP;
        BEGIN
          PERFORM club.footvers_subscription_plans(token,org,other||jsonb_build_object('plan_id',gen_random_uuid(),'name','Extra'));
          RAISE EXCEPTION 'plan cap';
        EXCEPTION WHEN serialization_failure THEN NULL; END;
      END $check$;
      """;
}
