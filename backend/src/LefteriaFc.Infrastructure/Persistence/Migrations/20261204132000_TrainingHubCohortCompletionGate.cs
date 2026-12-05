using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261204132000_TrainingHubCohortCompletionGate")]
public sealed class TrainingHubCohortCompletionGate : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
            CREATE OR REPLACE FUNCTION hub.complete_ai_education_brief(
              _id uuid,_lease uuid,_content_id uuid,_revision_id uuid,
              _title text,_body text,_model text,_prompt_version text
            ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
            SET search_path=pg_catalog,pg_temp
            AS $complete_brief$
            DECLARE v_job hub.ai_education_briefs%ROWTYPE;v_cohort_enabled boolean;
            BEGIN
              IF _id IS NULL OR _lease IS NULL OR _content_id IS NULL OR _revision_id IS NULL
                OR _title IS NULL OR length(_title) NOT BETWEEN 8 AND 180
                OR _title<>btrim(_title) OR _title ~ '[[:cntrl:]]'
                OR _body IS NULL OR length(_body) NOT BETWEEN 80 AND 6000
                OR _body<>btrim(_body) OR _body ~ '[[:cntrl:]]'
                OR _model IS NULL OR length(_model) NOT BETWEEN 1 AND 80
                OR _model !~ '^[A-Za-z0-9_.-]+$'
                OR _prompt_version IS DISTINCT FROM 'education-v1'
              THEN RAISE EXCEPTION 'invalid_ai_draft' USING ERRCODE='22023';
              END IF;

              -- Acquire release locks before the brief lock, matching the
              -- cohort queue and claim paths. Recheck attribution after the
              -- brief lock: a generic job may have been reused by a cohort.
              v_cohort_enabled:=hub.training_cohort_release_current();
              SELECT * INTO v_job FROM hub.ai_education_briefs
                WHERE id=_id FOR UPDATE;
              IF NOT FOUND OR v_job.status<>'processing'
                OR v_job.lease_id IS DISTINCT FROM _lease
                OR v_job.leased_until<=clock_timestamp() THEN
                RAISE EXCEPTION 'ai_lease_expired' USING ERRCODE='40001';
              END IF;

              IF NOT v_cohort_enabled AND EXISTS(
                SELECT 1 FROM hub.training_cohort_demand_briefs WHERE brief_id=_id)
              THEN RAISE EXCEPTION 'training_cohort_completion_disabled' USING ERRCODE='55000'; END IF;

              INSERT INTO hub.content
                (id,organization_id,kind,status,title,audience_parent,
                 audience_player,age_min,age_max,provenance,version)
              VALUES (_content_id,v_job.organization_id,'article','ai_draft',
                _title,v_job.audience='parent',v_job.audience='player',
                v_job.age_min,v_job.age_max,'ai',1);
              INSERT INTO hub.revisions
                (id,content_id,revision,body_text,text_review,
                 visual_review,source_provenance)
              VALUES (_revision_id,_content_id,1,_body,'pending','pending',
                'provider=openai;model='||_model||';prompt='||_prompt_version
                  ||';brief='||_id::text);
              INSERT INTO hub.review_events
                (id,content_id,revision_id,admin_account_id,action,metadata)
              VALUES (gen_random_uuid(),_content_id,_revision_id,NULL,'generated',
                jsonb_build_object('source','ai_worker','brief_id',_id,
                  'model',_model,'prompt_version',_prompt_version));
              UPDATE hub.ai_education_briefs SET
                status='completed',lease_id=NULL,leased_until=NULL,
                completed_at=clock_timestamp(),content_id=_content_id,
                last_error=NULL WHERE id=_id;
              INSERT INTO hub.ai_education_job_events(id,brief_id,organization_id,event)
              VALUES(gen_random_uuid(),_id,v_job.organization_id,'completed');

              RETURN jsonb_build_object('id',_id,'content_id',_content_id,
                'organization_id',v_job.organization_id,'status','completed',
                'draft_status','ai_draft','text_review','pending',
                'visual_review','pending');
            END $complete_brief$;
            """);

    protected override void Down(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql("""
            CREATE OR REPLACE FUNCTION hub.complete_ai_education_brief(
              _id uuid,_lease uuid,_content_id uuid,_revision_id uuid,
              _title text,_body text,_model text,_prompt_version text
            ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
            SET search_path=pg_catalog,pg_temp
            AS $complete_brief$
            DECLARE v_job hub.ai_education_briefs%ROWTYPE;
            BEGIN
              IF _id IS NULL OR _lease IS NULL OR _content_id IS NULL OR _revision_id IS NULL
                OR _title IS NULL OR length(_title) NOT BETWEEN 8 AND 180
                OR _title<>btrim(_title) OR _title ~ '[[:cntrl:]]'
                OR _body IS NULL OR length(_body) NOT BETWEEN 80 AND 6000
                OR _body<>btrim(_body) OR _body ~ '[[:cntrl:]]'
                OR _model IS NULL OR length(_model) NOT BETWEEN 1 AND 80
                OR _model !~ '^[A-Za-z0-9_.-]+$'
                OR _prompt_version IS DISTINCT FROM 'education-v1'
              THEN RAISE EXCEPTION 'invalid_ai_draft' USING ERRCODE='22023';
              END IF;

              SELECT * INTO v_job FROM hub.ai_education_briefs
                WHERE id=_id FOR UPDATE;
              IF NOT FOUND OR v_job.status<>'processing'
                OR v_job.lease_id IS DISTINCT FROM _lease
                OR v_job.leased_until<=clock_timestamp() THEN
                RAISE EXCEPTION 'ai_lease_expired' USING ERRCODE='40001';
              END IF;

              INSERT INTO hub.content
                (id,organization_id,kind,status,title,audience_parent,
                 audience_player,age_min,age_max,provenance,version)
              VALUES (_content_id,v_job.organization_id,'article','ai_draft',
                _title,v_job.audience='parent',v_job.audience='player',
                v_job.age_min,v_job.age_max,'ai',1);
              INSERT INTO hub.revisions
                (id,content_id,revision,body_text,text_review,
                 visual_review,source_provenance)
              VALUES (_revision_id,_content_id,1,_body,'pending','pending',
                'provider=openai;model='||_model||';prompt='||_prompt_version
                  ||';brief='||_id::text);
              INSERT INTO hub.review_events
                (id,content_id,revision_id,admin_account_id,action,metadata)
              VALUES (gen_random_uuid(),_content_id,_revision_id,NULL,'generated',
                jsonb_build_object('source','ai_worker','brief_id',_id,
                  'model',_model,'prompt_version',_prompt_version));
              UPDATE hub.ai_education_briefs SET
                status='completed',lease_id=NULL,leased_until=NULL,
                completed_at=clock_timestamp(),content_id=_content_id,
                last_error=NULL WHERE id=_id;
              INSERT INTO hub.ai_education_job_events(id,brief_id,organization_id,event)
              VALUES(gen_random_uuid(),_id,v_job.organization_id,'completed');

              RETURN jsonb_build_object('id',_id,'content_id',_content_id,
                'organization_id',v_job.organization_id,'status','completed',
                'draft_status','ai_draft','text_review','pending',
                'visual_review','pending');
            END $complete_brief$;
            """);
}
