using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LefteriaFc.Application.CalendarImport;
using LefteriaFc.Application.MobileAuth;
using LefteriaFc.Application.Roster;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Domain.Organizations;
using LefteriaFc.Infrastructure.ClubCalendar;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    private async Task CalendarEndToEndAsync()
    {
        var accounts=AccountImportFixture.Create(database,calendarScenario:true);
        await using(var initial=database.CreateContext())
            Check.True(!await initial.MobileIdentities.AnyAsync()&&!await initial.AdminAccounts.AnyAsync()&&!await initial.RosterImportStates.AnyAsync()&&
                !await initial.StaffRelationshipImportStates.AnyAsync()&&!await initial.CalendarImportStates.AnyAsync()&&!await initial.CalendarItems.AnyAsync(),
                "Calendar end-to-end scenario must run first against the empty guarded fixture.");
        try
        {
            await database.AssertCalendarEmptyMigrationRecoveryAsync();
            await database.ApplyRosterAsync(accounts.Roster);await database.ApplyStaffAsync(accounts.Staff);await database.ApplyAccountsAsync(accounts);
            var input=CalendarDatabaseFixture.Create(accounts);
            Check.Equal(0,input.Plan.QuarantinedRows,"Clean calendar fixture unexpectedly quarantined source rows.");
            using var player=Client();using var parent=Client();using var coach=Client();using var management=Client();using var fan=Client();
            await LoginAsync(player,accounts.PlayerPhone,"player");await LoginAsync(parent,accounts.ParentPhone,"parent");
            await LoginAsync(coach,accounts.StaffPhone,"coach");await LoginAsync(management,accounts.StaffPhone,"management");await LoginAsync(fan,accounts.PlayerPhone,"fan");
            // Every /api/mobile response, including a failed authorization,
            // contains private auth context and must never be cached by an
            // intermediary, browser history, or a shared proxy.
            using(var authorized=await parent.GetAsync("/api/mobile/auth/me"))
            {
                Check.Equal(200,(int)authorized.StatusCode,"Mobile profile cache-policy probe failed.");
                Check.True(authorized.Headers.CacheControl?.Private==true &&
                    authorized.Headers.CacheControl.NoStore &&
                    authorized.Headers.Pragma.Any(x=>x.Name=="no-cache"),
                    "Authorized mobile profile did not prohibit caching.");
            }
            using(var rejected=await fan.GetAsync("/api/mobile/calendar?month=2026-10"))
            {
                Check.Equal(403,(int)rejected.StatusCode,"Mobile role denial cache-policy probe failed.");
                Check.True(rejected.Headers.CacheControl?.Private==true &&
                    rejected.Headers.CacheControl.NoStore,
                    "Denied mobile calendar response could be cached.");
            }

            await FamilyReadChecksAsync(accounts,parent,player,coach,management,fan);
            await FamilyInvitationChecksAsync(accounts,parent,player,coach,management,fan);
            await CalendarRequestAsync(player,HttpMethod.Get,"/api/mobile/calendar?month=2026-10",null,503);
            await CalendarReadinessChecksAsync(input,player);
            await CalendarOwnerChecksAsync(input);
            await CalendarScopeChecksAsync(input,player,parent,coach,management,fan);
            await CalendarRoleSwitchBoundaryChecksAsync(input);
            await CalendarAvailabilityChecksAsync(input,player,parent,coach,management,fan);
            await CalendarFinalBindingChecksAsync(input,player,parent,coach,management);
            await FamilyDelegatedCalendarChecksAsync(input,parent,player,fan);
            await database.AssertCalendarRuntimePermissionsAsync(input);
            await AttendanceAchievementChecksAsync(input,player,parent,fan);
            await MatchWorkspaceHttpChecksAsync(input,player,parent,coach,management,fan);
        }
        finally
        {
            await database.CleanupCalendarImportsAsync();await database.CleanupAccountImportsAsync();
            await database.CleanupStaffImportAsync(accounts.Staff);await database.CleanupRosterImportAsync(accounts.Roster);
        }
        await using var cleaned=database.CreateContext();
        Check.True(!await cleaned.CalendarImportStates.AnyAsync()&&!await cleaned.CalendarItems.AnyAsync()&&!await cleaned.CalendarSourceDocuments.AnyAsync()&&
            !await cleaned.CalendarResponses.AnyAsync()&&!await cleaned.MobileIdentities.AnyAsync()&&!await cleaned.AdminAccounts.AnyAsync(),
            "Exact calendar cleanup left imported data before subsequent native-auth scenarios.");
    }

    private async Task AttendanceAchievementChecksAsync(CalendarDatabaseFixture input,HttpClient player,HttpClient parent,HttpClient fan)
    {
        const string path="/api/mobile/profile/matchday-awards";
        var first=input.Id("award-training-one");var second=input.Id("award-training-two");
        var child=input.Accounts.ChildId;
        await using var db=database.CreateContext();
        try
        {
            // Actual staff-marked attendance, not RSVP. The isolated fixture
            // owns both source events and the child; no production data.
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO club.academy_training_attendance(organization_id,event_id,player_id,status,recorded_by) SELECT 'lefteria_fc_academy',{first},{child},'present',id FROM identity.admin_accounts WHERE username={input.Accounts.Prefix+"-user"}");
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO club.academy_training_attendance(organization_id,event_id,player_id,status,recorded_by) SELECT 'lefteria_fc_academy',{second},{child},'present',id FROM identity.admin_accounts WHERE username={input.Accounts.Prefix+"-user"}");
            var page=await CalendarRequestAsync(parent,HttpMethod.Get,path,null,200);
            var award=page.GetProperty("attendance_achievements").EnumerateArray().Single(x=>x.GetProperty("player_id").GetString()==child&&x.GetProperty("period").GetString()=="week"&&x.GetProperty("start_date").GetString()=="2026-09-07");
            Check.Equal(2,award.GetProperty("attended").GetInt32(),"Verified weekly training milestone count is wrong.");
            Check.True(award.GetProperty("period_closed").GetBoolean(),"Historical training week was not closed.");
            var other=await CalendarRequestAsync(player,HttpMethod.Get,path,null,200);
            Check.True(!other.GetProperty("attendance_achievements").EnumerateArray().Any(x=>x.GetProperty("player_id").GetString()==child),"Foreign child's achievement leaked.");
            await CalendarRequestAsync(fan,HttpMethod.Get,path,null,403);
            var later=await CalendarRequestAsync(parent,HttpMethod.Get,path+"?offset=50",null,200);
            Check.Equal(0,later.GetProperty("attendance_achievements").GetArrayLength(),"Historical pages repeated attendance achievements.");
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.academy_training_attendance SET status='absent',version=2 WHERE event_id={second} AND player_id={child}");
            var corrected=await CalendarRequestAsync(parent,HttpMethod.Get,path,null,200);
            Check.True(!corrected.GetProperty("attendance_achievements").EnumerateArray().Any(x=>x.GetProperty("player_id").GetString()==child&&x.GetProperty("period").GetString()=="week"&&x.GetProperty("start_date").GetString()=="2026-09-07"),"Corrected absence retained an unearned badge.");
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.academy_training_attendance SET status='present',version=3 WHERE event_id={second} AND player_id={child}");
            await db.CalendarItems.Where(row=>row.Kind=="training"&&row.Id==second).ExecuteUpdateAsync(setters=>setters.SetProperty(row=>row.IsCancelled,true));
            var cancelled=await CalendarRequestAsync(parent,HttpMethod.Get,path,null,200);
            Check.True(!cancelled.GetProperty("attendance_achievements").EnumerateArray().Any(x=>x.GetProperty("player_id").GetString()==child&&x.GetProperty("period").GetString()=="week"&&x.GetProperty("start_date").GetString()=="2026-09-07"),"Cancelled training counted toward a milestone.");
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM club.academy_training_attendance WHERE player_id={child} AND event_id IN ({first},{second})");
            await db.CalendarItems.Where(row=>row.Kind=="training"&&row.Id==second).ExecuteUpdateAsync(setters=>setters.SetProperty(row=>row.IsCancelled,false));
        }
    }

    private async Task MatchWorkspaceHttpChecksAsync(CalendarDatabaseFixture input,HttpClient player,
        HttpClient parent,HttpClient coach,HttpClient management,HttpClient fan)
    {
        string Path(string suffix)=>"/api/mobile/calendar/match/"+input.Id(suffix)+"/workspace";
        var first=Path("rotation-one");var next=Path("rotation-two");
        var child=input.Accounts.ChildId;var guest=input.SecondChild;
        var city=Guid.NewGuid();var site=Guid.NewGuid();var scope=Guid.NewGuid();
        var adminName=input.Accounts.Prefix+"-user";
        var chosen=new[]{new{player_id=child,assignment="starter",position=(string?)null},
            new{player_id=guest,assignment="reserve",position=(string?)null}};
        var rotated=new[]{new{player_id=child,assignment="reserve",position=(string?)null},
            new{player_id=guest,assignment="starter",position=(string?)null}};
        object Squad(int version,object rows,string note="")=>new
        {action="select_squad",expected_version=version,squad=rows,statistics=(object?)null,
            rotation_note=note,review_reason=(string?)null};
        await using var db=database.CreateContext();
        try
        {
            await CalendarRequestAsync(parent,HttpMethod.Get,first,null,403);
            await CalendarRequestAsync(player,HttpMethod.Get,first,null,403);
            await CalendarRequestAsync(fan,HttpMethod.Get,first,null,403);
            await CalendarRequestAsync(coach,HttpMethod.Get,Path("rotation-outside"),null,403);
            var view=await CalendarRequestAsync(coach,HttpMethod.Get,first,null,200);
            Check.Equal("grassroots",view.GetProperty("mode").GetString(),"Academy fixture used First Team mode.");
            Check.True(view.GetProperty("roster").EnumerateArray().Any(p=>p.GetProperty("player_id").GetString()==guest),
                "Explicit current same-organization guest missing from host match roster.");
            Check.True(view.GetProperty("roster").EnumerateArray().All(p=>p.GetProperty("position").ValueKind==JsonValueKind.Null),
                "Academy roster exposed permanent playing positions.");
            await CalendarRequestAsync(coach,HttpMethod.Post,first,Squad(0,new[]{new{player_id=child,assignment="starter",position="GK"}}),422);
            await CalendarRequestAsync(coach,HttpMethod.Post,first,Squad(0,new[]{chosen[0],chosen[0]}),422);
            await CalendarRequestAsync(coach,HttpMethod.Post,first,Squad(0,new[]{new{player_id=input.FcChild,assignment="starter",position=(string?)null}}),422);
            var saved=await CalendarRequestAsync(coach,HttpMethod.Post,first,Squad(0,chosen),200);
            Check.Equal(1,saved.GetProperty("version").GetInt32(),"First selection was not persisted.");
            Check.Equal("selected",saved.GetProperty("state").GetString(),"Selection was not confirmed.");
            await CalendarRequestAsync(coach,HttpMethod.Post,first,Squad(0,chosen),409);
            var persisted=await CalendarRequestAsync(coach,HttpMethod.Get,first,null,200);
            Check.Equal(2,persisted.GetProperty("squad").GetArrayLength(),"Reload lost saved squad.");
            var nextView=await CalendarRequestAsync(coach,HttpMethod.Get,next,null,200);
            var priorReserve=nextView.GetProperty("roster").EnumerateArray().Single(p=>p.GetProperty("player_id").GetString()==guest);
            Check.Equal("reserve",priorReserve.GetProperty("last_assignment").GetString(),"Previous confirmed reserve not projected.");
            await CalendarRequestAsync(coach,HttpMethod.Post,next,Squad(0,chosen),422);
            var changed=await CalendarRequestAsync(coach,HttpMethod.Post,next,Squad(0,rotated),200);
            Check.Equal("starter",changed.GetProperty("squad").EnumerateArray().Single(p=>p.GetProperty("player_id").GetString()==guest).GetProperty("assignment").GetString(),
                "Next match did not persist rotated starter.");
            object Attendance(int version,params string[] ids)=>new{action="confirm_attendance",expected_version=version,
                squad=(object?)null,statistics=(object?)null,rotation_note=(string?)null,review_reason=(string?)null,attendance_ids=ids};
            await CalendarRequestAsync(parent,HttpMethod.Post,first,Attendance(1,child),403);
            var today=DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow,"Asia/Nicosia").DateTime);
            // Set a synthetic fixture to today's date only inside this isolated test.
            await db.CalendarItems.Where(row=>row.Kind=="match"&&row.Id==input.Id("rotation-one"))
                .ExecuteUpdateAsync(setters=>setters.SetProperty(row=>row.StaffDay,today).SetProperty(row=>row.StaffEndDay,today));
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO club.group_match_timing(organization_id,host_id,duration_minutes,players_on_field,version,updated_by) SELECT 'lefteria_fc_academy',{input.Accounts.GroupId},45,7,1,id FROM identity.admin_accounts WHERE username={input.Accounts.Prefix+"-user"}");
            var inherited=await CalendarRequestAsync(coach,HttpMethod.Get,first,null,200);
            Check.Equal(45,inherited.GetProperty("timing").GetProperty("duration_minutes").GetInt32(),"Group duration not inherited.");
            Check.Equal(7,inherited.GetProperty("timing").GetProperty("players_on_field").GetInt32(),"Group format not inherited.");
            Check.True(inherited.GetProperty("timing").GetProperty("attendance_ids").ValueKind==JsonValueKind.Null,
                "Attendance was fabricated from the selection.");
            await CalendarRequestAsync(coach,HttpMethod.Post,first,Attendance(1,child,child),422);
            await CalendarRequestAsync(coach,HttpMethod.Post,first,Attendance(1,input.FcChild),422);
            var attendance=await CalendarRequestAsync(coach,HttpMethod.Post,first,Attendance(1,child),200);
            Check.Equal(2,attendance.GetProperty("version").GetInt32(),"Attendance not versioned.");
            Check.True(attendance.GetProperty("timing").GetProperty("frozen").GetBoolean(),"Timing was not frozen on match day.");
            Check.Equal(1,attendance.GetProperty("timing").GetProperty("attendance_ids").GetArrayLength(),"Actual attendance not persisted.");
            await CalendarRequestAsync(coach,HttpMethod.Post,first,Attendance(1,child),409);
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.group_match_timing SET duration_minutes=60,players_on_field=9,version=2 WHERE organization_id='lefteria_fc_academy' AND host_id={input.Accounts.GroupId}");
            var frozen=await CalendarRequestAsync(coach,HttpMethod.Get,first,null,200);
            Check.Equal(45,frozen.GetProperty("timing").GetProperty("duration_minutes").GetInt32(),"Later group settings changed the match snapshot.");
            var corrected=await CalendarRequestAsync(coach,HttpMethod.Post,first,Attendance(2,child,guest),200);
            Check.Equal(3,corrected.GetProperty("version").GetInt32(),"Attendance correction not persisted.");
            Check.Equal(7,corrected.GetProperty("timing").GetProperty("players_on_field").GetInt32(),"Attendance correction changed frozen format.");
            object Stats(int version)=>new{action="submit_statistics",expected_version=version,squad=(object?)null,
                statistics=new[]{new{player_id=child,minutes_played=20,goals=4,assists=0},
                    new{player_id=guest,minutes_played=20,goals=1,assists=0}},rotation_note=(string?)null,review_reason=(string?)null};
            await CalendarRequestAsync(coach,HttpMethod.Post,first,Stats(3),409);
            await db.CalendarItems.Where(row=>row.Kind=="match"&&row.Id==input.Id("rotation-one"))
                .ExecuteUpdateAsync(setters=>setters.SetProperty(row=>row.Status,"completed"));
            // Exercise the real authenticated matchday endpoints with the frozen
            // actual-attendance snapshot, not RSVP or the full group roster.
            var matchday="/api/mobile/calendar/match/"+input.Id("rotation-one")+"/matchday";
            await CalendarRequestAsync(parent,HttpMethod.Get,matchday,null,403);
            var finished=DateTimeOffset.UtcNow;
            await CalendarRequestAsync(parent,HttpMethod.Post,matchday+"/open",new{finished_at=finished},403);
            var window=await CalendarRequestAsync(coach,HttpMethod.Post,matchday+"/open",new{finished_at=finished},200);
            Check.Equal(48d,(window.GetProperty("closes_at").GetDateTimeOffset()-window.GetProperty("finished_at").GetDateTimeOffset()).TotalHours,
                "The completion window must last exactly 48 hours.");
            await CalendarRequestAsync(coach,HttpMethod.Post,matchday+"/open",new{finished_at=finished.AddSeconds(-1)},409);
            var member=await CalendarRequestAsync(parent,HttpMethod.Get,matchday,null,200);
            Check.True(member.GetProperty("open").GetBoolean(),"Verified attendee did not get open matchday.");
            Check.Equal(2,member.GetProperty("candidates").GetArrayLength(),"MVP list is not the actual attendance.");
            await CalendarRequestAsync(player,HttpMethod.Get,matchday,null,403);
            await CalendarRequestAsync(fan,HttpMethod.Get,matchday,null,403);
            object Report(string id,Guid request,int minutes,int goals=0)=>new{
                action="submit",player_id=id,request_id=request,minutes_played=minutes,goals,assists=0};
            object Vote(string id)=>new{action="vote",player_id=id,request_id=(Guid?)null,
                minutes_played=(int?)null,goals=(int?)null,assists=(int?)null};
            await CalendarRequestAsync(parent,HttpMethod.Post,matchday,Report(input.FcChild,Guid.NewGuid(),20),403);
            await CalendarRequestAsync(parent,HttpMethod.Post,matchday,Report(child,Guid.NewGuid(),46),422);
            var request=Guid.NewGuid();
            var reported=await CalendarRequestAsync(parent,HttpMethod.Post,matchday,Report(child,request,20,4),200);
            var report=reported.GetProperty("reports").EnumerateArray().Single();
            Check.Equal("pending",report.GetProperty("status").GetString(),"Member report bypassed approval.");
            var reportId=report.GetProperty("id").GetGuid();
            var repeated=await CalendarRequestAsync(parent,HttpMethod.Post,matchday,Report(child,request,20,4),200);
            Check.Equal(1,repeated.GetProperty("reports").GetArrayLength(),"Retry created a duplicate report.");
            await CalendarRequestAsync(parent,HttpMethod.Post,matchday,Report(child,request,21),409);
            await CalendarRequestAsync(parent,HttpMethod.Post,matchday,Report(child,Guid.NewGuid(),20),409);
            var other=await CalendarRequestAsync(parent,HttpMethod.Post,matchday,Report(guest,Guid.NewGuid(),20,1),200);
            var guestReport=other.GetProperty("reports").EnumerateArray().Single(x=>x.GetProperty("player_id").GetString()==guest).GetProperty("id").GetGuid();
            await CalendarRequestAsync(parent,HttpMethod.Post,matchday+"/staff",new{report_id=reportId,action="approve",reason=""},403);
            const string trophies="/api/mobile/profile/matchday-awards";
            var pendingAwards=await CalendarRequestAsync(parent,HttpMethod.Get,trophies,null,200);
            var pendingTotals=pendingAwards.GetProperty("verified_statistics").EnumerateArray().Single(x=>x.GetProperty("player_id").GetString()==child).GetProperty("statistics");
            Check.Equal(0,pendingTotals.GetProperty("goals").GetInt32(),"Pending report inflated player statistics.");
            var pendingGoal=pendingAwards.GetProperty("collection").EnumerateArray().Single(x=>
                x.GetProperty("player_id").GetString()==child&&x.GetProperty("code").GetString()=="four_goals");
            Check.True(!pendingGoal.GetProperty("earned").GetBoolean(),"Pending goals unlocked a trophy.");
            Console.WriteLine("CHECK matchday: assigned coach approval");
            var reviewed=await CalendarRequestAsync(coach,HttpMethod.Post,matchday+"/staff",new{report_id=reportId,action="approve",reason=""},200);
            Check.Equal("approved",reviewed.GetProperty("reports").EnumerateArray().Single(x=>x.GetProperty("id").GetGuid()==reportId).GetProperty("status").GetString(),
                "Assigned coach could not approve an attended child's report.");
            var goalAwards=await CalendarRequestAsync(parent,HttpMethod.Get,trophies,null,200);
            var approvedTotals=goalAwards.GetProperty("verified_statistics").EnumerateArray().Single(x=>x.GetProperty("player_id").GetString()==child).GetProperty("statistics");
            Check.Equal(1,approvedTotals.GetProperty("verified_matches").GetInt32(),"Approved match counted incorrectly.");
            Check.Equal(1,approvedTotals.GetProperty("appearances").GetInt32(),"Verified appearance missing.");
            Check.Equal(4,approvedTotals.GetProperty("goals").GetInt32(),"Approved goals missing from player statistics.");
            Check.Equal(20,approvedTotals.GetProperty("minutes_played").GetInt32(),"Approved minutes missing from player statistics.");
            var goalTrophy=goalAwards.GetProperty("collection").EnumerateArray().Single(x=>
                x.GetProperty("player_id").GetString()==child&&x.GetProperty("code").GetString()=="four_goals");
            Check.True(goalTrophy.GetProperty("earned").GetBoolean(),"Four approved goals did not unlock the trophy.");
            Check.Equal(4,goalTrophy.GetProperty("progress").GetInt32(),"Incorrect verified goals.");
            Check.Equal(input.Id("rotation-one"),goalTrophy.GetProperty("match_evidence").GetProperty("match_id").GetString(),
                "Goal trophy lost exact match evidence.");
            Console.WriteLine("CHECK matchday: management rejection");
            var rejectReport=new{report_id=guestReport,action="reject",reason="Checked by staff"};
            // An imported group without a verified location is not sufficient
            // authority for management. Keep this negative test, then grant
            // the exact disposable Academy location before testing review.
            await PostAsync(management,"/api/mobile/management/organization",new{organization_id=OrganizationIds.Academy},200);
            await CalendarRequestAsync(management,HttpMethod.Post,matchday+"/staff",rejectRe…7820 tokens truncated…umerateArray()).ToArray();
        Check.Equal(201,players.Select(row=>row.GetProperty("id").GetString()).Distinct().Count(),"Staff response paging duplicated or omitted a player.");
        Check.True(players.Any(row=>row.GetProperty("id").GetString()==input.SecondChild),"Assigned host coach did not receive its explicit outside-group guest.");
        Check.True(players.Single(row=>row.GetProperty("id").GetString()==input.Accounts.ChildId).GetProperty("status").GetString()=="maybe","Staff response exposed physical attendance instead of RSVP.");
        var outside=await CalendarRequestAsync(coach,HttpMethod.Get,CalendarResponsesPath(input,"outside"),null,200);
        Check.True(outside.GetProperty("players").GetArrayLength()==1&&outside.GetProperty("players")[0].GetProperty("id").GetString()==input.Accounts.ChildId,
            "Guest invitation gave an outside coach the host group's roster names.");
        await CalendarRequestAsync(coach,HttpMethod.Get,CalendarResponsesPath(input,"group-two"),null,403);
        await CalendarRequestAsync(parent,HttpMethod.Get,CalendarResponsesPath(input,"host"),null,403);
        await CalendarRequestAsync(player,HttpMethod.Get,CalendarResponsesPath(input,"host"),null,403);
        await CalendarRequestAsync(coach,HttpMethod.Get,"/api/mobile/calendar/fixture/"+input.Id("shared")+"/responses",null,200);
        await CalendarRequestAsync(management,HttpMethod.Get,CalendarResponsesPath(input,"host"),null,200);
        foreach(var row in players)
            Check.True(row.EnumerateObject().All(property=>new[]{"id","name","number","position","image_url","status","updated_at"}.Contains(property.Name)),"Staff response returned a private roster field.");
        await CalendarEventChecksAsync(input,player,parent,coach,management,fan);
        await using var context=database.CreateContext();
        var actor=input.Accounts.Plan.Mobiles.Single(row=>row.Role=="parent").Id;
        var rows=await context.CalendarResponses.AsNoTracking().Where(row=>row.EventId==input.Id("host")&&row.PlayerId==input.Accounts.ChildId).ToArrayAsync();
        Check.True(rows.Count(row=>(row.Collection is "availability" or "event_attendance")&&row.Status=="maybe"&&row.ActorIdentityId==actor)==2&&
            rows.Single(row=>row.Collection=="attendance").Status=="present", "RSVP did not atomically upsert both response collections while preserving physical attendance.");
        var audit=await context.SecurityAuditEvents.AsNoTracking().Where(row=>row.Action=="mobile.calendar.availability"&&row.ActorIdentityId==actor).ToArrayAsync();
        Check.True(audit.Length==5&&audit.All(row=>row.DeviceSessionId.HasValue&&row.OrganizationId==OrganizationIds.Academy&&row.ReasonCode=="own_player_rsvp"&&row.SubjectDigest is null),"Successful own RSVP audit lost actor/session/organization binding or invalid writes added audit.");
        AssertCalendarSafe(JsonSerializer.Serialize(audit),input);
        var before=await context.CalendarResponses.AsNoTracking().Where(row=>row.EventId==input.Id("shared")&&row.Kind=="match").Select(row=>new{row.Collection,row.Status,row.UpdatedAt,row.ActorIdentityId}).ToArrayAsync();
        var playerActor=input.Accounts.Plan.Mobiles.Single(row=>row.Role=="player").Id;
        var count=await context.SecurityAuditEvents.CountAsync(row=>row.Action=="mobile.calendar.availability"&&row.ActorIdentityId==playerActor);
        var probe="calendar_audit_failure_"+Guid.NewGuid().ToString("N");
        await context.Database.ExecuteSqlRawAsync("CREATE FUNCTION audit.PROBE() RETURNS trigger LANGUAGE plpgsql AS $failure$ BEGIN IF NEW.action='mobile.calendar.availability' AND NEW.actor_identity_id='ACTOR'::uuid THEN RAISE EXCEPTION 'Isolated calendar audit failure'; END IF; RETURN NEW; END; $failure$; CREATE TRIGGER PROBE BEFORE INSERT ON audit.security_events FOR EACH ROW EXECUTE FUNCTION audit.PROBE();".Replace("PROBE",probe,StringComparison.Ordinal).Replace("ACTOR",playerActor.ToString(),StringComparison.Ordinal));
        try
        {
            await CalendarRequestAsync(player,HttpMethod.Post,path,new{event_id=input.Id("shared"),event_type="match",status="not_going"},503);
            var after=await context.CalendarResponses.AsNoTracking().Where(row=>row.EventId==input.Id("shared")&&row.Kind=="match").Select(row=>new{row.Collection,row.Status,row.UpdatedAt,row.ActorIdentityId}).ToArrayAsync();
            Check.True(before.OrderBy(row=>row.Collection).SequenceEqual(after.OrderBy(row=>row.Collection))&&
                await context.SecurityAuditEvents.CountAsync(row=>row.Action=="mobile.calendar.availability"&&row.ActorIdentityId==playerActor)==count,
                "Failed final RSVP audit left a response or availability mutation.");
        }
        finally{await context.Database.ExecuteSqlRawAsync("DROP TRIGGER IF EXISTS PROBE ON audit.security_events; DROP FUNCTION IF EXISTS audit.PROBE();".Replace("PROBE",probe,StringComparison.Ordinal));}
        foreach(var value in new[]{mine,staff,final,outside})AssertCalendarSafe(value.GetRawText(),input);
    }

    private async Task CalendarEventChecksAsync(CalendarDatabaseFixture input,HttpClient player,HttpClient parent,HttpClient coach,HttpClient management,HttpClient fan)
    {
        var hostPath="/api/mobile/calendar/event/"+input.Id("host");
        var parentAccount=input.Accounts.Plan.Mobiles.Single(row=>row.Role=="parent");
        var probeSession=new MobileSession(Guid.NewGuid(),parentAccount.Id,parentAccount.Phone,MobileRole.Parent,DateTimeOffset.UtcNow.AddMinutes(5));
        await using(var probeContext=database.CreateContext())
        {
            try
            {
                var probe=await new PostgresMobileCalendarRepository(probeContext).GetEventAsync(
                    probeSession,input.Id("host"),"event",input.Accounts.ChildId,CancellationToken.None);
                Check.Equal(input.Id("host"),probe.Item?.Id,"Single-event repository lookup returned the wrong source row.");
            }
            catch(NpgsqlException error)
            {
                throw new InvalidOperationException($"Single-event repository query failed. SQLSTATE={error.SqlState}; exception={error.GetType().Name}.");
            }
            catch(MobileAuthException error) when(error.Code==MobileAuthErrorCode.CalendarUnavailable)
            {
                throw new InvalidOperationException($"Single-event repository rejected the public projection with {error.Code}.");
            }
        }
        var member=await CalendarRequestAsync(parent,HttpMethod.Get,hostPath,null,200);
        Check.Equal(input.Accounts.ChildId,member.GetProperty("selected_player_id").GetString(),"Single-event lookup did not retain the canonical child selection.");
        Check.Equal(input.Id("host"),member.GetProperty("item").GetProperty("id").GetString(),"Single-event lookup returned the wrong item.");
        var secondPath="/api/mobile/calendar/event/"+input.Id("group-two");
        var second=await CalendarRequestAsync(parent,HttpMethod.Get,secondPath+"?player_id="+input.SecondChild,null,200);
        Check.Equal(input.SecondChild,second.GetProperty("selected_player_id").GetString(),"Authorized child selection was not returned.");
        var wrongChild=await CalendarRequestAsync(parent,HttpMethod.Get,secondPath+"?player_id="+input.Accounts.ChildId,null,404);
        var wrongOrganization=await CalendarRequestAsync(parent,HttpMethod.Get,"/api/mobile/calendar/match/"+input.Id("shared"),null,404);
        var fc=await CalendarRequestAsync(parent,HttpMethod.Get,"/api/mobile/calendar/fixture/"+input.Id("shared")+"?player_id="+input.FcChild,null,200);
        Check.Equal(OrganizationIds.Club,fc.GetProperty("item").GetProperty("organization_id").GetString(),"Parent single-event lookup crossed the selected child's organization.");
        var own=await CalendarRequestAsync(player,HttpMethod.Get,"/api/mobile/calendar/match/"+input.Id("shared"),null,200);
        Check.Equal("player",own.GetProperty("role").GetString(),"Player role was not retained in the event response.");
        var staff=await CalendarRequestAsync(coach,HttpMethod.Get,hostPath,null,200);
        Check.Equal(OrganizationIds.Academy,staff.GetProperty("item").GetProperty("organization_id").GetString(),"Coach event lookup lost the event organization.");
        var wrongGroup=await CalendarRequestAsync(coach,HttpMethod.Get,"/api/mobile/calendar/event/"+input.Id("group-two"),null,404);
        await CalendarRequestAsync(management,HttpMethod.Get,hostPath,null,200);
        var managementWrongOrganization=await CalendarRequestAsync(management,HttpMethod.Get,"/api/mobile/calendar/match/"+input.Id("shared"),null,404);
        var archived=await CalendarRequestAsync(parent,HttpMethod.Get,"/api/mobile/calendar/event/"+input.Id("archived"),null,404);
        var missing=await CalendarRequestAsync(parent,HttpMethod.Get,"/api/mobile/calendar/event/"+input.Id("missing"),null,404);
        var unlinked=await CalendarRequestAsync(parent,HttpMethod.Get,hostPath+"?player_id="+input.Accounts.PlayerId,null,404);
        var notFoundCode=missing.GetProperty("code").GetString();
        Check.True(new[]{wrongChild,wrongOrganization,wrongGroup,managementWrongOrganization,archived,unlinked}.All(result=>result.GetProperty("code").GetString()==notFoundCode),
            "Missing, archived and unauthorized calendar event responses were distinguishable.");
        await CalendarRequestAsync(fan,HttpMethod.Get,hostPath,null,403);
        await CalendarRequestAsync(coach,HttpMethod.Get,hostPath+"?player_id="+input.Accounts.ChildId,null,404);
        using(var response=await parent.GetAsync(hostPath))
        {
            Check.True(response.Headers.CacheControl?.Private==true&&response.Headers.CacheControl.NoStore&&
                response.Headers.Pragma.Any(value=>value.Name=="no-cache"),"Single-event calendar response did not use private no-store headers.");
        }
        foreach(var value in new[]{member,second,fc,own,staff})AssertCalendarSafe(value.GetRawText(),input);
    }

    private async Task CalendarFinalBindingChecksAsync(CalendarDatabaseFixture input,HttpClient player,HttpClient parent,HttpClient coach,HttpClient management)
    {
        await using var context=database.CreateContext();
        var playerId=input.Accounts.Plan.Mobiles.Single(row=>row.Role=="player").Id;
        var parentId=input.Accounts.Plan.Mobiles.Single(row=>row.Role=="parent").Id;
        var admin=input.Accounts.Plan.Admins.Single();
        var writePath="/api/mobile/availability";
        var month="/api/mobile/calendar?month=2026-10";
        var membership=await context.RosterPlayerAcademyGroups.AsNoTracking().SingleAsync(row=>row.PlayerId==input.Accounts.ChildId&&row.AcademyGroupId==input.Accounts.GroupId);
        var eventPath="/api/mobile/calendar/event/"+input.Id("host");
        await AtFinalQueryAsync(()=>CalendarRequestAsync(parent,HttpMethod.Get,eventPath,null,404),
            ()=>context.RosterPlayerAcademyGroups.Where(row=>row.PlayerId==membership.PlayerId&&row.AcademyGroupId==membership.AcademyGroupId).ExecuteDeleteAsync(),
            async()=>{context.RosterPlayerAcademyGroups.Add(membership);await context.SaveChangesAsync();});
        await AtFinalQueryAsync(()=>CalendarRequestAsync(parent,HttpMethod.Post,writePath,new{event_id=input.Id("host"),player_id=input.Accounts.ChildId,status="not_going"},403),
            ()=>context.RosterPlayerAcademyGroups.Where(row=>row.PlayerId==membership.PlayerId&&row.AcademyGroupId==membership.AcademyGroupId).ExecuteDeleteAsync(),
            async()=>{context.RosterPlayerAcademyGroups.Add(membership);await context.SaveChangesAsync();});
        context.ChangeTracker.Clear();
        var link=await context.MobileRecordLinks.AsNoTracking().SingleAsync(row=>row.IdentityId==parentId&&row.RecordId==input.Accounts.ChildId);
        await AtFinalQueryAsync(()=>CalendarRequestAsync(parent,HttpMethod.Get,month+"&player_id="+input.Accounts.ChildId,null,403),
            ()=>context.MobileRecordLinks.Where(row=>row.IdentityId==parentId&&row.RecordId==input.Accounts.ChildId).ExecuteDeleteAsync(),
            async()=>{context.MobileRecordLinks.Add(link);await context.SaveChangesAsync();});
        var assignment=await context.StaffAcademyGroups.AsNoTracking().SingleAsync(row=>row.StaffId==input.Accounts.StaffId&&row.AcademyGroupId==input.Accounts.GroupId);
        await AtFinalQueryAsync(()=>CalendarRequestAsync(coach,HttpMethod.Get,CalendarResponsesPath(input,"host"),null,403),
            ()=>context.StaffAcademyGroups.Where(row=>row.StaffId==assignment.StaffId&&row.AcademyGroupId==assignment.AcademyGroupId).ExecuteDeleteAsync(),
            async()=>{context.StaffAcademyGroups.Add(assignment);await context.SaveChangesAsync();});
        await AtFinalQueryAsync(()=>CalendarRequestAsync(coach,HttpMethod.Get,month,null,403),
            ()=>context.Staff.Where(row=>row.Id==input.Accounts.StaffId).ExecuteUpdateAsync(setters=>setters.SetProperty(row=>row.IsActive,false)),
            ()=>context.Staff.Where(row=>row.Id==input.Accounts.StaffId).ExecuteUpdateAsync(setters=>setters.SetProperty(row=>row.IsActive,true)));
        await AtFinalQueryAsync(()=>CalendarRequestAsync(management,HttpMethod.Get,CalendarResponsesPath(input,"host"),null,403),
            async()=>
            {
                await using var transaction=await context.Database.BeginTransactionAsync();
                await context.AdminAccounts.Where(row=>row.Id==admin.Id).ExecuteUpdateAsync(setters=>setters.SetProperty(row=>row.ActiveOrganizationId,(string?)null));
                await context.AdminOrganizationGrants.Where(row=>row.AdminAccountId==admin.Id&&row.OrganizationId==OrganizationIds.Academy).ExecuteDeleteAsync();
                await transaction.CommitAsync();
            },
            async()=>
            {
                context.AdminOrganizationGrants.Add(new(){AdminAccountId=admin.Id,OrganizationId=OrganizationIds.Academy});await context.SaveChangesAsync();
                await context.AdminAccounts.Where(row=>row.Id==admin.Id).ExecuteUpdateAsync(setters=>setters.SetProperty(row=>row.ActiveOrganizationId,OrganizationIds.Academy));
            });
        await AtFinalQueryAsync(()=>CalendarRequestAsync(management,HttpMethod.Get,month,null,403),
            ()=>context.AdminAccounts.Where(row=>row.Id==admin.Id).ExecuteUpdateAsync(setters=>setters.SetProperty(row=>row.NormalizedPhone,input.Accounts.ParentPhone.Digits)),
            ()=>context.AdminAccounts.Where(row=>row.Id==admin.Id).ExecuteUpdateAsync(setters=>setters.SetProperty(row=>row.NormalizedPhone,input.Accounts.StaffPhone.Digits)));
        await AtFinalQueryAsync(()=>CalendarRequestAsync(management,HttpMethod.Get,month,null,403),
            ()=>context.AdminAccounts.Where(row=>row.Id==admin.Id).ExecuteUpdateAsync(setters=>setters.SetProperty(row=>row.IsActive,false)),
            ()=>context.AdminAccounts.Where(row=>row.Id==admin.Id).ExecuteUpdateAsync(setters=>setters.SetProperty(row=>row.IsActive,true)));
        await AtFinalQueryAsync(()=>CalendarRequestAsync(player,HttpMethod.Get,"/api/mobile/my-availability",null,403),
            ()=>context.MobileIdentities.Where(row=>row.Id==playerId).ExecuteUpdateAsync(setters=>setters.SetProperty(row=>row.IsActive,false)),
            ()=>context.MobileIdentities.Where(row=>row.Id==playerId).ExecuteUpdateAsync(setters=>setters.SetProperty(row=>row.IsActive,true)));
        await AtFinalQueryAsync(()=>CalendarRequestAsync(parent,HttpMethod.Post,writePath,new{event_id=input.Id("host"),status="not_going"},403),
            ()=>context.MobileIdentities.Where(row=>row.Id==parentId).ExecuteUpdateAsync(setters=>setters.SetProperty(row=>row.IsActive,false)),
            ()=>context.MobileIdentities.Where(row=>row.Id==parentId).ExecuteUpdateAsync(setters=>setters.SetProperty(row=>row.IsActive,true)));
        await context.AdminAccounts.Where(row=>row.Id==admin.Id).ExecuteUpdateAsync(setters=>setters.SetProperty(row=>row.ActiveOrganizationId,(string?)null));
        try{await CalendarRequestAsync(management,HttpMethod.Get,month,null,403);}
        finally{await context.AdminAccounts.Where(row=>row.Id==admin.Id).ExecuteUpdateAsync(setters=>setters.SetProperty(row=>row.ActiveOrganizationId,OrganizationIds.Academy));}
        Check.Equal("maybe",(await context.CalendarResponses.AsNoTracking().SingleAsync(row=>row.Collection=="availability"&&row.EventId==input.Id("host")&&row.PlayerId==input.Accounts.ChildId)).Status,
            "A revoked final binding still changed RSVP state.");
        Check.Equal(5,await context.SecurityAuditEvents.CountAsync(row=>row.ActorIdentityId==parentId&&row.Action=="mobile.calendar.availability"),"Denied final-query mutations appended a success audit.");

        async Task AtFinalQueryAsync(Func<Task<JsonElement>> request,Func<Task> revoke,Func<Task> restore)
        {
            var gate=factory.CalendarGate.HoldNext();var pending=request();var revoked=false;
            try
            {
                var entered=gate.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
                if(await Task.WhenAny(entered,pending)==pending){await pending;throw new InvalidOperationException("Calendar request completed before the final-query gate.");}
                await entered;await revoke();revoked=true;gate.Release.TrySetResult();
                var denied=await pending;AssertCalendarSafe(denied.GetRawText(),input);
                Check.True(!denied.TryGetProperty("items",out _)&&!denied.TryGetProperty("players",out _),"Final authorization refusal returned stale private calendar data.");
            }
            finally{gate.Release.TrySetResult();try{await pending;}finally{if(revoked)await restore();}}
        }
    }

    private async Task ExpectCalendarRefusalAsync(CalendarDatabaseFixture input,string code,bool runtime=false,string? expectedDigest=null,
        ValidatedCalendarImport? manifest=null,string? expectedDatabase=null,string environment="development")
    {
        try{await database.ApplyCalendarAsync(input,runtime:runtime,expectedDigest:expectedDigest,manifest:manifest,expectedDatabase:expectedDatabase,environment:environment);}
        catch(RosterImportApplyException issue)when(issue.Code==code){return;}
        throw new InvalidOperationException("Owner calendar import did not refuse fixed code: "+code);
    }

    private static string CalendarResponsesPath(CalendarDatabaseFixture input,string suffix)=>"/api/mobile/calendar/event/"+input.Id(suffix)+"/responses";
    private static string[] CalendarIds(JsonElement page)=>page.GetProperty("items").EnumerateArray().Select(row=>row.GetProperty("id").GetString()!).ToArray();
    private static void AssertCalendarSafe(string output,CalendarDatabaseFixture input)
    {
        Check.True(!output.Contains("PRIVATE_CALENDAR_SOURCE_MARKER",StringComparison.Ordinal)&&!output.Contains("UNPUBLISHED_SUMMARY_MARKER",StringComparison.Ordinal)&&
            !output.Contains("private-principal-marker",StringComparison.Ordinal)&&!output.Contains("$2b$",StringComparison.Ordinal)&&!output.Contains("source_json",StringComparison.Ordinal)&&
            !output.Contains("manifest_bytes",StringComparison.Ordinal)&&!input.Accounts.Phones.Any(phone=>output.Contains(phone,StringComparison.Ordinal)),"Calendar output leaked protected source, credential or contact data.");
    }
    private static async Task<JsonElement> CalendarRequestAsync(HttpClient client,HttpMethod method,string path,object? body,int expectedStatus)
    {
        using var request=new HttpRequestMessage(method,path);if(body is not null)request.Content=JsonContent.Create(body);
        using var response=await client.SendAsync(request);return await CalendarResponseAsync(response,expectedStatus);
    }
    private static async Task CalendarRawRequestAsync(HttpClient client,string path,string json,int expectedStatus)
    {
        using var body=new StringContent(json,Encoding.UTF8,"application/json");using var response=await client.PostAsync(path,body);
        await CalendarResponseAsync(response,expectedStatus);
    }
    private static async Task<JsonElement> CalendarResponseAsync(HttpResponseMessage response,int expectedStatus)
    {
        var content=await response.Content.ReadAsByteArrayAsync();
        var actual=(int)response.StatusCode;
        var body=default(JsonElement);var code="none";
        if(content.Length>0)
        {
            try
            {
                using var document=JsonDocument.Parse(content);body=document.RootElement.Clone();
                if(body.ValueKind==JsonValueKind.Object&&body.TryGetProperty("code",out var value)&&value.ValueKind==JsonValueKind.String)
                {
                    var candidate=value.GetString();
                    code=candidate is {Length:>0 and <=64}&&candidate.All(character=>character is >= 'a' and <= 'z' or '_')?candidate:"redacted";
                }
            }
            catch(JsonException){code="non_json";}
        }
        var request=response.RequestMessage;
        Check.Equal(expectedStatus,actual,$"Calendar HTTP {request?.Method.Method??"unknown"} {CalendarSafeRequestPath(request?.RequestUri)} expected={expectedStatus} observed={actual} code={code}.");
        Check.True(response.Headers.CacheControl?.NoStore==true,"Private calendar response did not carry no-store.");
        if(content.Length==0)return default;
        Check.True(body.ValueKind!=JsonValueKind.Undefined,"Calendar HTTP returned a non-JSON response.");
        return body;
    }
    private static string CalendarSafeRequestPath(Uri? uri)
    {
        if(uri is null||!uri.IsAbsoluteUri)return "{unknown_path}";
        var path=uri.AbsolutePath;
        if(path.StartsWith("/api/mobile/calendar/",StringComparison.Ordinal))
        {
            var parts=path.Split('/',StringSplitOptions.RemoveEmptyEntries);
            var kind=parts.Length>3&&parts[3] is "event" or "match" or "fixture" or "training"?parts[3]:"{event_type}";
            var suffix=parts.Length>5&&parts[5] is "workspace" or "matchday" or "responses"?parts[5]:"{operation}";
            var sub=parts.Length>6&&parts[6] is "open" or "staff"?"/"+parts[6]:"";
            return "/api/mobile/calendar/"+kind+"/{event_id}/"+suffix+sub;
        }
        if(path is not ("/api/mobile/calendar" or "/api/mobile/availability" or "/api/mobile/my-availability" or "/api/mobile/profile/matchday-awards"))return "/api/mobile/{route}";
        if(uri.Query.Length==0)return path;
        var query=uri.Query.TrimStart('?').Split('&',StringSplitOptions.RemoveEmptyEntries).Select(part=>
        {
            var pair=part.Split('=',2);var key=pair[0];var value=pair.Length==2?pair[1]:"";
            return key switch
            {
                "month"=>"month="+(value.Length==7&&value[4]=='-'&&value.Where((_,index)=>index!=4).All(character=>character is >= '0' and <= '9')?value:"{invalid}"),
                "offset"=>"offset="+(value.Length is >0 and <=6&&value.All(character=>character is >= '0' and <= '9')?value:"{invalid}"),
                "player_id"=>"player_id={selected}","organization_id"=>"organization_id={selected}","role"=>"role={selected}",_=>"{selector}"
            };
        });
        return path+"?"+string.Join('&',query);
    }
}
