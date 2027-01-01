-- Disposable CI database only. Read object names, never application rows.
WITH tables AS (
    SELECT c.oid, (n.nspname || '.' || c.relname) COLLATE "C" AS name
    FROM pg_catalog.pg_class c
    JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
    WHERE c.relkind IN ('r', 'p') AND n.nspname !~ '^pg_' AND n.nspname <> 'information_schema'
      AND (n.nspname, c.relname) <> ('public', '__EFMigrationsHistory')
), pairs AS (
    SELECT DISTINCT src.name AS origin, dst.name AS target
    FROM pg_catalog.pg_constraint k
    JOIN tables src ON src.oid = k.conrelid
    JOIN tables dst ON dst.oid = k.confrelid
    WHERE k.contype = 'f'
)
SELECT json_build_object(
    'tables', (SELECT json_agg(name ORDER BY name) FROM tables),
    'relationships', (SELECT json_agg(json_build_array(origin, target) ORDER BY origin, target) FROM pairs)
);
