using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261130062000_MatchdayReportReview")]
public sealed class MatchdayReportReview : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      ALTER TABLE club.matchday_reports
        ADD COLUMN reviewed_by uuid REFERENCES identity.mobile_identities(id),
        ADD COLUMN reviewed_at timestamptz,
        ADD COLUMN review_reason text NOT NULL DEFAULT '' CHECK(length(review_reason)<=500 AND review_reason !~ '[[:cntrl:]]'),
        ADD CONSTRAINT ck_matchday_review_metadata CHECK(
          (status='pending' AND reviewed_by IS NULL AND reviewed_at IS NULL AND review_reason='')
          OR (status IN ('approved','rejected') AND reviewed_by IS NOT NULL AND reviewed_at IS NOT NULL
            AND reviewed_at>=submitted_at AND (status<>'rejected' OR length(btrim(review_reason))>0)));
      CREATE UNIQUE INDEX uq_matchday_approved_report ON club.matchday_reports(match_id,player_id) WHERE status='approved';

      CREATE FUNCTION club.read_staff_matchday(_actor uuid,_phone text,_role text,_expires timestamptz,_match text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $read$
      DECLARE v_owner text;v_host text;v_day date;v_completed boolean;w club.match_workspaces%ROWTYPE;
        v_finished timestamptz;v_reports jsonb;
      BEGIN
        SELECT owner,host,day,completed INTO STRICT v_owner,v_host,v_day,v_completed
          FROM club.require_mobile_match_host(_actor,_phone,_role,_expires,_match);
        SELECT * INTO w FROM club.match_workspaces WHERE kind='match' AND match_id=_match
          AND organization_id=v_owner AND host_id=v_host;
        IF NOT FOUND OR NOT v_completed OR w.attendance_ids IS NULL OR NOT w.timing_frozen
          THEN RAISE EXCEPTION 'matchday_review_unavailable' USING ERRCODE='42501'; END IF;
        SELECT finished_at INTO v_finished FROM club.matchday_windows WHERE match_id=_match;
        SELECT coalesce(jsonb_agg(jsonb_build_object('id',r.id,'player_id',r.player_id,'name',p.name,
          'minutes_played',r.minutes_played,'goals',r.goals,'assists',r.assists,'status',r.status,
          'review_reason',r.review_reason) ORDER BY r.submitted_at DESC,r.id),'[]'::jsonb)
          INTO v_reports FROM club.matchday_reports r JOIN club.players p
            ON p.id=r.player_id AND p.organization_id=v_owner
          WHERE r.match_id=_match AND w.attendance_ids ? r.player_id::text;
        RETURN jsonb_build_object('match_id',_match,'organization_id',v_owner,'host_id',v_host,
          'finished_at',v_finished,'closes_at',v_finished+interval '48 hours','reports',v_reports);
      END $read$;
      REVOKE ALL ON FUNCTION club.read_staff_matchday(uuid,text,text,timestamptz,text) FROM PUBLIC;

      CREATE FUNCTION club.review_staff_matchday_report(_actor uuid,_phone text,_role text,_expires timestamptz,
        _match text,_report uuid,_action text,_reason text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $review$
      DECLARE v_owner text;v_host text;v_day date;v_completed boolean;w club.match_workspaces%ROWTYPE;
        r club.matchday_reports%ROWTYPE;v_existing jsonb;
      BEGIN
        IF _report IS NULL OR _action IS NULL OR _action NOT IN ('approve','reject')
          OR _reason IS NULL OR length(_reason)>500 OR _reason ~ '[[:cntrl:]]'
          OR (_action='reject' AND length(btrim(_reason))=0)
          THEN RAISE EXCEPTION 'matchday_review_invalid' USING ERRCODE='22023'; END IF;
        PERFORM * FROM club.require_mobile_match_host(_actor,_phone,_role,_expires,_match);
        PERFORM 1 FROM club.calendar_items WHERE kind='match' AND id=_match FOR UPDATE;
        SELECT owner,host,day,completed INTO STRICT v_owner,v_host,v_day,v_completed
          FROM club.require_mobile_match_host(_actor,_phone,_role,_expires,_match);
        SELECT * INTO w FROM club.match_workspaces WHERE kind='match' AND match_id=_match
          AND organization_id=v_owner AND host_id=v_host FOR UPDATE;
        IF NOT FOUND OR NOT v_completed OR w.attendance_ids IS NULL OR NOT w.timing_frozen
          THEN RAISE EXCEPTION 'matchday_review_denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO r FROM club.matchday_reports WHERE id=_report AND match_id=_match FOR UPDATE;
        IF NOT FOUND OR NOT (w.attendance_ids ? r.player_id::text)
          OR NOT EXISTS(SELECT 1 FROM club.match_workspace_roster(v_owner,v_host,_match) p WHERE p.player_id=r.player_id)
          OR EXISTS(SELECT 1 FROM identity.mobile_identities i WHERE i.id=r.submitter_id AND i.normalized_phone=_phone)
          THEN RAISE EXCEPTION 'matchday_review_denied' USING ERRCODE='42501'; END IF;
        IF r.status<>'pending' THEN RAISE EXCEPTION 'matchday_review_conflict' USING ERRCODE='40001'; END IF;
        IF _action='approve' THEN
          IF EXISTS(SELECT 1 FROM club.matchday_reports a WHERE a.match_id=_match AND a.player_id=r.player_id AND a.status='approved')
            THEN RAISE EXCEPTION 'matchday_approved_report_exists' USING ERRCODE='40001'; END IF;
          SELECT s.value INTO v_existing FROM jsonb_array_elements(w.statistics) s(value) WHERE s.value->>'player_id'=r.player_id;
          IF v_existing IS NOT NULL AND (v_existing->>'minutes_played' IS DISTINCT FROM r.minutes_played::text
            OR v_existing->>'goals' IS DISTINCT FROM r.goals::text OR v_existing->>'assists' IS DISTINCT FROM r.assists::text)
            THEN RAISE EXCEPTION 'matchday_official_statistics_conflict' USING ERRCODE='40001'; END IF;
        END IF;
        UPDATE club.matchday_reports SET status=CASE WHEN _action='approve' THEN 'approved' ELSE 'rejected' END,
          reviewed_by=_actor,reviewed_at=clock_timestamp(),review_reason=btrim(_reason) WHERE id=_report;
        INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,action,outcome,organization_id,reason_code)
          VALUES(gen_random_uuid(),'mobile',clock_timestamp(),_actor,'mobile.matchday.'||_action,'succeeded',v_owner,'member_report_review');
        RETURN club.read_staff_matchday(_actor,_phone,_role,_expires,_match);
      END $review$;
      REVOKE ALL ON FUNCTION club.review_staff_matchday_report(uuid,text,text,timestamptz,text,uuid,text,text) FROM PUBLIC;

      CREATE FUNCTION club.check_matchday_approved_statistics()
      RETURNS trigger LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $check$
      BEGIN
        IF NEW.state IN ('submitted','approved') AND EXISTS(
          SELECT 1 FROM club.matchday_reports r WHERE r.match_id=NEW.match_id AND r.status='approved'
            AND NOT EXISTS(SELECT 1 FROM jsonb_array_elements(NEW.statistics) s(value)
              WHERE s.value->>'player_id'=r.player_id AND s.value->>'minutes_played'=r.minutes_played::text
                AND s.value->>'goals'=r.goals::text AND s.value->>'assists'=r.assists::text))
        THEN RAISE EXCEPTION 'matchday_approved_statistics_conflict' USING ERRCODE='40001'; END IF;
        RETURN NEW;
      END $check$;
      REVOKE ALL ON FUNCTION club.check_matchday_approved_statistics() FROM PUBLIC;
      CREATE TRIGGER matchday_approved_statistics_guard BEFORE INSERT OR UPDATE OF statistics,state
        ON club.match_workspaces FOR EACH ROW EXECUTE FUNCTION club.check_matchday_approved_statistics();
      """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new System.NotSupportedException("Preserve reviewed matchday reports using forward recovery.");
}
