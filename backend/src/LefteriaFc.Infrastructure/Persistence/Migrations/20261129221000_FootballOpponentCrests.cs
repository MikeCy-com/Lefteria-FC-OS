using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LefteriaFc.Infrastructure.Persistence.Migrations;

[DbContext(typeof(LefteriaDbContext))]
[Migration("20261129221000_FootballOpponentCrests")]
public sealed class FootballOpponentCrests : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $patch$
      DECLARE definition text;
      BEGIN
        SELECT pg_get_functiondef('club.read_admin_football_directory(text,text)'::regprocedure) INTO definition;
        IF strpos(definition,$old$'name',o.name,'is_active',o.is_active$old$)=0 THEN RAISE EXCEPTION 'football_read_crest_anchor_missing'; END IF;
        EXECUTE replace(definition,$old$'name',o.name,'is_active',o.is_active$old$,$new$'name',o.name,'crest_url',o.crest_url,'is_active',o.is_active$new$);
        SELECT pg_get_functiondef('club.create_admin_football_resource(text,text,text,jsonb)'::regprocedure) INTO definition;
        IF strpos(definition,'INSERT INTO club.football_opponents(id,organization_id,scope_id,name)')=0
          OR strpos(definition,'VALUES(v_id,_owner,v_scope,v_name);')=0
        THEN RAISE EXCEPTION 'football_write_crest_anchor_missing'; END IF;
        definition:=replace(definition,'INSERT INTO club.football_opponents(id,organization_id,scope_id,name)',
          'INSERT INTO club.football_opponents(id,organization_id,scope_id,name,crest_url)');
        definition:=replace(definition,'VALUES(v_id,_owner,v_scope,v_name);',
          'VALUES(v_id,_owner,v_scope,v_name,nullif(_data->>''crest_url'',''''));');
        EXECUTE definition;
      END $patch$;
      """);

    // Existing crest values are deliberately retained on downgrade.
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
      DO $patch$
      DECLARE definition text;
      BEGIN
        SELECT pg_get_functiondef('club.read_admin_football_directory(text,text)'::regprocedure) INTO definition;
        EXECUTE replace(definition,$new$'name',o.name,'crest_url',o.crest_url,'is_active',o.is_active$new$,$old$'name',o.name,'is_active',o.is_active$old$);
        SELECT pg_get_functiondef('club.create_admin_football_resource(text,text,text,jsonb)'::regprocedure) INTO definition;
        definition:=replace(definition,'INSERT INTO club.football_opponents(id,organization_id,scope_id,name,crest_url)',
          'INSERT INTO club.football_opponents(id,organization_id,scope_id,name)');
        EXECUTE replace(definition,'VALUES(v_id,_owner,v_scope,v_name,nullif(_data->>''crest_url'',''''));',
          'VALUES(v_id,_owner,v_scope,v_name);');
      END $patch$;
      """);
}
