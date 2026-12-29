using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261228075000_FootVersHeldMeetups")]
public sealed class FootVersHeldMeetups : Migration
{
    protected override void Up(MigrationBuilder builder)
    {
        builder.Sql(Eligibility);
        builder.Sql(Snapshot);
        builder.Sql(Reply);
    }

    private const string Eligibility = """
      -- A campaign still needs its own unreversed, settled quote even for
      -- private withdrawal. This predicate alone never authorizes delivery.
      CREATE FUNCTION club.footvers_unreversed_credit(_placement club.footvers_campaigns,_invoice bytea)
      RETURNS boolean LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $credit$
        SELECT EXISTS(
          SELECT 1 FROM club.footvers_payment_credits e
          WHERE e.club_id=(_placement).club_id AND e.business_id=(_placement).business_id
            AND e.campaign_id=(_placement).id AND e.kind=(_placement).kind AND e.days=(_placement).days
            AND e.amount_cents=(_placement).amount_cents AND e.currency='EUR' AND e.invoice_digest=_invoice
            AND CASE (_placement).state WHEN 'quoted' THEN e.quote_revision=(_placement).revision
              WHEN 'active' THEN e.quote_revision=(_placement).revision-1 ELSE false END
            AND NOT EXISTS(SELECT 1 FROM club.footvers_payment_reversals r
              WHERE r.club_id=e.club_id AND r.payment_digest=e.payment_digest))
      $credit$;

      -- Settlement, sponsored pages, venue selection, positive replies and
      -- alert eligibility all continue through the complete payment gate.
      CREATE OR REPLACE FUNCTION club.footvers_credit_matches(_placement club.footvers_campaigns,_invoice bytea)
      RETURNS boolean LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $match$
        SELECT EXISTS(SELECT 1 FROM club.footvers_payment_window((_placement).club_id)
          WHERE paid_delivery_until IS NOT NULL) AND club.footvers_unreversed_credit(_placement,_invoice)
      $match$;

      -- Private to current participants. A later listing for the same
      -- business must not revive invitations from a different campaign.
      CREATE FUNCTION club.footvers_can_withdraw_meetup(_club text,_actor uuid,_item club.footvers_meetups)
      RETURNS boolean LANGUAGE sql STABLE SET search_path=pg_catalog,pg_temp AS $withdraw$
        SELECT (_item).club_id=_club AND _actor IN ((_item).sender_id,(_item).recipient_id)
          AND (_item).starts_at>clock_timestamp()
          AND club.footvers_friends((_item).sender_id,(_item).recipient_id) AND EXISTS(
            SELECT 1 FROM club.footvers_businesses b JOIN club.footvers_campaigns c
              ON c.club_id=b.club_id AND c.business_id=b.id
            JOIN club.footvers_settlements s ON s.club_id=c.club_id AND s.campaign_id=c.id AND s.amount_cents=c.amount_cents
            WHERE b.club_id=_club AND b.id=(_item).business_id AND b.state='approved'
              AND c.kind='listing' AND c.state='active' AND c.starts_at<=least((_item).created_at,statement_timestamp())
              AND c.expires_at>(_item).starts_at AND s.currency='EUR'
              AND club.footvers_unreversed_credit(c,s.invoice_digest)
              AND club.fan_network_active(b.owner_id)
              AND NOT club.fan_network_hidden((_item).sender_id,b.owner_id)
              AND NOT club.fan_network_hidden((_item).recipient_id,b.owner_id))
      $withdraw$;
      REVOKE ALL ON FUNCTION club.footvers_unreversed_credit(club.footvers_campaigns,bytea),
        club.footvers_credit_matches(club.footvers_campaigns,bytea),
        club.footvers_can_withdraw_meetup(text,uuid,club.footvers_meetups) FROM PUBLIC;
      """;

    private const string Snapshot = """
      CREATE OR REPLACE FUNCTION club.footvers_snapshot(_club text,_id uuid,_sid uuid,_generation bigint,
        _listings boolean,_ads boolean,_meetups boolean,_presence boolean)
      RETURNS jsonb LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $snapshot$
      DECLARE content jsonb; deadline timestamptz; held jsonb;
      BEGIN
        PERFORM 1 FROM club.footvers_payment_checkpoints WHERE club_id=_club FOR SHARE;
        SELECT paid_delivery_until INTO deadline FROM club.footvers_payment_window(_club);
        content:=club.footvers_snapshot_content(_club,_id,_sid,_generation,_listings,_ads,_meetups,_presence);
        IF deadline IS NULL AND _meetups AND _listings THEN
          -- Build from an explicit allowlist. No business identifier, name,
          -- address, coordinates, owner, campaign or finance details.
          SELECT jsonb_agg(to_jsonb(m) ORDER BY m.starts_at,m.id) INTO held FROM (
            SELECT i.id,n.member_id,p.display_name,i.starts_at,i.recipient_id=_id incoming,i.state
            FROM club.footvers_meetups i
            JOIN club.fan_network_members n
              ON n.identity_id=CASE WHEN i.sender_id=_id THEN i.recipient_id ELSE i.sender_id END
            JOIN club.fan_community_profiles p ON p.identity_id=n.identity_id
            WHERE i.club_id=_club AND _id IN (i.sender_id,i.recipient_id)
              AND i.starts_at>clock_timestamp() AND i.state IN ('pending','accepted')
              AND club.footvers_can_withdraw_meetup(_club,_id,i)
            ORDER BY i.starts_at,i.id LIMIT 100) m;
          content:=content || jsonb_build_object('meetups','[]'::jsonb);
        END IF;
        IF deadline IS DISTINCT FROM (SELECT paid_delivery_until FROM club.footvers_payment_window(_club))
          THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
        RETURN content || jsonb_build_object('paid_delivery_until',deadline,'held_meetups',coalesce(held,'[]'::jsonb));
      END $snapshot$;
      REVOKE ALL ON FUNCTION club.footvers_snapshot(text,uuid,uuid,bigint,boolean,boolean,boolean,boolean) FROM PUBLIC;
      """;

    private const string Reply = """
      CREATE OR REPLACE FUNCTION club.footvers_meeting(_club text,_actor uuid,_action text,_body jsonb)
      RETURNS boolean LANGUAGE plpgsql VOLATILE SET search_path=pg_catalog,pg_temp AS $meeting$
      DECLARE key_id uuid:=(_body->>'id')::uuid; peer uuid; venue uuid; due timestamptz;
        existing club.footvers_meetups%ROWTYPE; choice text:=_body->>'decision'; next_state text;
        withdrawing boolean:=_action='reply' AND coalesce(choice IN ('decline','cancel'),false);
      BEGIN
        IF _action='invite' THEN
          SELECT identity_id INTO peer FROM club.fan_network_members WHERE member_id=(_body->>'member_id')::uuid;
          venue:=(_body->>'business_id')::uuid; due:=(_body->>'starts_at')::timestamptz;
        ELSIF _action='reply' THEN
          SELECT CASE WHEN sender_id=_actor THEN recipient_id ELSE sender_id END,business_id,starts_at
            INTO peer,venue,due FROM club.footvers_meetups
            WHERE id=key_id AND club_id=_club AND _actor IN (sender_id,recipient_id);
        ELSE RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;

        PERFORM club.footvers_lock_pair(_actor,peer);
        IF club.footvers_friends(_actor,peer) IS NOT TRUE THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        -- Revocation locks the same page before cancelling affected invitations.
        PERFORM 1 FROM club.footvers_businesses WHERE id=venue AND club_id=_club FOR SHARE;
        -- Invitation and acceptance still require full delivery eligibility.
        -- Check withdrawals against the locked invitation below.
        IF NOT FOUND OR (NOT withdrawing AND (club.footvers_venue(_club,venue,due,_actor) IS NOT TRUE
          OR club.footvers_venue(_club,venue,due,peer) IS NOT TRUE))
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        SELECT * INTO existing FROM club.footvers_meetups WHERE id=key_id AND club_id=_club FOR UPDATE;
        IF _action='invite' THEN
          IF FOUND THEN
            IF existing.sender_id=_actor AND existing.recipient_id=peer AND existing.starts_at=due
              AND existing.business_id=venue THEN RETURN false; END IF;
            RAISE EXCEPTION 'conflict' USING ERRCODE='40001';
          END IF;
          IF due IS NULL OR due<=clock_timestamp() OR due>clock_timestamp()+interval '720 hours'
            THEN RAISE EXCEPTION 'invalid' USING ERRCODE='22023'; END IF;
          IF (SELECT count(*) FROM club.footvers_meetups WHERE sender_id=_actor AND club_id=_club
            AND created_at>=clock_timestamp()-interval '1 hour')>=12 OR
            (SELECT count(*) FROM club.footvers_meetups WHERE sender_id=_actor AND recipient_id=peer AND club_id=_club
            AND created_at>=clock_timestamp()-interval '24 hours')>=4
            THEN RAISE EXCEPTION 'limit' USING ERRCODE='P0429'; END IF;
          INSERT INTO club.footvers_meetups(id,club_id,business_id,sender_id,recipient_id,starts_at)
            VALUES(key_id,_club,venue,_actor,peer,due);
          RETURN true;
        END IF;
        IF NOT FOUND OR existing.starts_at<=clock_timestamp() OR _actor NOT IN (existing.sender_id,existing.recipient_id)
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF existing.business_id<>venue OR existing.starts_at<>due
            OR peer NOT IN (existing.sender_id,existing.recipient_id)
            OR (withdrawing AND club.footvers_can_withdraw_meetup(_club,_actor,existing) IS NOT TRUE)
          THEN RAISE EXCEPTION 'denied' USING ERRCODE='42501'; END IF;
        IF existing.state='pending' AND existing.recipient_id=_actor AND choice IN ('accept','decline')
          THEN next_state:=CASE choice WHEN 'accept' THEN 'accepted' ELSE 'declined' END;
        ELSIF choice='cancel' AND (existing.state='accepted' OR (existing.state='pending' AND existing.sender_id=_actor))
          THEN next_state:='cancelled';
        ELSE RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
        UPDATE club.footvers_meetups SET state=next_state,updated_at=clock_timestamp() WHERE id=key_id AND club_id=_club;
        RETURN true;
      END $meeting$;
      REVOKE ALL ON FUNCTION club.footvers_meeting(text,uuid,text,jsonb) FROM PUBLIC;

      -- No table or record changes. Refuse an inconsistent pre-existing
      -- owner, definer or search path before exposing the new projection.
      DO $verify$
      BEGIN
        IF EXISTS(SELECT 1 FROM pg_proc WHERE oid IN (
            'club.footvers_unreversed_credit(club.footvers_campaigns,bytea)'::regprocedure,
            'club.footvers_credit_matches(club.footvers_campaigns,bytea)'::regprocedure,
            'club.footvers_can_withdraw_meetup(text,uuid,club.footvers_meetups)'::regprocedure,
            'club.footvers_snapshot(text,uuid,uuid,bigint,boolean,boolean,boolean,boolean)'::regprocedure,
            'club.footvers_meeting(text,uuid,text,jsonb)'::regprocedure)
          AND (prosecdef OR proowner<>(SELECT relowner FROM pg_class WHERE oid='club.footvers_meetups'::regclass)
            OR replace(coalesce(array_to_string(proconfig,','),''),' ','')<>'search_path=pg_catalog,pg_temp'))
          THEN RAISE EXCEPTION 'footvers_private_meetup_helper_invalid'; END IF;
      END $verify$;
      """;

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
      -- Pause meetups and repair forward without reverting a participant's withdrawal.
      DO $protect$ BEGIN RAISE EXCEPTION 'footvers_held_meetups_requires_forward_recovery'; END $protect$;
      """);
}
