namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FanCommunitySharing
{
    private const string Network = """
      CREATE FUNCTION club.fan_social_targets(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,_expires timestamptz,
        _action text,_kind text,_target text,_query text,_view text,_offset integer,_linked boolean)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE result jsonb;eligible boolean;existing uuid;
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        IF _action IN ('player_links','link_player') THEN
          IF _action='link_player' THEN
            IF _linked IS NULL OR _target IS NULL THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
            PERFORM pg_advisory_xact_lock(hashtextextended('fan-social/player/'||_target,0));
            IF _linked THEN
              IF club.fan_social_owns_player(_id,_target) IS NOT TRUE THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
              SELECT fan_id INTO existing FROM club.fan_social_player_links WHERE player_id=_target FOR UPDATE;
              IF existing IS NOT NULL AND existing<>_id THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
              INSERT INTO club.fan_social_player_links VALUES(_target,_id,clock_timestamp()) ON CONFLICT(player_id) DO NOTHING;
            ELSE DELETE FROM club.fan_social_player_links WHERE player_id=_target AND fan_id=_id; END IF;
            INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,reason_code)
              VALUES(gen_random_uuid(),'mobile',clock_timestamp(),_id,_sid,'mobile.fan.social','succeeded',CASE WHEN _linked THEN 'player_link' ELSE 'player_unlink' END);
            RETURN jsonb_build_object('updated',true);
          END IF;
          SELECT jsonb_build_object('items',coalesce(jsonb_agg(jsonb_build_object('player_id',p.id,'name',d.data_json->>'name',
            'linked',EXISTS(SELECT 1 FROM club.fan_social_player_links l WHERE l.player_id=p.id AND l.fan_id=_id)) ORDER BY d.data_json->>'name',p.id),'[]'::jsonb))
            INTO result FROM club.players p JOIN public_sections.current c ON c.id='current'
            JOIN public_sections.documents d ON d.snapshot_version=c.snapshot_version AND d.kind='player' AND d.id=p.id AND d.organization_id=p.organization_id
            WHERE club.fan_social_owns_player(_id,p.id);
          RETURN result;
        END IF;
        IF _action IN ('follow','unfollow') THEN
          IF _kind IS NULL OR _kind NOT IN ('fan','official','player') OR _target IS NULL OR length(_target) NOT BETWEEN 1 AND 128
            THEN RAISE EXCEPTION 'target' USING ERRCODE='22023'; END IF;
          IF _kind='fan' THEN
            IF NOT pg_input_is_valid(_target,'uuid') THEN RAISE EXCEPTION 'target' USING ERRCODE='22023'; END IF;
            RETURN club.fan_network_relation(_sid,_generation,_id,_phone,_role,_expires,_action,_target::uuid);
          END IF;
          IF _action='follow' AND (_kind='official' AND _target NOT IN ('lefteria_fc','lefteria_fc_academy') OR
            _kind='player' AND club.fan_social_player_eligible(_target) IS NOT TRUE) THEN RETURN NULL; END IF;
          PERFORM pg_advisory_xact_lock(hashtextextended('fan-network/'||_id::text,0));
          IF _action='follow' THEN
            IF EXISTS(SELECT 1 FROM club.fan_social_target_follows WHERE fan_id=_id AND kind=_kind AND target_id=_target)
              THEN RETURN jsonb_build_object('updated',true); END IF;
            IF NOT EXISTS(SELECT 1 FROM club.fan_social_target_follows WHERE fan_id=_id AND kind=_kind AND target_id=_target) THEN
              IF (SELECT count(*) FROM audit.security_events WHERE actor_identity_id=_id
                AND action IN ('mobile.fan.relation','mobile.fan.social') AND reason_code IN ('follow','follow_target')
                AND occurred_at>=clock_timestamp()-interval '1 hour')>=40 THEN RAISE EXCEPTION 'rate' USING ERRCODE='P0429'; END IF;
              INSERT INTO club.fan_social_target_follows VALUES(_id,_kind,_target,clock_timestamp());
            END IF;
          ELSE DELETE FROM club.fan_social_target_follows WHERE fan_id=_id AND kind=_kind AND target_id=_target; END IF;
          INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,reason_code)
            VALUES(gen_random_uuid(),'mobile',clock_timestamp(),_id,_sid,'mobile.fan.social','succeeded',_action||'_target');
          RETURN jsonb_build_object('updated',true);
        END IF;
        IF _action IS DISTINCT FROM 'list' OR _kind IS NULL OR _kind NOT IN ('all','fan','official','player')
          OR _view IS NULL OR _view NOT IN ('discover','following') OR _offset IS NULL OR _offset NOT BETWEEN 0 AND 10000
          OR _query IS NULL OR length(_query)>64 THEN RAISE EXCEPTION 'input' USING ERRCODE='22023'; END IF;
        eligible:=club.fan_network_active(_id);
        IF eligible AND _kind IN ('all','fan') THEN
          -- Preserve existing rate/eligibility controls for member discovery.
          PERFORM club.fan_network_page(_sid,_generation,_id,_phone,_role,_expires,'discover',_query,NULL,0);
        END IF;
        WITH candidates AS(
          SELECT 'fan'::text kind,n.member_id::text id,p.handle,p.display_name,p.bio,NULL::text avatar_url,NULL::text organization_id,
            n.member_id,coalesce(o.state,'none') relationship,n.allow_follows AND eligible can_follow,
            ((SELECT messaging_enabled FROM club.fan_network_policy WHERE singleton) AND n.allow_messages AND me.allow_messages
              AND o.state='active' AND i.state='active') IS TRUE can_message
          FROM club.fan_network_members n JOIN club.fan_community_profiles p ON p.identity_id=n.identity_id
          JOIN club.fan_network_members me ON me.identity_id=_id
          LEFT JOIN club.fan_network_follows o ON o.sender=_id AND o.recipient=n.identity_id
          LEFT JOIN club.fan_network_follows i ON i.sender=n.identity_id AND i.recipient=_id
          WHERE _kind IN ('all','fan') AND eligible AND n.identity_id<>_id AND club.fan_network_active(n.identity_id)
            AND NOT club.fan_network_hidden(_id,n.identity_id) AND (_view='following' AND o.state='active' OR _view='discover' AND n.discoverable)
          UNION ALL
          SELECT 'official',o.id,NULL,o.name,'Επίσημη σελίδα της ΛΕΥΤΕΡΙΑΣ',NULL,o.id,NULL,
            CASE WHEN f.fan_id IS NULL THEN 'none' ELSE 'active' END,true,false
          FROM (VALUES('lefteria_fc','ΛΕΥΤΕΡΙΑ FC'),('lefteria_fc_academy','ΛΕΥΤΕΡΙΑ FC ACADEMY')) o(id,name)
          LEFT JOIN club.fan_social_target_follows f ON f.fan_id=_id AND f.kind='official' AND f.target_id=o.id
          WHERE _kind IN ('all','official') AND (_view='discover' OR f.fan_id IS NOT NULL)
          UNION ALL
          SELECT 'player',p.id,NULL,d.data_json->>'name',coalesce(d.data_json->>'position',''),d.data_json->>'photo_url',p.organization_id,
            CASE WHEN club.fan_social_owns_player(l.fan_id,p.id) THEN n.member_id END,
            CASE WHEN f.fan_id IS NULL THEN 'none' ELSE 'active' END,true,false
          FROM club.players p JOIN public_sections.current c ON c.id='current'
          JOIN public_sections.documents d ON d.snapshot_version=c.snapshot_version AND d.kind='player' AND d.id=p.id AND d.organization_id=p.organization_id
          LEFT JOIN club.fan_social_target_follows f ON f.fan_id=_id AND f.kind='player' AND f.target_id=p.id
          LEFT JOIN club.fan_social_player_links l ON l.player_id=p.id LEFT JOIN club.fan_network_members n ON n.identity_id=l.fan_id
          WHERE _kind IN ('all','player') AND club.fan_social_player_eligible(p.id) AND (_view='discover' OR f.fan_id IS NOT NULL)
            AND (l.fan_id IS NULL OR NOT club.fan_network_hidden(_id,l.fan_id))
        ),page AS(SELECT candidates.*,row_number() OVER(ORDER BY kind,display_name,id) rn FROM candidates
          WHERE _query='' OR strpos(lower(coalesce(handle,'')||' '||display_name),lower(_query))>0
          ORDER BY kind,display_name,id OFFSET _offset LIMIT 21)
        SELECT jsonb_build_object('items',coalesce(jsonb_agg(to_jsonb(page)-'rn' ORDER BY rn) FILTER(WHERE rn<=_offset+20),'[]'::jsonb),
          'next_offset',CASE WHEN count(*)>20 AND _offset<10000 THEN _offset+20 END) INTO result FROM page;
        RETURN result;
      END $f$;
      """;
}
