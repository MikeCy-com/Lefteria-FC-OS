using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261209000000_TrainingHubAcademyAdultEditorialReview")]
public sealed class TrainingHubAcademyAdultEditorialReview : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- These dedicated ledgers represent one fixed Academy/el private desk.
      -- Neither a draft nor its approval is a publication or learner entitlement.
      CREATE TABLE hub.training_academy_adult_lesson_revisions (
        revision integer PRIMARY KEY CHECK(revision>0),
        digest text NOT NULL CHECK(digest ~ '^[0-9a-f]{64}$'),
        title text NOT NULL CHECK(char_length(title) BETWEEN 1 AND 160),
        body text NOT NULL CHECK(char_length(body) BETWEEN 1 AND 10000),
        accessible_text text NOT NULL CHECK(char_length(accessible_text) BETWEEN 1 AND 4000),
        created_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        created_session_id uuid NOT NULL,
        created_at timestamptz NOT NULL CHECK(isfinite(created_at)),
        UNIQUE(revision,digest)
      );
      CREATE TABLE hub.training_academy_adult_lesson_approvals (
        revision integer PRIMARY KEY,
        digest text NOT NULL,
        approval_reference uuid NOT NULL UNIQUE CHECK(approval_reference<>'00000000-0000-0000-0000-000000000000'),
        attested boolean NOT NULL CHECK(attested),
        reviewed_by uuid NOT NULL REFERENCES identity.admin_accounts(id) ON DELETE RESTRICT,
        reviewed_session_id uuid NOT NULL,
        reviewed_at timestamptz NOT NULL CHECK(isfinite(reviewed_at)),
        FOREIGN KEY(revision,digest) REFERENCES hub.training_academy_adult_lesson_revisions(revision,digest) ON DELETE RESTRICT
      );
      ALTER TABLE hub.training_academy_adult_lesson_revisions ENABLE ROW LEVEL SECURITY;
      ALTER TABLE hub.training_academy_adult_lesson_approvals ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON hub.training_academy_adult_lesson_revisions,hub.training_academy_adult_lesson_approvals FROM PUBLIC;
      CREATE TRIGGER training_academy_adult_lesson_revision_immutable BEFORE UPDATE OR DELETE
        ON hub.training_academy_adult_lesson_revisions FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_academy_adult_lesson_revision_no_truncate BEFORE TRUNCATE
        ON hub.training_academy_adult_lesson_revisions FOR EACH STATEMENT EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_academy_adult_lesson_approval_immutable BEFORE UPDATE OR DELETE
        ON hub.training_academy_adult_lesson_approvals FOR EACH ROW EXECUTE FUNCTION academy_intake.reject_evidence_mutation();
      CREATE TRIGGER training_academy_adult_lesson_approval_no_truncate BEFORE TRUNCATE
        ON hub.training_academy_adult_lesson_approvals FOR EACH STATEMENT EXECUTE FUNCTION academy_intake.reject_evidence_mutation();

      CREATE FUNCTION hub.admin_manage_training_academy_adult_editorial(
        _digest text,_operation text,_expected_revision int,_expected_approved bool,_expected_digest text,
        _title text,_body text,_accessible_text text,_approval_reference uuid,_attested bool
      ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $desk$
      DECLARE
        v_owner CONSTANT text:='lefteria_fc_academy';
        -- Match .NET char.IsWhiteSpace for empty-field validation without changing the stored text.
        v_whitespace CONSTANT text:=U&'\0009\000A\000B\000C\000D\0020\0085\00A0\1680\2000\2001\2002\2003\2004\2005\2006\2007\2008\2009\200A\2028\2029\202F\205F\3000';
        v_actor uuid;v_role text;v_session uuid;v_now timestamptz;
        v_head hub.training_academy_adult_lesson_revisions%ROWTYPE;
        v_approved boolean;
        v_title text;v_body text;v_accessible text;v_field text;
        v_title_bytes bytea;v_body_bytes bytea;v_accessible_bytes bytea;v_digest text;
      BEGIN
        SELECT actor_id,account_role INTO STRICT v_actor,v_role FROM club.authorize_admin_football(_digest,v_owner);
        IF v_role IS DISTINCT FROM 'super_admin'
          THEN RAISE EXCEPTION 'academy_adult_editorial_denied' USING ERRCODE='42501'; END IF;
        IF _operation IS NULL OR _operation NOT IN ('inspect','save_draft','approve')
          OR (_operation='inspect' AND (_expected_revision IS NOT NULL OR _expected_approved IS NOT NULL
              OR _expected_digest IS NOT NULL OR _title IS NOT NULL OR _body IS NOT NULL
              OR _accessible_text IS NOT NULL OR _approval_reference IS NOT NULL OR _attested IS NOT NULL))
          OR (_operation='save_draft' AND (_expected_revision IS NULL OR _expected_revision NOT BETWEEN 0 AND 2147483646
              OR _expected_approved IS NULL OR _expected_digest IS NOT NULL OR _title IS NULL OR _body IS NULL
              OR _accessible_text IS NULL OR _approval_reference IS NOT NULL OR _attested IS NOT NULL
              OR octet_length(_title)>1280 OR octet_length(_body)>50000 OR octet_length(_accessible_text)>20000))
          OR (_operation='approve' AND (_expected_revision IS NULL OR _expected_revision<1
              OR _expected_approved IS NOT NULL OR _expected_digest IS NULL OR _expected_digest !~ '^[0-9a-f]{64}$'
              OR _title IS NOT NULL OR _body IS NOT NULL OR _accessible_text IS NOT NULL OR _approval_reference IS NULL
              OR _approval_reference='00000000-0000-0000-0000-000000000000' OR _attested IS DISTINCT FROM true))
          THEN RAISE EXCEPTION 'academy_adult_editorial_invalid' USING ERRCODE='22023'; END IF;

        IF _operation='save_draft' THEN
          v_title:=btrim(normalize(_title,NFC));
          v_body:=btrim(normalize(replace(_body,E'\r\n',E'\n'),NFC),E' \n');
          v_accessible:=btrim(normalize(replace(_accessible_text,E'\r\n',E'\n'),NFC),E' \n');
          IF char_length(v_title) NOT BETWEEN 1 AND 160 OR char_length(v_body) NOT BETWEEN 1 AND 10000
            OR char_length(v_accessible) NOT BETWEEN 1 AND 4000 OR v_title ~ '[[:cntrl:]]'
            THEN RAISE EXCEPTION 'academy_adult_editorial_invalid' USING ERRCODE='22023'; END IF;
          FOREACH v_field IN ARRAY ARRAY[v_title,v_body,v_accessible] LOOP
            IF btrim(v_field,v_whitespace) = ''
              OR replace(v_field,E'\n','') ~ '[[:cntrl:]]'
              OR (v_field COLLATE "C") ~* '[<>]|[a-z][a-z0-9+.-]*://|www\.|(javascript|data|vbscript|file|blob|mailto|tel|sms):'
              OR strpos(v_field,'](')>0 OR strpos(v_field,'][')>0
              THEN RAISE EXCEPTION 'academy_adult_editorial_invalid' USING ERRCODE='22023'; END IF;
          END LOOP;
          -- Domain tag and fixed-width big-endian byte lengths retain exact
          -- field boundaries even when the fields contain the same delimiters.
          v_title_bytes:=convert_to(v_title,'UTF8');
          v_body_bytes:=convert_to(v_body,'UTF8');
          v_accessible_bytes:=convert_to(v_accessible,'UTF8');
          v_digest:=encode(sha256(convert_to('academy-adult-editorial:lefteria_fc_academy:el:v1','UTF8')
            || int4send(octet_length(v_title_bytes)) || v_title_bytes
            || int4send(octet_length(v_body_bytes)) || v_body_bytes
            || int4send(octet_length(v_accessible_bytes)) || v_accessible_bytes),'hex');
        END IF;

        -- The fixed slot includes its empty head. A transaction that cannot
        -- refresh after waiting would not be a valid editorial snapshot.
        IF current_setting('transaction_isolation')<>'read committed'
          THEN RAISE EXCEPTION 'academy_adult_editorial_stale' USING ERRCODE='40001'; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('training-academy-adult-editorial:lefteria_fc_academy:el',0));
        SELECT actor_id,account_role INTO STRICT v_actor,v_role FROM club.authorize_admin_football(_digest,v_owner);
        IF v_role IS DISTINCT FROM 'super_admin'
          THEN RAISE EXCEPTION 'academy_adult_editorial_denied' USING ERRCODE='42501'; END IF;
        v_now:=clock_timestamp();
        SELECT s.id INTO STRICT v_session FROM identity.admin_sessions s
          WHERE s.token_digest=_digest AND s.admin_account_id=v_actor AND s.revoked_at IS NULL AND s.expires_at>v_now;

        SELECT * INTO v_head FROM hub.training_academy_adult_lesson_revisions ORDER BY revision DESC LIMIT 1;
        v_approved:=EXISTS(SELECT 1 FROM hub.training_academy_adult_lesson_approvals a
          WHERE a.revision=v_head.revision AND a.digest=v_head.digest);

        IF _operation='save_draft' THEN
          IF _expected_revision<>coalesce(v_head.revision,0) OR _expected_approved IS DISTINCT FROM v_approved
            THEN RAISE EXCEPTION 'academy_adult_editorial_stale' USING ERRCODE='40001'; END IF;
          INSERT INTO hub.training_academy_adult_lesson_revisions(revision,digest,title,body,accessible_text,
            created_by,created_session_id,created_at)
          VALUES(_expected_revision+1,v_digest,v_title,v_body,v_accessible,v_actor,v_session,v_now)
          RETURNING * INTO v_head;
          v_approved:=false;
        ELSIF _operation='approve' THEN
          IF _expected_revision IS DISTINCT FROM v_head.revision OR _expected_digest IS DISTINCT FROM v_head.digest OR v_approved
            THEN RAISE EXCEPTION 'academy_adult_editorial_stale' USING ERRCODE='40001'; END IF;
          -- An attestation is the authenticated operator's decision about
          -- these exact bytes, not a proof of coaching or learner suitability.
          INSERT INTO hub.training_academy_adult_lesson_approvals(revision,digest,approval_reference,attested,
            reviewed_by,reviewed_session_id,reviewed_at)
          VALUES(v_head.revision,v_head.digest,_approval_reference,true,v_actor,v_session,v_now);
          v_approved:=true;
        END IF;
        RETURN jsonb_build_object('status',CASE WHEN v_head.revision IS NULL THEN 'empty'
            WHEN v_approved THEN 'approved' ELSE 'draft' END,'revision',coalesce(v_head.revision,0),
          'digest',v_head.digest,'title',v_head.title,'body',v_head.body,'accessible_text',v_head.accessible_text);
      EXCEPTION WHEN no_data_found OR too_many_rows THEN
        RAISE EXCEPTION 'academy_adult_editorial_denied' USING ERRCODE='42501';
      END $desk$;
      REVOKE ALL ON FUNCTION hub.admin_manage_training_academy_adult_editorial(
        text,text,integer,boolean,text,text,text,text,uuid,boolean) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $protect$ BEGIN
        LOCK TABLE hub.training_academy_adult_lesson_revisions, hub.training_academy_adult_lesson_approvals IN ACCESS EXCLUSIVE MODE;
        IF EXISTS(SELECT 1 FROM hub.training_academy_adult_lesson_revisions)
          OR EXISTS(SELECT 1 FROM hub.training_academy_adult_lesson_approvals)
          THEN RAISE EXCEPTION 'academy_adult_editorial_history_requires_forward_recovery'; END IF;
      END $protect$;
      DROP FUNCTION hub.admin_manage_training_academy_adult_editorial(text,text,integer,boolean,text,text,text,text,uuid,boolean);
      DROP TABLE hub.training_academy_adult_lesson_approvals;
      DROP TABLE hub.training_academy_adult_lesson_revisions;
      """);
}
