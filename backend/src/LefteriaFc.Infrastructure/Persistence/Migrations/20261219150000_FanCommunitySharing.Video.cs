namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FanCommunitySharing
{
    private const string Video = """
      CREATE FUNCTION club.fan_social_video_current(_post uuid,_job uuid,_revision integer) RETURNS boolean
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      BEGIN
        PERFORM 1 FROM club.fan_community_posts p JOIN identity.mobile_identities i ON i.id=p.author_id
          WHERE p.id=_post AND p.video_id=_job AND p.revision=_revision AND p.deleted_at IS NULL
            AND i.role='fan' AND i.is_active AND club.fan_community_adult(i.id)
            AND NOT EXISTS(SELECT 1 FROM club.fan_network_members n WHERE n.identity_id=i.id AND n.state='suspended') FOR SHARE OF p,i;
        RETURN FOUND;
      END $f$;
      CREATE FUNCTION club.enqueue_fan_video(_sid uuid,_generation bigint,_id uuid,_phone text,_role text,_expires timestamptz,
        _post uuid,_version integer,_job uuid,_type text,_source bytea) RETURNS jsonb
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE p club.fan_community_posts%ROWTYPE;j club.fan_social_video_jobs%ROWTYPE;now_at timestamptz:=clock_timestamp();
      BEGIN
        PERFORM club.fan_social_session(_sid,_generation,_id,_phone,_role,_expires);
        IF NOT club.fan_community_adult(_id) OR EXISTS(SELECT 1 FROM club.fan_network_members WHERE identity_id=_id AND state='suspended')
          THEN RAISE EXCEPTION 'forbidden' USING ERRCODE='42501'; END IF;
        IF _job IS NULL OR _job='00000000-0000-0000-0000-000000000000' OR _type IS NULL OR _type NOT IN ('video/mp4','video/webm','video/quicktime')
          OR _source IS NULL OR octet_length(_source) NOT BETWEEN 1 AND 52428800 THEN RAISE EXCEPTION 'video' USING ERRCODE='22023'; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-social/post/'||_post::text,0));
        SELECT * INTO p FROM club.fan_community_posts WHERE id=_post AND author_id=_id AND deleted_at IS NULL FOR UPDATE;
        IF p.id IS NULL THEN RETURN NULL; END IF;
        SELECT * INTO j FROM club.fan_social_video_jobs WHERE id=_job;
        IF j.id IS NOT NULL THEN
          IF j.author_id=_id AND j.post_id=_post AND p.video_id=_job AND j.source_content_type=_type AND j.source_sha256=sha256(_source)
            THEN RETURN club.fan_social_post_view(p,_id); END IF;
          RAISE EXCEPTION 'conflict' USING ERRCODE='40001';
        END IF;
        IF p.revision IS DISTINCT FROM _version THEN RAISE EXCEPTION 'conflict' USING ERRCODE='40001'; END IF;
        PERFORM pg_advisory_xact_lock(1749624101,712);
        IF (SELECT count(*) FROM club.fan_social_video_jobs WHERE state IN ('quarantined','processing'))>=32
          OR (SELECT count(*) FROM club.fan_social_video_jobs WHERE author_id=_id AND state IN ('quarantined','processing'))>=3
          OR (SELECT count(*) FROM club.fan_social_video_jobs WHERE author_id=_id AND created_at>=now_at-interval '24 hours')>=8
          OR (SELECT count(*) FROM club.fan_social_video_results r JOIN club.fan_social_video_jobs v ON v.id=r.job_id WHERE v.author_id=_id)>=100
          OR (SELECT coalesce(sum(octet_length(mp4)),0) FROM club.fan_social_video_results)>2147483648
          THEN RAISE EXCEPTION 'quota' USING ERRCODE='P0429'; END IF;
        UPDATE club.fan_social_video_jobs SET state='discarded',lease_token=NULL,lease_expires_at=NULL,finished_at=now_at
          WHERE post_id=_post AND state<>'discarded';
        DELETE FROM club.fan_social_video_sources WHERE job_id IN(SELECT id FROM club.fan_social_video_jobs WHERE post_id=_post);
        DELETE FROM club.fan_social_video_results WHERE job_id IN(SELECT id FROM club.fan_social_video_jobs WHERE post_id=_post);
        INSERT INTO club.fan_social_video_jobs(id,post_id,author_id,post_revision,source_content_type,source_size,source_sha256)
          VALUES(_job,_post,_id,p.revision+1,_type,octet_length(_source),sha256(_source));
        INSERT INTO club.fan_social_video_sources VALUES(_job,_source);
        UPDATE club.fan_community_posts SET video_id=_job,revision=revision+1,changed_at=now_at,publication_state='draft',published_revision=NULL,published_at=NULL
          WHERE id=_post RETURNING * INTO p;
        INSERT INTO audit.security_events(id,actor_realm,occurred_at,actor_identity_id,device_session_id,action,outcome,reason_code)
          VALUES(gen_random_uuid(),'mobile',now_at,_id,_sid,'mobile.fan.social','succeeded','video_quarantine');
        RETURN club.fan_social_post_view(p,_id);
      END $f$;
      CREATE FUNCTION club.claim_fan_video()
      RETURNS TABLE(job_id uuid,lease uuid,source_bytes bytea,source_sha256 bytea,source_content_type text)
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE candidate record;j club.fan_social_video_jobs%ROWTYPE;data bytea;token uuid;
      BEGIN
        -- Post advisory lock is always acquired before the job lock, matching
        -- owner mutation and finish, so cancellation cannot deadlock a decoder.
        FOR candidate IN SELECT q.id,q.post_id FROM club.fan_social_video_jobs q
          WHERE q.state='quarantined' OR q.state='processing' AND q.lease_expires_at<=clock_timestamp()
          ORDER BY q.created_at,q.id LIMIT 100
        LOOP
          IF NOT pg_try_advisory_xact_lock(hashtextextended('fan-social/post/'||candidate.post_id::text,0)) THEN CONTINUE; END IF;
          SELECT q.* INTO j FROM club.fan_social_video_jobs q WHERE q.id=candidate.id
            AND (q.state='quarantined' OR q.state='processing' AND q.lease_expires_at<=clock_timestamp()) FOR UPDATE SKIP LOCKED;
          IF NOT FOUND THEN CONTINUE; END IF;
          IF NOT club.fan_social_video_current(j.post_id,j.id,j.post_revision) OR j.attempts>=3 THEN
            UPDATE club.fan_social_video_jobs SET state=CASE WHEN j.attempts>=3 THEN 'rejected' ELSE 'discarded' END,
              lease_token=NULL,lease_expires_at=NULL,finished_at=clock_timestamp() WHERE id=j.id;
            DELETE FROM club.fan_social_video_sources s WHERE s.job_id=j.id;
            CONTINUE;
          END IF;
          SELECT s.source_bytes INTO data FROM club.fan_social_video_sources s WHERE s.job_id=j.id;
          IF NOT FOUND OR octet_length(data)<>j.source_size OR sha256(data)<>j.source_sha256 THEN
            UPDATE club.fan_social_video_jobs SET state='rejected',lease_token=NULL,lease_expires_at=NULL,finished_at=clock_timestamp() WHERE id=j.id;
            DELETE FROM club.fan_social_video_sources s WHERE s.job_id=j.id;
            CONTINUE;
          END IF;
          token:=gen_random_uuid();
          UPDATE club.fan_social_video_jobs SET state='processing',attempts=attempts+1,lease_token=token,lease_expires_at=clock_timestamp()+interval '5 minutes'
            WHERE id=j.id;
          RETURN QUERY SELECT j.id,token,data,j.source_sha256,j.source_content_type;
          RETURN;
        END LOOP;
      END $f$;
      CREATE FUNCTION club.finish_fan_video(_job uuid,_lease uuid,_outcome text,_mp4 bytea,_thumbnail bytea,
        _duration_ms integer,_width integer,_height integer) RETURNS text
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $f$
      DECLARE j club.fan_social_video_jobs%ROWTYPE;post_ref uuid;final_state text;
      BEGIN
        SELECT post_id INTO post_ref FROM club.fan_social_video_jobs WHERE id=_job;
        IF post_ref IS NULL THEN RAISE EXCEPTION 'lease' USING ERRCODE='42501'; END IF;
        PERFORM pg_advisory_xact_lock(hashtextextended('fan-social/post/'||post_ref::text,0));
        SELECT * INTO j FROM club.fan_social_video_jobs WHERE id=_job AND state='processing' AND lease_token=_lease
          AND lease_expires_at>clock_timestamp() FOR UPDATE;
        IF NOT FOUND OR j.lease_expires_at<=clock_timestamp() THEN RAISE EXCEPTION 'lease' USING ERRCODE='42501'; END IF;
        IF _outcome IS NULL OR _outcome NOT IN ('ready','retry','rejected') THEN RAISE EXCEPTION 'outcome' USING ERRCODE='22023'; END IF;
        IF _outcome='ready' THEN
          IF _mp4 IS NULL OR octet_length(_mp4) NOT BETWEEN 12 AND 26214400 OR substring(_mp4 FROM 5 FOR 4)<>decode('66747970','hex')
            OR _thumbnail IS NULL OR octet_length(_thumbnail) NOT BETWEEN 4 AND 1048576 OR substring(_thumbnail FROM 1 FOR 2)<>decode('ffd8','hex')
            OR substring(_thumbnail FROM octet_length(_thumbnail)-1 FOR 2)<>decode('ffd9','hex')
            OR _duration_ms IS NULL OR _duration_ms NOT BETWEEN 1 AND 60000 OR _width IS NULL OR _width NOT BETWEEN 2 AND 1920
            OR _height IS NULL OR _height NOT BETWEEN 2 AND 1920 THEN RAISE EXCEPTION 'result' USING ERRCODE='22023'; END IF;
        ELSIF _mp4 IS NOT NULL OR _thumbnail IS NOT NULL OR _duration_ms IS NOT NULL OR _width IS NOT NULL OR _height IS NOT NULL
          THEN RAISE EXCEPTION 'result' USING ERRCODE='22023'; END IF;
        IF NOT club.fan_social_video_current(j.post_id,j.id,j.post_revision) THEN final_state:='discarded';
        ELSIF _outcome='retry' THEN final_state:=CASE WHEN j.attempts<3 THEN 'quarantined' ELSE 'rejected' END;
        ELSE final_state:=_outcome; END IF;
        IF final_state='ready' THEN
          PERFORM pg_advisory_xact_lock(1749624101,712);
          IF (SELECT coalesce(sum(octet_length(mp4)),0) FROM club.fan_social_video_results)+octet_length(_mp4)>2147483648
            OR (SELECT count(*) FROM club.fan_social_video_results r JOIN club.fan_social_video_jobs v ON v.id=r.job_id WHERE v.author_id=j.author_id)>=100
            THEN final_state:='rejected';
          ELSE INSERT INTO club.fan_social_video_results VALUES(_job,_mp4,_thumbnail,_duration_ms,_width,_height); END IF;
        END IF;
        UPDATE club.fan_social_video_jobs SET state=final_state,lease_token=NULL,lease_expires_at=NULL,
          finished_at=CASE WHEN final_state='quarantined' THEN NULL ELSE clock_timestamp() END WHERE id=_job;
        IF final_state<>'quarantined' THEN DELETE FROM club.fan_social_video_sources WHERE job_id=_job; END IF;
        RETURN final_state;
      END $f$;
      """;
}
