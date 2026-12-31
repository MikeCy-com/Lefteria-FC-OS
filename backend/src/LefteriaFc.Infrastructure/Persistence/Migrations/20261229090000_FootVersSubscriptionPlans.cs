using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261229090000_FootVersSubscriptionPlans")]
public sealed class FootVersSubscriptionPlans : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql(Storage);
        builder.Sql(Administration);
        builder.Sql(Members);
    }

    private const string Storage = """
      CREATE TABLE footvers.subscription_plans(
        club_id text NOT NULL REFERENCES footvers.footvers_controls(club_id) CHECK(club_id='lefteria_fc'),
        plan_id uuid NOT NULL CHECK(plan_id<>'00000000-0000-0000-0000-000000000000'),
        revision int NOT NULL CHECK(revision>0),
        name text NOT NULL CHECK(name=btrim(name) AND name NOT LIKE '%  %'
          AND name COLLATE "C" ~ '^[A-Za-zΑ-ΡΣ-Ωα-ωΆΈΉΊΌΎΏάέήίόύώϊϋΐΰΪΫ0-9 +-]{2,48}$'
          AND name COLLATE "C" ~ '[A-Za-zΑ-ΡΣ-Ωα-ωΆΈΉΊΌΎΏάέήίόύώϊϋΐΰΪΫ]'),
        duration_days int NOT NULL CHECK(duration_days BETWEEN 1 AND 366),
        amount_cents int NOT NULL CHECK(amount_cents BETWEEN 1 AND 1000000),
        status text NOT NULL CHECK(status IN ('draft','published','paused','archived')),
        updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        PRIMARY KEY(club_id,plan_id), UNIQUE(club_id,plan_id,revision)
      );
      -- Consistent Greek case folding, including final sigma, even in a C locale.
      CREATE UNIQUE INDEX subscription_plan_names ON footvers.subscription_plans(club_id,
        translate(name,'ABCDEFGHIJKLMNOPQRSTUVWXYZΑΒΓΔΕΖΗΘΙΚΛΜΝΞΟΠΡΣΤΥΦΧΨΩΆΈΉΊΌΎΏΪΫς',
                       'abcdefghijklmnopqrstuvwxyzαβγδεζηθικλμνξοπρστυφχψωάέήίόύώϊϋσ') COLLATE "C")
        WHERE status<>'archived';
      CREATE TABLE footvers.subscription_plan_history(
        club_id text NOT NULL, plan_id uuid NOT NULL, revision int NOT NULL,
        name text NOT NULL, duration_days int NOT NULL, amount_cents int NOT NULL, status text NOT NULL,
        changed_at timestamptz NOT NULL, changed_by uuid NOT NULL REFERENCES identity.admin_accounts(id),
        PRIMARY KEY(club_id,plan_id,revision),
        FOREIGN KEY(club_id,plan_id) REFERENCES footvers.subscription_plans(club_id,plan_id)
      );
      -- An interest cannot survive the revision that was shown to its owner.
      CREATE TABLE footvers.subscription_interests(
        club_id text NOT NULL, plan_id uuid NOT NULL, revision int NOT NULL,
        member_id uuid NOT NULL REFERENCES club.fan_network_members(identity_id) ON DELETE CASCADE,
        PRIMARY KEY(club_id,plan_id,member_id),
        FOREIGN KEY(club_id,plan_id,revision) REFERENCES footvers.subscription_plans(club_id,plan_id,revision)
      );
      CREATE INDEX subscription_interest_owners ON footvers.subscription_interests(member_id);
      CREATE INDEX footvers_interest_rate ON audit.security_events(actor_identity_id,occurred_at DESC)
        WHERE action='mobile.footvers.interest';
      ALTER TABLE footvers.subscription_plans ENABLE ROW LEVEL SECURITY;
      ALTER TABLE footvers.subscription_plan_history ENABLE ROW LEVEL SECURITY;
      ALTER TABLE footvers.subscription_interests ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON footvers.subscription_plans,footvers.subscription_plan_history,
        footvers.subscription_interests FROM PUBLIC;
      """;

    private const string Administration = """
      CREATE FUNCTION club.footvers_subscription_plans(_digest text,_club text,_edit jsonb) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE actor uuid; plan footvers.subscription_plans%ROWTYPE; choice text; target uuid;
        days int; cents int; expected int; title text; next_status text;
        fields text[]:=ARRAY['plan_id','revision','action','name','duration_days','amount_cents'];
      BEGIN
        actor:=club.footvers_operator(_digest,_club);
        IF _club IS DISTINCT FROM 'lefteria_fc' OR NOT EXISTS(
          SELECT 1 FROM identity.admin_accounts WHERE id=actor AND is_active AND role='super_admin')
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF _edit IS NOT NULL THEN
          IF jsonb_typeof(_edit)<>'object' OR octet_length(_edit::text)>1024 OR NOT (_edit ?& fields)
            OR _edit-fields<>'{}'::jsonb OR jsonb_typeof(_edit->'name')<>'string'
            OR jsonb_typeof(_edit->'action')<>'string' OR jsonb_typeof(_edit->'plan_id')<>'string'
            OR _edit->>'plan_id' !~ '^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$'
            OR jsonb_typeof(_edit->'duration_days')<>'number' OR _edit->>'duration_days' !~ '^[1-9][0-9]{0,2}$'
            OR jsonb_typeof(_edit->'amount_cents')<>'number' OR _edit->>'amount_cents' !~ '^[1-9][0-9]{0,6}$'
            OR jsonb_typeof(_edit->'revision')<>'number' OR _edit->>'revision' !~ '^[0-9]{1,9}$'
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          target:=(_edit->>'plan_id')::uuid; expected:=(_edit->>'revision')::int;
          choice:=_edit->>'action'; title:=_edit->>'name';
          days:=(_edit->>'duration_days')::int; cents:=(_edit->>'amount_cents')::int;
          IF target='00000000-0000-0000-0000-000000000000' OR days>366 OR cents>1000000
            OR title<>btrim(title) OR title LIKE '%  %'
            OR title COLLATE "C" !~ '^[A-Za-zΑ-ΡΣ-Ωα-ωΆΈΉΊΌΎΏάέήίόύώϊϋΐΰΪΫ0-9 +-]{2,48}$'
            OR title COLLATE "C" !~ '[A-Za-zΑ-ΡΣ-Ωα-ωΆΈΉΊΌΎΏάέήίόύώϊϋΐΰΪΫ]'
            OR choice NOT IN ('create','edit','publish','pause','archive') OR (choice='create')<>(expected=0)
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;

          -- Serialize the cap and name reuse across admins. Mobile writers share-lock
          -- only the offer they saw, so an opt-in and a pause cannot cross revisions.
          PERFORM pg_advisory_xact_lock(hashtextextended('footvers/plans/'||_club,0));
          IF choice='create' THEN
            IF (SELECT count(*) FROM footvers.subscription_plans WHERE club_id=_club AND status<>'archived')>=25
              THEN RAISE EXCEPTION 'limit' USING ERRCODE='40001'; END IF;
          ELSE
            SELECT * INTO plan FROM footvers.subscription_plans
              WHERE club_id=_club AND plan_id=target AND revision=expected FOR UPDATE;
            IF NOT FOUND OR plan.status='archived' OR (plan.status='published')<>(choice='pause')
              OR (choice<>'edit' AND (title,days,cents)<>(plan.name,plan.duration_days,plan.amount_cents))
              THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
          END IF;
          -- Role and grant locks prevent revocation races, but wall time can advance
          -- while waiting for an earlier editor or a member finishing a choice.
          IF club.footvers_operator(_digest,_club) IS DISTINCT FROM actor
            THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
          IF choice='create' THEN
            INSERT INTO footvers.subscription_plans(club_id,plan_id,revision,name,duration_days,amount_cents,status)
              VALUES(_club,target,1,title,days,cents,'draft') RETURNING * INTO plan;
          ELSE
            IF choice='pause' THEN
              DELETE FROM footvers.subscription_interests WHERE club_id=_club AND plan_id=target;
            END IF;
            next_status:=CASE choice WHEN 'publish' THEN 'published' WHEN 'pause' THEN 'paused'
              WHEN 'archive' THEN 'archived' ELSE plan.status END;
            UPDATE footvers.subscription_plans SET name=title,duration_days=days,amount_cents=cents,
              status=next_status,revision=revision+1,updated_at=clock_timestamp()
              WHERE club_id=_club AND plan_id=target RETURNING * INTO plan;
          END IF;
          INSERT INTO footvers.subscription_plan_history(club_id,plan_id,revision,name,duration_days,amount_cents,
            status,changed_at,changed_by)
            VALUES(_club,target,plan.revision,title,days,cents,plan.status,plan.updated_at,actor);
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,organization_id,
            action,outcome,reason_code) VALUES(gen_random_uuid(),'admin',clock_timestamp(),actor,_club,
            'admin.footvers.plan','succeeded',choice);
        END IF;
        RETURN (SELECT jsonb_build_object('plans',coalesce(jsonb_agg(jsonb_build_object(
            'plan_id',p.plan_id,'revision',p.revision,'name',p.name,'duration_days',p.duration_days,
            'amount_cents',p.amount_cents,'status',p.status,
            'updated_at',to_char(p.updated_at AT TIME ZONE 'UTC','YYYY-MM-DD"T"HH24:MI:SS.US"Z"'),
            'interested_count',(SELECT count(*) FROM footvers.subscription_interests i
              WHERE i.club_id=p.club_id AND i.plan_id=p.plan_id))
            ORDER BY p.updated_at DESC,p.plan_id),'[]'::jsonb))
          FROM footvers.subscription_plans p WHERE p.club_id=_club AND p.status<>'archived');
      END $f$;
      REVOKE ALL ON FUNCTION club.footvers_subscription_plans(text,text,jsonb) FROM PUBLIC;
      """;

    private const string Members = """
      CREATE FUNCTION club.footvers_member_plans(_sid uuid,_generation bigint,_id uuid,_phone text,_expires timestamptz,
        _club text,_edit jsonb) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE eligible boolean; wants boolean; target uuid; expected int; tick timestamptz;
        fields text[]:=ARRAY['plan_id','revision','interested'];
      BEGIN
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_id,_phone,'fan',_expires);
        IF _club IS DISTINCT FROM 'lefteria_fc' OR NOT EXISTS(
          SELECT 1 FROM audit.security_events WHERE actor_realm='mobile' AND device_session_id=_sid
            AND actor_identity_id=_id AND action IN ('mobile.footvers.login','mobile.footvers.exchange')
            AND ((action='mobile.footvers.login' AND outcome='success') OR
                 (action='mobile.footvers.exchange' AND outcome='succeeded')))
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF _edit IS NOT NULL THEN
          IF jsonb_typeof(_edit)<>'object' OR octet_length(_edit::text)>512 OR NOT (_edit ?& fields)
            OR _edit-fields<>'{}'::jsonb OR jsonb_typeof(_edit->'plan_id')<>'string'
            OR _edit->>'plan_id' !~ '^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$'
            OR jsonb_typeof(_edit->'interested')<>'boolean'
            OR jsonb_typeof(_edit->'revision')<>'number' OR _edit->>'revision' !~ '^[1-9][0-9]{0,8}$'
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          target:=(_edit->>'plan_id')::uuid; expected:=(_edit->>'revision')::int;
          wants:=(_edit->>'interested')::boolean;
          IF target='00000000-0000-0000-0000-000000000000' OR expected<2
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          PERFORM pg_advisory_xact_lock(hashtextextended('footvers/interest/'||_id::text,0));
          IF wants THEN
            PERFORM 1 FROM club.fan_network_members n JOIN club.fan_community_profiles p ON p.identity_id=n.identity_id
              WHERE n.identity_id=_id FOR SHARE OF n,p;
          END IF;
          PERFORM 1 FROM footvers.subscription_plans WHERE club_id=_club AND plan_id=target
            AND revision=expected AND status='published' FOR SHARE;
          IF NOT FOUND THEN RAISE EXCEPTION 'refresh' USING ERRCODE='40001'; END IF;
        END IF;
        tick:=clock_timestamp();
        IF _expires<=tick THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        eligible:=club.fan_network_active(_id) IS TRUE AND identity.has_current_guardian_phone_grant(_phone) IS FALSE;
        IF _edit IS NOT NULL THEN
          IF wants AND NOT eligible THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
          IF wants<>EXISTS(SELECT 1 FROM footvers.subscription_interests
              WHERE club_id=_club AND plan_id=target AND member_id=_id) THEN
            -- A withdrawal stays available after an eligibility change or a rate limit.
            IF wants THEN
              IF (SELECT count(*) FROM audit.security_events WHERE actor_identity_id=_id
                AND action='mobile.footvers.interest' AND occurred_at>=tick-interval '1 minute')>=40
                THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
              INSERT INTO footvers.subscription_interests(club_id,plan_id,revision,member_id)
                VALUES(_club,target,expected,_id);
            ELSE
              DELETE FROM footvers.subscription_interests WHERE club_id=_club AND plan_id=target AND member_id=_id;
            END IF;
            INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,
              organization_id,action,outcome,reason_code)
              VALUES(gen_random_uuid(),'mobile',tick,_id,_sid,_club,'mobile.footvers.interest','succeeded',
                CASE WHEN wants THEN 'set' ELSE 'withdraw' END);
          END IF;
        END IF;
        RETURN (SELECT jsonb_build_object('can_express_interest',eligible,
          'plans',coalesce(jsonb_agg(jsonb_build_object('plan_id',p.plan_id,'revision',p.revision,'name',p.name,
            'duration_days',p.duration_days,'amount_cents',p.amount_cents,'interested',i.member_id IS NOT NULL)
            ORDER BY p.duration_days,p.amount_cents,p.name,p.plan_id),'[]'::jsonb))
          FROM footvers.subscription_plans p LEFT JOIN footvers.subscription_interests i
            ON i.club_id=p.club_id AND i.plan_id=p.plan_id AND i.member_id=_id
          WHERE p.club_id=_club AND p.status='published');
      END $f$;
      REVOKE ALL ON FUNCTION club.footvers_member_plans(uuid,bigint,uuid,text,timestamptz,text,jsonb) FROM PUBLIC;
      """;

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      LOCK TABLE footvers.subscription_plans IN ACCESS EXCLUSIVE MODE;
      DO $guard$ BEGIN
        IF EXISTS(SELECT 1 FROM footvers.subscription_plan_history) OR EXISTS(SELECT 1 FROM footvers.subscription_plans)
          THEN RAISE EXCEPTION 'footvers_plan_history_requires_forward_recovery'; END IF;
      END $guard$;
      DROP FUNCTION club.footvers_member_plans(uuid,bigint,uuid,text,timestamptz,text,jsonb);
      DROP FUNCTION club.footvers_subscription_plans(text,text,jsonb);
      DROP INDEX audit.footvers_interest_rate;
      DROP TABLE footvers.subscription_interests,footvers.subscription_plan_history,footvers.subscription_plans;
      """);
}
