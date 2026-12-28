namespace LefteriaFc.Infrastructure.Persistence.Migrations;

public sealed partial class FootVersScanAnchors
{
    private const string Registration = """
      -- Fit relative camera centres in capture order to a horizontal ENU plane.
      -- Camera Y points down. Only accept an upright, non-reflected similarity
      -- when both triangles have width beyond the measured GPS uncertainty.
      -- 3x4 row-major transform, east/north metres and height relative to the
      -- first camera plane. NULL preserves the unregistered cloud for review.
      CREATE FUNCTION footvers.fit_scan(_anchors float8[],_cameras jsonb) RETURNS float8[]
      LANGUAGE plpgsql IMMUTABLE STRICT SET search_path=pg_catalog,pg_temp AS $fit$
      DECLARE
        centres float8[]; u float8[]; v float8[]; up_axis float8[]; distance float8; along float8; width float8;
        v1 float8; v2 float8; v3 float8; radius float8; local_xy point[]; geo point[]; mean_local point;
        mean_geo point; delta point; factor point:=point(0,0); energy float8:=0; offset_xy point;
        east float8[]; north float8[]; height float8[]; origin float8[]:=ARRAY[0.,0.,0.]::float8[];
      BEGIN
        IF jsonb_typeof(_cameras)<>'array' OR octet_length(_cameras::text)>512
          THEN RAISE EXCEPTION 'invalid cameras' USING ERRCODE='22023'; END IF;
        IF jsonb_array_length(_cameras)<>9 OR EXISTS(SELECT 1 FROM jsonb_array_elements(_cameras) n
          WHERE jsonb_typeof(n)<>'number') THEN RAISE EXCEPTION 'invalid cameras' USING ERRCODE='22023'; END IF;
        IF EXISTS(SELECT 1 FROM jsonb_array_elements_text(_cameras) n WHERE abs(n::numeric)>100)
          THEN RAISE EXCEPTION 'invalid cameras' USING ERRCODE='22023'; END IF;
        centres:=ARRAY(SELECT round(n::numeric,8)::float8 FROM jsonb_array_elements_text(_cameras) n);
        u:=ARRAY[centres[4]-centres[1],centres[5]-centres[2],centres[6]-centres[3]];
        v:=ARRAY[centres[7]-centres[1],centres[8]-centres[2],centres[9]-centres[3]];
        distance:=sqrt(u[1]^2+u[2]^2+u[3]^2);
        IF distance<.045 THEN RETURN NULL; END IF;
        FOR i IN 1..3 LOOP u[i]:=u[i]/distance; END LOOP;
        along:=u[1]*v[1]+u[2]*v[2]+u[3]*v[3];
        FOR i IN 1..3 LOOP v[i]:=v[i]-along*u[i]; END LOOP;
        width:=sqrt(v[1]^2+v[2]^2+v[3]^2);
        IF width<greatest(.02,.08*distance) THEN RETURN NULL; END IF;
        FOR i IN 1..3 LOOP v[i]:=v[i]/width; END LOOP;
        up_axis:=ARRAY[u[2]*v[3]-u[3]*v[2],u[3]*v[1]-u[1]*v[3],u[1]*v[2]-u[2]*v[1]];
        IF abs(up_axis[2])<.90 THEN RETURN NULL; END IF;
        IF up_axis[2]>0 THEN
          FOR i IN 1..3 LOOP up_axis[i]:=-up_axis[i]; v[i]:=-v[i]; END LOOP;
          width:=-width;
        END IF;
        local_xy:=ARRAY[point(0,0),point(distance,0),point(along,width)];
        geo:=ARRAY[point(_anchors[1],_anchors[2]),point(_anchors[4],_anchors[5]),point(_anchors[7],_anchors[8])];
        radius:=greatest(_anchors[3],_anchors[6],_anchors[9]);
        v1:=geo[1]<->geo[2]; v2:=geo[1]<->geo[3]; v3:=geo[2]<->geo[3];
        IF least(v1,v2,v3)<greatest(2.,3*radius) OR
          width*((_anchors[4]-_anchors[1])*(_anchors[8]-_anchors[2])-(_anchors[5]-_anchors[2])*(_anchors[7]-_anchors[1]))
          <=abs(width)*greatest(v1,v2,v3)*greatest(.75,2*radius) THEN RETURN NULL; END IF;

        -- PostgreSQL point multiplication is complex multiplication. Minimise
        -- the squared error over all three observations without shearing the cloud.
        mean_local:=(local_xy[2]+local_xy[3])/point(3,0);
        mean_geo:=(geo[1]+geo[2]+geo[3])/point(3,0);
        FOR i IN 1..3 LOOP
          delta:=local_xy[i]-mean_local;
          factor:=factor+(geo[i]-mean_geo)*point(delta[0],-delta[1]);
          energy:=energy+delta[0]^2+delta[1]^2;
        END LOOP;
        factor:=factor/point(energy,0);
        offset_xy:=mean_geo-factor*mean_local;
        FOR i IN 1..3 LOOP
          IF (geo[i] <-> (offset_xy+factor*local_xy[i])) > least(.10*greatest(v1,v2,v3),greatest(.35,_anchors[3*i]))
            THEN RETURN NULL; END IF;
        END LOOP;
        FOR i IN 1..3 LOOP
          east[i]:=factor[0]*u[i]-factor[1]*v[i];
          north[i]:=factor[1]*u[i]+factor[0]*v[i];
          height[i]:=sqrt(factor[0]^2+factor[1]^2)*up_axis[i];
          origin[1]:=origin[1]-east[i]*centres[i];
          origin[2]:=origin[2]-north[i]*centres[i];
          origin[3]:=origin[3]-height[i]*centres[i];
        END LOOP;
        RETURN east||(origin[1]+offset_xy[0])||north||(origin[2]+offset_xy[1])||height||origin[3];
      END $fit$;
      REVOKE ALL ON FUNCTION footvers.fit_scan(float8[],jsonb) FROM PUBLIC;

      -- A fragment can cover more than one 50 m cell. Bin transformed
      -- observations in the FVW1 district, ignoring isolated outliers. Never
      -- clamp points outside the surveyed rectangle to the nearest edge.
      CREATE FUNCTION footvers.scan_coverage(_points jsonb,_pose float8[]) RETURNS smallint[]
      LANGUAGE sql IMMUTABLE STRICT SET search_path=pg_catalog,pg_temp AS $coverage$
        WITH xyz AS (
          SELECT (p->>0)::float8 x,(p->>1)::float8 y,(p->>2)::float8 z FROM jsonb_array_elements(_points) p
        ), projected AS (
          SELECT x*_pose[1]+y*_pose[2]+z*_pose[3]+_pose[4] AS east,
                 x*_pose[5]+y*_pose[6]+z*_pose[7]+_pose[8] AS north FROM xyz
        ), occupied AS (
          SELECT (floor((north+700)/50)*28+floor((east+700)/50))::smallint AS cell
            FROM projected WHERE east>=-700 AND east<700 AND north>=-700 AND north<700
            GROUP BY 1 HAVING count(DISTINCT (east,north))>=3
        )
        SELECT array_agg(cell ORDER BY cell) FROM occupied
      $coverage$;
      REVOKE ALL ON FUNCTION footvers.scan_coverage(jsonb,float8[]) FROM PUBLIC;

      CREATE OR REPLACE FUNCTION footvers_worker.finish(_site text,_token uuid,_status text,_points jsonb) RETURNS boolean
      LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $finish$
      DECLARE scan uuid; result boolean; payload jsonb:=_points; cameras jsonb; locate boolean;
        pose float8[]; cells smallint[];
      BEGIN
        -- Legacy workers may still return a plain point array. They cannot
        -- accidentally register an unposed cloud. Never give a worker a GPS fix.
        IF jsonb_typeof(_points)='object' THEN
          IF _status IS DISTINCT FROM 'ready' OR _points-ARRAY['points','cameras']<>'{}'::jsonb
            OR jsonb_typeof(_points->'cameras') IS DISTINCT FROM 'array'
            OR jsonb_typeof(_points->'points') IS DISTINCT FROM 'array'
            THEN RAISE EXCEPTION 'invalid reconstruction' USING ERRCODE='22023'; END IF;
          payload:=_points->'points';
          cameras:=_points->'cameras';
          SELECT location_enabled INTO locate FROM footvers.world_scan_pilot
            WHERE site=_site AND enabled AND reconstruction_enabled FOR UPDATE;
          IF locate THEN
            SELECT scan_id INTO scan FROM footvers.world_reconstructions
              WHERE lease_token=_token AND site=_site AND anchors IS NOT NULL;
          END IF;
        END IF;
        result:=footvers.finish_relative(_site,_token,_status,payload);
        IF result AND scan IS NOT NULL THEN
          SELECT footvers.fit_scan(anchors,cameras) INTO pose FROM footvers.world_reconstructions
            WHERE scan_id=scan AND site=_site AND state='ready';
          cells:=footvers.scan_coverage(payload,pose);
          IF cells IS NOT NULL THEN
            UPDATE footvers.world_reconstructions SET registration=pose,covered_tiles=cells
              WHERE scan_id=scan AND site=_site AND state='ready';
          END IF;
        END IF;
        RETURN result;
      END $finish$;
      """;
}
