using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261208060000_MatchRotationWatch")]
public sealed class MatchRotationWatch : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE TABLE club.match_rotation_watches (
        fingerprint text PRIMARY KEY CHECK(fingerprint ~ '^[0-9a-f]{24}$'),
        coach uuid NOT NULL REFERENCES identity.mobile_identities(id),
        match_id text NOT NULL CHECK(length(match_id) BETWEEN 1 AND 128),
        device_session uuid NOT NULL REFERENCES identity.training_mobile_sessions(device_session_id),
        generation bigint NOT NULL CHECK(generation>0),
        session_expires timestamptz NOT NULL,
        paired_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        expires_at timestamptz NOT NULL,
        revoked_at timestamptz,
        CHECK(expires_at<=session_expires)
      );
      CREATE UNIQUE INDEX match_rotation_one_watch ON club.match_rotation_watches(coach,match_id) WHERE revoked_at IS NULL;
      ALTER TABLE club.match_rotation_watches ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON club.match_rotation_watches FROM PUBLIC;

      CREATE FUNCTION club.mobile_pair_rotation_watch(_sid uuid,_generation bigint,_actor uuid,_phone text,
        _role text,_expires timestamptz,_match text,_action text,_fingerprint text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $pair$
      DECLARE row_ club.match_rotation_watches%ROWTYPE; clock_ jsonb;
      BEGIN
        IF _role IS DISTINCT FROM 'coach' OR _match IS NULL OR length(_match) NOT BETWEEN 1 AND 128
          OR _action IS NULL OR _action NOT IN ('status','pair','revoke')
          OR (_action='pair' AND (_fingerprint IS NULL OR _fingerprint !~ '^[0-9a-f]{24}$'))
          OR (_action<>'pair' AND _fingerprint IS NOT NULL) THEN
          RAISE EXCEPTION 'watch_pair_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.assert_training_mobile_session(_sid,_generation,_actor,_phone,_role,_expires);
        IF _action='pair' THEN
          PERFORM 1 FROM club.require_mobile_match_host(_actor,_phone,_role,_expires,_match);
          -- Lock the fixture before the workspace, as kickoff and the final whistle do.
          PERFORM 1 FROM club.calendar_items c
            WHERE c.kind='match' AND c.id=_match AND c.organization_id='lefteria_fc_academy'
              AND c.staff_day=(clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date AND NOT c.is_archived AND NOT c.is_cancelled
              AND lower(btrim(coalesce(club.effective_match_status(c.status,c.rotation_finished_at),''))) NOT IN
                ('completed','finished','ft','final','abandoned','cancelled','canceled','postponed') FOR SHARE;
          IF NOT FOUND THEN RAISE EXCEPTION 'watch_match_not_available' USING ERRCODE='40001'; END IF;
        END IF;
        -- Recheck the team's current authority. Withdrawal by the owner remains possible after kickoff/finish.
        IF _action<>'revoke' THEN
          clock_:=club.mobile_match_rotation_clock(_actor,_phone,_role,_expires,_match,'read',NULL,NULL);
          IF _action='pair' AND (coalesce(clock_->>'status','') NOT IN ('ready','running','paused') OR
              NOT EXISTS(SELECT 1 FROM club.match_workspaces w WHERE w.kind='match' AND w.match_id=_match AND w.state='selected')) THEN
            RAISE EXCEPTION 'watch_match_not_ready' USING ERRCODE='40001'; END IF;
        END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('match-watch/'||_actor::text||'/'||_match,0));
        SELECT * INTO row_ FROM club.match_rotation_watches w WHERE w.coach=_actor AND w.match_id=_match AND w.revoked_at IS NULL FOR UPDATE;
        IF _action='pair' AND (row_.fingerprint IS DISTINCT FROM _fingerprint OR row_.expires_at<=clock_timestamp()
          OR row_.device_session<>_sid OR row_.generation<>_generation) THEN
          IF row_.fingerprint IS NOT NULL THEN UPDATE club.match_rotation_watches SET revoked_at=clock_timestamp() WHERE fingerprint=row_.fingerprint; END IF;
          INSERT INTO club.match_rotation_watches(fingerprint,coach,match_id,device_session,generation,session_expires,expires_at)
            VALUES(_fingerprint,_actor,_match,_sid,_generation,_expires,least(_expires,clock_timestamp()+interval '4 hours'))
            RETURNING * INTO row_;
        ELSIF _action='revoke' AND row_.fingerprint IS NOT NULL THEN
          UPDATE club.match_rotation_watches SET revoked_at=clock_timestamp() WHERE fingerprint=row_.fingerprint RETURNING * INTO row_;
        END IF;
        IF row_.fingerprint IS NULL OR row_.revoked_at IS NOT NULL OR row_.expires_at<=clock_timestamp()
          OR row_.device_session<>_sid OR row_.generation<>_generation OR row_.session_expires<>_expires THEN
          RETURN jsonb_build_object('paired',false,'expires_at',NULL); END IF;
        RETURN jsonb_build_object('paired',true,'expires_at',row_.expires_at);
      END $pair$;

      CREATE FUNCTION club.watch_rotation_clock(_secret bytea,_action text,_version integer,_step integer)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $watch$
      DECLARE row_ club.match_rotation_watches%ROWTYPE; phone_ text; state_ jsonb; next_ jsonb; step_ integer;
      BEGIN
        IF _secret IS NULL OR octet_length(_secret)<>32 OR _action IS NULL OR _action NOT IN ('read','confirm')
          OR (_action='read' AND (_version IS NOT NULL OR _step IS NOT NULL))
          OR (_action='confirm' AND (_version IS NULL OR _version<1 OR _step IS NULL OR _step<1)) THEN
          RAISE EXCEPTION 'watch_scope_denied' USING ERRCODE='42501'; END IF;
        SELECT w.* INTO row_ FROM club.match_rotation_watches w WHERE w.fingerprint=left(encode(sha256(_secret),'hex'),24) AND w.revoked_at IS NULL
          AND w.expires_at>clock_timestamp();
        IF NOT FOUND THEN RAISE EXCEPTION 'watch_scope_denied' USING ERRCODE='42501'; END IF;
        SELECT i.normalized_phone INTO phone_ FROM identity.mobile_identities i WHERE i.id=row_.coach AND i.role='coach' AND i.is_active FOR SHARE;
        PERFORM identity.assert_training_mobile_session(row_.device_session,row_.generation,row_.coach,phone_,'coach',row_.session_expires);
        state_:=club.mobile_match_rotation_clock(row_.coach,phone_,'coach',row_.session_expires,row_.match_id,_action,_version,_step);
        -- Take the watch lock after the session and match locks, as in the phone pairing path.
        -- A concurrent withdrawal rolls back the confirmation before returning any roster data.
        PERFORM 1 FROM club.match_rotation_watches w WHERE w.fingerprint=row_.fingerprint AND w.revoked_at IS NULL
          AND w.expires_at>clock_timestamp() FOR SHARE;
        IF NOT FOUND THEN RAISE EXCEPTION 'watch_scope_denied' USING ERRCODE='42501'; END IF;
        step_:=(state_->>'confirmed_step')::integer+1;
        IF state_->>'status' IN ('running','paused') THEN next_:=state_->'periods'->step_; END IF;
        RETURN jsonb_build_object('status',state_->'status','version',state_->'version','elapsed_seconds',state_->'elapsed_seconds',
          'duration_seconds',state_->'duration_seconds','server_time',state_->'server_time','confirmed_step',state_->'confirmed_step',
          'next_step',CASE WHEN next_ IS NOT NULL THEN step_ END,'next_due_seconds',next_->'start_seconds',
          'enter',coalesce((SELECT jsonb_agg(jsonb_build_object('name',p->'name','number',p->'number') ORDER BY n.ord)
            FROM jsonb_array_elements_text(next_->'enter') WITH ORDINALITY n(id,ord)
            JOIN jsonb_array_elements(state_->'players') p ON p->>'id'=n.id),'[]'::jsonb),
          'leave',coalesce((SELECT jsonb_agg(jsonb_build_object('name',p->'name','number',p->'number') ORDER BY n.ord)
            FROM jsonb_array_elements_text(next_->'leave') WITH ORDINALITY n(id,ord)
            JOIN jsonb_array_elements(state_->'players') p ON p->>'id'=n.id),'[]'::jsonb),
          'expires_at',row_.expires_at);
      END $watch$;
      REVOKE ALL ON FUNCTION club.mobile_pair_rotation_watch(uuid,bigint,uuid,text,text,timestamptz,text,text,text),
        club.watch_rotation_clock(bytea,text,integer,integer) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DROP FUNCTION club.watch_rotation_clock(bytea,text,integer,integer),
        club.mobile_pair_rotation_watch(uuid,bigint,uuid,text,text,timestamptz,text,text,text);
      DROP TABLE club.match_rotation_watches;
      """);
}
