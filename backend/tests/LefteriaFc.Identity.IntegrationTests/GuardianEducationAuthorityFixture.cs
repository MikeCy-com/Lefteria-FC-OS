using LefteriaFc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LefteriaFc.Identity.IntegrationTests;

// Synthetic upstream registration metadata only. The reviewed proof, OTP
// claim, derived Parent, tracked session and educational release are native.
internal sealed class GuardianEducationAuthorityFixture(string player,string phone,Guid owner,string adminDigest)
{
    private readonly Guid registration=Guid.NewGuid();
    private readonly Guid proofRequest=Guid.NewGuid();
    private readonly Guid releaseApproval=Guid.NewGuid();
    public string UnrelatedPlayer { get; }="ci-guardian-unrelated-"+Guid.NewGuid().ToString("N");

    public static async Task VerifyDatabaseAsync(LefteriaDbContext db)
    {
        FixtureConfiguration.ValidateConnection(db.Database.GetConnectionString(),"lefteria_tests");
        Check.True(await db.Database.SqlQuery<bool>($"""
            SELECT (current_database()={FixtureConfiguration.ExpectedDatabase} AND host(inet_server_addr())='127.0.0.1'
                AND inet_server_port()={FixtureConfiguration.ExpectedPort} AND current_user='lefteria_tests') AS "Value"
            """).SingleAsync(),"Guardian educational fixture refused a non-fixture server.");
    }

    public async Task SeedAsync(LefteriaDbContext db,Guid city,Guid site,Guid scope,string group,bool enableSharing=true)
    {
        await VerifyDatabaseAsync(db);
        Check.True(player.StartsWith("ci-training-player-",StringComparison.Ordinal)
            &&group.StartsWith("ci-training-group-",StringComparison.Ordinal)
            &&phone.StartsWith("999",StringComparison.Ordinal),"Guardian fixture requires exact synthetic inputs.");
        await using var tx=await db.Database.BeginTransactionAsync();
        Check.True(await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (SELECT 1 FROM club.players p
              JOIN club.academy_group_location_assignments a ON a.group_id=p.primary_academy_group_id
              JOIN identity.admin_organization_grants g ON g.organization_id=p.organization_id AND g.admin_account_id={owner}
              WHERE p.id={player} AND p.organization_id='lefteria_fc_academy' AND p.is_active
                AND a.group_id={group} AND a.city_id={city} AND a.location_id={site} AND a.scope_id={scope})
            AND NOT EXISTS (SELECT 1 FROM academy_intake.registration_placements WHERE player_id={player})
            AND NOT EXISTS (SELECT 1 FROM identity.mobile_identities WHERE normalized_phone={phone})
            AND NOT EXISTS (SELECT 1 FROM identity.academy_guardian_otp_claims WHERE normalized_phone={phone})
            AND NOT EXISTS (SELECT 1 FROM hub.training_educational_release_events)
            AND EXISTS (SELECT 1 FROM hub.training_delivery_release WHERE approved_by={owner} AND enabled
              AND educational_release_revision=0 AND NOT guardian_educational_sharing_enabled) AS "Value"
            """).SingleAsync(),"Guardian fixture mismatched the isolated child, proof, or release.");
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO club.players(id,organization_id,name,number,position,team_type,primary_academy_group_id,is_active,is_archived,is_transferred,has_explicit_picker_fields)
              VALUES({UnrelatedPlayer},'lefteria_fc_academy','Synthetic unrelated player',11,'Forward','Academy',{group},true,false,false,true);
            INSERT INTO academy_intake.registrations(id,organization_id,applicant_first_name,applicant_last_name,applicant_birth_date,
              guardian_name,guardian_relationship,guardian_phone,guardian_email,status,status_version,decided_at,decided_by,onboarded_player_id)
              VALUES({registration},'lefteria_fc_academy','Synthetic','Learner',
                ((clock_timestamp() AT TIME ZONE 'Asia/Nicosia')::date-interval '9 years')::date,
                'Synthetic Guardian','parent',{phone},'synthetic@example.invalid','approved',2,clock_timestamp(),{owner},{player});
            INSERT INTO academy_intake.registration_review_events(id,registration_id,actor_id,previous_status,next_status,status_version,reason_code)
              VALUES(gen_random_uuid(),{registration},{owner},'pending','approved',2,'synthetic_guardian_fixture');
            INSERT INTO academy_intake.registration_placements(registration_id,city_id,location_id,scope_id,group_id,player_id,enrolled_by)
              VALUES({registration},{city},{site},{scope},{group},{player},{owner});
            INSERT INTO academy_intake.registration_sealed_evidence(registration_id,encryption_key_id,evidence_ciphertext,evidence_sha256)
              VALUES({registration},'fixture-only',decode(repeat('00',32),'hex'),repeat('a',64));
            INSERT INTO academy_intake.registration_consents(registration_id,consent_kind,revision,granted,policy_version,evidence_digest)
              SELECT {registration},v,1,true,'fixture-v1',repeat('a',64)
              FROM unnest(ARRAY['participation','medical_authorization','privacy_notice','liability','financial']) AS kinds(v);
            """);
        var proof=await db.Database.SqlQuery<string>($"""
            SELECT identity.admin_academy_guardian_proof({adminDigest},'verify',jsonb_build_object(
              'registration_id',{registration},'phone',{phone},'proof_method','in_person_document',
              'case_reference','CI-GUARDIAN-'||{proofRequest}::text,'request_id',{proofRequest},'attested',true))->>'status' AS "Value"
            """).SingleAsync();
        Check.Equal("verified_proof",proof,"Native review did not recognize the synthetic original guardian proof.");
        Check.True(!await db.Database.SqlQuery<bool>($"""
            SELECT identity.has_current_guardian_phone_grant({phone}) AS "Value"
            """).SingleAsync(),"Original guardian became entitled before the OTP.");
        if(enableSharing)
        {
            var release=await db.Database.SqlQuery<bool>($"""
                SELECT (hub.admin_manage_training_educational_release({adminDigest},'update',0,false,true,{releaseApproval},true)
                  ->>'guardian_enabled')::boolean AS "Value"
                """).SingleAsync();
            Check.True(release,"Native guardian educational release did not activate inside the fixture.");
        }
        await tx.CommitAsync();
    }

    public async Task AssertTrackedOriginalParentAsync(LefteriaDbContext db)
    {
        Check.True(await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
              SELECT 1 FROM identity.mobile_identities i JOIN identity.training_mobile_sessions s ON s.identity_id=i.id
              JOIN identity.academy_guardian_otp_claims c ON c.normalized_phone=i.normalized_phone AND c.registration_id={registration}
              JOIN academy_intake.guardian_proof_reviews p ON p.registration_id=c.registration_id AND p.request_id={proofRequest}
              WHERE i.normalized_phone={phone} AND i.role='parent' AND i.is_active AND i.guardian_derived_parent
                AND p.player_id={player} AND p.status='verified_proof' AND c.confirmed_at>=p.reviewed_at
                AND s.generation>0 AND s.revoked_at IS NULL AND s.expires_at>clock_timestamp())
            AND NOT EXISTS (SELECT 1 FROM identity.mobile_record_links WHERE record_id IN ({player},{UnrelatedPlayer}) AND role='parent')
            AS "Value"
            """).SingleAsync(),"Real OTP did not create an exact tracked original Parent without a bare role link.");
    }

    public async Task<string> SummaryStateAsync(LefteriaDbContext db,Guid learner)
    {
        return await db.Database.SqlQuery<string>($"""
            SELECT jsonb_build_object(
                'learners',(SELECT count(*) FROM hub.training_learners WHERE academy_player_id={player}),
                'enrollments',(SELECT count(*) FROM hub.training_enrollments WHERE learner_id={learner}),
                'assignments',(SELECT count(*) FROM hub.training_learner_units WHERE learner_id={learner}),
                'lessons',(SELECT count(*) FROM hub.training_unit_lesson_completions c JOIN hub.training_learner_units u ON u.id=c.assignment_id WHERE u.learner_id={learner}),
                'assessments',(SELECT count(*) FROM hub.training_unit_assessments a JOIN hub.training_learner_units u ON u.id=a.assignment_id WHERE u.learner_id={learner}),
                'consent_decisions',(SELECT count(*) FROM hub.training_guardian_share_decisions WHERE registration_id={registration}),
                'sharing_enabled',(SELECT guardian_educational_sharing_enabled FROM hub.training_delivery_release WHERE approved_by={owner})
            )::text AS "Value"
            """).SingleAsync();
    }

    public async Task SetSportingIntakeAsync(LefteriaDbContext db,bool enabled)
    {
        await VerifyDatabaseAsync(db);
        // Only the isolated fixture can alter the default-off intake row.
        // Never enable the separate public statistics release.
        var changed=enabled
            ? await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE club.academy_sporting_control_release SET enabled=true,reviewed_by={owner},reviewed_at=clock_timestamp()
                WHERE id='guardian_staff' AND NOT enabled AND reviewed_by IS NULL AND reviewed_at IS NULL
                  AND EXISTS(SELECT 1 FROM identity.admin_accounts a JOIN identity.admin_organization_grants g
                    ON g.admin_account_id=a.id AND g.organization_id='lefteria_fc_academy'
                    WHERE a.id={owner} AND a.role='super_admin' AND a.is_active)
                """)
            : await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE club.academy_sporting_control_release SET enabled=false,reviewed_by=NULL,reviewed_at=NULL
                WHERE id='guardian_staff' AND enabled AND reviewed_by={owner}
                """);
        Check.Equal(1,changed,"Sporting fixture must use its own exact intake decision.");
    }

    public async Task RevokeProofAsync(LefteriaDbContext db)
    {
        await VerifyDatabaseAsync(db);
        var status=await db.Database.SqlQuery<string>($"""
            SELECT identity.admin_academy_guardian_proof({adminDigest},'revoke',
              jsonb_build_object('registration_id',{registration},'version',1))->>'status' AS "Value"
            """).SingleAsync();
        Check.Equal("revoked",status,"Native reviewer did not revoke the exact original guardian proof.");
    }

    // Runs inside the surrounding Academy fixture's disposable owner cleanup
    // transaction; no trigger may be left disabled if any delete fails.
    public async Task CleanupAsync(LefteriaDbContext db)
    {
        await VerifyDatabaseAsync(db);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE club.academy_sporting_control_release SET enabled=false,reviewed_by=NULL,reviewed_at=NULL
              WHERE id='guardian_staff' AND reviewed_by={owner};
            ALTER TABLE club.academy_sporting_publication_consents DISABLE TRIGGER sporting_consent_immutable;
            DELETE FROM club.academy_sporting_publication_consents d USING identity.mobile_identities i
              WHERE d.registration_id={registration} AND d.guardian_identity_id=i.id
                AND i.normalized_phone={phone} AND i.role='parent';
            ALTER TABLE club.academy_sporting_publication_consents ENABLE TRIGGER sporting_consent_immutable;
            ALTER TABLE hub.training_guardian_share_decisions DISABLE TRIGGER training_guardian_share_decision_immutable;
            DELETE FROM hub.training_guardian_share_decisions d USING identity.mobile_identities i
              WHERE d.registration_id={registration} AND d.guardian_identity_id=i.id
                AND i.normalized_phone={phone} AND i.role='parent';
            ALTER TABLE hub.training_guardian_share_decisions ENABLE TRIGGER training_guardian_share_decision_immutable;
            ALTER TABLE identity.academy_guardian_otp_claims DISABLE TRIGGER academy_guardian_otp_claims_immutable;
            DELETE FROM identity.academy_guardian_otp_claims WHERE registration_id={registration} AND normalized_phone={phone};
            ALTER TABLE identity.academy_guardian_otp_claims ENABLE TRIGGER academy_guardian_otp_claims_immutable;
            ALTER TABLE academy_intake.guardian_proof_review_events DISABLE TRIGGER guardian_proof_event_immutable;
            DELETE FROM academy_intake.guardian_proof_review_events WHERE registration_id={registration} AND actor_id={owner};
            ALTER TABLE academy_intake.guardian_proof_review_events ENABLE TRIGGER guardian_proof_event_immutable;
            ALTER TABLE academy_intake.guardian_proof_reviews DISABLE TRIGGER guardian_proof_review_immutable;
            DELETE FROM academy_intake.guardian_proof_reviews WHERE registration_id={registration}
              AND request_id={proofRequest} AND reviewed_by={owner} AND normalized_phone={phone} AND player_id={player};
            ALTER TABLE academy_intake.guardian_proof_reviews ENABLE TRIGGER guardian_proof_review_immutable;
            DELETE FROM academy_intake.placement_workflow_outbox o USING academy_intake.registration_placements p
              WHERE o.registration_id={registration} AND o.registration_id=p.registration_id
                AND o.organization_id='lefteria_fc_academy' AND o.organization_id=p.organization_id
                AND o.player_id={player} AND o.player_id=p.player_id AND o.group_id=p.group_id AND p.enrolled_by={owner}
                AND o.stage='welcome' AND o.delivery_state='blocked_verification'
                AND NOT o.consent_verified AND NOT o.provider_enabled;
            ALTER TABLE academy_intake.registration_placements DISABLE TRIGGER registration_placements_immutable;
            DELETE FROM academy_intake.registration_placements WHERE registration_id={registration} AND player_id={player} AND enrolled_by={owner};
            ALTER TABLE academy_intake.registration_placements ENABLE TRIGGER registration_placements_immutable;
            ALTER TABLE academy_intake.registration_review_events DISABLE TRIGGER review_events_append_only;
            DELETE FROM academy_intake.registration_review_events WHERE registration_id={registration} AND actor_id={owner};
            ALTER TABLE academy_intake.registration_review_events ENABLE TRIGGER review_events_append_only;
            ALTER TABLE academy_intake.registration_consents DISABLE TRIGGER consent_history_append_only;
            DELETE FROM academy_intake.registration_consents WHERE registration_id={registration} AND policy_version='fixture-v1';
            ALTER TABLE academy_intake.registration_consents ENABLE TRIGGER consent_history_append_only;
            DELETE FROM academy_intake.registration_sealed_evidence WHERE registration_id={registration} AND encryption_key_id='fixture-only';
            DELETE FROM academy_intake.registrations WHERE id={registration} AND onboarded_player_id={player}
              AND guardian_phone={phone} AND decided_by={owner};
            DELETE FROM club.players WHERE id={UnrelatedPlayer} AND organization_id='lefteria_fc_academy';
            ALTER TABLE hub.training_educational_release_events DISABLE TRIGGER training_educational_release_events_immutable;
            DELETE FROM hub.training_educational_release_events WHERE actor_id={owner} AND approval_reference={releaseApproval};
            ALTER TABLE hub.training_educational_release_events ENABLE TRIGGER training_educational_release_events_immutable;
            """);
    }
}
