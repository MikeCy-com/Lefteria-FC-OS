using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Private organization-scoped campaign planning. There are no
/// recipients, provider credentials, delivery jobs or financial transactions.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261130085000_MarketingCampaignPlanner")]
public sealed class MarketingCampaignPlanner : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE marketing.campaign_drafts (
        id uuid PRIMARY KEY,
        organization_id text NOT NULL CHECK(organization_id IN ('lefteria_fc','lefteria_fc_academy')),
        revision integer NOT NULL CHECK(revision>0),
        title text NOT NULL CHECK(length(title) BETWEEN 1 AND 160),
        objective text NOT NULL CHECK(length(objective)<=1000),
        campaign_type text NOT NULL CHECK(campaign_type IN ('recruitment','camp','trials','event','promo','other')),
        start_date date NOT NULL,
        end_date date NOT NULL CHECK(end_date>=start_date),
        budget_cents bigint NOT NULL CHECK(budget_cents BETWEEN 0 AND 100000000),
        target_audience text NOT NULL CHECK(length(target_audience)<=240),
        channels text[] NOT NULL CHECK(cardinality(channels) BETWEEN 1 AND 6 AND channels<@ARRAY['website','social','email','sms','print','other']::text[]),
        notes text NOT NULL CHECK(length(notes)<=2000),
        archived boolean NOT NULL DEFAULT false,
        created_at timestamptz NOT NULL DEFAULT statement_timestamp(),
        updated_at timestamptz NOT NULL DEFAULT statement_timestamp()
      );
      CREATE INDEX campaign_drafts_owner_updated ON marketing.campaign_drafts(organization_id,updated_at DESC,id);
      REVOKE ALL ON TABLE marketing.campaign_drafts FROM PUBLIC;

      CREATE FUNCTION marketing.require_campaign_admin(_digest text,_owner text,_write boolean)
      RETURNS uuid LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $authority$
      DECLARE v_actor uuid;v_role text;
      BEGIN
        IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$' OR _owner IS NULL
          OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy') OR _write IS NULL
          THEN RAISE EXCEPTION 'campaign_invalid_scope' USING ERRCODE='22023'; END IF;
        BEGIN
          PERFORM identity.lock_admin_club_authority(_digest,_owner);
        EXCEPTION WHEN raise_exception THEN
          RAISE EXCEPTION 'campaign_access_denied' USING ERRCODE='42501';
        END;
        SELECT a.id,a.role INTO v_actor,v_role FROM identity.admin_sessions s
          JOIN identity.admin_accounts a ON a.id=s.admin_account_id
          JOIN identity.admin_organization_grants g ON g.admin_account_id=a.id AND g.organization_id=_owner
          WHERE s.token_digest=_digest AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp()
          AND a.is_active AND NOT a.invite_pending AND NOT a.otp2fa_enabled AND a.password_hash IS NOT NULL;
        IF v_actor IS NULL OR v_role NOT IN ('super_admin','manager','marketing','editor')
          OR (_write AND v_role='editor')
          THEN RAISE EXCEPTION 'campaign_access_denied' USING ERRCODE='42501'; END IF;
        RETURN v_actor;
      END $authority$;
      REVOKE ALL ON FUNCTION marketing.require_campaign_admin(text,text,boolean) FROM PUBLIC;

      CREATE FUNCTION marketing.read_campaign_drafts(_digest text,_owner text,_offset integer,_limit integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $read$
      DECLARE v_result jsonb;
      BEGIN
        PERFORM marketing.require_campaign_admin(_digest,_owner,false);
        IF _offset IS NULL OR _offset NOT BETWEEN 0 AND 20000 OR _limit IS NULL OR _limit NOT BETWEEN 1 AND 50
          THEN RAISE EXCEPTION 'campaign_invalid_page' USING ERRCODE='22023'; END IF;
        WITH items AS (
          SELECT * FROM marketing.campaign_drafts WHERE organization_id=_owner
        ), page AS (
          SELECT * FROM items ORDER BY updated_at DESC,id LIMIT _limit OFFSET _offset
        )
        SELECT jsonb_build_object('organization_id',_owner,'offset',_offset,'limit',_limit,
          'total',(SELECT count(*) FROM items),
          'items',COALESCE((SELECT jsonb_agg(to_jsonb(page) ORDER BY updated_at DESC,id) FROM page),'[]'::jsonb))
        INTO v_result;
        RETURN v_result;
      END $read$;

      CREATE FUNCTION marketing.save_campaign_draft(
        _digest text,_owner text,_id uuid,_expected integer,_title text,_objective text,
        _type text,_start date,_end date,_budget bigint,_audience text,_channels text[],_notes text,_archived boolean
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $save$
      DECLARE v_actor uuid;v_row marketing.campaign_drafts%ROWTYPE;v_session uuid;
      BEGIN
        v_actor:=marketing.require_campaign_admin(_digest,_owner,true);
        IF _id IS NULL OR _expected IS NULL OR _expected NOT BETWEEN 0 AND 2147483646
          OR _title IS NULL OR length(_title) NOT BETWEEN 1 AND 160 OR _title<>btrim(_title) OR _title~'[[:cntrl:]]'
          OR _objective IS NULL OR length(_objective)>1000 OR _type IS NULL OR _type NOT IN ('recruitment','camp','trials','event','promo','other')
          OR _start IS NULL OR _end IS NULL OR _start<'2000-01-01'::date OR _end>'2100-12-31'::date OR _end<_start
          OR _budget IS NULL OR _budget NOT BETWEEN 0 AND 100000000 OR _audience IS NULL OR length(_audience)>240
          OR _channels IS NULL OR cardinality(_channels) NOT BETWEEN 1 AND 6
          OR EXISTS(SELECT 1 FROM unnest(_channels) c WHERE c IS NULL OR c NOT IN ('website','social','email','sms','print','other'))
          OR (SELECT count(DISTINCT c) FROM unnest(_channels) c)<>cardinality(_channels)
          OR _notes IS NULL OR length(_notes)>2000 OR _archived IS NULL OR (_expected=0 AND _archived)
          THEN RAISE EXCEPTION 'campaign_invalid' USING ERRCODE='22023'; END IF;
        IF _expected=0 THEN
          INSERT INTO marketing.campaign_drafts(id,organization_id,revision,title,objective,campaign_type,start_date,end_date,
            budget_cents,target_audience,channels,notes,archived)
          VALUES(_id,_owner,1,_title,_objective,_type,_start,_end,_budget,_audience,_channels,_notes,false)
          ON CONFLICT(id) DO NOTHING RETURNING * INTO v_row;
        ELSE
          UPDATE marketing.campaign_drafts SET revision=revision+1,title=_title,objective=_objective,
            campaign_type=_type,start_date=_start,end_date=_end,budget_cents=_budget,target_audience=_audience,
            channels=_channels,notes=_notes,archived=_archived,updated_at=statement_timestamp()
          WHERE id=_id AND organization_id=_owner AND revision=_expected RETURNING * INTO v_row;
        END IF;
        IF v_row.id IS NULL THEN RAISE EXCEPTION 'campaign_conflict' USING ERRCODE='40001'; END IF;
        SELECT id INTO v_session FROM identity.admin_sessions WHERE token_digest=_digest;
        INSERT INTO audit.security_events(id,occurred_at,actor_identity_id,device_session_id,action,outcome,subject_digest,reason_code,actor_realm)
        VALUES(gen_random_uuid(),statement_timestamp(),v_actor,v_session,
          'admin.campaign.plan','succeeded',md5(_id::text),CASE WHEN _archived THEN 'archived' ELSE 'saved' END,'admin');
        RETURN to_jsonb(v_row);
      END $save$;
      REVOKE ALL ON FUNCTION marketing.read_campaign_drafts(text,text,integer,integer),
        marketing.save_campaign_draft(text,text,uuid,integer,text,text,text,date,date,bigint,text,text[],text,boolean) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $guard$ BEGIN
        IF EXISTS(SELECT 1 FROM marketing.campaign_drafts) THEN
          RAISE EXCEPTION 'campaign_drafts_require_forward_recovery';
        END IF;
      END $guard$;
      DROP FUNCTION marketing.save_campaign_draft(text,text,uuid,integer,text,text,text,date,date,bigint,text,text[],text,boolean);
      DROP FUNCTION marketing.read_campaign_drafts(text,text,integer,integer);
      DROP FUNCTION marketing.require_campaign_admin(text,text,boolean);
      DROP TABLE marketing.campaign_drafts;
      """);
}
