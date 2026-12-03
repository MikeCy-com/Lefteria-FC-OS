-- Rollback-only checks for app/worker agreement on the Training Hub's D7 clock.
BEGIN;
SET LOCAL TIME ZONE 'Asia/Nicosia';
DO $training_auto_release_clock$
DECLARE
  v_anchor CONSTANT timestamptz := '2026-10-24 13:00:00+00';
  v_lesson CONSTANT timestamptz := v_anchor+interval '24 hours';
  v_assessed CONSTANT timestamptz := v_anchor+interval '96 hours';
  v_late_lesson CONSTANT timestamptz := v_anchor+interval '299 hours';
  v_actual_release CONSTANT timestamptz := v_anchor+interval '300 hours';
  v_page jsonb;
BEGIN
  IF (hub.training_unit_clock(v_anchor,v_lesson,v_assessed,
      v_anchor+interval '167 hours 59 minutes')->>'next_ready')::boolean IS DISTINCT FROM false
    THEN RAISE EXCEPTION 'training_auto_release_before_168_hours'; END IF;
  v_page:=hub.training_unit_clock(v_anchor,v_lesson,v_assessed,v_anchor+interval '168 hours');
  IF (v_page->>'next_ready')::boolean IS DISTINCT FROM true
    OR (v_page->>'next_at')::timestamptz IS DISTINCT FROM '2026-10-31 13:00:00+00'::timestamptz
    THEN RAISE EXCEPTION 'training_auto_release_dst_boundary'; END IF;
  IF (hub.training_unit_clock(v_anchor,v_late_lesson,NULL,v_actual_release)->>'next_ready')::boolean IS DISTINCT FROM false
    OR (hub.training_unit_clock(v_anchor,v_late_lesson,v_actual_release,v_actual_release)->>'next_ready')::boolean IS DISTINCT FROM true
    THEN RAISE EXCEPTION 'training_auto_release_late_assessment_boundary'; END IF;
  v_page:=hub.training_unit_clock(v_actual_release,NULL,NULL,v_actual_release);
  IF (v_page->>'next_ready')::boolean IS DISTINCT FROM false
    OR (v_page->>'next_at')::timestamptz IS DISTINCT FROM v_actual_release+interval '168 hours'
    THEN RAISE EXCEPTION 'training_auto_release_successor_uses_actual_anchor'; END IF;
END $training_auto_release_clock$;
ROLLBACK;
