using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Versioned structured coaching content; legacy drill writes preserve it.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261129230000_StructuredAcademyDrillContent")]
public sealed class StructuredAcademyDrillContent : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE FUNCTION club.valid_drill_coaching_content(_content jsonb)
      RETURNS boolean LANGUAGE plpgsql IMMUTABLE SET search_path=pg_catalog,pg_temp AS $validate$
      DECLARE field record; step jsonb; item record; minimum integer; maximum integer; recommended integer;
      BEGIN
        IF _content IS NULL OR jsonb_typeof(_content)<>'object' OR octet_length(_content::text)>40000 THEN RETURN false; END IF;
        FOR field IN SELECT * FROM jsonb_each(_content) LOOP
          IF field.key IN ('summary','development_level','intensity','age_bands','topic_tags','setup','equipment','technical_principles','tactical_principles','common_errors','success_criteria','key_points','regressions','progressions','variations','safety','phase','work_rest','pitch_dimensions','pitch_area','image_url','video_url') THEN
            IF jsonb_typeof(field.value)<>'string' OR length(field.value#>>'{}')>2000 OR replace(field.value#>>'{}',chr(10),'') ~ '[[:cntrl:]]' THEN RETURN false; END IF;
            IF field.key='development_level' AND field.value#>>'{}' NOT IN ('','foundation','youth','intermediate','advanced','performance') THEN RETURN false; END IF;
            IF field.key='intensity' AND field.value#>>'{}' NOT IN ('','low','medium','high') THEN RETURN false; END IF;
            IF field.key IN ('image_url','video_url') AND field.value#>>'{}'<>'' AND
              (field.value#>>'{}' !~ '^https://[a-zA-Z0-9.-]+(/|[?]|$)' OR field.value#>>'{}' ~ '[[:space:][:cntrl:]]') THEN RETURN false; END IF;
          ELSIF field.key IN ('min_players','max_players','recommended_players') THEN
            IF jsonb_typeof(field.value)<>'number' OR field.value::text !~ '^[0-9]{1,2}$' OR field.value::text::integer NOT BETWEEN 1 AND 99 THEN RETURN false; END IF;
          ELSIF field.key='steps' THEN
            IF jsonb_typeof(field.value)<>'array' THEN RETURN false; END IF;
            IF jsonb_array_length(field.value)>20 THEN RETURN false; END IF;
            FOR step IN SELECT value FROM jsonb_array_elements(field.value) LOOP
              IF jsonb_typeof(step)<>'object' THEN RETURN false; END IF;
              IF NOT (step ?& ARRAY['title','difficulty','instructions']) THEN RETURN false; END IF;
              FOR item IN SELECT * FROM jsonb_each(step) LOOP
                IF item.key NOT IN ('title','difficulty','instructions','image_url','video_url') OR jsonb_typeof(item.value)<>'string'
                  OR length(item.value#>>'{}')>2000 OR replace(item.value#>>'{}',chr(10),'') ~ '[[:cntrl:]]' THEN RETURN false; END IF;
                IF item.key IN ('title','instructions') AND length(btrim(item.value#>>'{}'))=0 THEN RETURN false; END IF;
                IF item.key='title' AND length(item.value#>>'{}')>180 THEN RETURN false; END IF;
                IF item.key='difficulty' AND item.value#>>'{}' NOT IN ('beginner','intermediate','advanced') THEN RETURN false; END IF;
                IF item.key IN ('image_url','video_url') AND item.value#>>'{}'<>'' AND
                  (item.value#>>'{}' !~ '^https://[a-zA-Z0-9.-]+(/|[?]|$)' OR item.value#>>'{}' ~ '[[:space:][:cntrl:]]') THEN RETURN false; END IF;
              END LOOP;
            END LOOP;
          ELSE RETURN false;
          END IF;
        END LOOP;
        minimum:=(_content->>'min_players')::integer;maximum:=(_content->>'max_players')::integer;recommended:=(_content->>'recommended_players')::integer;
        IF minimum>maximum OR recommended<minimum OR recommended>maximum THEN RETURN false; END IF;
        RETURN true;
      END $validate$;
      REVOKE ALL ON FUNCTION club.valid_drill_coaching_content(jsonb) FROM PUBLIC;
      ALTER TABLE club.academy_coaching_drills ADD COLUMN coaching_content jsonb NOT NULL DEFAULT '{}'::jsonb
        CHECK(club.valid_drill_coaching_content(coaching_content));
      CREATE OR REPLACE FUNCTION club.central_academy_drill_view(d club.academy_coaching_drills)
            RETURNS jsonb LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $view$
              SELECT jsonb_build_object('id',d.id,'organization_id',d.organization_id,'title',d.title,
                'category',d.category,'age_band',d.age_band,'duration_minutes',d.duration_minutes,
                'objective',d.objective,'instructions',d.instructions,'status',d.status,'version',d.version)
                ||CASE WHEN d.difficulty IS NULL THEN '{}'::jsonb ELSE jsonb_build_object('difficulty',d.difficulty) END
                ||CASE WHEN d.variant_of IS NULL THEN '{}'::jsonb ELSE jsonb_build_object('variant_of',d.variant_of,'variant_base_version',d.variant_base_version) END
              ||CASE WHEN d.coaching_content='{}'::jsonb THEN '{}'::jsonb ELSE jsonb_build_object('coaching_content',d.coaching_content) END
            $view$;
      CREATE FUNCTION club.write_central_academy_drill_content(_digest text,_id uuid,_expected integer,_action text,
              _title text,_category text,_age text,_duration integer,_objective text,_instructions text,_content jsonb)
            RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $write$
            DECLARE v_actor uuid;v_session uuid;v_row club.academy_coaching_drills%ROWTYPE;v_snapshot jsonb;
            BEGIN
              SELECT actor_id,session_id INTO v_actor,v_session FROM club.require_central_academy_drills(_digest,true);
              IF _id IS NULL OR _expected IS NULL OR _expected NOT BETWEEN 0 AND 9999
                OR _action IS NULL OR _action NOT IN ('create','edit','approve','archive','restore')
                OR (_action='create') IS DISTINCT FROM (_expected=0) THEN
                RAISE EXCEPTION 'drill_command_invalid' USING ERRCODE='22023';
              END IF;
              IF _action NOT IN ('create','edit') OR _content IS NULL OR NOT club.valid_drill_coaching_content(_content) THEN
                RAISE EXCEPTION 'drill_structured_content_invalid' USING ERRCODE='22023'; END IF;
              IF _action IN ('create','edit') THEN
                IF _title IS NULL OR length(_title) NOT BETWEEN 1 AND 180 OR _title<>btrim(_title) OR _title ~ '[[:cntrl:]]'
                  OR _category IS NULL OR _category NOT IN ('technical','tactical','physical','goalkeeping','warmup','game','recovery','other')
                  OR _age IS NULL OR _age NOT IN ('all','u6-u8','u9-u11','u12-u14','u15-u18','adult')
                  OR _duration IS NULL OR _duration NOT BETWEEN 1 AND 120
                  OR _objective IS NULL OR length(_objective) NOT BETWEEN 1 AND 1000 OR _objective<>btrim(_objective) OR _objective ~ '[[:cntrl:]]'
                  OR _instructions IS NULL OR length(_instructions) NOT BETWEEN 1 AND 4000 OR _instructions<>btrim(_instructions,' '||chr(10)) OR replace(_instructions,chr(10),'') ~ '[[:cntrl:]]'
                THEN RAISE EXCEPTION 'drill_content_invalid' USING ERRCODE='22023'; END IF;
              ELSE
                IF _title IS NOT NULL OR _category IS NOT NULL OR _age IS NOT NULL OR _duration IS NOT NULL
                  OR _objective IS NOT NULL OR _instructions IS NOT NULL
                THEN RAISE EXCEPTION 'drill_lifecycle_content_invalid' USING ERRCODE='22023'; END IF;
              END IF;
              IF EXISTS(SELECT 1 FROM club.academy_coach_drill_proposals WHERE drill_id=_id AND proposal_kind='revision'
                AND (_action='approve' OR applied_version IS NOT NULL))
                THEN RAISE EXCEPTION 'use_exact_revision_review' USING ERRCODE='23505'; END IF;
              IF _action='create' THEN
                INSERT INTO club.academy_coaching_drills(id,organization_id,title,category,age_band,duration_minutes,objective,instructions,status,version,coaching_content)
                VALUES(_id,'lefteria_fc_academy',_title,_category,_age,_duration,_objective,_instructions,'draft',1,_content)
                RETURNING * INTO v_row;
              ELSE
                SELECT * INTO v_row FROM club.academy_coaching_drills
                  WHERE id=_id AND organization_id='lefteria_fc_academy' FOR UPDATE;
                IF NOT FOUND OR v_row.version<>_expected OR
                  (_action IN ('edit','archive') AND v_row.status NOT IN ('draft','approved')) OR
                  (_action='approve' AND v_row.status<>'draft') OR
                  (_action='restore' AND v_row.status<>'archived')
                THEN RAISE EXCEPTION 'drill_version_conflict' USING ERRCODE='23505'; END IF;
                UPDATE club.academy_coaching_drills SET
                  title=CASE WHEN _action='edit' THEN _title ELSE title END,
                  category=CASE WHEN _action='edit' THEN _category ELSE category END,
                  age_band=CASE WHEN _action='edit' THEN _age ELSE age_band END,
                  duration_minutes=CASE WHEN _action='edit' THEN _duration ELSE duration_minutes END,
                  objective=CASE WHEN _action='edit' THEN _objective ELSE objective END,
                  instructions=CASE WHEN _action='edit' THEN _instructions ELSE instructions END,
                  coaching_content=_content,
                  status=CASE _action WHEN 'approve' THEN 'approved' WHEN 'archive' THEN 'archived' ELSE 'draft' END,
                  version=version+1 WHERE id=_id AND version=_expected RETURNING * INTO v_row;
              END IF;
              v_snapshot:=club.central_academy_drill_view(v_row);
              INSERT INTO club.academy_coaching_drill_versions(drill_id,version,action,actor_id,snapshot)
                VALUES(_id,v_row.version,_action,v_actor,v_snapshot);
              INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,organization_id,reason_code)
                VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,v_session,'admin.drill.'||_action,'succeeded','lefteria_fc_academy','central_coaching_library');
              RETURN v_snapshot;
            END $write$;
      REVOKE ALL ON FUNCTION club.write_central_academy_drill_content(text,uuid,integer,text,text,text,text,integer,text,text,jsonb) FROM PUBLIC;
      CREATE OR REPLACE FUNCTION club.apply_coach_drill_revision(_digest text,_id uuid,_expected integer,_base_version integer)
            RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $apply$
            DECLARE v_actor uuid;v_session uuid;v_source club.academy_coaching_drills%ROWTYPE;
              v_candidate club.academy_coaching_drills%ROWTYPE;v_proposal club.academy_coach_drill_proposals%ROWTYPE;
            BEGIN
              SELECT actor_id,session_id INTO v_actor,v_session FROM club.require_central_academy_drills(_digest,true);
              IF _id IS NULL OR _expected IS NULL OR _expected NOT BETWEEN 1 AND 9999 OR _base_version IS NULL OR _base_version NOT BETWEEN 1 AND 9999
                THEN RAISE EXCEPTION 'drill_revision_review_invalid' USING ERRCODE='22023'; END IF;
              SELECT * INTO v_proposal FROM club.academy_coach_drill_proposals WHERE drill_id=_id AND proposal_kind='revision' FOR UPDATE;
              IF NOT FOUND OR v_proposal.applied_version IS NOT NULL OR v_proposal.base_version<>_base_version
                THEN RAISE EXCEPTION 'drill_revision_conflict' USING ERRCODE='23505'; END IF;
              SELECT * INTO v_candidate FROM club.academy_coaching_drills WHERE id=_id AND status='draft' AND version=_expected FOR UPDATE;
              IF NOT FOUND THEN RAISE EXCEPTION 'drill_revision_conflict' USING ERRCODE='23505'; END IF;
              SELECT * INTO v_source FROM club.academy_coaching_drills WHERE id=v_proposal.base_drill_id AND status='approved' AND version=_base_version FOR UPDATE;
              IF NOT FOUND THEN RAISE EXCEPTION 'drill_revision_base_changed' USING ERRCODE='23505'; END IF;
              UPDATE club.academy_coaching_drills SET title=v_candidate.title,category=v_candidate.category,age_band=v_candidate.age_band,
                duration_minutes=v_candidate.duration_minutes,objective=v_candidate.objective,instructions=v_candidate.instructions,
                difficulty=v_candidate.difficulty,coaching_content=CASE WHEN v_candidate.coaching_content='{}'::jsonb THEN coaching_content ELSE v_candidate.coaching_content END,version=version+1 WHERE id=v_source.id RETURNING * INTO v_source;
              INSERT INTO club.academy_coaching_drill_versions(drill_id,version,action,actor_id,snapshot)
                VALUES(v_source.id,v_source.version,'approve',v_actor,club.central_academy_drill_view(v_source));
              UPDATE club.academy_coaching_drills SET status='archived',version=version+1 WHERE id=_id RETURNING * INTO v_candidate;
              UPDATE club.academy_coach_drill_proposals SET applied_version=v_source.version WHERE drill_id=_id RETURNING * INTO v_proposal;
              INSERT INTO club.academy_coaching_drill_versions(drill_id,version,action,actor_id,snapshot)
                VALUES(_id,v_candidate.version,'archive',v_actor,club.coach_drill_proposal_view(v_candidate,v_proposal));
              INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,organization_id,reason_code)
                VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,v_session,'admin.drill.revision.applied','succeeded','lefteria_fc_academy','coach_proposal_exact_base_version');
              RETURN club.coach_drill_proposal_view(v_candidate,v_proposal);
            END $apply$;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $guard$ BEGIN
        IF EXISTS(SELECT 1 FROM club.academy_coaching_drills WHERE coaching_content<>'{}'::jsonb)
          OR EXISTS(SELECT 1 FROM club.academy_coaching_drill_versions WHERE snapshot ? 'coaching_content')
        THEN RAISE EXCEPTION 'Preserve structured drill content using forward recovery.'; END IF;
      END $guard$;
      CREATE OR REPLACE FUNCTION club.central_academy_drill_view(d club.academy_coaching_drills)
            RETURNS jsonb LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $view$
              SELECT jsonb_build_object('id',d.id,'organization_id',d.organization_id,'title',d.title,
                'category',d.category,'age_band',d.age_band,'duration_minutes',d.duration_minutes,
                'objective',d.objective,'instructions',d.instructions,'status',d.status,'version',d.version)
                ||CASE WHEN d.difficulty IS NULL THEN '{}'::jsonb ELSE jsonb_build_object('difficulty',d.difficulty) END
                ||CASE WHEN d.variant_of IS NULL THEN '{}'::jsonb ELSE jsonb_build_object('variant_of',d.variant_of,'variant_base_version',d.variant_base_version) END
            $view$;
      CREATE OR REPLACE FUNCTION club.apply_coach_drill_revision(_digest text,_id uuid,_expected integer,_base_version integer)
            RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $apply$
            DECLARE v_actor uuid;v_session uuid;v_source club.academy_coaching_drills%ROWTYPE;
              v_candidate club.academy_coaching_drills%ROWTYPE;v_proposal club.academy_coach_drill_proposals%ROWTYPE;
            BEGIN
              SELECT actor_id,session_id INTO v_actor,v_session FROM club.require_central_academy_drills(_digest,true);
              IF _id IS NULL OR _expected IS NULL OR _expected NOT BETWEEN 1 AND 9999 OR _base_version IS NULL OR _base_version NOT BETWEEN 1 AND 9999
                THEN RAISE EXCEPTION 'drill_revision_review_invalid' USING ERRCODE='22023'; END IF;
              SELECT * INTO v_proposal FROM club.academy_coach_drill_proposals WHERE drill_id=_id AND proposal_kind='revision' FOR UPDATE;
              IF NOT FOUND OR v_proposal.applied_version IS NOT NULL OR v_proposal.base_version<>_base_version
                THEN RAISE EXCEPTION 'drill_revision_conflict' USING ERRCODE='23505'; END IF;
              SELECT * INTO v_candidate FROM club.academy_coaching_drills WHERE id=_id AND status='draft' AND version=_expected FOR UPDATE;
              IF NOT FOUND THEN RAISE EXCEPTION 'drill_revision_conflict' USING ERRCODE='23505'; END IF;
              SELECT * INTO v_source FROM club.academy_coaching_drills WHERE id=v_proposal.base_drill_id AND status='approved' AND version=_base_version FOR UPDATE;
              IF NOT FOUND THEN RAISE EXCEPTION 'drill_revision_base_changed' USING ERRCODE='23505'; END IF;
              UPDATE club.academy_coaching_drills SET title=v_candidate.title,category=v_candidate.category,age_band=v_candidate.age_band,
                duration_minutes=v_candidate.duration_minutes,objective=v_candidate.objective,instructions=v_candidate.instructions,
                difficulty=v_candidate.difficulty,version=version+1 WHERE id=v_source.id RETURNING * INTO v_source;
              INSERT INTO club.academy_coaching_drill_versions(drill_id,version,action,actor_id,snapshot)
                VALUES(v_source.id,v_source.version,'approve',v_actor,club.central_academy_drill_view(v_source));
              UPDATE club.academy_coaching_drills SET status='archived',version=version+1 WHERE id=_id RETURNING * INTO v_candidate;
              UPDATE club.academy_coach_drill_proposals SET applied_version=v_source.version WHERE drill_id=_id RETURNING * INTO v_proposal;
              INSERT INTO club.academy_coaching_drill_versions(drill_id,version,action,actor_id,snapshot)
                VALUES(_id,v_candidate.version,'archive',v_actor,club.coach_drill_proposal_view(v_candidate,v_proposal));
              INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,organization_id,reason_code)
                VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,v_session,'admin.drill.revision.applied','succeeded','lefteria_fc_academy','coach_proposal_exact_base_version');
              RETURN club.coach_drill_proposal_view(v_candidate,v_proposal);
            END $apply$;
      DROP FUNCTION club.write_central_academy_drill_content(text,uuid,integer,text,text,text,text,integer,text,text,jsonb);
      ALTER TABLE club.academy_coaching_drills DROP COLUMN coaching_content;
      DROP FUNCTION club.valid_drill_coaching_content(jsonb);
      """);
}
