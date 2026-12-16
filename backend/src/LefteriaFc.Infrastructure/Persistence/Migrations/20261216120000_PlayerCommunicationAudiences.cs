using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261216120000_PlayerCommunicationAudiences")]
public sealed class PlayerCommunicationAudiences : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        -- Additive, preserving every existing audience and shared-room history.
        ALTER TABLE club.admin_announcement_drafts ADD COLUMN audience text NOT NULL DEFAULT 'both'
          CONSTRAINT ck_admin_announcement_audience CHECK (audience IN ('players','parents','both'));
        ALTER TABLE club.app_announcements ADD COLUMN audience text NOT NULL DEFAULT 'both'
          CONSTRAINT ck_app_announcement_audience CHECK (audience IN ('players','parents','both'));
        ALTER TABLE club.app_chat_messages ADD COLUMN channel text NOT NULL DEFAULT 'shared'
          CONSTRAINT ck_app_chat_channel CHECK (channel IN ('shared','players'));
        CREATE INDEX ix_app_chat_channel_recent ON club.app_chat_messages
          (organization_id,group_kind,group_id,channel,created_at DESC,id DESC);

        CREATE OR REPLACE FUNCTION club.mobile_announcement_audience_allowed(_audience text,_role text)
        RETURNS boolean LANGUAGE sql IMMUTABLE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $audience$
          SELECT coalesce(_audience IN ('players','parents','both') AND
            (_role IN ('coach','management') OR (_role='player' AND _audience IN ('players','both'))
              OR (_role='parent' AND _audience IN ('parents','both'))),false);
        $audience$;

        REVOKE ALL ON FUNCTION club.mobile_announcement_audience_allowed(text,text) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.mobile_chat_channel_allowed(_channel text,_role text)
        RETURNS boolean LANGUAGE sql IMMUTABLE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $channel$
          SELECT coalesce((_channel='shared' AND _role IN ('player','parent','coach','management'))
            OR (_channel='players' AND _role IN ('player','coach','management')),false);
        $channel$;

        REVOKE ALL ON FUNCTION club.mobile_chat_channel_allowed(text,text) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.create_admin_announcement_draft(
          _digest text,_owner text,_id text,_group text,_title text,_body text
        ,_audience text) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp
        AS $draft_write$
        DECLARE
          v_actor uuid;
          v_session uuid;
          v_role text;
        BEGIN
          IF _audience IS NULL OR _audience NOT IN ('players','parents','both')
            OR _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
            OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy')
            OR _id IS NULL OR _id !~ '^ann_[0-9a-f]{32}$'
            OR _group IS NULL OR length(_group) NOT BETWEEN 1 AND 128
            OR _group !~ '^[a-zA-Z0-9_-]+$'
            OR _title IS NULL OR char_length(_title) NOT BETWEEN 1 AND 140
            OR _title<>btrim(_title) OR _title ~ '[[:cntrl:]]'
            OR _body IS NULL OR char_length(_body) NOT BETWEEN 1 AND 4000
            OR _body<>btrim(_body) THEN
            RAISE EXCEPTION 'draft_invalid' USING ERRCODE='22023';
          END IF;
          PERFORM identity.lock_admin_club_authority(_digest,_owner);
          SELECT a.id,s.id,a.role INTO v_actor,v_session,v_role
          FROM identity.admin_sessions s
          JOIN identity.admin_accounts a ON a.id=s.admin_account_id
          JOIN identity.admin_organization_grants g
            ON g.admin_account_id=a.id AND g.organization_id=_owner
          WHERE s.token_digest=_digest AND s.revoked_at IS NULL
            AND s.expires_at>clock_timestamp() AND a.is_active
            AND NOT a.invite_pending AND NOT a.otp2fa_enabled
            AND a.password_hash IS NOT NULL;
          IF NOT FOUND OR v_role NOT IN ('manager','super_admin') THEN
            RAISE EXCEPTION 'draft_denied' USING ERRCODE='42501';
          END IF;
          IF NOT EXISTS(SELECT 1 FROM club.roster_import_state WHERE id='initial') THEN
            RAISE EXCEPTION 'draft_roster_unready' USING ERRCODE='55000';
          END IF;
          IF (_owner='lefteria_fc' AND NOT EXISTS(
              SELECT 1 FROM club.teams t
              WHERE t.organization_id=_owner AND t.id=_group))
            OR (_owner='lefteria_fc_academy' AND NOT EXISTS(
              SELECT 1 FROM club.academy_groups g
              WHERE g.organization_id=_owner AND g.id=_group)) THEN
            RAISE EXCEPTION 'draft_group_invalid' USING ERRCODE='22023';
          END IF;
          -- Reject cross-city, neighboring-location, FC/Academy and unassigned
          -- targets BEFORE any private draft/audit mutation.
          IF NOT club.admin_app_notice_group_allowed(v_actor,_owner,_group) THEN
            RAISE EXCEPTION 'notice_territory_denied' USING ERRCODE='42501';
          END IF;
          -- Draft target remains a canonical group reference, not a saved
          -- list of children, parents, contacts, or recipients.
          INSERT INTO club.admin_announcement_drafts(
            id,organization_id,group_id,title,body,created_by,audience)
          VALUES(_id,_owner,_group,_title,_body,v_actor,_audience);
          INSERT INTO audit.security_events(
            id,actor_realm,occurred_at,actor_identity_id,
            device_session_id,action,outcome,organization_id,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,v_session,
            'admin.announcement.draft.create','succeeded',_owner,'announcement_draft');
          RETURN jsonb_build_object('id',_id,'organization_id',_owner,
            'group_id',_group,'audience',_audience,'title',_title,'body',_body,'status','draft','version',1);
        END;
        $draft_write$;

        REVOKE ALL ON FUNCTION club.create_admin_announcement_draft(text,text,text,text,text,text,text) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.create_admin_announcement_draft(
          _digest text,_owner text,_id text,_group text,_title text,_body text
        )
        RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $legacy_communication$
          SELECT club.create_admin_announcement_draft(_digest,_owner,_id,_group,_title,_body,'both');
        $legacy_communication$;

        REVOKE ALL ON FUNCTION club.create_admin_announcement_draft(text,text,text,text,text,text) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.read_admin_announcement_drafts(
          _digest text,_owner text
        ) RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp
        AS $draft_read$
        DECLARE
          v_role text;
          v_actor uuid;
          v_drafts jsonb;
        BEGIN
          IF _digest IS NULL OR _digest !~ '^[0-9a-f]{64}$'
            OR _owner NOT IN ('lefteria_fc','lefteria_fc_academy') THEN
            RAISE EXCEPTION 'draft_invalid_owner' USING ERRCODE='22023';
          END IF;
          PERFORM identity.lock_admin_club_authority(_digest,_owner);
          SELECT a.id,a.role INTO v_actor,v_role
          FROM identity.admin_sessions s
          JOIN identity.admin_accounts a ON a.id=s.admin_account_id
          JOIN identity.admin_organization_grants g
            ON g.admin_account_id=a.id AND g.organization_id=_owner
          WHERE s.token_digest=_digest AND s.revoked_at IS NULL
            AND s.expires_at>clock_timestamp() AND a.is_active
            AND NOT a.invite_pending AND NOT a.otp2fa_enabled
            AND a.password_hash IS NOT NULL;
          IF NOT FOUND OR v_role NOT IN ('manager','super_admin') THEN
            RAISE EXCEPTION 'draft_denied' USING ERRCODE='42501';
          END IF;
          SELECT coalesce(jsonb_agg(jsonb_build_object(
            'id',d.id,'organization_id',d.organization_id,
            'group_id',d.group_id,'audience',d.audience,'title',d.title,'body',d.body,
            'status',d.status,'version',d.version,
            'media',coalesce((SELECT jsonb_agg(jsonb_build_object(
              'id',f.id,'kind',f.kind,'file_name',f.file_name,
              'content_type',f.content_type,'size',octet_length(f.content))
            ORDER BY f.kind,f.created_at,f.id)
            FROM club.app_announcement_media f
            WHERE f.announcement_id=d.id),'[]'::jsonb))
            ORDER BY d.created_at DESC,d.id),'[]'::jsonb)
          INTO v_drafts
          FROM (SELECT * FROM club.admin_announcement_drafts
            WHERE organization_id=_owner AND status='draft'
              AND club.admin_app_notice_group_allowed(v_actor,_owner,group_id)
            ORDER BY created_at DESC,id LIMIT 100) d;
          RETURN jsonb_build_object('organization_id',_owner,'drafts',v_drafts);
        END;
        $draft_read$;

        REVOKE ALL ON FUNCTION club.read_admin_announcement_drafts(text,text) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.publish_admin_app_announcement(
          _digest text,_owner text,_id text,_expected_version bigint)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $app_publish$
        DECLARE v_actor uuid;
          v_draft club.admin_announcement_drafts%ROWTYPE;
          v_item club.app_announcements%ROWTYPE;
        BEGIN
          IF _id IS NULL OR _id !~ '^ann_[0-9a-f]{32}$'
            OR _expected_version IS NULL OR _expected_version<1 THEN
            RAISE EXCEPTION 'app_announcement_invalid' USING ERRCODE='22023';
          END IF;
          v_actor:=club.app_announcement_admin_actor(_digest,_owner);
          -- A real canonical target remains compulsory AT PUBLISH TIME.
          UPDATE club.admin_announcement_drafts d
          SET status='published',version=version+1
          WHERE d.id=_id AND d.organization_id=_owner
            AND d.status='draft' AND d.version=_expected_version
            AND club.admin_app_notice_group_allowed(v_actor,_owner,d.group_id)
            AND EXISTS(SELECT 1 FROM club.roster_import_state WHERE id='initial')
            AND ((
              _owner='lefteria_fc' AND EXISTS(
                SELECT 1 FROM club.teams t
                WHERE t.organization_id=_owner AND t.id=d.group_id))
              OR (_owner='lefteria_fc_academy' AND EXISTS(
                SELECT 1 FROM club.academy_groups g
                WHERE g.organization_id=_owner AND g.id=d.group_id)))
          RETURNING * INTO v_draft;
          IF NOT FOUND THEN
            IF EXISTS(SELECT 1 FROM club.admin_announcement_drafts d
              WHERE d.id=_id AND d.organization_id=_owner AND d.status='draft'
                AND NOT club.admin_app_notice_group_allowed(v_actor,_owner,d.group_id)) THEN
              RAISE EXCEPTION 'notice_territory_denied' USING ERRCODE='42501';
            END IF;
            IF EXISTS(SELECT 1 FROM club.admin_announcement_drafts d
              WHERE d.id=_id AND d.organization_id=_owner AND d.status='draft')
            THEN RAISE EXCEPTION 'app_announcement_stale' USING ERRCODE='40001';
            END IF;
            RAISE EXCEPTION 'app_announcement_denied' USING ERRCODE='42501';
          END IF;
          INSERT INTO club.app_announcements(
            id,organization_id,group_id,title,body,published_by,audience)
          VALUES(v_draft.id,_owner,v_draft.group_id,v_draft.title,v_draft.body,v_actor,v_draft.audience)
          RETURNING * INTO v_item;
          INSERT INTO audit.security_events(
            id,actor_realm,occurred_at,actor_identity_id,
            action,outcome,organization_id,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,
            'admin.app.announcement.publish','succeeded',_owner,'canonical_group');
          RETURN jsonb_build_object(
            'id',v_item.id,'organization_id',_owner,'group_id',v_item.group_id,
            'title',v_item.title,'body',v_item.body,'audience',v_item.audience,
            'published_at',v_item.published_at,'status','published',
            'version',v_item.version);
        END $app_publish$;

        REVOKE ALL ON FUNCTION club.publish_admin_app_announcement(text,text,text,bigint) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.read_admin_app_announcements(
          _digest text,_owner text)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $admin_announcements$
        DECLARE v_items jsonb;
          v_actor uuid;
        BEGIN
          v_actor:=club.app_announcement_admin_actor(_digest,_owner);
          SELECT coalesce(jsonb_agg(jsonb_build_object(
            'id',a.id,'organization_id',a.organization_id,
            'group_id',a.group_id,'audience',a.audience,'title',a.title,'body',a.body,
            'published_at',a.published_at,
            'status','published','version',a.version,
            'media',coalesce((SELECT jsonb_agg(jsonb_build_object(
              'id',f.id,'kind',f.kind,'file_name',f.file_name,
              'content_type',f.content_type,'size',octet_length(f.content))
            ORDER BY f.kind,f.created_at,f.id)
            FROM club.app_announcement_media f
            WHERE f.announcement_id=a.id),'[]'::jsonb))
            ORDER BY a.published_at DESC,a.id DESC),'[]'::jsonb)
          INTO v_items FROM (SELECT * FROM club.app_announcements
            WHERE organization_id=_owner AND removed_at IS NULL
              AND club.admin_app_notice_group_allowed(v_actor,_owner,group_id)
            ORDER BY published_at DESC,id DESC LIMIT 101) a;
          IF jsonb_array_length(v_items)>100 THEN
            RAISE EXCEPTION 'app_announcement_list_limit' USING ERRCODE='54000';
          END IF;
          RETURN jsonb_build_object('organization_id',_owner,'announcements',v_items);
        END $admin_announcements$;

        REVOKE ALL ON FUNCTION club.read_admin_app_announcements(text,text) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.read_admin_app_announcement_readers(
          _digest text,_owner text,_announcement text)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $notice_admin_readers$
        DECLARE v_group text; v_audience text;
          v_readers jsonb;
          v_actor uuid;
        BEGIN
          IF _announcement IS NULL OR _announcement !~ '^ann_[0-9a-f]{32}$' THEN
            RAISE EXCEPTION 'notice_read_invalid' USING ERRCODE='22023';
          END IF;
          -- This locks and rechecks the active admin session, management
          -- rank and exact FC or Academy grant, never a mobile bearer.
          v_actor:=club.app_announcement_admin_actor(_digest,_owner);
          SELECT a.group_id,a.audience INTO v_group,v_audience
          FROM club.app_announcements a
          WHERE a.id=_announcement AND a.organization_id=_owner
            AND a.removed_at IS NULL;
          IF NOT FOUND THEN
            RAISE EXCEPTION 'notice_read_denied' USING ERRCODE='42501';
          END IF;
          IF NOT club.admin_app_notice_group_allowed(v_actor,_owner,v_group) THEN
            RAISE EXCEPTION 'notice_territory_denied' USING ERRCODE='42501';
          END IF;
          -- Historical receipts never justify disclosing a person's name
          -- after their canonical membership or active role is revoked.
          SELECT coalesce(jsonb_agg(jsonb_build_object(
            'id',current_reader.id,'name',current_reader.display_name)
            ORDER BY current_reader.display_name COLLATE "C",current_reader.id),'[]'::jsonb)
          INTO v_readers
          FROM (SELECT i.id,i.display_name
            FROM club.app_announcement_read_receipts r
            JOIN identity.mobile_identities i ON i.id=r.reader_identity_id
            WHERE r.announcement_id=_announcement
              AND club.mobile_announcement_audience_allowed(v_audience,i.role)
              AND club.is_current_mobile_chat_reader(i.id,_owner,v_group)
            ORDER BY i.display_name COLLATE "C",i.id LIMIT 151) current_reader;
          IF jsonb_array_length(v_readers)>150 THEN
            RAISE EXCEPTION 'notice_read_limit' USING ERRCODE='54000';
          END IF;
          INSERT INTO audit.security_events(
            id,actor_realm,occurred_at,actor_identity_id,
            action,outcome,organization_id,reason_code)
          VALUES(gen_random_uuid(),'admin',clock_timestamp(),v_actor,
            'admin.app.announcement.readers.view','succeeded',_owner,
            'current_member_names');
          RETURN jsonb_build_object('announcement_id',_announcement,'readers',v_readers);
        END $notice_admin_readers$;

        REVOKE ALL ON FUNCTION club.read_admin_app_announcement_readers(text,text,text) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.read_mobile_app_announcements(
          _actor uuid,_phone text,_role text,_expires timestamptz,
          _organization text,_group text,_offset integer)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $mobile_announcements$
        DECLARE v_items jsonb;
        BEGIN
          IF _organization NOT IN ('lefteria_fc','lefteria_fc_academy')
            OR _group IS NULL OR length(_group) NOT BETWEEN 1 AND 128
            OR _offset IS NULL OR _offset NOT BETWEEN 0 AND 100000 THEN
            RAISE EXCEPTION 'app_announcement_invalid' USING ERRCODE='22023';
          END IF;
          IF NOT EXISTS(SELECT 1 FROM jsonb_array_elements(
            club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups'
          ) AS scoped(value)
            WHERE scoped.value->>'organization_id'=_organization
              AND scoped.value->>'id'=_group) THEN
            RAISE EXCEPTION 'app_announcement_denied' USING ERRCODE='42501';
          END IF;
          SELECT coalesce(jsonb_agg(jsonb_build_object(
            'id',item.id,'organization_id',item.organization_id,
            'group_id',item.group_id,'audience',item.audience,'title',item.title,'body',item.body,
            'published_at',item.published_at,'status','published',
            'reactions',coalesce((SELECT jsonb_agg(jsonb_build_object(
              'emoji',reaction_totals.emoji,'count',reaction_totals.total,
              'mine',reaction_totals.mine
            ) ORDER BY reaction_totals.emoji COLLATE "C")
              FROM (SELECT r.emoji,count(*)::integer AS total,
                bool_or(r.actor_identity_id=_actor) AS mine
                FROM club.app_announcement_reactions r
                WHERE r.announcement_id=item.id
                GROUP BY r.emoji) reaction_totals),'[]'::jsonb),
            'media',coalesce((SELECT jsonb_agg(jsonb_build_object(
              'id',f.id,'kind',f.kind,'file_name',f.file_name,
              'content_type',f.content_type,'size',octet_length(f.content))
            ORDER BY f.kind,f.created_at,f.id)
            FROM club.app_announcement_media f
            WHERE f.announcement_id=item.id),'[]'::jsonb))
            ORDER BY item.published_at DESC,item.id DESC),'[]'::jsonb)
          INTO v_items FROM (
            SELECT a.* FROM club.app_announcements a
            WHERE a.organization_id=_organization AND a.group_id=_group
              AND a.removed_at IS NULL AND club.mobile_announcement_audience_allowed(a.audience,_role)
              AND EXISTS(SELECT 1 FROM jsonb_array_elements(
                club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups'
              ) AS scoped(value)
                WHERE scoped.value->>'organization_id'=_organization
                  AND scoped.value->>'id'=_group)
            ORDER BY a.published_at DESC,a.id DESC
            LIMIT 50 OFFSET _offset
          ) item;
          RETURN jsonb_build_object('announcements',v_items,
            'next_offset',CASE WHEN jsonb_array_length(v_items)=50
              THEN _offset+50 ELSE NULL END);
        END $mobile_announcements$;

        REVOKE ALL ON FUNCTION club.read_mobile_app_announcements(uuid,text,text,timestamptz,text,text,integer) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.read_mobile_app_announcement_media(
          _actor uuid,_phone text,_role text,_expires timestamptz,
          _organization text,_group text,_announcement text,_media uuid)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $media_read$
        DECLARE v_item jsonb;
        BEGIN
          IF _organization NOT IN ('lefteria_fc','lefteria_fc_academy')
            OR _group IS NULL OR length(_group) NOT BETWEEN 1 AND 128
            OR _announcement IS NULL OR _announcement !~ '^ann_[0-9a-f]{32}$'
            OR _media IS NULL THEN
            RAISE EXCEPTION 'media_invalid' USING ERRCODE='22023';
          END IF;
          -- A published notice and the caller's current canonical roster
          -- membership are checked on EVERY individual binary retrieval.
          SELECT jsonb_build_object(
            'id',f.id,'kind',f.kind,'file_name',f.file_name,
            'content_type',f.content_type,'size',octet_length(f.content),
            'base64',encode(f.content,'base64')) INTO v_item
          FROM club.app_announcement_media f
          JOIN club.app_announcements a ON a.id=f.announcement_id
          WHERE f.id=_media AND a.id=_announcement
            AND a.organization_id=_organization AND a.group_id=_group
            AND a.removed_at IS NULL AND club.mobile_announcement_audience_allowed(a.audience,_role) AND
            EXISTS(SELECT 1 FROM jsonb_array_elements(
              club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups'
            ) AS current_member(value)
            WHERE current_member.value->>'organization_id'=_organization
              AND current_member.value->>'id'=_group)
          FOR SHARE OF a;
          IF NOT FOUND THEN RAISE EXCEPTION 'media_denied' USING ERRCODE='42501'; END IF;
          RETURN v_item;
        END $media_read$;

        REVOKE ALL ON FUNCTION club.read_mobile_app_announcement_media(uuid,text,text,timestamptz,text,text,text,uuid) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.set_mobile_app_announcement_reaction(
          _actor uuid,_phone text,_role text,_expires timestamptz,
          _organization text,_group text,_announcement text,
          _emoji text,_active boolean)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $announcement_react$
        DECLARE v_announcement text;
          v_changed integer;
          v_reactions jsonb;
        BEGIN
          IF _organization NOT IN ('lefteria_fc','lefteria_fc_academy')
            OR _group IS NULL OR length(_group) NOT BETWEEN 1 AND 128
            OR _announcement IS NULL OR _announcement !~ '^ann_[0-9a-f]{32}$'
            OR _active IS NULL OR _emoji IS NULL
            OR _emoji NOT IN ('👍','❤️','😂','⚽','👏','🎉','🙏','🔥') THEN
            RAISE EXCEPTION 'app_announcement_reaction_invalid' USING ERRCODE='22023';
          END IF;
          -- Serialize every write against an admin removal of this notice.
          -- The server always resolves the current canonical roster, not a
          -- cached subscription or a client supplied role/member flag.
          SELECT a.id INTO v_announcement
          FROM club.app_announcements a
          WHERE a.id=_announcement AND a.organization_id=_organization
            AND a.group_id=_group AND a.removed_at IS NULL AND club.mobile_announcement_audience_allowed(a.audience,_role)
            AND EXISTS(SELECT 1 FROM jsonb_array_elements(
              club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups'
            ) AS scoped(value) WHERE scoped.value->>'organization_id'=_organization
              AND scoped.value->>'id'=_group)
          FOR UPDATE OF a;
          IF NOT FOUND THEN
            RAISE EXCEPTION 'app_announcement_reaction_denied' USING ERRCODE='42501';
          END IF;
          IF _active THEN
            INSERT INTO club.app_announcement_reactions(
              announcement_id,actor_identity_id,emoji)
            SELECT a.id,_actor,_emoji FROM club.app_announcements a
            WHERE a.id=v_announcement AND a.organization_id=_organization
              AND a.group_id=_group AND a.removed_at IS NULL AND club.mobile_announcement_audience_allowed(a.audience,_role)
              AND EXISTS(SELECT 1 FROM jsonb_array_elements(
                club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups'
              ) AS scoped(value) WHERE scoped.value->>'organization_id'=_organization
                AND scoped.value->>'id'=_group)
            ON CONFLICT DO NOTHING;
          ELSE
            DELETE FROM club.app_announcement_reactions r
            USING club.app_announcements a
            WHERE r.announcement_id=a.id AND r.actor_identity_id=_actor
              AND r.emoji=_emoji AND a.id=v_announcement
              AND a.organization_id=_organization AND a.group_id=_group
              AND a.removed_at IS NULL AND club.mobile_announcement_audience_allowed(a.audience,_role)
              AND EXISTS(SELECT 1 FROM jsonb_array_elements(
                club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups'
              ) AS scoped(value) WHERE scoped.value->>'organization_id'=_organization
                AND scoped.value->>'id'=_group);
          END IF;
          GET DIAGNOSTICS v_changed=ROW_COUNT;
          IF v_changed>0 THEN
            INSERT INTO audit.security_events(
              id,actor_realm,occurred_at,actor_identity_id,
              action,outcome,organization_id,reason_code)
            VALUES(gen_random_uuid(),'mobile',clock_timestamp(),_actor,
              CASE WHEN _active THEN 'app.announcement.reaction.add'
                ELSE 'app.announcement.reaction.remove' END,
              'succeeded',_organization,'published_group_notice');
          END IF;
          SELECT coalesce((SELECT jsonb_agg(jsonb_build_object(
              'emoji',totals.emoji,'count',totals.total,'mine',totals.mine
            ) ORDER BY totals.emoji COLLATE "C")
            FROM (SELECT r.emoji,count(*)::integer AS total,
              bool_or(r.actor_identity_id=_actor) AS mine
              FROM club.app_announcement_reactions r
              WHERE r.announcement_id=v_announcement
              GROUP BY r.emoji) totals),'[]'::jsonb) INTO v_reactions;
          RETURN jsonb_build_object(
            'announcement_id',v_announcement,'reactions',v_reactions);
        END $announcement_react$;

        REVOKE ALL ON FUNCTION club.set_mobile_app_announcement_reaction(uuid,text,text,timestamptz,text,text,text,text,boolean) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.ack_mobile_app_announcement_read(
          _actor uuid,_phone text,_role text,_expires timestamptz,
          _organization text,_group text,_announcement text)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $notice_ack$
        DECLARE v_announcement text;
        BEGIN
          IF _organization NOT IN ('lefteria_fc','lefteria_fc_academy')
             OR _group IS NULL OR length(_group) NOT BETWEEN 1 AND 128
             OR _announcement IS NULL OR _announcement !~ '^ann_[0-9a-f]{32}$' THEN
            RAISE EXCEPTION 'notice_read_invalid' USING ERRCODE='22023';
          END IF;
          -- Displaying/fetching a list does NOT call this procedure. A
          -- visible, focused card in the member app triggers explicit POST.
          -- SHARE conflicts with the admin's notice-removal UPDATE.
          SELECT a.id INTO v_announcement FROM club.app_announcements a
          WHERE a.id=_announcement AND a.organization_id=_organization
            AND a.group_id=_group AND a.removed_at IS NULL AND club.mobile_announcement_audience_allowed(a.audience,_role)
            AND EXISTS(SELECT 1 FROM jsonb_array_elements(
              club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups'
            ) AS member(value) WHERE member.value->>'organization_id'=_organization
              AND member.value->>'id'=_group)
          FOR SHARE OF a;
          IF NOT FOUND THEN
            RAISE EXCEPTION 'notice_read_denied' USING ERRCODE='42501';
          END IF;
          INSERT INTO club.app_announcement_read_receipts(
            announcement_id,reader_identity_id)
          SELECT a.id,_actor FROM club.app_announcements a
          WHERE a.id=v_announcement AND a.organization_id=_organization
            AND a.group_id=_group AND a.removed_at IS NULL AND club.mobile_announcement_audience_allowed(a.audience,_role)
            AND EXISTS(SELECT 1 FROM jsonb_array_elements(
              club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups'
            ) AS member(value) WHERE member.value->>'organization_id'=_organization
              AND member.value->>'id'=_group)
          ON CONFLICT DO NOTHING;
          -- An existing receipt is a successful, idempotent acknowledgement.
          RETURN jsonb_build_object('announcement_id',v_announcement,'seen',true);
        END $notice_ack$;

        REVOKE ALL ON FUNCTION club.ack_mobile_app_announcement_read(uuid,text,text,timestamptz,text,text,text) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.read_mobile_app_notification_inbox(
          _actor uuid,_phone text,_role text,_expires timestamptz,_offset integer)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $notification_inbox$
        DECLARE v_groups jsonb;
          v_opted_out boolean;
          v_items jsonb;
          v_unread integer;
        BEGIN
          IF _offset IS NULL OR _offset NOT BETWEEN 0 AND 100000 THEN
            RAISE EXCEPTION 'notification_invalid' USING ERRCODE='22023';
          END IF;
          -- Re-resolve live bearer identity, role, guardian/coach/player links,
          -- selected management organization and canonical roster EVERY time.
          v_groups:=club.read_mobile_chat_groups(
            _actor,_phone,_role,_expires)->'groups';
          SELECT coalesce(i.notification_preferences @>
            '{"administrative": false}'::jsonb,false)
          INTO v_opted_out
          FROM identity.mobile_identities i
          WHERE i.id=_actor AND i.normalized_phone=_phone
            AND i.role=_role AND i.is_active
            AND _expires>statement_timestamp();
          IF NOT FOUND THEN
            RAISE EXCEPTION 'notification_denied' USING ERRCODE='42501';
          END IF;
          -- Preference disables notification delivery, NOT the separate
          -- published-announcements tab. Existing read receipts remain intact.
          IF v_opted_out THEN
            RETURN jsonb_build_object('notifications','[]'::jsonb,
              'unread_count',0,'next_offset',NULL,'enabled',false);
          END IF;

          SELECT count(*)::integer INTO v_unread
          FROM club.app_announcement_notification_events e
          JOIN club.app_announcements a ON a.id=e.announcement_id
          LEFT JOIN club.app_announcement_read_receipts r
            ON r.announcement_id=a.id AND r.reader_identity_id=_actor
          WHERE a.removed_at IS NULL AND club.mobile_announcement_audience_allowed(a.audience,_role) AND r.announcement_id IS NULL
            AND EXISTS(SELECT 1 FROM jsonb_array_elements(v_groups) AS scoped(value)
              WHERE scoped.value->>'organization_id'=a.organization_id
                AND scoped.value->>'id'=a.group_id);
          SELECT coalesce(jsonb_agg(jsonb_build_object(
            'announcement_id',n.id,
            'organization_id',n.organization_id,'group_id',n.group_id,
            'group_name',n.group_name,'audience',n.audience,'title',n.title,
            'published_at',n.published_at,'seen',n.seen
          ) ORDER BY n.published_at DESC,n.id DESC),'[]'::jsonb)
          INTO v_items
          FROM (
            SELECT a.id,a.organization_id,a.group_id,a.audience,
              (SELECT scoped.value->>'name'
               FROM jsonb_array_elements(v_groups) AS scoped(value)
               WHERE scoped.value->>'organization_id'=a.organization_id
                 AND scoped.value->>'id'=a.group_id LIMIT 1) AS group_name,
              a.title,a.published_at,(r.announcement_id IS NOT NULL) AS seen
            FROM club.app_announcement_notification_events e
            JOIN club.app_announcements a ON a.id=e.announcement_id
            LEFT JOIN club.app_announcement_read_receipts r
              ON r.announcement_id=a.id AND r.reader_identity_id=_actor
            WHERE a.removed_at IS NULL AND club.mobile_announcement_audience_allowed(a.audience,_role)
              AND EXISTS(SELECT 1 FROM jsonb_array_elements(v_groups) AS scoped(value)
                WHERE scoped.value->>'organization_id'=a.organization_id
                  AND scoped.value->>'id'=a.group_id)
            ORDER BY a.published_at DESC,a.id DESC
            LIMIT 30 OFFSET _offset
          ) n;
          RETURN jsonb_build_object('notifications',v_items,
            'unread_count',least(v_unread,999),
            'next_offset',CASE WHEN jsonb_array_length(v_items)=30
              THEN _offset+30 ELSE NULL END,
            'enabled',true);
        END $notification_inbox$;

        REVOKE ALL ON FUNCTION club.read_mobile_app_notification_inbox(uuid,text,text,timestamptz,integer) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.read_mobile_announcement_archive(
          _sid uuid,_generation bigint,_actor uuid,_phone text,_role text,_expires timestamptz,_offset integer)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $archive$
        DECLARE result jsonb;
        BEGIN
          IF _role IS NULL OR _role NOT IN ('parent','player','coach','management') THEN
            RAISE EXCEPTION 'announcement_archive_denied' USING ERRCODE='42501';
          END IF;
          IF _offset IS NULL OR _offset NOT BETWEEN 0 AND 100000 THEN
            RAISE EXCEPTION 'announcement_archive_invalid' USING ERRCODE='22023';
          END IF;
          PERFORM identity.assert_training_mobile_session(_sid,_generation,_actor,_phone,_role,_expires);
          -- This is the publication archive, independent of delivery preferences and read receipts.
          -- Apply current membership and publication state in the same statement as the projected rows.
          WITH rooms AS MATERIALIZED (
            SELECT r.value->>'organization_id' AS owner,r.value->>'id' AS id,r.value->>'name' AS name
            FROM jsonb_array_elements(club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups') r(value)
          ), candidates AS MATERIALIZED (
            SELECT a.id,a.organization_id,a.group_id,r.name,a.title,a.audience,
              CASE WHEN length(a.body)>240 THEN left(a.body,239)||'…' ELSE a.body END AS body,a.published_at
            FROM rooms r JOIN club.app_announcements a ON a.organization_id=r.owner AND a.group_id=r.id
            WHERE a.removed_at IS NULL AND club.mobile_announcement_audience_allowed(a.audience,_role)
            ORDER BY a.published_at DESC,a.id DESC LIMIT 21 OFFSET _offset
          ), visible AS (
            SELECT * FROM candidates ORDER BY published_at DESC,id DESC LIMIT 20
          )
          SELECT jsonb_build_object('announcements',coalesce(jsonb_agg(jsonb_build_object(
            'id',v.id,'organization_id',v.organization_id,'group_id',v.group_id,'group_name',v.name,
            'title',v.title,'body',v.body,'audience',v.audience,'published_at',v.published_at
          ) ORDER BY v.published_at DESC,v.id DESC),'[]'::jsonb),
          'next_offset',CASE WHEN (SELECT count(*) FROM candidates)>20 AND _offset<=99980 THEN _offset+20 END)
          INTO result FROM visible v;
          RETURN result;
        END $archive$;

        REVOKE ALL ON FUNCTION club.read_mobile_announcement_archive(uuid,bigint,uuid,text,text,timestamptz,integer) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.read_mobile_announcement_by_id(
          _sid uuid,_generation bigint,_actor uuid,_phone text,_role text,_expires timestamptz,
          _owner text,_group text,_notice text)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $detail$
        DECLARE result jsonb;
        BEGIN
          IF _role IS NULL OR _role NOT IN ('parent','player','coach','management') THEN
            RAISE EXCEPTION 'announcement_detail_denied' USING ERRCODE='42501';
          END IF;
          PERFORM identity.assert_training_mobile_session(_sid,_generation,_actor,_phone,_role,_expires);
          WITH rooms AS MATERIALIZED (
            SELECT r.value->>'organization_id' AS owner,r.value->>'id' AS group_id
            FROM jsonb_array_elements(club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups') r(value)
          ), scoped AS (
            SELECT a.* FROM rooms r JOIN club.app_announcements a
              ON a.organization_id=r.owner AND a.group_id=r.group_id
            WHERE a.id=_notice AND a.organization_id=_owner AND a.group_id=_group AND a.removed_at IS NULL AND club.mobile_announcement_audience_allowed(a.audience,_role)
          )
          SELECT jsonb_build_object('announcements',jsonb_build_array(jsonb_build_object(
            'id',a.id,'organization_id',a.organization_id,'group_id',a.group_id,'published_at',a.published_at,
            'title',a.title,'body',a.body,'audience',a.audience,'status','published',
            'reactions',coalesce((SELECT jsonb_agg(jsonb_build_object('emoji',r.emoji,'count',r.n,'mine',r.mine)
              ORDER BY r.emoji COLLATE "C") FROM (SELECT e.emoji,count(*)::integer AS n,bool_or(e.actor_identity_id=_actor) AS mine
                FROM club.app_announcement_reactions e WHERE e.announcement_id=a.id GROUP BY e.emoji) r),'[]'::jsonb),
            'media',coalesce((SELECT jsonb_agg(jsonb_build_object('id',f.id,'kind',f.kind,'file_name',f.file_name,
              'content_type',f.content_type,'size',octet_length(f.content)) ORDER BY f.kind,f.created_at,f.id)
              FROM club.app_announcement_media f WHERE f.announcement_id=a.id),'[]'::jsonb)
          )),'next_offset',NULL) INTO result FROM scoped a;
          -- An absent, removed or unauthorized item has the same response.
          IF result IS NULL THEN RAISE EXCEPTION 'announcement_detail_denied' USING ERRCODE='42501'; END IF;
          RETURN result;
        END $detail$;

        REVOKE ALL ON FUNCTION club.read_mobile_announcement_by_id(uuid,bigint,uuid,text,text,timestamptz,text,text,text) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.claim_app_announcement_push_attempts(_limit integer)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $push_claim$
        DECLARE v_batch jsonb;
        BEGIN
          IF _limit IS NULL OR _limit NOT BETWEEN 1 AND 15 THEN
            RAISE EXCEPTION 'push_invalid' USING ERRCODE='22023';
          END IF;
          -- Bound backfill. An existing in-app notice older than 48h never
          -- generates a new remote push, and old events are not pushed to
          -- devices registered after the publication.
          INSERT INTO club.app_announcement_push_attempts(
            id,announcement_id,subscription_id)
          SELECT gen_random_uuid(),e.announcement_id,s.id
          FROM club.app_announcement_notification_events e
          JOIN club.app_announcements a ON a.id=e.announcement_id
          JOIN club.mobile_push_subscriptions s
            ON s.created_at<=e.queued_at
          JOIN identity.mobile_identities i ON i.id=s.identity_id
          WHERE e.queued_at>clock_timestamp()-interval '48 hours'
            AND a.removed_at IS NULL AND s.revoked_at IS NULL
            AND s.last_seen_at>clock_timestamp()-interval '30 days'
            AND i.is_active AND club.mobile_announcement_audience_allowed(a.audience,i.role)
            AND NOT coalesce(i.notification_preferences @>
              '{"administrative":false}'::jsonb,false)
            AND NOT EXISTS(
              SELECT 1 FROM club.app_announcement_read_receipts r
              WHERE r.announcement_id=a.id AND r.reader_identity_id=i.id)
            AND club.is_current_mobile_chat_reader(
              i.id,a.organization_id,a.group_id)
            AND NOT EXISTS(
              SELECT 1 FROM club.app_announcement_push_attempts prior
              WHERE prior.announcement_id=e.announcement_id
                AND prior.subscription_id=s.id)
          ORDER BY e.queued_at DESC,s.id
          LIMIT 150
          ON CONFLICT(announcement_id,subscription_id) DO NOTHING;

          UPDATE club.app_announcement_push_attempts d
          SET status='cancelled',updated_at=clock_timestamp(),lease_until=NULL
          FROM club.app_announcements a
          WHERE a.id=d.announcement_id AND d.status IN ('pending','leased')
            AND (a.removed_at IS NOT NULL OR a.published_at<
              clock_timestamp()-interval '48 hours');
          -- Atomic row-level leases avoid parallel workers issuing the same
          -- notification concurrently. Retry expired leases at most 5 times.
          WITH selected AS (
            SELECT d.id FROM club.app_announcement_push_attempts d
            JOIN club.app_announcements a ON a.id=d.announcement_id
            JOIN club.mobile_push_subscriptions s ON s.id=d.subscription_id
            JOIN identity.mobile_identities i ON i.id=s.identity_id
            WHERE d.status IN ('pending','leased')
              AND d.next_attempt_at<=clock_timestamp()
              AND (d.lease_until IS NULL OR d.lease_until<clock_timestamp())
              AND d.attempts<5 AND a.removed_at IS NULL
              AND a.published_at>clock_timestamp()-interval '48 hours'
              AND s.revoked_at IS NULL
              AND s.last_seen_at>clock_timestamp()-interval '30 days'
              AND i.is_active AND club.mobile_announcement_audience_allowed(a.audience,i.role)
              AND NOT coalesce(i.notification_preferences @>
                '{"administrative":false}'::jsonb,false)
              AND NOT EXISTS(
                SELECT 1 FROM club.app_announcement_read_receipts r
                WHERE r.announcement_id=a.id AND r.reader_identity_id=i.id)
              AND club.is_current_mobile_chat_reader(
                i.id,a.organization_id,a.group_id)
            ORDER BY d.next_attempt_at,d.id
            FOR UPDATE OF d SKIP LOCKED LIMIT _limit
          ), updated AS (
            UPDATE club.app_announcement_push_attempts d
            SET status='leased',lease_token=gen_random_uuid(),
              lease_until=clock_timestamp()+interval '2 minutes',
              attempts=d.attempts+1,updated_at=clock_timestamp()
            WHERE d.id IN (SELECT id FROM selected)
            RETURNING d.id,d.lease_token,d.attempts,d.subscription_id
          )
          SELECT coalesce(jsonb_agg(jsonb_build_object(
            'id',u.id,'lease_token',u.lease_token,'attempts',u.attempts,
            'endpoint',s.endpoint)),'[]'::jsonb)
          INTO v_batch
          FROM updated u JOIN club.mobile_push_subscriptions s
            ON s.id=u.subscription_id;
          RETURN jsonb_build_object('deliveries',v_batch);
        END $push_claim$;

        REVOKE ALL ON FUNCTION club.claim_app_announcement_push_attempts(integer) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.check_app_announcement_push_lease(
          _delivery uuid,_lease uuid)
        RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $push_recheck$
        BEGIN
          RETURN EXISTS(
            SELECT 1 FROM club.app_announcement_push_attempts d
            JOIN club.app_announcements a ON a.id=d.announcement_id
            JOIN club.mobile_push_subscriptions s ON s.id=d.subscription_id
            JOIN identity.mobile_identities i ON i.id=s.identity_id
            WHERE d.id=_delivery AND d.lease_token=_lease
              AND d.status='leased' AND d.lease_until>clock_timestamp()
              AND a.removed_at IS NULL
              AND a.published_at>clock_timestamp()-interval '48 hours'
              AND s.revoked_at IS NULL
              AND s.last_seen_at>clock_timestamp()-interval '30 days'
              AND i.is_active AND club.mobile_announcement_audience_allowed(a.audience,i.role)
              AND NOT coalesce(i.notification_preferences @>
                '{"administrative":false}'::jsonb,false)
              AND NOT EXISTS(
                SELECT 1 FROM club.app_announcement_read_receipts r
                WHERE r.announcement_id=a.id AND r.reader_identity_id=i.id)
              AND club.is_current_mobile_chat_reader(
                i.id,a.organization_id,a.group_id));
        END $push_recheck$;

        REVOKE ALL ON FUNCTION club.check_app_announcement_push_lease(uuid,uuid) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.read_mobile_chat_messages(
          _actor uuid,_phone text,_role text,_expires timestamptz,
          _organization text,_group text,_offset integer,_channel text)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp
        AS $chat_read$
        DECLARE v_items jsonb;
        BEGIN
          IF _channel IS NULL OR _channel NOT IN ('shared','players') THEN
            RAISE EXCEPTION 'chat_channel_invalid' USING ERRCODE='22023'; END IF;
          IF NOT club.mobile_chat_channel_allowed(_channel,_role) THEN
            RAISE EXCEPTION 'chat_channel_denied' USING ERRCODE='42501'; END IF;
          IF _organization NOT IN ('lefteria_fc','lefteria_fc_academy')
            OR _group IS NULL OR length(_group) NOT BETWEEN 1 AND 128
            OR _offset IS NULL OR _offset NOT BETWEEN 0 AND 100000 THEN
            RAISE EXCEPTION 'chat_invalid_scope' USING ERRCODE='22023';
          END IF;
          IF NOT EXISTS(SELECT 1 FROM jsonb_array_elements(
            club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups') AS entry(value)
            WHERE entry.value->>'organization_id'=_organization AND entry.value->>'id'=_group) THEN
            RAISE EXCEPTION 'chat_denied' USING ERRCODE='42501';
          END IF;
          SELECT coalesce(jsonb_agg(jsonb_build_object(
            'id',m.id,'organization_id',m.organization_id,'group_id',m.group_id,'channel',m.channel,
            'sender_id',m.sender_identity_id,'sender_name',m.sender_name,
            'content',m.content,'created_at',m.created_at,
            'edited_at',m.edited_at,'is_deleted',m.is_deleted,'version',m.version,
            'reactions',CASE WHEN m.is_deleted THEN '[]'::jsonb ELSE coalesce((SELECT jsonb_agg(jsonb_build_object(
              'emoji',counts.emoji,'count',counts.total,'mine',counts.mine
            ) ORDER BY counts.emoji COLLATE "C")
              FROM (SELECT reaction.emoji,count(*)::integer AS total,
                bool_or(reaction.actor_identity_id=_actor) AS mine
                FROM club.app_chat_reactions reaction
                WHERE reaction.message_id=m.id
                GROUP BY reaction.emoji) counts),'[]'::jsonb) END)
            ORDER BY m.created_at DESC,m.id DESC),'[]'::jsonb)
          INTO v_items FROM (
            SELECT c.*,i.display_name AS sender_name
            FROM club.app_chat_messages c JOIN identity.mobile_identities i
              ON i.id=c.sender_identity_id
            WHERE c.organization_id=_organization AND c.group_id=_group AND c.channel=_channel
              AND club.mobile_chat_channel_allowed(c.channel,_role)
              AND c.group_kind=CASE WHEN _organization='lefteria_fc'
                THEN 'team' ELSE 'academy_group' END
              AND EXISTS(SELECT 1 FROM jsonb_array_elements(
                  club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups') AS entry(value)
                  WHERE entry.value->>'organization_id'=_organization AND entry.value->>'id'=_group)
            ORDER BY c.created_at DESC,c.id DESC
            LIMIT 50 OFFSET _offset
          ) m;
          RETURN jsonb_build_object('messages',v_items,'channel',_channel,
            'next_offset',CASE WHEN jsonb_array_length(v_items)=50 THEN _offset+50 ELSE NULL END);
        END $chat_read$;

        REVOKE ALL ON FUNCTION club.read_mobile_chat_messages(uuid,text,text,timestamptz,text,text,integer,text) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.read_mobile_chat_messages(
          _actor uuid,_phone text,_role text,_expires timestamptz,
          _organization text,_group text,_offset integer)
        RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $legacy_communication$
          SELECT club.read_mobile_chat_messages(_actor,_phone,_role,_expires,_organization,_group,_offset,'shared');
        $legacy_communication$;

        REVOKE ALL ON FUNCTION club.read_mobile_chat_messages(uuid,text,text,timestamptz,text,text,integer) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.send_mobile_chat_message(
          _actor uuid,_phone text,_role text,_expires timestamptz,
          _organization text,_group text,_content text,_channel text)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp
        AS $chat_send$
        DECLARE v_id uuid := gen_random_uuid();
          v_row club.app_chat_messages%ROWTYPE;
          v_name text;
        BEGIN
          IF _channel IS NULL OR _channel NOT IN ('shared','players') THEN
            RAISE EXCEPTION 'chat_channel_invalid' USING ERRCODE='22023'; END IF;
          IF NOT club.mobile_chat_channel_allowed(_channel,_role) THEN
            RAISE EXCEPTION 'chat_channel_denied' USING ERRCODE='42501'; END IF;
          IF _organization NOT IN ('lefteria_fc','lefteria_fc_academy')
            OR _group IS NULL OR length(_group) NOT BETWEEN 1 AND 128
            OR _content IS NULL OR char_length(_content) NOT BETWEEN 1 AND 10000
            OR _content<>btrim(_content) OR _content ~ '[[:cntrl:]]' THEN
            RAISE EXCEPTION 'chat_invalid_message' USING ERRCODE='22023';
          END IF;
          -- The final INSERT repeats the roster check in the SAME SQL statement
          -- as the write. An invalid room cannot be created by supplying IDs.
          INSERT INTO club.app_chat_messages(id,organization_id,group_id,group_kind,
            sender_identity_id,content,channel)
          SELECT v_id,_organization,_group,
            CASE WHEN _organization='lefteria_fc' THEN 'team' ELSE 'academy_group' END,
            _actor,_content,_channel
          WHERE club.mobile_chat_channel_allowed(_channel,_role) AND EXISTS (SELECT 1 FROM jsonb_array_elements(
            club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups') AS entry(value)
            WHERE entry.value->>'organization_id'=_organization AND entry.value->>'id'=_group)
          RETURNING * INTO v_row;
          IF NOT FOUND THEN
            RAISE EXCEPTION 'chat_denied' USING ERRCODE='42501';
          END IF;
          SELECT i.display_name INTO v_name FROM identity.mobile_identities i WHERE i.id=_actor;
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,
            action,outcome,organization_id,reason_code)
          VALUES(gen_random_uuid(),'mobile',clock_timestamp(),_actor,
            'app.chat.message.send','succeeded',_organization,'group_message');
          RETURN jsonb_build_object('id',v_row.id,'organization_id',_organization,
            'group_id',_group,'channel',v_row.channel,'sender_id',_actor,'sender_name',v_name,
            'content',v_row.content,'created_at',v_row.created_at,
            'edited_at',NULL,'is_deleted',false,'version',1,'reactions','[]'::jsonb);
        END $chat_send$;

        REVOKE ALL ON FUNCTION club.send_mobile_chat_message(uuid,text,text,timestamptz,text,text,text,text) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.send_mobile_chat_message(
          _actor uuid,_phone text,_role text,_expires timestamptz,
          _organization text,_group text,_content text)
        RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $legacy_communication$
          SELECT club.send_mobile_chat_message(_actor,_phone,_role,_expires,_organization,_group,_content,'shared');
        $legacy_communication$;

        REVOKE ALL ON FUNCTION club.send_mobile_chat_message(uuid,text,text,timestamptz,text,text,text) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.mutate_mobile_chat_message(
          _actor uuid,_phone text,_role text,_expires timestamptz,
          _organization text,_group text,_message uuid,
          _expected_version bigint,_operation text,_content text,_channel text)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp
        AS $chat_mutate$
        DECLARE
          v_row club.app_chat_messages%ROWTYPE;
          v_name text;
        BEGIN
          IF _channel IS NULL OR _channel NOT IN ('shared','players') THEN
            RAISE EXCEPTION 'chat_channel_invalid' USING ERRCODE='22023'; END IF;
          IF NOT club.mobile_chat_channel_allowed(_channel,_role) THEN
            RAISE EXCEPTION 'chat_channel_denied' USING ERRCODE='42501'; END IF;
          IF _organization NOT IN ('lefteria_fc','lefteria_fc_academy')
            OR _group IS NULL OR length(_group) NOT BETWEEN 1 AND 128
            OR _message IS NULL OR _expected_version IS NULL OR _expected_version<1
            OR _operation IS NULL OR _operation NOT IN ('edit','delete')
            OR (_operation='edit' AND
              (_content IS NULL OR char_length(_content) NOT BETWEEN 1 AND 10000
               OR _content<>btrim(_content) OR _content ~ '[[:cntrl:]]'))
            OR (_operation='delete' AND _content IS NOT NULL) THEN
            RAISE EXCEPTION 'chat_mutation_invalid' USING ERRCODE='22023';
          END IF;

          -- UPDATE is the final authorization boundary, not an earlier HTTP
          -- preflight. Match current canonical group, room, sender, version
          -- and active row in the same SQL statement that mutates content.
          UPDATE club.app_chat_messages AS m
          SET content=CASE WHEN _operation='delete' THEN '' ELSE _content END,
              is_deleted=(_operation='delete'),
              edited_at=CASE WHEN _operation='edit' THEN clock_timestamp() ELSE m.edited_at END,
              version=m.version+1
          WHERE m.id=_message AND m.organization_id=_organization
            AND m.group_id=_group AND m.channel=_channel
              AND club.mobile_chat_channel_allowed(m.channel,_role) AND m.group_kind=CASE
              WHEN _organization='lefteria_fc' THEN 'team' ELSE 'academy_group' END
            AND m.sender_identity_id=_actor AND NOT m.is_deleted
            AND m.version=_expected_version
            AND EXISTS(SELECT 1 FROM jsonb_array_elements(
              club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups'
            ) AS scoped(group_row) WHERE scoped.group_row->>'organization_id'=_organization
              AND scoped.group_row->>'id'=_group)
          RETURNING * INTO v_row;

          IF NOT FOUND THEN
            -- Conflict is revealed only to the still-authorized room member
            -- and original author, not to guessed message IDs.
            IF EXISTS(SELECT 1 FROM club.app_chat_messages m
              WHERE m.id=_message AND m.organization_id=_organization
                AND m.group_id=_group AND m.channel=_channel
              AND club.mobile_chat_channel_allowed(m.channel,_role) AND m.sender_identity_id=_actor
                AND NOT m.is_deleted
                AND EXISTS(SELECT 1 FROM jsonb_array_elements(
                  club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups'
                ) AS scoped(group_row) WHERE scoped.group_row->>'organization_id'=_organization
                  AND scoped.group_row->>'id'=_group)) THEN
              RAISE EXCEPTION 'chat_message_stale' USING ERRCODE='40001';
            END IF;
            RAISE EXCEPTION 'chat_message_denied' USING ERRCODE='42501';
          END IF;

          IF _operation='delete' THEN
            DELETE FROM club.app_chat_reactions WHERE message_id=v_row.id;
          END IF;
          -- A message edit invalidates receipts for its old content version.
          DELETE FROM club.app_chat_read_receipts WHERE message_id=v_row.id;
          INSERT INTO club.app_chat_message_revisions(
            message_id,version,actor_identity_id,operation)
          VALUES(v_row.id,v_row.version,_actor,_operation);
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,
            action,outcome,organization_id,reason_code)
          VALUES(gen_random_uuid(),'mobile',clock_timestamp(),_actor,
            CASE WHEN _operation='edit' THEN 'app.chat.message.edit'
              ELSE 'app.chat.message.delete' END,
            'succeeded',_organization,'group_message');

          SELECT i.display_name INTO v_name FROM identity.mobile_identities i WHERE i.id=_actor;
          RETURN jsonb_build_object('id',v_row.id,'organization_id',_organization,
            'group_id',_group,'channel',v_row.channel,'sender_id',_actor,'sender_name',v_name,
            'content',v_row.content,'created_at',v_row.created_at,
            'edited_at',v_row.edited_at,'is_deleted',v_row.is_deleted,'version',v_row.version,
            'reactions',CASE WHEN v_row.is_deleted THEN '[]'::jsonb ELSE coalesce((SELECT jsonb_agg(jsonb_build_object(
              'emoji',counts.emoji,'count',counts.total,'mine',counts.mine
            ) ORDER BY counts.emoji COLLATE "C")
              FROM (SELECT reaction.emoji,count(*)::integer AS total,
                bool_or(reaction.actor_identity_id=_actor) AS mine
                FROM club.app_chat_reactions reaction
                WHERE reaction.message_id=v_row.id
                GROUP BY reaction.emoji) counts),'[]'::jsonb) END);
        END $chat_mutate$;

        REVOKE ALL ON FUNCTION club.mutate_mobile_chat_message(uuid,text,text,timestamptz,text,text,uuid,bigint,text,text,text) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.mutate_mobile_chat_message(
          _actor uuid,_phone text,_role text,_expires timestamptz,
          _organization text,_group text,_message uuid,
          _expected_version bigint,_operation text,_content text)
        RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $legacy_communication$
          SELECT club.mutate_mobile_chat_message(_actor,_phone,_role,_expires,_organization,_group,_message,_expected_version,_operation,_content,'shared');
        $legacy_communication$;

        REVOKE ALL ON FUNCTION club.mutate_mobile_chat_message(uuid,text,text,timestamptz,text,text,uuid,bigint,text,text) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.set_mobile_chat_reaction(
          _actor uuid,_phone text,_role text,_expires timestamptz,
          _organization text,_group text,_message uuid,_emoji text,_active boolean,_channel text)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp
        AS $reaction_change$
        DECLARE v_message uuid;
          v_changed integer;
          v_reactions jsonb;
        BEGIN
          IF _channel IS NULL OR _channel NOT IN ('shared','players') THEN
            RAISE EXCEPTION 'chat_channel_invalid' USING ERRCODE='22023'; END IF;
          IF NOT club.mobile_chat_channel_allowed(_channel,_role) THEN
            RAISE EXCEPTION 'chat_channel_denied' USING ERRCODE='42501'; END IF;
          IF _organization NOT IN ('lefteria_fc','lefteria_fc_academy')
            OR _group IS NULL OR length(_group) NOT BETWEEN 1 AND 128
            OR _message IS NULL OR _active IS NULL OR _emoji IS NULL
            OR _emoji NOT IN ('👍','❤️','😂','⚽','👏','🎉','🙏','🔥') THEN
            RAISE EXCEPTION 'invalid_reaction' USING ERRCODE='22023';
          END IF;
          -- Lock the exact live message before mutation. This serializes
          -- reactions with an author's deletion of the same message.
          SELECT m.id INTO v_message
          FROM club.app_chat_messages m
          WHERE m.id=_message AND m.organization_id=_organization
            AND m.group_id=_group AND m.channel=_channel
              AND club.mobile_chat_channel_allowed(m.channel,_role) AND NOT m.is_deleted
            AND m.group_kind=CASE WHEN _organization='lefteria_fc'
              THEN 'team' ELSE 'academy_group' END
            AND EXISTS(SELECT 1 FROM jsonb_array_elements(
              club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups'
            ) AS scoped(group_row)
            WHERE scoped.group_row->>'organization_id'=_organization
              AND scoped.group_row->>'id'=_group)
          FOR UPDATE OF m;
          IF NOT FOUND THEN
            RAISE EXCEPTION 'reaction_denied' USING ERRCODE='42501';
          END IF;
          -- Membership is resolved again within the guarded write, never
          -- from a client-supplied participant flag or stale UI directory.
          IF _active THEN
            INSERT INTO club.app_chat_reactions(
              message_id,actor_identity_id,emoji)
            SELECT m.id,_actor,_emoji
            FROM club.app_chat_messages m
            WHERE m.id=v_message AND m.organization_id=_organization
              AND m.group_id=_group AND m.channel=_channel
              AND club.mobile_chat_channel_allowed(m.channel,_role) AND NOT m.is_deleted
              AND EXISTS(SELECT 1 FROM jsonb_array_elements(
                club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups'
              ) AS scoped(group_row)
              WHERE scoped.group_row->>'organization_id'=_organization
                AND scoped.group_row->>'id'=_group)
            ON CONFLICT DO NOTHING;
          ELSE
            DELETE FROM club.app_chat_reactions r
            USING club.app_chat_messages m
            WHERE r.message_id=m.id AND r.actor_identity_id=_actor
              AND r.emoji=_emoji AND m.id=v_message
              AND m.organization_id=_organization AND m.group_id=_group AND m.channel=_channel
              AND club.mobile_chat_channel_allowed(m.channel,_role)
              AND NOT m.is_deleted
              AND EXISTS(SELECT 1 FROM jsonb_array_elements(
                club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups'
              ) AS scoped(group_row)
              WHERE scoped.group_row->>'organization_id'=_organization
                AND scoped.group_row->>'id'=_group);
          END IF;
          GET DIAGNOSTICS v_changed=ROW_COUNT;
          IF v_changed>0 THEN
            INSERT INTO audit.security_events(
              id,actor_realm,occurred_at,actor_identity_id,
              action,outcome,organization_id,reason_code)
            VALUES(gen_random_uuid(),'mobile',clock_timestamp(),_actor,
              CASE WHEN _active THEN 'app.chat.reaction.add'
                ELSE 'app.chat.reaction.remove' END,
              'succeeded',_organization,'group_message');
          END IF;
          SELECT coalesce((SELECT jsonb_agg(jsonb_build_object(
              'emoji',counts.emoji,'count',counts.total,'mine',counts.mine
            ) ORDER BY counts.emoji COLLATE "C")
              FROM (SELECT reaction.emoji,count(*)::integer AS total,
                bool_or(reaction.actor_identity_id=_actor) AS mine
                FROM club.app_chat_reactions reaction
                WHERE reaction.message_id=m.id
                GROUP BY reaction.emoji) counts),'[]'::jsonb) INTO v_reactions
          FROM club.app_chat_messages m WHERE m.id=v_message;
          RETURN jsonb_build_object(
            'message_id',v_message,'reactions',v_reactions);
        END $reaction_change$;

        REVOKE ALL ON FUNCTION club.set_mobile_chat_reaction(uuid,text,text,timestamptz,text,text,uuid,text,boolean,text) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.set_mobile_chat_reaction(
          _actor uuid,_phone text,_role text,_expires timestamptz,
          _organization text,_group text,_message uuid,_emoji text,_active boolean)
        RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $legacy_communication$
          SELECT club.set_mobile_chat_reaction(_actor,_phone,_role,_expires,_organization,_group,_message,_emoji,_active,'shared');
        $legacy_communication$;

        REVOKE ALL ON FUNCTION club.set_mobile_chat_reaction(uuid,text,text,timestamptz,text,text,uuid,text,boolean) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.ack_mobile_chat_read(
          _actor uuid,_phone text,_role text,_expires timestamptz,
          _organization text,_group text,_message uuid,_version bigint,_channel text)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp
        AS $ack_read$
        DECLARE v_id uuid;
        BEGIN
          IF _channel IS NULL OR _channel NOT IN ('shared','players') THEN
            RAISE EXCEPTION 'chat_channel_invalid' USING ERRCODE='22023'; END IF;
          IF NOT club.mobile_chat_channel_allowed(_channel,_role) THEN
            RAISE EXCEPTION 'chat_channel_denied' USING ERRCODE='42501'; END IF;
          IF _organization NOT IN ('lefteria_fc','lefteria_fc_academy')
             OR _group IS NULL OR length(_group) NOT BETWEEN 1 AND 128
             OR _message IS NULL OR _version IS NULL OR _version<1 THEN
            RAISE EXCEPTION 'receipt_invalid' USING ERRCODE='22023';
          END IF;
          -- Lock to serialize explicit acknowledgments against deletion.
          -- GET and message hydration NEVER call this function.
          SELECT m.id INTO v_id
          FROM club.app_chat_messages m
          WHERE m.id=_message AND m.version=_version AND m.organization_id=_organization
            AND m.group_id=_group AND m.channel=_channel
              AND club.mobile_chat_channel_allowed(m.channel,_role) AND NOT m.is_deleted
            AND m.sender_identity_id<>_actor
            AND m.group_kind=CASE WHEN _organization='lefteria_fc'
              THEN 'team' ELSE 'academy_group' END
            AND EXISTS(SELECT 1 FROM jsonb_array_elements(
              club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups'
            ) AS g(value) WHERE g.value->>'organization_id'=_organization
              AND g.value->>'id'=_group)
          FOR SHARE OF m;
          IF NOT FOUND THEN
            RAISE EXCEPTION 'receipt_denied' USING ERRCODE='42501';
          END IF;
          -- Final write repeats current-authority verification in this very
          -- INSERT statement. Conflicts are idempotent (first seen_at wins).
          INSERT INTO club.app_chat_read_receipts(message_id,reader_identity_id,message_version)
          SELECT m.id,_actor,m.version FROM club.app_chat_messages m
          WHERE m.id=v_id AND m.version=_version AND m.organization_id=_organization
            AND m.group_id=_group AND m.channel=_channel
              AND club.mobile_chat_channel_allowed(m.channel,_role) AND NOT m.is_deleted
            AND m.sender_identity_id<>_actor
            AND EXISTS(SELECT 1 FROM jsonb_array_elements(
              club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups'
            ) AS g(value) WHERE g.value->>'organization_id'=_organization
              AND g.value->>'id'=_group)
          ON CONFLICT DO NOTHING;
          RETURN jsonb_build_object('message_id',v_id,'seen',true,'version',_version);
        END $ack_read$;

        REVOKE ALL ON FUNCTION club.ack_mobile_chat_read(uuid,text,text,timestamptz,text,text,uuid,bigint,text) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.ack_mobile_chat_read(
          _actor uuid,_phone text,_role text,_expires timestamptz,
          _organization text,_group text,_message uuid,_version bigint)
        RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $legacy_communication$
          SELECT club.ack_mobile_chat_read(_actor,_phone,_role,_expires,_organization,_group,_message,_version,'shared');
        $legacy_communication$;

        REVOKE ALL ON FUNCTION club.ack_mobile_chat_read(uuid,text,text,timestamptz,text,text,uuid,bigint) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.read_mobile_chat_readers(
          _actor uuid,_phone text,_role text,_expires timestamptz,
          _organization text,_group text,_message uuid,_channel text)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp
        AS $readers$
        DECLARE v_readers jsonb;
        BEGIN
          IF _channel IS NULL OR _channel NOT IN ('shared','players') THEN
            RAISE EXCEPTION 'chat_channel_invalid' USING ERRCODE='22023'; END IF;
          IF NOT club.mobile_chat_channel_allowed(_channel,_role) THEN
            RAISE EXCEPTION 'chat_channel_denied' USING ERRCODE='42501'; END IF;
          IF _organization NOT IN ('lefteria_fc','lefteria_fc_academy')
             OR _group IS NULL OR length(_group) NOT BETWEEN 1 AND 128
             OR _message IS NULL THEN
            RAISE EXCEPTION 'receipt_invalid' USING ERRCODE='22023';
          END IF;
          -- A team manager can inspect ONLY a message they authored,
          -- while their currently selected organization and room access
          -- remain valid. Coaches/parents/players never get names.
          IF _role IS DISTINCT FROM 'management' OR NOT EXISTS(
            SELECT 1 FROM club.app_chat_messages m
            WHERE m.id=_message AND m.organization_id=_organization
              AND m.group_id=_group AND m.channel=_channel
              AND club.mobile_chat_channel_allowed(m.channel,_role) AND NOT m.is_deleted
              AND m.sender_identity_id=_actor
              AND m.group_kind=CASE WHEN _organization='lefteria_fc'
                THEN 'team' ELSE 'academy_group' END
              AND EXISTS(SELECT 1 FROM jsonb_array_elements(
                club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups'
              ) AS g(value) WHERE g.value->>'organization_id'=_organization
                AND g.value->>'id'=_group)) THEN
            RAISE EXCEPTION 'readers_denied' USING ERRCODE='42501';
          END IF;
          SELECT coalesce(jsonb_agg(jsonb_build_object('id',entry.id,'name',entry.display_name)
            ORDER BY entry.display_name COLLATE "C",entry.id),'[]'::jsonb)
            INTO v_readers
          FROM (SELECT i.id,i.display_name
            FROM club.app_chat_read_receipts receipt
            JOIN identity.mobile_identities i ON i.id=receipt.reader_identity_id
            WHERE receipt.message_id=_message
              AND receipt.message_version=(SELECT m.version FROM club.app_chat_messages m WHERE m.id=_message)
              AND club.mobile_chat_channel_allowed(_channel,i.role)
              AND club.is_current_mobile_chat_reader(i.id,_organization,_group)
            ORDER BY i.display_name COLLATE "C",i.id LIMIT 151) entry;
          IF jsonb_array_length(v_readers)>150 THEN
            RAISE EXCEPTION 'readers_limit' USING ERRCODE='54000';
          END IF;
          RETURN jsonb_build_object('readers',v_readers);
        END $readers$;

        REVOKE ALL ON FUNCTION club.read_mobile_chat_readers(uuid,text,text,timestamptz,text,text,uuid,text) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.read_mobile_chat_readers(
          _actor uuid,_phone text,_role text,_expires timestamptz,
          _organization text,_group text,_message uuid)
        RETURNS jsonb LANGUAGE sql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $legacy_communication$
          SELECT club.read_mobile_chat_readers(_actor,_phone,_role,_expires,_organization,_group,_message,'shared');
        $legacy_communication$;

        REVOKE ALL ON FUNCTION club.read_mobile_chat_readers(uuid,text,text,timestamptz,text,text,uuid) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.mobile_private_pair_allowed(
          _actor uuid,_phone text,_role text,_expires timestamptz,
          _other uuid,_organization text,_group text)
        RETURNS boolean LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $private_pair$
        DECLARE v_other identity.mobile_identities%ROWTYPE;
        BEGIN
          -- Players may participate only in a currently scoped staff conversation.
          IF _actor IS NULL OR _other IS NULL OR _actor=_other
             OR _role IS NULL OR _role NOT IN ('parent','player','coach','management')
             OR _organization NOT IN ('lefteria_fc','lefteria_fc_academy')
             OR _group IS NULL OR length(_group) NOT BETWEEN 1 AND 128 THEN
            RETURN false;
          END IF;
          SELECT * INTO v_other FROM identity.mobile_identities
            WHERE id=_other AND is_active AND role IN ('parent','player','coach','management');
          IF NOT FOUND THEN
            RETURN false;
          END IF;
          IF (_role='player' AND v_other.role NOT IN ('coach','management'))
            OR (v_other.role='player' AND _role NOT IN ('coach','management')) THEN RETURN false; END IF;
          IF _role='parent' AND v_other.role='parent' THEN
            RETURN EXISTS (
              SELECT 1 FROM club.family_team_conversation_links link
              JOIN identity.mobile_identities self ON self.id=_actor AND self.normalized_phone=_phone AND self.is_active AND self.role='parent'
              WHERE link.organization_id=_organization AND link.team_id=_group AND _expires>statement_timestamp()
                AND ((link.guardian_a=_actor AND link.guardian_b=_other) OR (link.guardian_b=_actor AND link.guardian_a=_other))
                AND EXISTS (SELECT 1 FROM club.mobile_family_child_teams(_actor,_phone,
                    CASE WHEN link.guardian_a=_actor THEN link.player_a ELSE link.player_b END) t
                  WHERE t.organization_id=_organization AND t.id=_group)
                AND EXISTS (SELECT 1 FROM club.mobile_family_child_teams(_other,v_other.normalized_phone,
                    CASE WHEN link.guardian_b=_other THEN link.player_b ELSE link.player_a END) t
                  WHERE t.organization_id=_organization AND t.id=_group));
          END IF;
          -- The inviter AND recipient must still belong to exactly this
          -- canonical FC/Academy group. A displayed contact/role is NOT
          -- a grant; the actual write repeats this guard.
          RETURN EXISTS(SELECT 1 FROM jsonb_array_elements(
            club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups'
          ) AS g(value)
            WHERE g.value->>'organization_id'=_organization
              AND g.value->>'id'=_group)
          AND EXISTS(SELECT 1 FROM jsonb_array_elements(
            club.read_mobile_chat_groups(v_other.id,v_other.normalized_phone,
              v_other.role,statement_timestamp()+interval '1 minute')->'groups'
          ) AS g(value)
            WHERE g.value->>'organization_id'=_organization
              AND g.value->>'id'=_group);
        EXCEPTION WHEN SQLSTATE '42501' OR SQLSTATE '55000' OR SQLSTATE '54000'
          THEN RETURN false;
        END $private_pair$;

        REVOKE ALL ON FUNCTION club.mobile_private_pair_allowed(uuid,text,text,timestamptz,uuid,text,text) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.read_mobile_private_contacts(
          _actor uuid,_phone text,_role text,_expires timestamptz,
          _organization text,_group text)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $private_contacts$
        DECLARE v_items jsonb;
        BEGIN
          IF _role NOT IN ('parent','coach','management') OR NOT EXISTS(
            SELECT 1 FROM jsonb_array_elements(
              club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups'
            ) AS g(value) WHERE g.value->>'organization_id'=_organization
              AND g.value->>'id'=_group) THEN
            RAISE EXCEPTION 'private_contact_denied' USING ERRCODE='42501';
          END IF;
          SELECT coalesce(jsonb_agg(jsonb_build_object(
            'id',contact.id,'name',contact.display_name,'role',contact.role)
            ORDER BY contact.display_name COLLATE "C",contact.id),'[]'::jsonb)
            INTO v_items
          FROM (SELECT i.id,i.display_name,i.role
            FROM identity.mobile_identities i
            WHERE i.id<>_actor AND i.is_active
              AND i.role IN ('parent','player','coach','management') AND NOT (_role='parent' AND i.role='parent')
              AND club.mobile_private_pair_allowed(
                _actor,_phone,_role,_expires,i.id,_organization,_group)
            ORDER BY i.display_name COLLATE "C",i.id LIMIT 101
          ) contact;
          IF jsonb_array_length(v_items)>100 THEN
            RAISE EXCEPTION 'private_directory_too_large' USING ERRCODE='54000';
          END IF;
          RETURN jsonb_build_object('contacts',v_items);
        END $private_contacts$;

        REVOKE ALL ON FUNCTION club.read_mobile_private_contacts(uuid,text,text,timestamptz,text,text) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.request_mobile_private_conversation(
          _actor uuid,_phone text,_role text,_expires timestamptz,
          _organization text,_group text,_recipient uuid)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $private_request$
        DECLARE v_conv club.app_private_conversations%ROWTYPE;
        BEGIN
          IF _role IS NULL OR _role='player' THEN
            RAISE EXCEPTION 'private_invite_denied' USING ERRCODE='42501'; END IF;
          IF _recipient IS NULL OR NOT club.mobile_private_pair_allowed(
               _actor,_phone,_role,_expires,_recipient,_organization,_group) THEN
            RAISE EXCEPTION 'private_invite_denied' USING ERRCODE='42501';
          END IF;
          INSERT INTO club.app_private_conversations(
            organization_id,context_group_id,requested_by,invited_identity_id)
          SELECT _organization,_group,_actor,_recipient
          WHERE club.mobile_private_pair_allowed(
            _actor,_phone,_role,_expires,_recipient,_organization,_group)
            AND NOT EXISTS(SELECT 1 FROM club.app_private_conversations previous
              WHERE previous.organization_id=_organization
                AND previous.context_group_id=_group
                AND _actor IN(previous.requested_by,previous.invited_identity_id)
                AND _recipient IN(previous.requested_by,previous.invited_identity_id)
                AND previous.status='declined'
                AND previous.updated_at>clock_timestamp()-interval '1 day')
          ON CONFLICT DO NOTHING
          RETURNING * INTO v_conv;
          IF NOT FOUND THEN
            SELECT * INTO v_conv FROM club.app_private_conversations existing
            WHERE existing.organization_id=_organization
              AND existing.context_group_id=_group
              AND existing.requested_by=_actor
              AND existing.invited_identity_id=_recipient
              AND existing.status='pending';
            IF NOT FOUND THEN
              RAISE EXCEPTION 'private_invitation_unavailable' USING ERRCODE='42501';
            END IF;
          ELSE
            INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,
              action,outcome,organization_id,reason_code)
            VALUES(gen_random_uuid(),'mobile',clock_timestamp(),_actor,
              'app.private.invitation.request','succeeded',_organization,'consent_required');
          END IF;
          RETURN club.private_conversation_json(v_conv,_actor);
        END $private_request$;

        REVOKE ALL ON FUNCTION club.request_mobile_private_conversation(uuid,text,text,timestamptz,text,text,uuid) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.read_mobile_private_conversations(
          _actor uuid,_phone text,_role text,_expires timestamptz)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $private_inbox$
        DECLARE v_items jsonb;
        BEGIN
          IF _role IS NULL OR _role NOT IN ('parent','player','coach','management') OR NOT EXISTS(
             SELECT 1 FROM jsonb_array_elements(
               club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups'
             ) g(value)) THEN
            RAISE EXCEPTION 'private_inbox_denied' USING ERRCODE='42501';
          END IF;
          SELECT coalesce(jsonb_agg(
            club.private_conversation_json(c,_actor)
            ORDER BY c.updated_at DESC,c.id DESC),'[]'::jsonb)
          INTO v_items FROM (SELECT conv.*
            FROM club.app_private_conversations conv
            LEFT JOIN club.app_private_conversation_views v
              ON v.conversation_id=conv.id AND v.viewer_identity_id=_actor
            WHERE conv.status IN ('pending','accepted')
              AND _actor IN (conv.requested_by,conv.invited_identity_id)
              AND club.mobile_private_pair_allowed(
                _actor,_phone,_role,_expires,
                CASE WHEN _actor=conv.requested_by
                  THEN conv.invited_identity_id ELSE conv.requested_by END,
                conv.organization_id,conv.context_group_id)
              AND (conv.status='pending' OR v.hidden_before IS NULL OR EXISTS(
                SELECT 1 FROM club.app_private_messages m
                WHERE m.conversation_id=conv.id AND m.created_at>v.hidden_before))
            ORDER BY conv.updated_at DESC,conv.id DESC LIMIT 101) c;
          IF jsonb_array_length(v_items)>100 THEN
            RAISE EXCEPTION 'private_inbox_too_large' USING ERRCODE='54000';
          END IF;
          RETURN jsonb_build_object('conversations',v_items);
        END $private_inbox$;

        REVOKE ALL ON FUNCTION club.read_mobile_private_conversations(uuid,text,text,timestamptz) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.read_mobile_private_unread_summary(
          _actor uuid,_phone text,_role text,_expires timestamptz)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $private_unread$
        DECLARE v_opted_out boolean;
          v_count integer;
        BEGIN
          IF _role IS NULL OR _role NOT IN ('parent','player','coach','management') OR NOT EXISTS(
            SELECT 1 FROM jsonb_array_elements(
              club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups') g(value)
          ) THEN RAISE EXCEPTION 'private_unread_denied' USING ERRCODE='42501'; END IF;
          SELECT coalesce(i.notification_preferences @> '{"messages":false}'::jsonb,false)
          INTO v_opted_out FROM identity.mobile_identities i
          WHERE i.id=_actor AND i.normalized_phone=_phone AND i.role=_role
            AND i.is_active AND _expires>statement_timestamp();
          IF NOT FOUND THEN RAISE EXCEPTION 'private_unread_denied' USING ERRCODE='42501'; END IF;
          IF v_opted_out THEN
            RETURN jsonb_build_object('unread_count',0,'enabled',false);
          END IF;
          WITH permitted AS MATERIALIZED (
            SELECT c.id,v.hidden_before FROM club.app_private_conversations c
            LEFT JOIN club.app_private_conversation_views v
              ON v.conversation_id=c.id AND v.viewer_identity_id=_actor
            WHERE c.status='accepted' AND _actor IN(c.requested_by,c.invited_identity_id)
              AND club.mobile_private_pair_allowed(_actor,_phone,_role,_expires,
                CASE WHEN _actor=c.requested_by THEN c.invited_identity_id
                  ELSE c.requested_by END,c.organization_id,c.context_group_id)
          )
          SELECT count(*)::integer INTO v_count FROM (
            SELECT 1 FROM permitted p JOIN club.app_private_messages m ON m.conversation_id=p.id
            WHERE NOT m.is_deleted AND m.sender_identity_id<>_actor
              AND (p.hidden_before IS NULL OR m.created_at>p.hidden_before)
              AND NOT EXISTS(SELECT 1 FROM club.app_private_read_receipts r
                WHERE r.message_id=m.id AND r.reader_identity_id=_actor
                  AND r.message_version=m.version)
            LIMIT 999
          ) unread;
          RETURN jsonb_build_object('unread_count',v_count,'enabled',true);
        END $private_unread$;

        REVOKE ALL ON FUNCTION club.read_mobile_private_unread_summary(uuid,text,text,timestamptz) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.read_mobile_chat_unread_summary(
          _actor uuid,_phone text,_role text,_expires timestamptz)
        RETURNS jsonb LANGUAGE plpgsql STABLE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp
        AS $unread$
        DECLARE v_groups jsonb;
          v_opted_out boolean;
          v_count integer;
        BEGIN
          -- Resolve canonical membership and live session, including selected
          -- management organization, even when the user has opted out.
          v_groups:=club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups';
          SELECT coalesce(i.notification_preferences @> '{"messages":false}'::jsonb,false)
          INTO v_opted_out
          FROM identity.mobile_identities i
          WHERE i.id=_actor AND i.normalized_phone=_phone AND i.role=_role
            AND i.is_active AND _expires>statement_timestamp();
          IF NOT FOUND THEN
            RAISE EXCEPTION 'chat_unread_denied' USING ERRCODE='42501';
          END IF;
          IF v_opted_out THEN
            RETURN jsonb_build_object('unread_count',0,'enabled',false);
          END IF;
          -- Count only unseen current versions, not own messages, deleted
          -- messages, or rooms no longer present in the live directory.
          -- A capped projection avoids returning message bodies or identities.
          SELECT count(*)::integer INTO v_count
          FROM (
            SELECT 1 FROM club.app_chat_messages m
            WHERE club.mobile_chat_channel_allowed(m.channel,_role)
              AND NOT m.is_deleted AND m.sender_identity_id<>_actor
              AND EXISTS(SELECT 1 FROM jsonb_array_elements(v_groups) g(value)
                WHERE g.value->>'organization_id'=m.organization_id
                  AND g.value->>'id'=m.group_id
                  AND g.value->>'kind'=m.group_kind)
              AND NOT EXISTS(SELECT 1 FROM club.app_chat_read_receipts r
                WHERE r.message_id=m.id AND r.reader_identity_id=_actor
                  AND r.message_version=m.version)
            LIMIT 999
          ) unread;
          RETURN jsonb_build_object('unread_count',v_count,'enabled',true);
        END $unread$;

        REVOKE ALL ON FUNCTION club.read_mobile_chat_unread_summary(uuid,text,text,timestamptz) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.read_mobile_notification_unread_summary(
          _actor uuid,_phone text,_role text,_expires timestamptz)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $summary$
        DECLARE v_groups jsonb;
          v_ann jsonb;
          v_group jsonb;
          v_private jsonb:=jsonb_build_object('unread_count',0,'enabled',false);
          v_ann_count integer;
          v_group_count integer;
          v_private_count integer;
        BEGIN
          -- Reuse the existing authorization boundary, including empty
          -- but valid roster directories and the selected management owner.
          v_groups:=club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups';
          v_ann:=club.read_mobile_app_notification_inbox(_actor,_phone,_role,_expires,0);
          v_group:=club.read_mobile_chat_unread_summary(_actor,_phone,_role,_expires);
          IF _role IN ('parent','player','coach','management') AND jsonb_array_length(v_groups)>0 THEN
            v_private:=club.read_mobile_private_unread_summary(_actor,_phone,_role,_expires);
          END IF;
          v_ann_count:=(v_ann->>'unread_count')::integer;
          v_group_count:=(v_group->>'unread_count')::integer;
          v_private_count:=(v_private->>'unread_count')::integer;
          -- No raw notification rows, names, IDs or message bodies in the
          -- summary. Preserve each destination's independent preference.
          RETURN jsonb_build_object(
            'announcements',jsonb_build_object('unread_count',v_ann_count,'enabled',(v_ann->>'enabled')::boolean),
            'group_messages',v_group,'private_messages',v_private,
            'unread_count',least(v_ann_count+v_group_count+v_private_count,999));
        END $summary$;

        REVOKE ALL ON FUNCTION club.read_mobile_notification_unread_summary(uuid,text,text,timestamptz) FROM PUBLIC;

        CREATE OR REPLACE FUNCTION club.read_mobile_notification_activity(
          _actor uuid,_phone text,_role text,_expires timestamptz,
          _kind text,_offset integer)
        RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER
        SET search_path=pg_catalog,pg_temp AS $activity$
        DECLARE v_groups jsonb;
          v_admin_enabled boolean;
          v_messages_enabled boolean;
          v_items jsonb;
          v_next integer;
        BEGIN
          IF _kind IS NULL OR _kind NOT IN ('all','announcement','group_message','private_message')
             OR _offset IS NULL OR _offset NOT BETWEEN 0 AND 100000 THEN
            RAISE EXCEPTION 'notification_activity_invalid' USING ERRCODE='22023';
          END IF;
          v_groups:=club.read_mobile_chat_groups(_actor,_phone,_role,_expires)->'groups';
          SELECT NOT coalesce(i.notification_preferences @> '{"administrative":false}'::jsonb,false),
                 NOT coalesce(i.notification_preferences @> '{"messages":false}'::jsonb,false)
          INTO v_admin_enabled,v_messages_enabled FROM identity.mobile_identities i
          WHERE i.id=_actor AND i.normalized_phone=_phone AND i.role=_role
            AND i.is_active AND _expires>statement_timestamp();
          IF NOT FOUND THEN RAISE EXCEPTION 'notification_activity_denied' USING ERRCODE='42501'; END IF;

          WITH rooms AS MATERIALIZED (
            SELECT g.value->>'organization_id' AS organization_id,
              g.value->>'id' AS group_id,g.value->>'kind' AS group_kind,
              g.value->>'name' AS group_name
            FROM jsonb_array_elements(v_groups) g(value)
          ), permitted_private AS MATERIALIZED (
            SELECT c.id,c.organization_id,c.context_group_id,v.hidden_before,
              c.requested_by,c.invited_identity_id
            FROM club.app_private_conversations c
            LEFT JOIN club.app_private_conversation_views v
              ON v.conversation_id=c.id AND v.viewer_identity_id=_actor
            WHERE _role IN ('parent','player','coach','management')
              AND v_messages_enabled AND _kind IN ('all','private_message')
              AND c.status='accepted' AND _actor IN(c.requested_by,c.invited_identity_id)
              AND EXISTS(SELECT 1 FROM rooms r WHERE r.organization_id=c.organization_id
                AND r.group_id=c.context_group_id)
              AND club.mobile_private_pair_allowed(_actor,_phone,_role,_expires,
                CASE WHEN _actor=c.requested_by THEN c.invited_identity_id
                  ELSE c.requested_by END,c.organization_id,c.context_group_id)
          ), activity AS (
            SELECT 'announcement'::text AS kind,a.id::text AS entity_id,
              a.organization_id::text AS organization_id,a.group_id::text AS group_id,
              NULL::uuid AS conversation_id,a.published_at AS occurred_at,
              a.title::text AS title,r.group_name AS group_name,NULL::text AS channel
            FROM club.app_announcement_notification_events e
            JOIN club.app_announcements a ON a.id=e.announcement_id
            JOIN rooms r ON r.organization_id=a.organization_id AND r.group_id=a.group_id
            WHERE v_admin_enabled AND _kind IN ('all','announcement') AND a.removed_at IS NULL AND club.mobile_announcement_audience_allowed(a.audience,_role)
              AND NOT EXISTS(SELECT 1 FROM club.app_announcement_read_receipts receipt
                WHERE receipt.announcement_id=a.id AND receipt.reader_identity_id=_actor)
            UNION ALL
            SELECT 'group_message',m.id::text,m.organization_id::text,m.group_id::text,
              NULL::uuid,coalesce(m.edited_at,m.created_at),NULL::text,r.group_name,m.channel
            FROM club.app_chat_messages m
            JOIN rooms r ON r.organization_id=m.organization_id AND r.group_id=m.group_id
              AND r.group_kind=m.group_kind
            WHERE v_messages_enabled AND _kind IN ('all','group_message')
              AND club.mobile_chat_channel_allowed(m.channel,_role)
              AND NOT m.is_deleted AND m.sender_identity_id<>_actor
              AND NOT EXISTS(SELECT 1 FROM club.app_chat_read_receipts receipt
                WHERE receipt.message_id=m.id AND receipt.reader_identity_id=_actor
                  AND receipt.message_version=m.version)
            UNION ALL
            SELECT 'private_message',m.id::text,c.organization_id::text,c.context_group_id::text,
              c.id,coalesce(m.edited_at,m.created_at),NULL::text,NULL::text,NULL::text
            FROM permitted_private c JOIN club.app_private_messages m ON m.conversation_id=c.id
            WHERE NOT m.is_deleted AND m.sender_identity_id<>_actor
              AND m.sender_identity_id IN(c.requested_by,c.invited_identity_id)
              AND (c.hidden_before IS NULL OR m.created_at>c.hidden_before)
              AND NOT EXISTS(SELECT 1 FROM club.app_private_read_receipts receipt
                WHERE receipt.message_id=m.id AND receipt.reader_identity_id=_actor
                  AND receipt.message_version=m.version)
          ), limited AS (
            SELECT * FROM activity ORDER BY occurred_at DESC,kind COLLATE "C",entity_id COLLATE "C"
            LIMIT 31 OFFSET _offset
          ), visible AS (
            SELECT * FROM limited ORDER BY occurred_at DESC,kind COLLATE "C",entity_id COLLATE "C" LIMIT 30
          )
          SELECT coalesce((SELECT jsonb_agg(jsonb_build_object(
            'kind',kind,'entity_id',entity_id,'organization_id',organization_id,
            'group_id',group_id,'conversation_id',conversation_id,'occurred_at',occurred_at,
            'title',title,'group_name',group_name,'channel',channel)
            ORDER BY occurred_at DESC,kind COLLATE "C",entity_id COLLATE "C") FROM visible),'[]'::jsonb),
            CASE WHEN (SELECT count(*) FROM limited)>30 AND _offset+30<=100000
              THEN _offset+30 ELSE NULL END
          INTO v_items,v_next;
          RETURN jsonb_build_object('items',v_items,'next_offset',v_next);
        END $activity$;

        REVOKE ALL ON FUNCTION club.read_mobile_notification_activity(uuid,text,text,timestamptz,text,integer) FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Use a reviewed forward migration to preserve targeted announcement visibility, player-channel history and private conversation consent.");
}
