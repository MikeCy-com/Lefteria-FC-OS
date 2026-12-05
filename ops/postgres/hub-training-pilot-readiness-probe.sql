-- Session-local, owner-run curriculum coverage probe for a disposable database.
-- The result covers curriculum only, not learner eligibility, feature release,
-- external delivery, or staging readiness. No persistent schema or business data
-- changes. The canonical approval lookup takes share locks, so invoke in an
-- ordinary rollback transaction, not a PostgreSQL READ ONLY transaction.
CREATE FUNCTION pg_temp.training_pilot_readiness(
    _policy integer,
    _band text,
    _locale text,
    _position text,
    _audience text
)
RETURNS TABLE(unit_number integer, ready boolean)
LANGUAGE plpgsql VOLATILE SECURITY INVOKER
SET search_path = pg_catalog, pg_temp
AS $probe$
DECLARE
    checked_at timestamptz;
BEGIN
    IF (_policy > 0
        AND _band IN ('U6', 'U8', 'U10', 'U12', 'U14', 'U16', 'U18')
        AND _locale IN ('el', 'en')
        AND _position IN ('all', 'goalkeeper', 'defender', 'fullback', 'midfielder', 'winger', 'striker')
        AND (_audience = 'academy_player'
            OR (_audience = 'fan_player' AND _position = 'all'))) IS NOT TRUE THEN
        RETURN QUERY SELECT slot.n, false FROM generate_series(1, 4) AS slot(n) ORDER BY slot.n;
        RETURN;
    END IF;

    checked_at := clock_timestamp();
    IF NOT EXISTS (
        SELECT 1
        FROM hub.training_age_policies AS policy
        JOIN identity.admin_accounts AS reviewer ON reviewer.id = policy.reviewed_by
        JOIN identity.admin_organization_grants AS academy
            ON academy.admin_account_id = reviewer.id AND academy.organization_id = 'lefteria_fc_academy'
        WHERE policy.version = _policy
            AND policy.enabled
            AND (checked_at AT TIME ZONE 'Asia/Nicosia')::date BETWEEN policy.season_start AND policy.season_end
            AND policy.reviewed_at <= checked_at
            AND reviewer.is_active AND reviewer.role = 'super_admin' AND NOT reviewer.invite_pending
            AND (_audience = 'academy_player' OR policy.fan_enrollment_enabled)
            -- Uniqueness and the 6..18 bounds guarantee all 13 distinct ages.
            AND (SELECT count(*) FROM hub.training_age_policy_bands AS bands WHERE bands.policy_version = _policy) = 13
            AND EXISTS (SELECT 1 FROM hub.training_age_policy_bands AS bands
                        WHERE bands.policy_version = _policy AND bands.age_band = _band)
    ) THEN
        RETURN QUERY SELECT slot.n, false FROM generate_series(1, 4) AS slot(n) ORDER BY slot.n;
        RETURN;
    END IF;

    RETURN QUERY
        SELECT slot.n, hub.current_training_unit_version(_policy, _band, _locale, _position, slot.n) IS NOT NULL
        FROM generate_series(1, 4) AS slot(n)
        ORDER BY slot.n;
END
$probe$;
