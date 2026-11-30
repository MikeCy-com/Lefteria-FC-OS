using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

/// <summary>Allow assigned coaches to submit structured private drill drafts
/// through the same quota, ownership and exact-version review boundaries.</summary>
[DbContext(typeof(LefteriaDbContext))]
[Migration("20261130083000_CoachStructuredDrillProposals")]
public sealed class CoachStructuredDrillProposals : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      -- Clone the audited submission functions with an extra explicit content
      -- argument. The original signatures remain available for old clients.
      DO $patch$
      DECLARE definition text;target regprocedure;old_columns text;new_columns text;old_values text;new_values text;
      BEGIN
        FOREACH target IN ARRAY ARRAY[
          'club.submit_coach_drill_proposal(text,uuid,text,text,text,integer,text,text)'::regprocedure,
          'club.submit_linked_coach_drill_proposal(text,uuid,uuid,integer,text,text,text,text,text,integer,text,text)'::regprocedure
        ] LOOP
          SELECT pg_get_functiondef(target) INTO definition;
          IF target='club.submit_coach_drill_proposal(text,uuid,text,text,text,integer,text,text)'::regprocedure THEN
            old_columns:='instructions,status,version)';
            new_columns:='instructions,status,version,coaching_content)';
            old_values:=$old$_instructions,'draft',1)$old$;
            new_values:=$new$_instructions,'draft',1,_content)$new$;
            definition:=replace(definition,'club.submit_coach_drill_proposal(', 'club.submit_coach_drill_proposal_content(');
          ELSE
            old_columns:='instructions,status,version,difficulty,variant_of,variant_base_version)';
            new_columns:='instructions,status,version,difficulty,variant_of,variant_base_version,coaching_content)';
            old_values:=$old$CASE WHEN _kind='variant' THEN _base_version ELSE NULL END)$old$;
            new_values:=$new$CASE WHEN _kind='variant' THEN _base_version ELSE NULL END,_content)$new$;
            definition:=replace(definition,'club.submit_linked_coach_drill_proposal(', 'club.submit_linked_coach_drill_proposal_content(');
          END IF;
          IF strpos(definition,old_columns)=0 OR strpos(definition,old_values)=0
            OR strpos(definition,'_instructions text)')=0
            OR strpos(definition,'FROM club.require_drill_proposal_coach(_digest);')=0
            THEN RAISE EXCEPTION 'coach_structured_drill_anchor_missing'; END IF;
          definition:=replace(definition,'_instructions text)','_instructions text, _content jsonb)');
          definition:=replace(definition,'FROM club.require_drill_proposal_coach(_digest);',
            $new$FROM club.require_drill_proposal_coach(_digest);
            IF NOT club.valid_drill_coaching_content(_content) THEN
              RAISE EXCEPTION 'drill_structured_content_invalid' USING ERRCODE='22023'; END IF;$new$);
          definition:=replace(definition,old_columns,new_columns);
          definition:=replace(definition,old_values,new_values);
          EXECUTE definition;
        END LOOP;
      END $patch$;
      -- Explicit structured revisions may remove the final coaching field.
      -- Use an internal provenance bit rather than treating an empty object
      -- as a legacy proposal with no supplied coaching data.
      ALTER TABLE club.academy_coach_drill_proposals ADD COLUMN structured_content_supplied boolean NOT NULL DEFAULT false;
      DO $patch$
      DECLARE definition text;target regprocedure;anchor text:='VALUES(_id,v_actor,_kind,_base,_base_version)';
      BEGIN
        target:='club.submit_linked_coach_drill_proposal_content(text,uuid,uuid,integer,text,text,text,text,text,integer,text,text,jsonb)'::regprocedure;
        SELECT pg_get_functiondef(target) INTO definition;
        IF strpos(definition,anchor)=0 OR strpos(definition,'proposal_kind,base_drill_id,base_version)')=0
          THEN RAISE EXCEPTION 'structured_proposal_provenance_anchor_missing'; END IF;
        definition:=replace(definition,'proposal_kind,base_drill_id,base_version)','proposal_kind,base_drill_id,base_version,structured_content_supplied)');
        EXECUTE replace(definition,anchor,'VALUES(_id,v_actor,_kind,_base,_base_version,true)');
        SELECT pg_get_functiondef('club.apply_coach_drill_revision(text,uuid,integer,integer)'::regprocedure) INTO definition;
        anchor:=$old$CASE WHEN v_candidate.coaching_content='{}'::jsonb THEN coaching_content ELSE v_candidate.coaching_content END$old$;
        IF strpos(definition,anchor)=0 THEN RAISE EXCEPTION 'structured_revision_apply_anchor_missing'; END IF;
        EXECUTE replace(definition,anchor,$new$CASE WHEN NOT v_proposal.structured_content_supplied AND v_candidate.coaching_content='{}'::jsonb THEN coaching_content ELSE v_candidate.coaching_content END$new$);
      END $patch$;
      REVOKE ALL ON FUNCTION club.submit_coach_drill_proposal_content(text,uuid,text,text,text,integer,text,text,jsonb),
        club.submit_linked_coach_drill_proposal_content(text,uuid,uuid,integer,text,text,text,text,text,integer,text,text,jsonb) FROM PUBLIC;
      """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new System.NotSupportedException("Preserve structured coach proposal history using forward recovery.");
}
