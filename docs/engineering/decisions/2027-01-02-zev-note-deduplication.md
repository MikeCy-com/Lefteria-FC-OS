# Repeated ZEV knowledge notes

The knowledge library has room for 500 entries and 20,000 audit events. A second save of the same lesson with a fresh ID consumed both budgets. The admin client verifies the ID and revision it requested. The research importer also uses its chosen ID as a foreign key. Returning another record's ID could invalidate either operation.

## Compatibility

Migration `20270102120000_ZevKnowledgeNoteDuplicates` adds a partial PostgreSQL hash index and a trigger on inserts into `zev.brain_knowledge`. The trigger checks full text after the hash lookup. It rejects a repeated first-revision draft or reviewed note only when the creator, scope, title, body, source URL, state and expiry match exactly. It uses the existing HTTP 409 conflict response. The caller can refresh the library to see the original. No alternate ID or new approval is issued.

The existing control row serializes saves. Updating its tuple version also prevents a waiting writer at Repeatable Read from relying on a stale snapshot. A competing transaction can receive the same conflict response and should refresh. Edits, archived notes, platform task assignments, research imports, review requirements and historical duplicates retain their existing behavior. The trigger runs with the caller's privileges. There are no new role grants or worker connections.

This prevents future duplicate writes to a bounded library. The index adds a small storage cost. No historical text, audit event or reference is removed.

## Verification and recovery

Use the repository's isolated integration suite. `ZevBrainChecks` covers access denial, writer locking, distinct sources and scopes, UUID and revision checks, review transitions and transactionally reversing and reapplying this migration over preexisting duplicates. `ZevResearchChecks` covers research imports. A separate local two-connection trial on disposable PostgreSQL 18.7 observed one committed note and one event after competing saves at both Read Committed and Repeatable Read.

Apply the migration through the normal reviewed EF release process. The API does not migrate at startup. At this migration's tip, its rollback removes only the trigger, function and index. After a later migration, use a reviewed forward correction limited to those objects. Validate that note IDs, revisions and event counts are unchanged through recovery. No data rewrite or grant change is required.
