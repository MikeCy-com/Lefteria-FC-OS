using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>
/// Organization-scoped polls. One current vote per verified mobile identity.
/// Phone numbers are not stored. Replacing options clears that poll's votes.
/// </summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261129010000_EngagementPolls")]
public sealed class EngagementPolls : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      CREATE SCHEMA engagement;
      REVOKE ALL ON SCHEMA engagement FROM PUBLIC;

      CREATE FUNCTION engagement.poll_text_ok(_value text,_min integer,_max integer)
      RETURNS boolean LANGUAGE sql IMMUTABLE
      SET search_path=pg_catalog,pg_temp AS $poll_text$
        SELECT _value IS NOT NULL AND length(_value) BETWEEN _min AND _max
          AND _value=btrim(_value) AND _value !~ '[[:cntrl:]]'
      $poll_text$;

      CREATE FUNCTION engagement.poll_url_ok(_url text)
      RETURNS boolean LANGUAGE sql IMMUTABLE
      SET search_path=pg_catalog,pg_temp AS $poll_url$
        SELECT _url IS NULL OR (
          length(_url) BETWEEN 1 AND 2048
          AND _url !~ '[[:space:][:cntrl:]\\"]'
          AND ((_url ~ '^https://[^/]' ) OR (_url ~ '^/[^/]' AND _url !~ '^//'))
        )
      $poll_url$;

      CREATE FUNCTION engagement.poll_roles_ok(_roles text[])
      RETURNS boolean LANGUAGE plpgsql IMMUTABLE
      SET search_path=pg_catalog,pg_temp AS $poll_roles$
      DECLARE v_count integer;
      BEGIN
        IF _roles IS NULL OR cardinality(_roles)>5
          OR NOT _roles <@ ARRAY['fan','player','parent','coach','management']::text[]
        THEN RETURN false; END IF;
        SELECT count(DISTINCT role) INTO v_count FROM unnest(_roles) AS role;
        RETURN v_count=cardinality(_roles);
      END $poll_roles$;

      CREATE FUNCTION engagement.poll_choice_ids_ok(_ids uuid[])
      RETURNS boolean LANGUAGE plpgsql IMMUTABLE
      SET search_path=pg_catalog,pg_temp AS $poll_choices$
      DECLARE v_count integer;
      BEGIN
        IF _ids IS NULL OR cardinality(_ids) NOT BETWEEN 1 AND 8 THEN RETURN false; END IF;
        SELECT count(DISTINCT choice) INTO v_count FROM unnest(_ids) AS choice;
        RETURN v_count=cardinality(_ids);
      END $poll_choices$;

      CREATE FUNCTION engagement.poll_audience_ok(_owner text,_audience text)
      RETURNS boolean LANGUAGE sql IMMUTABLE
      SET search_path=pg_catalog,pg_temp AS $poll_audience$
        SELECT (_owner='lefteria_fc' AND _audience IN ('all','first_team'))
          OR (_owner='lefteria_fc_academy' AND _audience IN ('all','academy'))
      $poll_audience$;

      CREATE TABLE engagement.polls (
        id uuid PRIMARY KEY,
        organization_id varchar(32) NOT NULL REFERENCES club.organizations(id),
        question varchar(280) NOT NULL,
        description varchar(1000),
        image_url varchar(2048),
        audience varchar(16) NOT NULL,
        allowed_roles text[] NOT NULL,
        expires_at timestamptz,
        is_active boolean NOT NULL,
        multi_choice boolean NOT NULL,
        created_by uuid NOT NULL REFERENCES identity.admin_accounts(id),
        created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        updated_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        CONSTRAINT ck_poll_owner_audience CHECK (
          engagement.poll_audience_ok(organization_id,audience)),
        CONSTRAINT ck_poll_question CHECK (engagement.poll_text_ok(question,1,280)),
        CONSTRAINT ck_poll_description CHECK (
          description IS NULL OR engagement.poll_text_ok(description,1,1000)),
        CONSTRAINT ck_poll_image CHECK (engagement.poll_url_ok(image_url)),
        CONSTRAINT ck_poll_roles CHECK (engagement.poll_roles_ok(allowed_roles)),
        CONSTRAINT ck_poll_expiry CHECK (
          expires_at IS NULL OR expires_at BETWEEN created_at-interval '10 years'
            AND created_at+interval '10 years')
      );
      CREATE INDEX ix_polls_owner_created ON engagement.polls(organization_id,created_at DESC);

      CREATE TABLE engagement.poll_options (
        id uuid PRIMARY KEY,
        poll_id uuid NOT NULL REFERENCES engagement.polls(id) ON DELETE CASCADE,
        label varchar(120) NOT NULL,
        image_url varchar(2048),
        sort_order smallint NOT NULL,
        UNIQUE(poll_id,sort_order),
        CONSTRAINT ck_poll_option_label CHECK (engagement.poll_text_ok(label,1,120)),
        CONSTRAINT ck_poll_option_image CHECK (engagement.poll_url_ok(image_url)),
        CONSTRAINT ck_poll_option_order CHECK (sort_order BETWEEN 0 AND 7)
      );

      CREATE TABLE engagement.poll_votes (
        poll_id uuid NOT NULL REFERENCES engagement.polls(id) ON DELETE CASCADE,
        voter_identity_id uuid NOT NULL REFERENCES identity.mobile_identities(id),
        option_ids uuid[] NOT NULL,
        voted_at timestamptz NOT NULL DEFAULT clock_timestamp(),
        PRIMARY KEY(poll_id,voter_identity_id),
        CONSTRAINT ck_poll_vote_choices CHECK (engagement.poll_choice_ids_ok(option_ids))
      );

      ALTER TABLE engagement.polls ENABLE ROW LEVEL SECURITY;
      ALTER TABLE engagement.poll_options ENABLE ROW LEVEL SECURITY;
      ALTER TABLE engagement.poll_votes ENABLE ROW LEVEL SECURITY;
      REVOKE ALL ON engagement.polls,engagement.poll_options,engagement.poll_votes FROM PUBLIC;
      REVOKE ALL ON FUNCTION engagement.poll_text_ok(text,integer,integer),
        engagement.poll_url_ok(text),engagement.poll_roles_ok(text[]),
        engagement.poll_choice_ids_ok(uuid[]),
        engagement.poll_audience_ok(text,text) FROM PUBLIC;

      CREATE FUNCTION engagement.poll_document(_poll uuid,_voter uuid)
      RETURNS jsonb LANGUAGE sql STABLE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $poll_doc$
        SELECT jsonb_build_object(
          'id',p.id,'organization_id',p.organization_id,'question',p.question,
          'description',p.description,'image_url',p.image_url,'audience',p.audience,
          'allowed_roles',to_jsonb(p.allowed_roles),'expires_at',p.expires_at,
          'is_active',p.is_active,'multi_choice',p.multi_choice,'created_at',p.created_at,
          'total_votes',(SELECT count(*)::int FROM engagement.poll_votes v WHERE v.poll_id=p.id),
          'user_vote',CASE WHEN _voter IS NULL THEN 'null'::jsonb ELSE coalesce((
            SELECT to_jsonb(v.option_ids) FROM engagement.poll_votes v
            WHERE v.poll_id=p.id AND v.voter_identity_id=_voter),'null'::jsonb) END,
          'options',(
            SELECT coalesce(jsonb_agg(jsonb_build_object(
              'id',o.id,'label',o.label,'image_url',o.image_url,'votes',c.votes,
              'percent',CASE WHEN t.total=0 THEN 0
                ELSE round((c.votes::numeric*100)/t.total,1) END
            ) ORDER BY o.sort_order),'[]'::jsonb)
            FROM engagement.poll_options o
            CROSS JOIN LATERAL (
              SELECT count(*)::int AS total FROM engagement.poll_votes v WHERE v.poll_id=p.id
            ) t
            CROSS JOIN LATERAL (
              SELECT count(*)::int AS votes FROM engagement.poll_votes v
              WHERE v.poll_id=p.id AND o.id=ANY(v.option_ids)
            ) c
            WHERE o.poll_id=p.id)
        )
        FROM engagement.polls p WHERE p.id=_poll
      $poll_doc$;
      REVOKE ALL ON FUNCTION engagement.poll_document(uuid,uuid) FROM PUBLIC;

      CREATE FUNCTION engagement.lock_poll_voter(
        _identity uuid,_phone text,_role text,_expires timestamptz)
      RETURNS void LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $poll_voter$
      BEGIN
        IF _identity IS NULL OR _phone IS NULL OR _phone !~ '^[1-9][0-9]{7,14}$'
          OR _role NOT IN ('fan','player','parent','coach','management')
          OR _expires IS NULL OR _expires<=clock_timestamp()
        THEN RAISE EXCEPTION 'poll_voter_denied' USING ERRCODE='42501'; END IF;
        PERFORM 1 FROM identity.mobile_identities
          WHERE id=_identity AND normalized_phone=_phone AND role=_role AND is_active
          FOR UPDATE;
        IF NOT FOUND OR _expires<=clock_timestamp()
        THEN RAISE EXCEPTION 'poll_voter_denied' USING ERRCODE='42501'; END IF;
      END $poll_voter$;
      REVOKE ALL ON FUNCTION engagement.lock_poll_voter(uuid,text,text,timestamptz) FROM PUBLIC;

      CREATE FUNCTION engagement.assert_poll_admin(_digest text,_owner text)
      RETURNS uuid LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $poll_admin$
      DECLARE v_actor uuid;
      BEGIN
        IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
          OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy')
        THEN RAISE EXCEPTION 'poll_admin_denied' USING ERRCODE='42501'; END IF;
        PERFORM identity.lock_admin_club_authority(_digest,_owner);
        SELECT a.id INTO v_actor
        FROM identity.admin_sessions s
        JOIN identity.admin_accounts a ON a.id=s.admin_account_id
        JOIN identity.admin_organization_grants g
          ON g.admin_account_id=a.id AND g.organization_id=_owner
        WHERE s.token_digest=_digest AND s.revoked_at IS NULL
          AND s.expires_at>clock_timestamp() AND a.is_active
          AND NOT a.invite_pending AND NOT a.otp2fa_enabled
          AND a.password_hash IS NOT NULL
          AND a.role IN ('super_admin','manager');
        IF v_actor IS NULL THEN
          RAISE EXCEPTION 'poll_admin_denied' USING ERRCODE='42501';
        END IF;
        RETURN v_actor;
      END $poll_admin$;
      REVOKE ALL ON FUNCTION engagement.assert_poll_admin(text,text) FROM PUBLIC;

      CREATE FUNCTION engagement.read_public_polls(_owner text)
      RETURNS jsonb LANGUAGE plpgsql STABLE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $poll_public$
      BEGIN
        IF _owner NOT IN ('lefteria_fc','lefteria_fc_academy')
        THEN RAISE EXCEPTION 'poll_owner_denied' USING ERRCODE='22023'; END IF;
        RETURN coalesce((
          SELECT jsonb_agg(engagement.poll_document(p.id,NULL) ORDER BY p.created_at DESC)
          FROM (
            SELECT id,created_at FROM engagement.polls
            WHERE organization_id=_owner AND is_active
              AND (expires_at IS NULL OR expires_at>clock_timestamp())
            ORDER BY created_at DESC LIMIT 50
          ) p
        ),'[]'::jsonb);
      END $poll_public$;
      REVOKE ALL ON FUNCTION engagement.read_public_polls(text) FROM PUBLIC;

      CREATE FUNCTION engagement.read_mobile_polls(
        _identity uuid,_phone text,_role text,_expires timestamptz,_owner text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $poll_mobile$
      BEGIN
        PERFORM engagement.lock_poll_voter(_identity,_phone,_role,_expires);
        IF _owner NOT IN ('lefteria_fc','lefteria_fc_academy')
        THEN RAISE EXCEPTION 'poll_owner_denied' USING ERRCODE='22023'; END IF;
        RETURN coalesce((
          SELECT jsonb_agg(engagement.poll_document(p.id,_identity) ORDER BY p.created_at DESC)
          FROM (
            SELECT id,created_at FROM engagement.polls
            WHERE organization_id=_owner AND is_active
              AND (expires_at IS NULL OR expires_at>clock_timestamp())
              AND (cardinality(allowed_roles)=0 OR _role=ANY(allowed_roles))
            ORDER BY created_at DESC LIMIT 50
          ) p
        ),'[]'::jsonb);
      END $poll_mobile$;
      REVOKE ALL ON FUNCTION engagement.read_mobile_polls(uuid,text,text,timestamptz,text) FROM PUBLIC;

      CREATE FUNCTION engagement.vote_mobile_poll(
        _identity uuid,_phone text,_role text,_expires timestamptz,
        _owner text,_poll uuid,_options uuid[])
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $poll_vote$
      DECLARE v_multi boolean;v_active boolean;v_exp timestamptz;v_roles text[];
        v_chosen uuid[];
      BEGIN
        PERFORM engagement.lock_poll_voter(_identity,_phone,_role,_expires);
        IF _owner NOT IN ('lefteria_fc','lefteria_fc_academy') OR _poll IS NULL
          OR _options IS NULL OR cardinality(_options) NOT BETWEEN 1 AND 8
        THEN RAISE EXCEPTION 'poll_vote_invalid' USING ERRCODE='22023'; END IF;
        SELECT multi_choice,is_active,expires_at,allowed_roles
          INTO v_multi,v_active,v_exp,v_roles
        FROM engagement.polls
        WHERE id=_poll AND organization_id=_owner
        FOR UPDATE;
        IF NOT FOUND THEN RAISE EXCEPTION 'poll_not_found' USING ERRCODE='P0002'; END IF;
        IF NOT v_active OR (v_exp IS NOT NULL AND v_exp<=clock_timestamp())
        THEN RAISE EXCEPTION 'poll_closed' USING ERRCODE='55000'; END IF;
        IF cardinality(v_roles)>0 AND NOT (_role=ANY(v_roles))
        THEN RAISE EXCEPTION 'poll_voter_denied' USING ERRCODE='42501'; END IF;
        SELECT coalesce(array_agg(o.id ORDER BY o.sort_order),ARRAY[]::uuid[])
          INTO v_chosen
        FROM unnest(_options) AS picked(id)
        JOIN engagement.poll_options o ON o.poll_id=_poll AND o.id=picked.id;
        IF cardinality(v_chosen)<>cardinality(_options)
          OR cardinality(v_chosen)<>(SELECT count(DISTINCT choice) FROM unnest(_options) AS choice)
          OR (NOT v_multi AND cardinality(v_chosen)<>1)
        THEN RAISE EXCEPTION 'poll_vote_invalid' USING ERRCODE='22023'; END IF;
        INSERT INTO engagement.poll_votes(poll_id,voter_identity_id,option_ids,voted_at)
        VALUES(_poll,_identity,v_chosen,clock_timestamp())
        ON CONFLICT(poll_id,voter_identity_id) DO UPDATE
          SET option_ids=EXCLUDED.option_ids,voted_at=EXCLUDED.voted_at;
        RETURN engagement.poll_document(_poll,_identity);
      END $poll_vote$;
      REVOKE ALL ON FUNCTION engagement.vote_mobile_poll(
        uuid,text,text,timestamptz,text,uuid,uuid[]) FROM PUBLIC;

      CREATE FUNCTION engagement.replace_poll_options(_poll uuid,_options jsonb)
      RETURNS void LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $poll_options$
      DECLARE v_item jsonb;v_index integer:=0;v_label text;v_image text;v_seen text[]:=ARRAY[]::text[];
      BEGIN
        IF jsonb_typeof(_options)<>'array' OR jsonb_array_length(_options) NOT BETWEEN 2 AND 8
        THEN RAISE EXCEPTION 'poll_options_invalid' USING ERRCODE='22023'; END IF;
        DELETE FROM engagement.poll_votes WHERE poll_id=_poll;
        DELETE FROM engagement.poll_options WHERE poll_id=_poll;
        FOR v_item IN SELECT value FROM jsonb_array_elements(_options)
        LOOP
          IF jsonb_typeof(v_item)<>'object'
            OR EXISTS(SELECT 1 FROM jsonb_object_keys(v_item) key
              WHERE key NOT IN ('label','image_url'))
          THEN RAISE EXCEPTION 'poll_options_invalid' USING ERRCODE='22023'; END IF;
          v_label:=v_item->>'label';
          v_image:=v_item->>'image_url';
          IF v_image='' THEN v_image:=NULL; END IF;
          IF NOT engagement.poll_text_ok(v_label,1,120)
            OR NOT engagement.poll_url_ok(v_image)
            OR v_label=ANY(v_seen)
          THEN RAISE EXCEPTION 'poll_options_invalid' USING ERRCODE='22023'; END IF;
          v_seen:=v_seen||v_label;
          INSERT INTO engagement.poll_options(id,poll_id,label,image_url,sort_order)
          VALUES(gen_random_uuid(),_poll,v_label,v_image,v_index);
          v_index:=v_index+1;
        END LOOP;
      END $poll_options$;
      REVOKE ALL ON FUNCTION engagement.replace_poll_options(uuid,jsonb) FROM PUBLIC;

      CREATE FUNCTION engagement.admin_list_polls(_digest text,_owner text)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $poll_admin_list$
      BEGIN
        PERFORM engagement.assert_poll_admin(_digest,_owner);
        RETURN coalesce((
          SELECT jsonb_agg(engagement.poll_document(p.id,NULL) ORDER BY p.created_at DESC)
          FROM (
            SELECT id,created_at FROM engagement.polls
            WHERE organization_id=_owner
            ORDER BY created_at DESC LIMIT 100
          ) p
        ),'[]'::jsonb);
      END $poll_admin_list$;
      REVOKE ALL ON FUNCTION engagement.admin_list_polls(text,text) FROM PUBLIC;

      CREATE FUNCTION engagement.admin_read_poll(_digest text,_owner text,_poll uuid)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $poll_admin_read$
      DECLARE v_doc jsonb;
      BEGIN
        PERFORM engagement.assert_poll_admin(_digest,_owner);
        IF _poll IS NULL THEN RAISE EXCEPTION 'poll_not_found' USING ERRCODE='P0002'; END IF;
        SELECT engagement.poll_document(id,NULL) INTO v_doc
        FROM engagement.polls WHERE id=_poll AND organization_id=_owner;
        IF v_doc IS NULL THEN RAISE EXCEPTION 'poll_not_found' USING ERRCODE='P0002'; END IF;
        RETURN v_doc;
      END $poll_admin_read$;
      REVOKE ALL ON FUNCTION engagement.admin_read_poll(text,text,uuid) FROM PUBLIC;

      CREATE FUNCTION engagement.admin_create_poll(_digest text,_owner text,_body jsonb)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $poll_create$
      DECLARE v_actor uuid;v_id uuid:=gen_random_uuid();v_question text;v_description text;
        v_image text;v_audience text;v_roles text[];v_expires timestamptz;
        v_active boolean;v_multi boolean;
      BEGIN
        v_actor:=engagement.assert_poll_admin(_digest,_owner);
        IF jsonb_typeof(_body)<>'object' OR EXISTS(
          SELECT 1 FROM jsonb_object_keys(_body) key WHERE key NOT IN (
            'question','description','image_url','audience','allowed_roles',
            'expires_at','is_active','multi_choice','options'))
        THEN RAISE EXCEPTION 'poll_body_invalid' USING ERRCODE='22023'; END IF;
        IF (_body ? 'allowed_roles' AND jsonb_typeof(_body->'allowed_roles')<>'array')
          OR (_body ? 'options' AND jsonb_typeof(_body->'options')<>'array')
        THEN RAISE EXCEPTION 'poll_body_invalid' USING ERRCODE='22023'; END IF;
        v_question:=_body->>'question';
        v_description:=NULLIF(_body->>'description','');
        v_image:=NULLIF(_body->>'image_url','');
        v_audience:=_body->>'audience';
        SELECT coalesce(array_agg(value),'{}'::text[]) INTO v_roles
        FROM jsonb_array_elements_text(coalesce(_body->'allowed_roles','[]'::jsonb));
        IF _body ? 'expires_at' AND jsonb_typeof(_body->'expires_at')<>'null'
        THEN v_expires:=(_body->>'expires_at')::timestamptz;
        ELSE v_expires:=NULL; END IF;
        v_active:=coalesce((_body->>'is_active')::boolean,true);
        v_multi:=coalesce((_body->>'multi_choice')::boolean,false);
        IF NOT engagement.poll_text_ok(v_question,1,280)
          OR (v_description IS NOT NULL AND NOT engagement.poll_text_ok(v_description,1,1000))
          OR NOT engagement.poll_url_ok(v_image)
          OR NOT engagement.poll_audience_ok(_owner,v_audience)
          OR NOT engagement.poll_roles_ok(v_roles)
          OR (_body ? 'expires_at' AND jsonb_typeof(_body->'expires_at') NOT IN ('string','null'))
          OR jsonb_typeof(_body->'is_active') NOT IN ('boolean','null')
          OR jsonb_typeof(_body->'multi_choice') NOT IN ('boolean','null')
        THEN RAISE EXCEPTION 'poll_body_invalid' USING ERRCODE='22023'; END IF;
        INSERT INTO engagement.polls(
          id,organization_id,question,description,image_url,audience,allowed_roles,
          expires_at,is_active,multi_choice,created_by)
        VALUES(v_id,_owner,v_question,v_description,v_image,v_audience,v_roles,
          v_expires,v_active,v_multi,v_actor);
        PERFORM engagement.replace_poll_options(v_id,_body->'options');
        RETURN engagement.poll_document(v_id,NULL);
      EXCEPTION WHEN invalid_text_representation OR datetime_field_overflow THEN
        RAISE EXCEPTION 'poll_body_invalid' USING ERRCODE='22023';
      END $poll_create$;
      REVOKE ALL ON FUNCTION engagement.admin_create_poll(text,text,jsonb) FROM PUBLIC;

      CREATE FUNCTION engagement.admin_update_poll(
        _digest text,_owner text,_poll uuid,_body jsonb)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $poll_update$
      DECLARE v_question text;v_description text;v_image text;v_audience text;
        v_roles text[];v_expires timestamptz;v_active boolean;v_multi boolean;
      BEGIN
        PERFORM engagement.assert_poll_admin(_digest,_owner);
        IF _poll IS NULL OR jsonb_typeof(_body)<>'object' OR EXISTS(
          SELECT 1 FROM jsonb_object_keys(_body) key WHERE key NOT IN (
            'question','description','image_url','audience','allowed_roles',
            'expires_at','is_active','multi_choice','options'))
          OR NOT EXISTS(SELECT 1 FROM engagement.polls
            WHERE id=_poll AND organization_id=_owner)
        THEN
          IF NOT EXISTS(SELECT 1 FROM engagement.polls WHERE id=_poll AND organization_id=_owner)
          THEN RAISE EXCEPTION 'poll_not_found' USING ERRCODE='P0002'; END IF;
          RAISE EXCEPTION 'poll_body_invalid' USING ERRCODE='22023';
        END IF;
        SELECT question,description,image_url,audience,allowed_roles,expires_at,is_active,multi_choice
          INTO v_question,v_description,v_image,v_audience,v_roles,v_expires,v_active,v_multi
        FROM engagement.polls WHERE id=_poll AND organization_id=_owner FOR UPDATE;
        IF _body ? 'question' THEN v_question:=_body->>'question'; END IF;
        IF _body ? 'description' THEN v_description:=NULLIF(_body->>'description',''); END IF;
        IF _body ? 'image_url' THEN v_image:=NULLIF(_body->>'image_url',''); END IF;
        IF _body ? 'audience' THEN v_audience:=_body->>'audience'; END IF;
        IF _body ? 'allowed_roles' THEN
          IF jsonb_typeof(_body->'allowed_roles')<>'array'
          THEN RAISE EXCEPTION 'poll_body_invalid' USING ERRCODE='22023'; END IF;
          SELECT coalesce(array_agg(value),'{}'::text[]) INTO v_roles
          FROM jsonb_array_elements_text(_body->'allowed_roles');
        END IF;
        IF _body ? 'options' AND jsonb_typeof(_body->'options')<>'array'
        THEN RAISE EXCEPTION 'poll_body_invalid' USING ERRCODE='22023'; END IF;
        IF _body ? 'expires_at' THEN
          IF jsonb_typeof(_body->'expires_at')='null' THEN v_expires:=NULL;
          ELSE v_expires:=(_body->>'expires_at')::timestamptz; END IF;
        END IF;
        IF _body ? 'is_active' THEN v_active:=(_body->>'is_active')::boolean; END IF;
        IF _body ? 'multi_choice' THEN v_multi:=(_body->>'multi_choice')::boolean; END IF;
        IF NOT engagement.poll_text_ok(v_question,1,280)
          OR (v_description IS NOT NULL AND NOT engagement.poll_text_ok(v_description,1,1000))
          OR NOT engagement.poll_url_ok(v_image)
          OR NOT engagement.poll_audience_ok(_owner,v_audience)
          OR NOT engagement.poll_roles_ok(v_roles)
        THEN RAISE EXCEPTION 'poll_body_invalid' USING ERRCODE='22023'; END IF;
        UPDATE engagement.polls SET
          question=v_question,description=v_description,image_url=v_image,
          audience=v_audience,allowed_roles=v_roles,expires_at=v_expires,
          is_active=v_active,multi_choice=v_multi,updated_at=clock_timestamp()
        WHERE id=_poll AND organization_id=_owner;
        IF _body ? 'options' THEN
          PERFORM engagement.replace_poll_options(_poll,_body->'options');
        END IF;
        RETURN engagement.poll_document(_poll,NULL);
      EXCEPTION WHEN invalid_text_representation OR datetime_field_overflow THEN
        RAISE EXCEPTION 'poll_body_invalid' USING ERRCODE='22023';
      END $poll_update$;
      REVOKE ALL ON FUNCTION engagement.admin_update_poll(text,text,uuid,jsonb) FROM PUBLIC;

      CREATE FUNCTION engagement.admin_delete_poll(_digest text,_owner text,_poll uuid)
      RETURNS void LANGUAGE plpgsql VOLATILE SECURITY DEFINER
      SET search_path=pg_catalog,pg_temp AS $poll_delete$
      BEGIN
        PERFORM engagement.assert_poll_admin(_digest,_owner);
        DELETE FROM engagement.polls WHERE id=_poll AND organization_id=_owner;
        IF NOT FOUND THEN RAISE EXCEPTION 'poll_not_found' USING ERRCODE='P0002'; END IF;
      END $poll_delete$;
      REVOKE ALL ON FUNCTION engagement.admin_delete_poll(text,text,uuid) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $poll_recovery$ BEGIN
        IF to_regclass('engagement.poll_votes') IS NOT NULL
          AND EXISTS(SELECT 1 FROM engagement.poll_votes) THEN
          RAISE EXCEPTION 'poll_votes_require_forward_recovery';
        END IF;
      END $poll_recovery$;
      DROP SCHEMA IF EXISTS engagement CASCADE;
      """);
}
