using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Private content planning, explicitly not a delivery queue. Each
/// target owns its caption and exact account revision. No provider calls.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261130092000_SocialContentCalendar")]
public sealed class SocialContentCalendar : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      CREATE TABLE marketing.social_post_plans(
        id uuid PRIMARY KEY,
        organization_id text NOT NULL CHECK(organization_id IN ('lefteria_fc','lefteria_fc_academy')),
        revision integer NOT NULL CHECK(revision>0),
        title text NOT NULL CHECK(length(title) BETWEEN 1 AND 160),
        planned_at timestamptz NOT NULL,
        archived boolean NOT NULL DEFAULT false,
        updated_at timestamptz NOT NULL DEFAULT statement_timestamp()
      );
      CREATE INDEX social_post_plans_owner_date ON marketing.social_post_plans(organization_id,planned_at,id);
      CREATE TABLE marketing.social_post_targets(
        plan_id uuid NOT NULL REFERENCES marketing.social_post_plans(id) ON DELETE CASCADE,
        connection_id uuid NOT NULL REFERENCES marketing.social_connections(id),
        connection_revision integer NOT NULL CHECK(connection_revision>0),
        caption text NOT NULL CHECK(length(caption) BETWEEN 1 AND 5000),
        PRIMARY KEY(plan_id,connection_id)
      );
      ALTER TABLE marketing.social_post_plans ENABLE ROW LEVEL SECURITY;
      ALTER TABLE marketing.social_post_targets ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON marketing.social_post_plans,marketing.social_post_targets FROM PUBLIC;

      CREATE FUNCTION marketing.social_plan_projection(_id uuid,_owner text)
      RETURNS jsonb LANGUAGE sql STABLE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $project$
        SELECT jsonb_build_object('id',p.id,'organization_id',p.organization_id,'revision',p.revision,
          'title',p.title,'planned_at',p.planned_at,'archived',p.archived,'updated_at',p.updated_at,
          'targets',COALESCE((SELECT jsonb_agg(jsonb_build_object('connection_id',c.id,'connection_revision',t.connection_revision,
             'caption',t.caption,'provider',c.provider,'display_name',c.display_name,
             'connection_current',c.credential_envelope IS NOT NULL AND c.revision=t.connection_revision)
             ORDER BY c.provider,c.display_name,c.id)
             FROM marketing.social_post_targets t JOIN marketing.social_connections c ON c.id=t.connection_id
             WHERE t.plan_id=p.id AND c.organization_id=p.organization_id),'[]'::jsonb))
        FROM marketing.social_post_plans p WHERE p.id=_id AND p.organization_id=_owner
      $project$;

      CREATE FUNCTION marketing.read_social_post_plans(_digest text,_owner text,_from timestamptz,_to timestamptz)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $read$
      DECLARE v_items jsonb;v_accounts jsonb;v_total integer;
      BEGIN
        PERFORM marketing.require_campaign_admin(_digest,_owner,false);
        IF _from IS NULL OR _to IS NULL OR _to<=_from OR _to-_from>interval '93 days'
          THEN RAISE EXCEPTION 'social_invalid_range' USING ERRCODE='22023'; END IF;
        WITH bounded AS (
          SELECT id,planned_at FROM marketing.social_post_plans
          WHERE organization_id=_owner AND planned_at>=_from AND planned_at<_to
          ORDER BY planned_at,id LIMIT 501
        )
        SELECT count(*)::integer,COALESCE(jsonb_agg(marketing.social_plan_projection(id,_owner) ORDER BY planned_at,id),'[]'::jsonb)
          INTO v_total,v_items FROM bounded;
        IF v_total>500 THEN RAISE EXCEPTION 'social_range_too_large' USING ERRCODE='22023'; END IF;
        SELECT COALESCE(jsonb_agg(jsonb_build_object('id',id,'provider',provider,'display_name',display_name,'revision',revision,
          'authorized',credential_envelope IS NOT NULL) ORDER BY provider,display_name,id),'[]'::jsonb)
          INTO v_accounts FROM marketing.social_connections WHERE organization_id=_owner;
        RETURN jsonb_build_object('organization_id',_owner,'items',v_items,'accounts',v_accounts,'total',v_total);
      END $read$;

      CREATE FUNCTION marketing.save_social_post_plan(_digest text,_owner text,_id uuid,_expected integer,
        _title text,_at timestamptz,_targets jsonb,_archived boolean)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $save$
      DECLARE v_actor uuid;v_session uuid;v_target jsonb;v_id uuid;v_rev integer;v_count integer;v_row uuid;
      BEGIN
        v_actor:=marketing.require_campaign_admin(_digest,_owner,true);
        IF _id IS NULL OR _expected IS NULL OR _expected NOT BETWEEN 0 AND 2147483646
          OR _title IS NULL OR length(_title) NOT BETWEEN 1 AND 160 OR _title<>btrim(_title) OR _title~'[[:cntrl:]]'
          OR _at IS NULL OR _at<'2000-01-01'::timestamptz OR _at>'2101-01-01'::timestamptz
          OR _targets IS NULL OR jsonb_typeof(_targets)<>'array' OR _archived IS NULL OR (_expected=0 AND _archived)
          THEN RAISE EXCEPTION 'social_invalid_plan' USING ERRCODE='22023'; END IF;
        IF jsonb_array_length(_targets) NOT BETWEEN 1 AND 12 OR octet_length(_targets::text)>260000
          THEN RAISE EXCEPTION 'social_invalid_targets' USING ERRCODE='22023'; END IF;
        FOR v_target IN SELECT value FROM jsonb_array_elements(_targets) LOOP
          IF jsonb_typeof(v_target)<>'object' OR NOT (v_target ?& ARRAY['connection_id','connection_revision','caption'])
            OR (v_target-ARRAY['connection_id','connection_revision','caption'])<>'{}'::jsonb
            OR jsonb_typeof(v_target->'connection_id')<>'string' OR (v_target->>'connection_id') !~ '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$'
            OR jsonb_typeof(v_target->'connection_revision')<>'number' OR (v_target->>'connection_revision') !~ '^[1-9][0-9]{0,9}$'
            OR jsonb_typeof(v_target->'caption')<>'string' OR length(v_target->>'caption') NOT BETWEEN 1 AND 5000
            OR length(btrim(v_target->>'caption'))=0
            THEN RAISE EXCEPTION 'social_invalid_targets' USING ERRCODE='22023'; END IF;
          IF (v_target->>'connection_revision')::bigint>2147483647
            THEN RAISE EXCEPTION 'social_invalid_targets' USING ERRCODE='22023'; END IF;
        END LOOP;
        IF (SELECT count(DISTINCT value->>'connection_id') FROM jsonb_array_elements(_targets))<>jsonb_array_length(_targets)
          THEN RAISE EXCEPTION 'social_invalid_targets' USING ERRCODE='22023'; END IF;
        -- Lock the exact existing plan first. Archive preserves historical
        -- captions and stale account bindings; it never schedules a write.
        IF _expected>0 THEN
          SELECT id INTO v_row FROM marketing.social_post_plans
            WHERE id=_id AND organization_id=_owner AND revision=_expected FOR UPDATE;
          IF v_row IS NULL THEN RAISE EXCEPTION 'social_plan_conflict' USING ERRCODE='40001'; END IF;
        END IF;
        IF _archived THEN
          UPDATE marketing.social_post_plans SET archived=true,revision=revision+1,updated_at=statement_timestamp()
            WHERE id=_id AND organization_id=_owner AND revision=_expected;
        ELSE
          -- Deterministic account lock order; reconnect/disconnect cannot
          -- race an accepted plan save. Only current owner accounts.
          FOR v_target IN SELECT value FROM jsonb_array_elements(_targets) ORDER BY value->>'connection_id' LOOP
            v_id:=(v_target->>'connection_id')::uuid;v_rev:=(v_target->>'connection_revision')::integer;
            PERFORM id FROM marketing.social_connections WHERE id=v_id AND organization_id=_owner
              AND revision=v_rev AND credential_envelope IS NOT NULL FOR SHARE;
            IF NOT FOUND THEN RAISE EXCEPTION 'social_account_conflict' USING ERRCODE='40001'; END IF;
          END LOOP;
          IF _expected=0 THEN
            INSERT INTO marketing.social_post_plans(id,organization_id,revision,title,planned_at)
              VALUES(_id,_owner,1,_title,_at) ON CONFLICT(id) DO NOTHING RETURNING id INTO v_row;
            IF v_row IS NULL THEN RAISE EXCEPTION 'social_plan_conflict' USING ERRCODE='40001'; END IF;
          ELSE
            UPDATE marketing.social_post_plans SET title=_title,planned_at=_at,archived=false,
              revision=revision+1,updated_at=statement_timestamp() WHERE id=_id AND organization_id=_owner AND revision=_expected;
          END IF;
          DELETE FROM marketing.social_post_targets WHERE plan_id=_id;
          INSERT INTO marketing.social_post_targets(plan_id,connection_id,connection_revision,caption)
            SELECT _id,(value->>'connection_id')::uuid,(value->>'connection_revision')::integer,value->>'caption'
            FROM jsonb_array_elements(_targets);
        END IF;
        SELECT id INTO v_session FROM identity.admin_sessions WHERE token_digest=_digest;
        INSERT INTO audit.security_events(id,occurred_at,actor_identity_id,device_session_id,action,outcome,subject_digest,reason_code,actor_realm)
          VALUES(gen_random_uuid(),statement_timestamp(),v_actor,v_session,'admin.social.plan','succeeded',
            md5(_id::text),CASE WHEN _archived THEN 'archived' ELSE 'saved' END,'admin');
        RETURN marketing.social_plan_projection(_id,_owner);
      END $save$;
      REVOKE ALL ON FUNCTION marketing.social_plan_projection(uuid,text),
        marketing.read_social_post_plans(text,text,timestamptz,timestamptz),
        marketing.save_social_post_plan(text,text,uuid,integer,text,timestamptz,jsonb,boolean) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
      DO $guard$ BEGIN
        IF EXISTS(SELECT 1 FROM marketing.social_post_plans) THEN
          RAISE EXCEPTION 'social_plans_require_forward_recovery';
        END IF;
      END $guard$;
      DROP FUNCTION marketing.save_social_post_plan(text,text,uuid,integer,text,timestamptz,jsonb,boolean);
      DROP FUNCTION marketing.read_social_post_plans(text,text,timestamptz,timestamptz);
      DROP FUNCTION marketing.social_plan_projection(uuid,text);
      DROP TABLE marketing.social_post_targets,marketing.social_post_plans;
      """);
}
