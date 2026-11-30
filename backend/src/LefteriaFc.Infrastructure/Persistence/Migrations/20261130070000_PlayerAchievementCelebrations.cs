using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Account-scoped, durable acknowledgement of server-verified earned
/// achievement celebrations. Never trust a client to grant an achievement.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261130070000_PlayerAchievementCelebrations")]
public sealed class PlayerAchievementCelebrations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE club.player_achievement_seen(
        identity_id uuid NOT NULL REFERENCES identity.mobile_identities(id) ON DELETE CASCADE,
        award_key text NOT NULL CHECK(award_key ~ '^[0-9a-f]{64}$'),
        seen_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        PRIMARY KEY(identity_id,award_key)
      );
      ALTER TABLE club.player_achievement_seen ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.player_achievement_seen FROM PUBLIC;

      CREATE FUNCTION club.decorate_player_achievement_celebrations(_actor uuid,_role text,
        _offset integer,_payload jsonb)
      RETURNS jsonb LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $decorate$
        SELECT _payload||jsonb_build_object('celebrations',CASE WHEN _role='player' AND _offset=0 THEN (
          WITH candidates AS (
            -- Each closed match MVP has a distinct durable notification key.
            SELECT jsonb_build_array(x->>'organization_id',x->>'player_id','mvp',x->>'match_id') AS identity,
              x->>'player_id' AS player_id,x->>'player_name' AS player_name,'mvp'::text AS code,
              x->>'match_date' AS event_day,x->>'title' AS context
            FROM jsonb_array_elements(_payload->'items') x
            UNION ALL
            -- Every verified period milestone is distinct; the generic
            -- collection card does not also generate a duplicate celebration.
            SELECT jsonb_build_array(x->>'organization_id',x->>'player_id',
                (x->>'activity')||'_'||(x->>'period'),x->>'start_date'),
              x->>'player_id',x->>'player_name',(x->>'activity')||'_'||(x->>'period'),
              x->>'start_date',(x->>'start_date')||' – '||(x->>'end_date')
            FROM jsonb_array_elements(_payload->'attendance_achievements') x
            UNION ALL
            -- Goal and assist thresholds are lifetime, one-time milestones,
            -- regardless of a later better performance in another match.
            SELECT jsonb_build_array(x->>'organization_id',x->>'player_id',x->>'code'),
              x->>'player_id',x->>'player_name',x->>'code',
              x->'match_evidence'->>'match_date',x->'match_evidence'->>'title'
            FROM jsonb_array_elements(_payload->'collection') x
            WHERE x->>'earned'='true' AND x->>'code' IN
              ('first_goal','brace','hat_trick','four_goals','first_assist','playmaker')
          ), keyed AS (
            SELECT encode(sha256(convert_to(c.identity::text,'UTF8')),'hex') AS award_key,c.*
            FROM candidates c
          ), unseen AS (
            SELECT k.* FROM keyed k WHERE NOT EXISTS(
              SELECT 1 FROM club.player_achievement_seen a WHERE a.identity_id=_actor AND a.award_key=k.award_key)
            ORDER BY k.event_day DESC NULLS LAST,k.award_key LIMIT 20
          )
          SELECT coalesce(jsonb_agg(jsonb_build_object('key',u.award_key,'code',u.code,
            'player_id',u.player_id,'player_name',u.player_name,'event_date',u.event_day,'context',u.context)
            ORDER BY u.event_day DESC NULLS LAST,u.award_key),'[]'::jsonb) FROM unseen u
        ) ELSE '[]'::jsonb END)
      $decorate$;
      REVOKE ALL ON FUNCTION club.decorate_player_achievement_celebrations(uuid,text,integer,jsonb) FROM PUBLIC;

      DO $patch$
      DECLARE definition text;anchor constant text:=$old$RETURN jsonb_build_object('offset',_offset,'has_more',v_count>50,'items',v_items-50,$old$;
        tail constant text:=$old$'collection',CASE WHEN _offset=0 THEN club.read_player_achievement_collection(_actor,_phone,_role,_expires) ELSE '[]'::jsonb END);$old$;
      BEGIN
        SELECT pg_get_functiondef('club.read_mobile_matchday_awards(uuid,text,text,timestamptz,integer)'::regprocedure) INTO definition;
        IF strpos(definition,anchor)=0 OR length(definition)-length(replace(definition,anchor,''))<>length(anchor)
          OR strpos(definition,tail)=0 OR length(definition)-length(replace(definition,tail,''))<>length(tail)
          THEN RAISE EXCEPTION 'achievement_celebration_reader_anchor_missing'; END IF;
        definition:=replace(definition,anchor,$new$RETURN club.decorate_player_achievement_celebrations(_actor,_role,_offset,
          jsonb_build_object('offset',_offset,'has_more',v_count>50,'items',v_items-50,$new$);
        EXECUTE replace(definition,tail,$new$'collection',CASE WHEN _offset=0 THEN club.read_player_achievement_collection(_actor,_phone,_role,_expires) ELSE '[]'::jsonb END));$new$);
      END $patch$;

      CREATE FUNCTION club.ack_mobile_achievement_celebrations(_actor uuid,_phone text,_role text,
        _expires timestamptz,_keys text[])
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $ack$
      DECLARE v_payload jsonb;v_key text;
      BEGIN
        IF _role IS DISTINCT FROM 'player' THEN RAISE EXCEPTION 'achievement_ack_denied' USING ERRCODE='42501'; END IF;
        IF _keys IS NULL OR cardinality(_keys) NOT BETWEEN 1 AND 20 OR array_ndims(_keys)<>1
          OR EXISTS(SELECT 1 FROM unnest(_keys) k WHERE k IS NULL OR k !~ '^[0-9a-f]{64}$')
          OR (SELECT count(DISTINCT k) FROM unnest(_keys) k)<>cardinality(_keys)
          THEN RAISE EXCEPTION 'achievement_ack_invalid' USING ERRCODE='22023'; END IF;
        -- The reader rechecks current identity and actual player bindings.
        v_payload:=club.read_mobile_matchday_awards(_actor,_phone,_role,_expires,0);
        FOREACH v_key IN ARRAY _keys LOOP
          IF NOT EXISTS(SELECT 1 FROM jsonb_array_elements(v_payload->'celebrations') x WHERE x->>'key'=v_key)
            AND NOT EXISTS(SELECT 1 FROM club.player_achievement_seen s WHERE s.identity_id=_actor AND s.award_key=v_key)
          THEN RAISE EXCEPTION 'achievement_ack_not_current' USING ERRCODE='40001'; END IF;
          INSERT INTO club.player_achievement_seen(identity_id,award_key) VALUES(_actor,v_key)
            ON CONFLICT(identity_id,award_key) DO NOTHING;
        END LOOP;
        IF _expires<=clock_timestamp() THEN RAISE EXCEPTION 'achievement_ack_denied' USING ERRCODE='42501'; END IF;
        RETURN jsonb_build_object('acknowledged',to_jsonb(_keys));
      END $ack$;
      REVOKE ALL ON FUNCTION club.ack_mobile_achievement_celebrations(uuid,text,text,timestamptz,text[]) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new System.NotSupportedException("Preserve acknowledged player achievements using forward recovery.");
}
